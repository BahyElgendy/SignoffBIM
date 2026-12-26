using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using SignoffBIM.Core;

namespace SignoffBIM.Revit;

/// <summary>Applies the ticked fixes in one transaction, so a single Ctrl+Z reverses them all.</summary>
public static class Fixer
{
    public static List<FixResult> Apply(Document doc, IEnumerable<Issue> issues)
    {
        List<Issue> all = issues.ToList();
        Dictionary<Issue, string> skipped = FindSkipped(doc, all);
        var results = new List<FixResult>();
        var batch = new Batch(doc);
        using var tx = new Transaction(doc, "SignoffBIM: apply fixes");
        tx.Start();
        foreach (Issue issue in all)
        {
            if (!skipped.TryGetValue(issue, out string? outcome))
            {
                try { outcome = batch.Apply(issue); }
                catch (Exception ex) { outcome = "Failed: " + ex.Message; }
            }
            results.Add(new FixResult(DateTime.Now, issue.ElementId, issue.Element, issue.Fix, issue.Current, issue.Proposed, outcome, issue.ProposedId, issue.UniqueId));
        }
        // Revit can still reject the whole transaction at this point, so never assume it worked.
        if (tx.Commit() != TransactionStatus.Committed)
            throw new InvalidOperationException("Revit rolled the changes back. Nothing was changed." + StillReserved(doc));
        return results;
    }

    private static string StillReserved(Document doc) =>
        doc.IsWorkshared ? " Some elements may still be reserved for you. Synchronize to release them." : "";

    /// <summary>
    /// Finds what cannot be fixed before anything is changed. In a shared model Revit cancels the whole batch
    /// if even one element turns out not to be editable, so elements are reserved first.
    /// </summary>
    private static Dictionary<Issue, string> FindSkipped(Document doc, List<Issue> issues)
    {
        var skipped = new Dictionary<Issue, string>();
        foreach (Issue issue in issues)
            if (WhyNot(doc, issue) is { } reason) skipped[issue] = reason;
        if (!doc.IsWorkshared) return skipped;

        // One element that is out of date can stop others being reserved, so leave the known ones out first.
        SkipOutOfDate();
        HashSet<ElementId> wanted = issues.Where(i => !skipped.ContainsKey(i)).Select(i => new ElementId(i.ElementId)).ToHashSet();
        if (wanted.Count == 0) return skipped;
        HashSet<ElementId> reserved;
        try { reserved = WorksharingUtils.CheckoutElements(doc, wanted).ToHashSet(); }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            throw new InvalidOperationException($"The elements could not be reserved in the central model, so nothing was changed.{StillReserved(doc)} {ex.Message}");
        }
        SkipOutOfDate(); // reserving also refreshes what Revit knows about the central model
        foreach (Issue issue in issues.Where(i => !skipped.ContainsKey(i)))
        {
            var id = new ElementId(issue.ElementId);
            if (reserved.Contains(id)) continue;
            skipped[issue] = WorksharingUtils.GetCheckoutStatus(doc, id, out string owner) == CheckoutStatus.OwnedByOtherUser
                ? $"Skipped: in use by {owner}"
                : "Skipped: Revit could not reserve it, synchronize and try again";
        }
        return skipped;

