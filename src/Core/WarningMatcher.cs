using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SignoffBIM.Core;

/// <summary>
/// Decides which warnings one requirement counts. A shared rule file could hold a pattern that would freeze Revit,
/// so all its patterns together get a time limit.
/// </summary>
public sealed class WarningMatcher
{
    private static readonly TimeSpan LimitForOne = TimeSpan.FromSeconds(1), LimitForAll = TimeSpan.FromSeconds(5);

    private readonly RuleSet _rules;
    private readonly Requirement _requirement;
    private readonly List<(Regex Pattern, Stopwatch Used)> _patterns;
    private readonly Dictionary<string, bool> _known = new(); // models repeat the same few texts many times

    public WarningMatcher(RuleSet rules, Requirement requirement)
    {
        (_rules, _requirement) = (rules, requirement);
        // Culture-invariant: otherwise "I" and "i" differ on a Turkish computer.
        _patterns = requirement.Match.Select(m =>
            (new Regex(LevelQuotes(m), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, LimitForOne), new Stopwatch())).ToList();
    }

    /// <summary>With no patterns, every warning counts.</summary>
    public bool Matches(string warning)
    {
        if (_patterns.Count == 0) return true;
        if (_known.TryGetValue(warning, out bool known)) return known;
        string text = LevelQuotes(warning);
        return _known[warning] = _patterns.Any(p => Matches(text, p.Pattern, p.Used));
    }

    private bool Matches(string text, Regex pattern, Stopwatch used)
    {
        bool found = false, stopped = false;
        used.Start();
        try { found = pattern.IsMatch(text); }
        catch (RegexMatchTimeoutException) { stopped = true; }
        used.Stop();
        if (stopped || _patterns.Sum(p => p.Used.Elapsed.TotalSeconds) > LimitForAll.TotalSeconds) throw TooSlow();
        return found;
    }

    /// <summary>Names the pattern that took the most time, not the one that happened to be last.</summary>
    private InvalidDataException TooSlow()
    {
        int i = Enumerable.Range(0, _patterns.Count).MaxBy(n => _patterns[n].Used.Elapsed);
        return new InvalidDataException(
            $"Nothing was checked, because '{_rules.FileName}' has a pattern that takes too long:\n\n"
            + $"Line {_requirement.MatchLines.ElementAtOrDefault(i)}: \"{_requirement.Match[i]}\" in '{_requirement.Title}'. Use plain words instead.\n\n"
            + "Choose Rules > Edit rules, correct and save the file, then choose Check again.");
    }

    /// <summary>Quote styles vary between messages, so they are made the same in both.</summary>
    private static string LevelQuotes(string text) => Regex.Replace(text, "[\"\u2018\u2019\u201C\u201D]", "'");
}
