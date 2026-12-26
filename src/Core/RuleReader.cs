using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SignoffBIM.Core;

/// <summary>
/// Turns the text of a rule file into a RuleSet, or lists every mistake with its line number.
/// Anything not understood is a mistake: a silently ignored rule would look like a pass.
/// </summary>
internal sealed class RuleReader
{
    /// <summary>The settings each check uses, besides those in Common.</summary>
    private static readonly Dictionary<CheckKind, string[]> SettingsOf = new()
    {
        [CheckKind.Manual] = Array.Empty<string>(),
        [CheckKind.Warnings] = new[] { "max", "match" },
        [CheckKind.DuplicateMarks] = new[] { "max", "marks" },
        [CheckKind.MissingMarks] = new[] { "max", "marks" },
        [CheckKind.ImportedCad] = new[] { "max" },
        [CheckKind.Pinned] = new[] { "max", "targets" },
        [CheckKind.ViewTemplates] = new[] { "max" },
        [CheckKind.ViewsNotOnSheets] = new[] { "max" },
        [CheckKind.UnusedViewTemplates] = new[] { "max" },
        [CheckKind.RequiredParameters] = new[] { "max", "parameters" },
        [CheckKind.DesignOptions] = new[] { "max" },
        [CheckKind.Groups] = new[] { "max" },
        [CheckKind.Worksharing] = Array.Empty<string>(),
        [CheckKind.View3dNamed] = new[] { "name" },
        [CheckKind.CopyMonitored] = new[] { "max", "targets" },
        [CheckKind.LinkWorksets] = new[] { "max" },
        [CheckKind.UnusedFamilies] = new[] { "max" },
        [CheckKind.EmptyElevationTags] = new[] { "max" }
    };
    private const int Shown = 10;
    private const string Partly = "partlyChecked";
    private static readonly string[] Common = { "title", "clause", "note", "check", Partly };
    private static readonly string[] Targets = { "links", "levels", "grids" };
    private static readonly Dictionary<string, CheckKind> Checks =
        SettingsOf.Keys.ToDictionary(k => JsonNamingPolicy.CamelCase.ConvertName(k.ToString()), StringComparer.OrdinalIgnoreCase);

    private sealed record Node(JsonTokenType Kind, string Text, int Line)
    {
        public List<(string Key, int Line, Node Value)> Settings { get; } = new();
        public List<Node> Items { get; } = new();
    }

    private readonly IReadOnlySet<string>? _categories;
    private readonly List<(int Line, string Text)> _mistakes = new();

    private RuleReader(IReadOnlySet<string>? categories) => _categories = categories;

    /// <param name="categories">Every category name Revit knows, or null when Revit is not running.</param>
    public static RuleSet Read(string json, IReadOnlySet<string>? categories)
    {
        Node root;
        try { root = Parse(Encoding.UTF8.GetBytes(json)); }
        catch (JsonException ex)
        {
            string hint = ex.Message.Contains("escap") ? "a backslash must be written twice, as in \"\\\\b\"."
                : json.Trim().Length == 0 ? "the file is empty."
                : "this cannot be read. Look for a missing or extra comma, quote or bracket, here or on the line before.";
            throw new InvalidDataException($"Line {ex.LineNumber + 1}: {hint}", ex);
        }
        var reader = new RuleReader(categories);
        RuleSet rules = reader.File(root);
        if (reader._mistakes.Count == 0) return rules;
        var lines = reader._mistakes.OrderBy(m => m.Line).Select(m => $"Line {m.Line}: {m.Text}").ToList();
        if (lines.Count > Shown) lines = lines.Take(Shown).Append($"... and {lines.Count - Shown} more.").ToList();
        throw new InvalidDataException(string.Join("\n", lines));
    }

    private static Node Parse(byte[] utf8)
    {
        var json = new Utf8JsonReader(utf8, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        int line = 1; long at = 0;
        json.Read();
        Node root = Value(ref json);
        json.Read(); // anything after the last bracket is an error
        return root;

        int Line(long position)
        {
            for (; at < position; at++) if (utf8[at] == '\n') line++;
            return line;
        }

        Node Value(ref Utf8JsonReader r)
        {
            string text = r.TokenType == JsonTokenType.String ? r.GetString()! : Encoding.UTF8.GetString(r.ValueSpan);
            var node = new Node(r.TokenType, text, Line(r.TokenStartIndex));
            if (r.TokenType == JsonTokenType.StartArray)
                while (r.Read() && r.TokenType != JsonTokenType.EndArray) node.Items.Add(Value(ref r));
            else if (r.TokenType == JsonTokenType.StartObject)
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    string key = r.GetString()!;
                    int keyLine = Line(r.TokenStartIndex);
                    r.Read();
                    node.Settings.Add((key, keyLine, Value(ref r)));
                }
            return node;
        }
    }