        void SkipOutOfDate()
        {
            foreach (Issue issue in issues.Where(i => !skipped.ContainsKey(i)))
            {
                ModelUpdatesStatus status = WorksharingUtils.GetModelUpdatesStatus(doc, new ElementId(issue.ElementId));
                if (status == ModelUpdatesStatus.DeletedInCentral) skipped[issue] = "Skipped: deleted in the central model, synchronize first";
                if (status == ModelUpdatesStatus.UpdatedInCentral) skipped[issue] = "Skipped: changed in the central model, synchronize first";
            }
        }
    }

    /// <summary>Why this fix cannot be made, or null. The window stays open while people work, so the scan may be old.</summary>
    private static string? WhyNot(Document doc, Issue issue)
    {
        Element? e = Find(doc, issue.ElementId, issue.UniqueId);
        if (e == null) return "Skipped: element no longer exists";
        if (Scanner.IsInGroup(e)) return "Skipped: inside a group, edit the group instead";
        return Has(e, issue.Fix, issue.Current, NoTemplate) ? null : "Skipped: changed since the scan";
    }

    /// <summary>Marks a logged fix as no longer in place if it was undone, or restores it after a redo.</summary>
    public static FixResult Verify(Document doc, FixResult r)
    {
        if (r.Outcome is not (FixResult.Fixed or FixResult.Reverted)) return r;
        Element? e = Find(doc, r.ElementId, r.UniqueId);
        return r with { Outcome = e != null && Has(e, r.Kind, r.After, r.AfterId) ? FixResult.Fixed : FixResult.Reverted };
    }

    /// <summary>An id alone is not proof: Revit does not promise that the id of an element that is gone is never used again.</summary>
    private static Element? Find(Document doc, long id, string uniqueId) =>
        doc.GetElement(new ElementId(id)) is { } e && e.UniqueId == uniqueId ? e : null;

    private const long NoTemplate = -1; // ElementId.InvalidElementId

    /// <summary>Templates are compared by id, because a deleted one can be replaced by another with the same name.</summary>
    private static bool Has(Element e, FixKind kind, string value, long templateId) => kind switch
    {
        FixKind.SetMark => Scanner.MarkOf(e) == value,
        FixKind.ApplyViewTemplate => e is View v && v.ViewTemplateId.Value == templateId,
        FixKind.Pin => e.Pinned == (value == "Pinned"),
        _ => false
    };

    /// <summary>Makes the fixes one by one and remembers what they changed.</summary>
    private sealed class Batch
    {
        private readonly Document _doc;
        private readonly HashSet<(long, FixKind)> _done = new();
        private readonly Dictionary<ElementId, HashSet<string>> _marks = new();

        public Batch(Document doc) => _doc = doc;

        public string Apply(Issue issue)
        {
            // Every fix was compared with the model just before the batch, so anything different now was changed by the batch.
            // Two requirements can propose the same fix, and then both count as made.
            Element? e = Find(_doc, issue.ElementId, issue.UniqueId);
            if (e != null && Has(e, issue.Fix, issue.Proposed, issue.ProposedId)) return FixResult.Fixed;
            if (_done.Contains((issue.ElementId, issue.Fix))) return "Skipped: already changed by another fix in this batch";
            if (WhyNot(_doc, issue) is { } reason) return reason;

            switch (issue.Fix)
            {
                case FixKind.SetMark:
                    if (Marks(e!).Contains(issue.Proposed)) return $"Skipped: the mark '{issue.Proposed}' was taken since the scan, check again";
                    if (!e!.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set(issue.Proposed)) return "Failed: Revit refused the value";
                    Marks(e).Add(issue.Proposed);
                    break;
                case FixKind.ApplyViewTemplate:
                    ((View)e!).ViewTemplateId = new ElementId(issue.ProposedId);
                    break;
                case FixKind.Pin:
                    e!.Pinned = true;
                    break;
            }
            if (!Has(e!, issue.Fix, issue.Proposed, issue.ProposedId)) return "Failed: the change did not take effect";
            _done.Add((issue.ElementId, issue.Fix));
            return FixResult.Fixed;
        }

        /// <summary>Every mark in the element's category, including design options and marks that cannot be edited.</summary>
        private HashSet<string> Marks(Element e)
        {
            if (!_marks.TryGetValue(e.Category.Id, out HashSet<string>? marks))
                _marks[e.Category.Id] = marks = new FilteredElementCollector(_doc).OfCategoryId(e.Category.Id).WhereElementIsNotElementType()
                    .Select(x => Scanner.MarkOf(x).Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return marks;
        }
    }
}
