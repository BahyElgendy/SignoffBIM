using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SignoffBIM.Core;

public enum CheckKind
{
    Manual, Warnings, DuplicateMarks, MissingMarks, ImportedCad, Pinned, ViewTemplates, ViewsNotOnSheets,
    UnusedViewTemplates, RequiredParameters, DesignOptions, Groups, Worksharing, View3dNamed, CopyMonitored, LinkWorksets, UnusedFamilies, EmptyElevationTags
}

public sealed class MarkRule
{
    public string Category { get; set; } = "";
    public string Prefix { get; set; } = "";
}

public sealed class ParameterRule
{
    public string Category { get; set; } = "";
    public List<string> Names { get; set; } = new();
}

/// <summary>One line of a client's checklist.</summary>
public sealed class Requirement
{
    public string Title { get; set; } = "";
    public string Clause { get; set; } = "";
    public string Note { get; set; } = "";
    public CheckKind? Check { get; set; }
    /// <summary>How many findings are still acceptable.</summary>
    public int Max { get; set; }
    /// <summary>SignoffBIM covers only part of this requirement, so finding nothing is not a pass.</summary>
    public bool PartlyChecked { get; set; }
    public List<string> Match { get; set; } = new();
    /// <summary>The line of each pattern in the rule file.</summary>
    public List<int> MatchLines { get; set; } = new();
    public List<string> Targets { get; set; } = new();
    public List<MarkRule> Marks { get; set; } = new();
    public List<ParameterRule> Parameters { get; set; } = new();
    public string Name { get; set; } = "";
}

/// <summary>A client's or office's requirements, loaded from one JSON file in the rules folder.</summary>
public sealed class RuleSet
{
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string FileName { get; set; } = "";
    public List<string> PlaceholderValues { get; set; } = new();
    public List<string> IgnoreViewPrefixes { get; set; } = new();
    public List<Requirement> Requirements { get; set; } = new();

    /// <summary>Loads a rule file, or throws one message that lists every mistake with its line.</summary>
    public static RuleSet Load(string path, IReadOnlySet<string>? categories = null)
    {
        try
        {
            if (new FileInfo(path).Length > 1_000_000) throw new InvalidDataException("The file is larger than 1 MB, so it is probably not a rule file.");
            RuleSet rules = RuleReader.Read(File.ReadAllText(path), categories);
            rules.FileName = Path.GetFileName(path);
            if (rules.Name.Length == 0) rules.Name = Path.GetFileNameWithoutExtension(path);
            return rules;
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Nothing was checked, because '{Path.GetFileName(path)}' has mistakes:\n\n{ex.Message}\n\nChoose Rules > Edit rules, correct and save the file, then choose Check again.", ex);
        }
    }

    public static RuleSet Parse(string json) => RuleReader.Read(json, null);

    public bool IsBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) || PlaceholderValues.Any(p => p.Trim().Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));

    public bool IsIgnoredView(string name) =>
        IgnoreViewPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
}