    private void Wrong(int line, string text) => _mistakes.Add((line, text.Length > 400 ? text[..400] + "..." : text));

    private RuleSet File(Node root)
    {
        var rules = new RuleSet();
        var s = Settings(root, "The file", "name", "source", "placeholderValues", "ignoreViewPrefixes", "requirements");
        if (s == null) return rules;
        rules.Name = Text(s, "name");
        rules.Source = Text(s, "source");
        rules.PlaceholderValues = Texts(s, "placeholderValues");
        rules.IgnoreViewPrefixes = Texts(s, "ignoreViewPrefixes"); // an empty one would ignore every view, so Texts refuses it
        rules.Requirements = List(s, "requirements").Select(Requirement).ToList();
        if (!s.ContainsKey("requirements")) Wrong(root.Line, "the file needs a \"requirements\" list.");
        else if (s["requirements"] is { Kind: JsonTokenType.StartArray, Items.Count: 0 } empty) Wrong(empty.Line, "the \"requirements\" list is empty.");
        return rules;
    }

    private Requirement Requirement(Node node)
    {
        var r = new Requirement();
        var s = Settings(node, "A requirement", Common.Concat(SettingsOf.Values.SelectMany(v => v)).Distinct().ToArray());
        if (s == null) return r;
        r.Title = Text(s, "title");
        r.Clause = Text(s, "clause");
        r.Note = Text(s, "note");
        string who = r.Title.Length > 0 ? $"'{r.Title}'" : "this requirement";
        if (r.Title.Length == 0) Wrong(node.Line, "this requirement needs a \"title\".");

        string check = Text(s, "check");
        if (!s.ContainsKey("check")) { Wrong(node.Line, $"{who} needs a \"check\"."); return r; }
        if (!Checks.TryGetValue(check, out CheckKind kind))
        {
            if (s["check"].Kind == JsonTokenType.String) Wrong(s["check"].Line, $"there is no check called \"{check}\".{Suggest(check, Checks.Keys)}");
            return r;
        }
        r.Check = kind;
        foreach (var (key, value) in s)
            if (key == Partly ? kind == CheckKind.Manual : !Common.Contains(key) && !SettingsOf[kind].Contains(key))
                Wrong(value.Line, $"the check \"{check}\" does not use \"{key}\". Remove it, or use a different check.");
        foreach (string needed in SettingsOf[kind].Where(k => k is not ("max" or "match") && !s.ContainsKey(k)))
            Wrong(node.Line, $"{who} needs \"{needed}\".");

        if (s.TryGetValue("max", out Node? max))
        {
            if (max.Kind == JsonTokenType.Number && int.TryParse(max.Text, out int n) && n >= 0) r.Max = n;
            else Wrong(max.Line, "\"max\" must be a whole number, 0 or more, without quotes.");
        }
        if (s.TryGetValue(Partly, out Node? partly))
        {
            r.PartlyChecked = partly.Kind == JsonTokenType.True;
            if (partly.Kind is not (JsonTokenType.True or JsonTokenType.False)) Wrong(partly.Line, $"\"{Partly}\" must be true or false, without quotes.");
            else if (r.PartlyChecked && r.Note.Trim().Length == 0) Wrong(partly.Line, $"{who} is partly checked, so it needs a \"note\" that says what is not checked.");
        }
        r.Name = Text(s, "name");
        if (s.TryGetValue("name", out Node? name) && name.Kind == JsonTokenType.String && r.Name.Trim().Length == 0) Wrong(name.Line, "\"name\" is empty.");
        r.Match = Texts(s, "match", (text, line) =>
        {
            r.MatchLines.Add(line);
            try { _ = new Regex(text); } catch (ArgumentException) { Wrong(line, $"\"{text}\" is not a valid pattern. Check its brackets."); }
        });
        r.Targets = Texts(s, "targets", (text, line) =>
        {
            if (kind == CheckKind.CopyMonitored && text is not ("levels" or "grids")) Wrong(line, $"\"{text}\" cannot be used by this check. Use \"levels\" or \"grids\".");
            else if (!Targets.Contains(text)) Wrong(line, $"\"{text}\" cannot be pinned by this check. Use \"links\", \"levels\" or \"grids\".");
        });
        r.Marks = List(s, "marks").Select(n =>
        {
            var m = Settings(n, "An entry in \"marks\"", "category", "prefix");
            string prefix = m == null ? "" : Text(m, "prefix");
            if (prefix != prefix.TrimStart()) Wrong(m!["prefix"].Line, "\"prefix\" starts with a space. Remove it."); // " C-001" would hide that C-001 is taken
            return new MarkRule { Category = Category(n, m), Prefix = prefix };
        }).ToList();
        r.Parameters = List(s, "parameters").Select(n =>
        {
            var p = Settings(n, "An entry in \"parameters\"", "category", "names");
            if (p != null && !p.ContainsKey("names")) Wrong(n.Line, "this entry needs \"names\".");
            return new ParameterRule { Category = Category(n, p), Names = p == null ? new() : Texts(p, "names") };
        }).ToList();
        foreach (string key in new[] { "match", "targets", "marks", "parameters" })
            if (s.TryGetValue(key, out Node? list)) NotEmpty(key, list);
        return r;
    }

