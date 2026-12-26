using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SignoffBIM.Core;

/// <summary>
/// Finds rule files in two folders: the ones supplied with the program, and the user's own.
/// The installer only ever touches the supplied folder, so updates cannot overwrite a user's edits.
/// </summary>
public sealed class RuleLibrary
{
    private readonly string _supplied;

    public RuleLibrary(string suppliedFolder, string userFolder) => (_supplied, UserFolder) = (suppliedFolder, userFolder);

    public string UserFolder { get; }

    /// <summary>Why some rule files are not listed, or empty.</summary>
    public string Problem { get; private set; } = "";

    /// <summary>A folder that cannot be read is left out and explained in <see cref="Problem"/>.</summary>
    public List<string> Names()
    {
        Problem = "";
        var files = new List<string>();
        foreach (string folder in new[] { _supplied, UserFolder }.Where(Directory.Exists))
        {
            try { files.AddRange(Directory.GetFiles(folder, "*.json")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Problem = $"Some rule files are not listed. {ex.Message}"; }
        }
        return files.Select(f => Path.GetFileNameWithoutExtension(f))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The name in a path the user typed. Only .json is an ending: in "Client v1.2" the ".2" is part of the name.</summary>
    public static string NameFrom(string path)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? name[..^5] : name;
    }

    public bool IsUsers(string name) => File.Exists(UserPath(name));

    /// <summary>The user's file wins over a supplied one with the same name.</summary>
    public string PathOf(string name) => IsUsers(name) ? UserPath(name) : Path.Combine(_supplied, name + ".json");

    /// <summary>Returns a file the user can edit, copying the supplied one first if needed.</summary>
    public string PathToEdit(string name)
    {
        if (!IsUsers(name))
        {
            Directory.CreateDirectory(UserFolder);
            File.Copy(Path.Combine(_supplied, name + ".json"), UserPath(name));
        }
        return UserPath(name);
    }

    /// <summary>Starts a new rule file in the user's folder. Never replaces or hides an existing one.</summary>
    public string Create(string name)
    {
        if (Names().Contains(name, StringComparer.OrdinalIgnoreCase)) throw new IOException($"There is already a rule file called '{name}'. Choose another name.");
        Directory.CreateDirectory(UserFolder);
        using var file = new StreamWriter(new FileStream(UserPath(name), FileMode.CreateNew));
        file.Write(Starter.Replace("CLIENT", System.Text.Json.JsonEncodedText.Encode(name).ToString()));
        return UserPath(name);
    }

    private const string Starter = """
        {
          // Lines that start with // are notes for people. The full guide is docs/rule-files.md on the project page.
          "name": "CLIENT",
          "source": "Unofficial summary of: document title, version, date",
          "placeholderValues": [ "Author", "Checker", "TBC", "-" ],
          "ignoreViewPrefixes": [ "WIP", "{3D" ],
          "requirements": [
            { "title": "Links are pinned", "clause": "1.1", "check": "pinned", "targets": [ "links" ] },
            { "title": "Sheets have Drawn By and Checked By", "clause": "1.2", "check": "requiredParameters",
              "parameters": [ { "category": "OST_Sheets", "names": [ "Drawn By", "Checked By" ] } ] },

            // Use "manual" for anything SignoffBIM cannot check, so that nobody forgets it.
            { "title": "File name follows the client's naming rule", "clause": "1.3", "check": "manual" }

            // Other checks: warnings, duplicateMarks, missingMarks, importedCad, viewTemplates, viewsNotOnSheets,
            // unusedViewTemplates, unusedFamilies, emptyElevationTags, copyMonitored, linkWorksets, designOptions, groups,
            // worksharing, view3dNamed
          ]
        }
        """;

    private string UserPath(string name) => Path.Combine(UserFolder, name + ".json");
}
