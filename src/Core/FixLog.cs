using System;
using System.Collections.Generic;
using System.Linq;

namespace SignoffBIM.Core;

/// <param name="AfterId">The element id of the new value, for a view template. Names can repeat; ids cannot.</param>
/// <param name="UniqueId">See <see cref="Issue.UniqueId"/>.</param>
public sealed record FixResult(DateTime Time, long ElementId, string Element, FixKind Kind, string Before, string After, string Outcome, long AfterId = -1, string UniqueId = "")
{
    public const string Fixed = "Fixed";
    public const string Reverted = "Undone or changed since";
    public bool IsFixed => Outcome == Fixed;
}

/// <summary>What happened to every fix since the window opened on this model.</summary>
public static class FixLog
{
    /// <summary>Adds a batch. A fix made again replaces its older entry, so each change still in the model is listed once.</summary>
    public static void Add(List<FixResult> log, IEnumerable<FixResult> batch)
    {
        foreach (FixResult r in batch)
        {
            if (r.IsFixed)
                log.RemoveAll(old => old.Outcome is FixResult.Fixed or FixResult.Reverted
                    && (old.ElementId, old.UniqueId, old.Kind, old.After, old.AfterId) == (r.ElementId, r.UniqueId, r.Kind, r.After, r.AfterId));
            log.Add(r);
        }
    }

    public static string Summary(IReadOnlyCollection<FixResult> batch)
    {
        int ok = batch.Count(r => r.IsFixed);
        return ok == batch.Count ? $"{ok} fixed. Ctrl+Z in Revit reverses them." : $"{ok} fixed, {batch.Count - ok} skipped or failed.";
    }
}
