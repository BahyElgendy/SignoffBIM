using System;
using System.Collections.Generic;
using System.Linq;

namespace SignoffBIM.Core;

/// <param name="Locked">Cannot be changed here, such as an element inside a group.</param>
/// <param name="OptionSet">The design option set and option the element is in. 0 is the main model.</param>
public sealed record MarkItem(long Id, string? Mark, bool Locked = false, long OptionSet = 0, long Option = 0);
public sealed record MarkProblem(long Id, bool IsDuplicate, string Current, string Proposed);

/// <summary>Decides which marks are wrong and what to replace them with. No Revit types, so it can be tested alone.</summary>
public static class MarkPlanner
{
    /// <param name="proposedElsewhere">Marks other checks have proposed for the same category. New proposals are added to it,
    /// so applying two checks together cannot create duplicates.</param>
    public static List<MarkProblem> Plan(IEnumerable<MarkItem> items, string prefix, bool findDuplicates, bool findMissing,
        ISet<string>? proposedElsewhere = null)
    {
        // Locked elements come first, so they keep the mark and one that can be changed is renumbered.
        var ordered = items.OrderByDescending(i => i.Locked).ThenBy(i => i.Id).ToList();

        // Reserve every existing mark first, so a proposal can never clash with one further down the list.
        var used = new HashSet<string>(
            ordered.Select(i => (i.Mark ?? "").Trim()).Where(m => m.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        if (proposedElsewhere != null) used.UnionWith(proposedElsewhere);

        var seen = new Dictionary<string, List<MarkItem>>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<MarkProblem>();
        int next = 1;

        foreach (var item in ordered)
        {
            string mark = (item.Mark ?? "").Trim();
            bool missing = mark.Length == 0;
            // The first element keeps the mark; later ones are renumbered.
            bool duplicate = false;
            if (!missing)
            {
                if (!seen.TryGetValue(mark, out List<MarkItem>? holders)) seen[mark] = holders = new();
                // Alternatives in one option set replace each other, so they may repeat a mark.
                duplicate = holders.Any(h => h.OptionSet != item.OptionSet || h.Option == item.Option);
                if (!duplicate || item.Locked) holders.Add(item); // a locked one keeps its mark
            }
            if (!(duplicate && findDuplicates) && !(missing && findMissing)) continue;

            string proposed = "";
            if (!item.Locked)
            {
                do proposed = $"{prefix}{next++:000}"; while (!used.Add(proposed));
                proposedElsewhere?.Add(proposed);
            }
            problems.Add(new MarkProblem(item.Id, duplicate, item.Mark ?? "", proposed));
        }
        return problems;
    }
}