    private void NotEmpty(string key, Node list)
    {
        if (list is { Kind: JsonTokenType.StartArray, Items.Count: 0 }) Wrong(list.Line, $"the \"{key}\" list is empty.");
    }

    private string Category(Node node, Dictionary<string, Node>? s)
    {
        if (s == null) return "";
        if (!s.TryGetValue("category", out Node? value)) { Wrong(node.Line, "this entry needs a \"category\"."); return ""; }
        string name = Text(s, "category");
        if (value.Kind == JsonTokenType.String && (_categories != null ? !_categories.Contains(name) : !name.StartsWith("OST_")))
            Wrong(value.Line, $"\"{name}\" is not a Revit category name.{Suggest(name, _categories ?? Enumerable.Empty<string>())}{(name.StartsWith("OST_") ? "" : " These names start with \"OST_\".")}");
        return name;
    }

    /// <summary>Settings by name, or null if this is not a { } block. Names may use any capitals.</summary>
    private Dictionary<string, Node>? Settings(Node node, string what, params string[] allowed)
    {
        if (node.Kind != JsonTokenType.StartObject) { Wrong(node.Line, $"{what} must be a block in curly brackets {{ }}."); return null; }
        var found = new Dictionary<string, Node>();
        foreach (var (key, line, value) in node.Settings)
        {
            string? known = allowed.FirstOrDefault(a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (known == null) Wrong(line, $"there is no setting called \"{key}\" here.{Suggest(key, allowed)}");
            else if (!found.TryAdd(known, value)) Wrong(line, $"\"{known}\" is given twice.");
        }
        return found;
    }

    private string Text(Dictionary<string, Node> s, string key)
    {
        if (!s.TryGetValue(key, out Node? node)) return "";
        if (node.Kind != JsonTokenType.String) { Wrong(node.Line, $"\"{key}\" must be text in quotes."); return ""; }
        return Clean(node);
    }

    /// <summary>"\b" with one backslash is legal JSON for an invisible character, so the pattern would never match.</summary>
    private string Clean(Node node)
    {
        if (node.Text.Any(char.IsControl)) Wrong(node.Line, "this text has a hidden character. A backslash must be written twice, as in \"\\\\b\".");
        return node.Text;
    }

    private List<Node> List(Dictionary<string, Node> s, string key)
    {
        if (!s.TryGetValue(key, out Node? node)) return new();
        if (node.Kind == JsonTokenType.StartArray) return node.Items;
        Wrong(node.Line, $"\"{key}\" must be a list in square brackets [ ].");
        return new();
    }

    private List<string> Texts(Dictionary<string, Node> s, string key, Action<string, int>? test = null)
    {
        var texts = new List<string>();
        foreach (Node node in List(s, key))
        {
            if (node.Kind != JsonTokenType.String) { Wrong(node.Line, $"every item in \"{key}\" must be text in quotes."); continue; }
            if (node.Text.Trim().Length == 0) { Wrong(node.Line, $"\"{key}\" has an empty item."); continue; }
            texts.Add(Clean(node));
            test?.Invoke(node.Text, node.Line);
        }
        if (key == "names" && s.TryGetValue(key, out Node? list)) NotEmpty(key, list);
        return texts;
    }

    private int _suggested;

    /// <summary>Comparing with every category name is slow, so only for text that could be one, and not for hundreds of mistakes.</summary>
    private string Suggest(string typed, IEnumerable<string> known)
    {
        if (typed.Length > 100 || _suggested++ >= 5 * Shown) return "";
        var best = known.Select(k => (Name: k, Distance: Distance(typed.ToLowerInvariant(), k.ToLowerInvariant()))).OrderBy(x => x.Distance).FirstOrDefault();
        return best.Name != null && best.Distance <= Math.Max(2, typed.Length / 3) ? $" Did you mean \"{best.Name}\"?" : "";
    }

    /// <summary>How many letters must change to turn one word into the other.</summary>
    private static int Distance(string a, string b)
    {
        int[] row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
                (diagonal, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[b.Length];
    }
}
