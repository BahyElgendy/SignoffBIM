#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SignoffBIM.Core;

namespace SignoffBIM.Revit;

/// <summary>Fixes in the situations where Revit can refuse them or change more than was asked.</summary>
public sealed partial class SelfTest
{
    private void Detached()
    {
        string central = Path.Combine(_folder, "detach-central.rvt");
        Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "detach-source.rvt");
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        List<Element> columns = Columns(doc).Take(8).ToList();
        Change(doc, () => { foreach (Element c in columns) c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("SAME"); });
        doc.SaveAs(central, AsCentral());
        Sync(doc);
        doc.Close(false);

        foreach (var option in new[] { DetachFromCentralOption.DetachAndPreserveWorksets, DetachFromCentralOption.DetachAndDiscardWorksets })
        {
            doc = _app.OpenDocumentFile(ModelPathUtils.ConvertUserVisiblePathToModelPath(central), new OpenOptions { DetachFromCentralOption = option });
            Log($"detached: {option}, workshared {doc.IsWorkshared}, detached {doc.IsDetached}, path '{doc.PathName}'");
            List<FixResult> done = Fix(doc, Scan(doc).Where(i => i.CanFix).Take(3));
            Check($"detached: {option}, not saved", done.Count == 3 && done.All(r => r.Outcome == FixResult.Fixed), Summary(done));
            doc.SaveAs(Path.Combine(_folder, "detached.rvt"), doc.IsWorkshared ? AsCentral() : Overwrite());
            done = Fix(doc, Scan(doc).Where(i => i.CanFix));
            Check($"detached: {option}, saved", done.Count > 0 && done.All(r => r.Outcome == FixResult.Fixed), Summary(done));
            CloseQuietly(doc);
        }
    }

    private void Templates()
    {
        foreach (bool parentFirst in new[] { true, false })
        {
            Document doc = Blank();
            ElementId planType = First<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.FloorPlan).Id;
            Level level = First<Level>(doc);
            View template = null!, parent = null!;
            Change(doc, () =>
            {
                ((ViewFamilyType)doc.GetElement(planType)).DefaultTemplateId = ElementId.InvalidElementId;
                Wall.Create(doc, Line.CreateBound(XYZ.Zero, new XYZ(10, 0, 0)), level.Id, false); // an empty view cannot be placed
                View good = ViewPlan.Create(doc, planType, level.Id);
                template = good.CreateViewTemplate();
                good.ViewTemplateId = template.Id;
                parent = ViewPlan.Create(doc, planType, level.Id);
                var dependents = Enumerable.Range(0, 2).Select(_ => parent.Duplicate(ViewDuplicateOption.AsDependent)).ToList();
                foreach (ElementId id in dependents.Append(good.Id).Append(parent.Id))
                    Viewport.Create(doc, ViewSheet.Create(doc, ElementId.InvalidElementId).Id, id, XYZ.Zero);
            });
            Log("templates: " + string.Join("; ", Many<View>(doc).Where(v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate).Select(v =>
                $"{v.Name}: template {v.ViewTemplateId}, valid {v.IsValidViewTemplate(template.Id)}, sheet {Many<Viewport>(doc).Any(p => p.ViewId == v.Id)}")));
            string order = parentFirst ? "parent first" : "dependents first";
            List<Issue> found = new Scanner(doc, Rule("'check':'viewTemplates'")).Run()[0].Issues;
            found = found.OrderBy(i => (i.ElementId == parent.Id.Value) != parentFirst).ToList();
            using (var trial = new Transaction(doc, "Trial"))
            {
                trial.Start();
                parent.ViewTemplateId = template.Id;
                Log($"templates: setting the parent's template also sets {parent.GetDependentViewIds().Count(id => ((View)doc.GetElement(id)).ViewTemplateId == template.Id)} of 2 dependents");
                trial.RollBack();
            }
            List<FixResult> done = Fix(doc, found);
            Check($"templates: parent and dependents together, {order}", done.Count == 3 && done.All(r => r.Outcome == FixResult.Fixed), Summary(done));
            Expect(doc, $"templates applied, {order}", "'check':'viewTemplates'", "PASS", 0);
            if (parentFirst && done.Count > 0)
            {
                string name = template.Name;
                Change(doc, () =>
                {
                    doc.Delete(template.Id);
                    View other = parent.CreateViewTemplate();
                    other.Name = name;
                    parent.ViewTemplateId = other.Id;
                });
                Check("templates: another template with the same name is not our fix", done.All(r => Fixer.Verify(doc, r).Outcome == FixResult.Reverted));
            }
            doc.Close(false);
        }
    }

    // Kept here because Revit drops a request whose event has been garbage collected.
    private static readonly List<RevitBridge> _bridges = new();

    /// <summary>The window's requests: repeated, and closed before Revit gets to them. Reported after DONE, when Revit is free.</summary>
    private void Requests()
    {
        int ran = 0;
        bool closedRan = false;
        RevitBridge closed = new(), open = new();
        _bridges.AddRange(new[] { closed, open });
        closed.ShowError = _ => closedRan = true;
        bool accepted = closed.Run(_ => closedRan = true);
        closed.Dispose();
        Check("requests: nothing is accepted after closing", accepted && !closed.Run(_ => closedRan = true));
        // Revit refuses once: what was asked for then must never run later.
        bool refuse = true, refusedRan = false;
        string refusal = "";
        Autodesk.Revit.UI.ExternalEventRequest Raise() => refuse ? ExternalEventRequest.Denied : ExternalEventRequest.Accepted;
        RevitBridge unsure = new(Raise) { ShowError = message => refusal = message };
        _bridges.Add(unsure);
        bool refused = !unsure.Run(_ => refusedRan = true);
        refuse = false;
        bool later = false;
        unsure.Run(_ => later = true);
        unsure.Execute(null!);
        Check("requests: a refused request is reported and forgotten", refused && refusal.Contains("did not accept") && later && !refusedRan);
        open.ShowError = message => Log($"requests: said '{message}'");
        open.Run(_ => ran++);
        open.Run(_ => throw new InvalidOperationException("planned"));
        open.Run(_ => ran++);
        open.Run(_ => { Check("requests: each runs once, and an error does not stop the rest", ran == 2, $"{ran}"); Check("requests: nothing runs after closing", !closedRan); });
    }

    /// <summary>Every reason to skip in an ordinary model that changes after the check. "shared" and "held" test the others.</summary>
    private void Skips()
    {
        const string rules = "'check':'missingMarks','marks':[{'category':'OST_Walls','prefix':'W-'}]";
        Document doc = Blank();
        Level level = First<Level>(doc);
        var walls = new List<Wall>();
        Change(doc, () => { for (int i = 0; i < 8; i++) walls.Add(Wall.Create(doc, Line.CreateBound(new XYZ(0, i * 20, 0), new XYZ(10, i * 20, 0)), level.Id, false)); });
        void Mark(int wall, string mark) => walls[wall].get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set(mark);
        List<Issue> found = new Scanner(doc, Rule(rules)).Run()[0].Issues;
        ElementId gone = walls[1].Id;
        Change(doc, () =>
        {
            Mark(0, " w-005 ");                             // takes the mark proposed for wall 4, and is itself changed
            doc.Delete(gone);
            doc.Create.NewGroup(new[] { walls[2].Id, walls[7].Id });
        });
        found.RemoveAll(i => i.ElementId == walls[7].Id.Value);
        Issue again = new() { Category = "", Element = "again", Detail = "", ElementId = walls[6].Id.Value, UniqueId = walls[6].UniqueId, Fix = FixKind.SetMark, Proposed = "X-1" };
        var commits = new List<string>();
        void Count(object? sender, Autodesk.Revit.DB.Events.DocumentChangedEventArgs e) => commits.AddRange(e.GetTransactionNames());
        _app.DocumentChanged += Count;
        List<FixResult> done = Fix(doc, found.Append(found[6]).Append(again));
        _app.DocumentChanged -= Count;
        void Said(string name, int row, string outcome) => Check($"skips: {name}", done[row].Outcome.Contains(outcome), done[row].Outcome);
        Check("skips: one transaction, so one Undo", commits.Count == 1, string.Join(", ", commits));
        Said("changed since the scan", 0, "changed since the scan");
        Said("deleted", 1, "no longer exists");
        Said("in a group", 2, "inside a group");
        Said("not affected by the others", 3, FixResult.Fixed);
        Said("mark taken since the scan", 4, "'W-005' was taken");
        Said("not affected by the others, 2", 5, FixResult.Fixed);
        Said("the same fix twice counts as made", 7, FixResult.Fixed);
        Said("two different fixes for one element", 8, "already changed by another fix");
        var log = new List<FixResult>();
        FixLog.Add(log, done);
        Check("skips: the same fix is logged once", log.Count(r => r.IsFixed) == 3, $"{log.Count(r => r.IsFixed)}");
        Change(doc, () => Mark(3, "other"));
        Check("skips: a later change shows in the log", Fixer.Verify(doc, done[3]).Outcome == FixResult.Reverted && Fixer.Verify(doc, done[5]).IsFixed);

        Issue pin = new() { Category = "", Element = "pin", Detail = "", ElementId = walls[7].Id.Value, UniqueId = walls[7].UniqueId, Fix = FixKind.Pin, Current = "Not pinned", Proposed = "Pinned" };
        Check("skips: a pin in a group", Fix(doc, new[] { pin }).Single().Outcome.Contains("inside a group"));

        // An element that was undone, and a new one after it. The log says whether Revit used the same id.
        Issue forFirst;
        long firstId;
        using (var undone = new TransactionGroup(doc, "Trial"))
        {
            undone.Start();
            Wall first = null!;
            Change(doc, () => first = Wall.Create(doc, Line.CreateBound(new XYZ(0, 500, 0), new XYZ(10, 500, 0)), level.Id, false));
            firstId = first.Id.Value;
            forFirst = new Scanner(doc, Rule(rules)).Run()[0].Issues.Single(i => i.ElementId == firstId);
            undone.RollBack();
        }
        Wall second = null!;
        Change(doc, () => second = Wall.Create(doc, Line.CreateBound(new XYZ(0, 600, 0), new XYZ(10, 600, 0)), level.Id, false));
        string outcome = Fix(doc, new[] { forFirst }).Single().Outcome;
        Check("skips: a fix for an element that was undone does not reach the next one", outcome.Contains("no longer exists") && Scanner.MarkOf(second) == "", $"same id: {second.Id.Value == firstId}; {outcome}");

        // Revit rejects the whole batch.
        List<Issue> rest = new Scanner(doc, Rule(rules)).Run()[0].Issues.Where(i => i.CanFix).ToList();
        _reject = true;
        done = Fix(doc, rest);
        _reject = false;
        Check("skips: a rejected batch changes nothing and says so", done.Count > 0 && done.All(r => r.Outcome.Contains("Nothing was changed") && !r.Outcome.Contains("reserved"))
            && new Scanner(doc, Rule(rules)).Run()[0].Issues.Count(i => i.CanFix) == rest.Count, Summary(done));
        doc.Close(false);
    }

    private static SaveAsOptions AsCentral()
    {
        var save = new SaveAsOptions { OverwriteExistingFile = true };
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        return save;
    }
}
#endif
