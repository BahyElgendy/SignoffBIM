using System.Collections.Generic;
using System.Linq;

namespace SignoffBIM.Core;

/// <summary>The outcome of all requirements together. Passed means that every one was judged and passed.</summary>
public enum Overall { NotReady, ToConfirm, Passed }

/// <summary>The outcome of one requirement.</summary>
public sealed class CheckResult
{
    public required Requirement Requirement { get; init; }
    public required List<Issue> Issues { get; init; }

    /// <summary>What this check could not judge here. It can still fail on what it found, but it never passes.</summary>
    public string NotJudged { get; init; } = "";

    /// <summary>Anything that makes a pass weaker than it looks, such as a category with no elements.</summary>
    public string Caution { get; init; } = "";

    /// <summary>One row can stand for many elements, so count those and not the rows.</summary>
    public int Count => Issues.Sum(i => i.Count);
    private bool NeverChecked => Requirement.Check == CheckKind.Manual;
    public bool IsManual => Status == "MANUAL";
    public string Status => NeverChecked ? "MANUAL"
        : Count > Requirement.Max ? "FAIL"
        : NotJudged.Length > 0 || Requirement.PartlyChecked ? "MANUAL" : "PASS";
    public string Note => string.Join(" ", new[]
    {
        NotJudged, Requirement.PartlyChecked ? "Only partly checked." : "", Caution, Requirement.Note
    }.Where(s => s.Length > 0));
    public string Title => Requirement.Title;
    private bool IsYesNo => Requirement.Check is CheckKind.Worksharing or CheckKind.View3dNamed;
    public string Found => NeverChecked || (IsManual && Count == 0) ? "" : IsYesNo ? (Count == 0 ? "Yes" : "No") : Requirement.Max > 0 ? $"{Count} (max {Requirement.Max})" : Count.ToString();
    public string Tip => string.Join("\n", new[] { Title, Requirement.Clause.Length > 0 ? "Clause: " + Requirement.Clause : "", Note }.Where(s => s.Length > 0));

    /// <summary>What needs work comes first. Otherwise the order of the rule file stays.</summary>
    public static List<CheckResult> WorkFirst(IEnumerable<CheckResult> results) =>
        results.OrderBy(r => r.Status switch { "FAIL" => 0, "MANUAL" => 1, _ => 2 }).ToList();

    public static Overall OverallOf(IReadOnlyCollection<CheckResult> results) =>
        results.Any(r => r.Status == "FAIL") ? Overall.NotReady
        : results.Count > 0 && results.All(r => r.Status == "PASS") ? Overall.Passed : Overall.ToConfirm;

    /// <summary>Never says "ready": the tool cannot judge the manual items.</summary>
    public static string Verdict(IReadOnlyCollection<CheckResult> results) =>
        (OverallOf(results) == Overall.NotReady ? "NOT READY: " : "") + Counts(results);

    /// <summary>The verdict without its first words, for a window that shows those as a heading.</summary>
    public static string Counts(IReadOnlyCollection<CheckResult> results)
    {
        int fail = results.Count(r => r.Status == "FAIL"), manual = results.Count(r => r.IsManual), auto = results.Count - manual;
        if (auto == 0) return $"{(results.All(r => r.NeverChecked) ? "Nothing was checked automatically" : "No automatic check covered everything")}, {manual} to confirm by hand";
        string text = fail > 0 ? $"{fail} of {auto} automatic checks failed" : $"All {auto} automatic checks passed";
        return manual > 0 ? $"{text}, {manual} to confirm by hand" : text;
    }
}
