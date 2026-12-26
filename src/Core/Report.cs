using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SignoffBIM.Core;

/// <summary>What was checked, when and against what. The report repeats it, so a reader can tell where it came from.</summary>
public sealed record CheckInfo(string Model, DateTime Checked, string Profile, string Source, string RuleFile, bool IsUsersFile, string Version);

/// <summary>The content of the exported workbook.</summary>
public static class Report
{
    public static string FileName(CheckInfo info) => $"{info.Model} - {info.RuleFile} {Date(info.Checked, "yyyy-MM-dd HHmm")}.xlsx";

    public static IReadOnlyList<SheetData> Sheets(CheckInfo info, IReadOnlyCollection<CheckResult> results, IEnumerable<FixResult> log) => new[]
    {
        new SheetData("Summary", new[] { "Result", "Requirement", "Clause", "Found", "Allowed", "Note" }, Summary(info, results), new[] { 16d, 60, 14, 10, 10, 70 }),
        new SheetData("Findings", new[] { "Requirement", "Category", "Element", "Problem", "Current", "Proposed", "Element Id", "All element Ids" },
            results.SelectMany(r => r.Issues.Select(i => new object[]
            {
                r.Title, i.Category, i.Element, i.Detail, i.Current, i.Proposed,
                i.ElementId < 0 ? "" : i.ElementId, string.Join(", ", i.AllIds)
            })).ToList(),
            new[] { 44d, 22, 34, 60, 16, 26, 13, 30 }),
        new SheetData("Fix log", new[] { "Time", "Element Id", "Element", "Action", "Before", "After", "Outcome" },
            log.Select(r => new object[] { Date(r.Time, "yyyy-MM-dd HH:mm:ss"), r.ElementId, r.Element, ActionName(r.Kind), r.Before, r.After, r.Outcome }).ToList(),
            new[] { 21d, 13, 34, 21, 18, 28, 48 })
    };

    public static string ActionName(FixKind kind) => kind switch
    {
        FixKind.SetMark => "Set mark", FixKind.ApplyViewTemplate => "Apply view template", FixKind.Pin => "Pin", _ => kind.ToString()
    };

    private static List<object[]> Summary(CheckInfo info, IReadOnlyCollection<CheckResult> results)
    {
        var rows = results.Select(r => new object[]
        {
            r.Status, r.Title, r.Requirement.Clause,
            r.Found.Length == 0 ? "" : r.Requirement.Max > 0 || r.Found.All(char.IsDigit) ? r.Count : r.Found, r.Found.Length == 0 ? "" : r.Requirement.Max, r.Note
        }).ToList();
        void Line(string label, string value) => rows.Add(new object[] { label, value, "", "", "", "" });
        Line("", "");
        Line("Overall", CheckResult.Verdict(results));
        Line("Model", info.Model);
        Line("Checked", Date(info.Checked, "yyyy-MM-dd HH:mm"));
        Line("Checked with", $"SignoffBIM {info.Version}");
        Line("Against", info.Profile);
        Line("Source", info.Source);
        Line("Rule file", $"{info.RuleFile}.json ({(info.IsUsersFile ? "the user's own file" : "supplied with SignoffBIM")})");
        return rows;
    }

    /// <summary>Windows may use another calendar, such as Hijri, but a report must read the same everywhere.</summary>
    private static string Date(DateTime time, string format) => time.ToString(format, CultureInfo.InvariantCulture);
}
