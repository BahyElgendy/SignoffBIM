#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Structure;
using SignoffBIM.Core;

namespace SignoffBIM.Revit;

/// <summary>
/// Development only. Runs the checks and fixes inside Revit on temporary copies of the sample models.
/// Started by test-in-revit.ps1. Results go to results.txt in the folder named by SIGNOFFBIM_TEST.
/// </summary>
public sealed partial class SelfTest
{
    private const string RulesJson = """
        { "name": "Self test", "requirements": [
          { "title": "dup", "check": "duplicateMarks", "marks": [ { "category": "OST_StructuralColumns", "prefix": "T-" } ] },
          { "title": "miss", "check": "missingMarks", "marks": [ { "category": "OST_StructuralColumns", "prefix": "T-" } ] },
          { "title": "template", "check": "viewTemplates" },
          { "title": "pin", "check": "pinned", "targets": [ "grids", "levels", "links" ] } ] }
        """;

    private readonly Application _app;
    private readonly string _folder;
    private readonly string _samples;
    private readonly RuleSet _rules = RuleSet.Parse(RulesJson);
    private readonly List<string> _revitMessages = new();

    private SelfTest(Application app, string folder)
    {
        (_app, _folder) = (app, folder);
        _samples = Path.Combine(Path.GetDirectoryName(Process.GetCurrentProcess().MainModule!.FileName)!, "Samples");
    }

    public static void RunIfAsked(Autodesk.Revit.UI.UIApplication ui)
    {
        Application app = ui.Application;
        string? folder = Environment.GetEnvironmentVariable("SIGNOFFBIM_TEST");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder); // an empty temporary folder can be cleaned up before Revit has started
        var test = new SelfTest(app, folder);
        app.FailuresProcessing += test.OnFailures;
        try
        {
            string only = Environment.GetEnvironmentVariable("SIGNOFFBIM_TEST_ONLY") is { Length: > 0 } some ? some : "ribbon,views,elements,parameters,links,worksharing,worksets,monitored,unused,tags,speed,groups,templates,skips,detached,requests,shared,hold,held,large,samples,warnings,window";
            foreach (string name in only.Split(','))
                test.Section(name, name switch
                {
                    "ribbon" => test.RibbonChecks, "groups" => test.Groups, "shared" => test.Shared, "large" => test.Large, "samples" => test.Samples,
                    "hold" => test.Hold, "held" => test.Held, "detached" => test.Detached, "templates" => test.Templates, "requests" => test.Requests, "skips" => test.Skips, "window" => test.WindowChecks,
                    "views" => test.ViewChecks, "elements" => test.ElementChecks, "parameters" => test.ParameterChecks,
                    "links" => test.LinkChecks, "worksets" => test.WorksetChecks, "monitored" => test.MonitoredChecks, "unused" => test.UnusedChecks, "tags" => test.TagChecks, "speed" => test.SpeedOfNewChecks, "worksharing" => test.WorksharingChecks, "warnings" => test.WarningChecks,
                    _ => throw new ArgumentException($"No test called '{name}'")
                });
        }
        finally
        {
            app.FailuresProcessing -= test.OnFailures;
            test.Log("DONE");
        }
    }

    // ---- Groups ----

    private void Groups()
    {
        Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "groups.rvt");
        List<Element> columns = Columns(doc).Take(6).ToList();
        ElementId[] grouped = { columns[1].Id, columns[3].Id, columns[4].Id };
        Group group = null!;
        Change(doc, () =>
        {
            foreach (Element c in columns) c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("SAME");
            columns[4].get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("");
            columns[5].get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("");
            group = doc.Create.NewGroup(grouped.ToList());
            doc.Create.PlaceGroup(new XYZ(500, 0, 0), group.GroupType);
        });
        int groupTypes = Count<GroupType>(doc);
        List<Issue> found = Scan(doc);
        List<Issue> inGroup = found.Where(i => InGroup(doc, i)).ToList();
        Check("groups: findings inside groups are reported", inGroup.Count >= 5, $"{inGroup.Count} found");
        Check("groups: no fix is offered inside a group", inGroup.All(i => !i.CanFix), $"{inGroup.Count(i => i.CanFix)} offered");
        Check("groups: the finding says it is in a group", inGroup.All(i => i.Detail.Contains("group", StringComparison.OrdinalIgnoreCase)));

        Dictionary<long, string> before = Members(doc);
        List<FixResult> done = Fix(doc, found.Where(i => i.CanFix || inGroup.Contains(i)));
        Check("groups: every fix outside groups worked", done.Where(r => !before.ContainsKey(r.ElementId)).All(r => r.Outcome == FixResult.Fixed), Summary(done));
        Check("groups: nothing inside a group changed", before.SequenceEqual(Members(doc)) && Count<GroupType>(doc) == groupTypes);
        doc.Close(false);
    }

    // ---- Shared model, one Revit user with two local copies ----

    private void Shared()
    {
        string central = Path.Combine(_folder, "central.rvt");
        Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "source.rvt");
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        List<Element> columns = Columns(doc).Take(8).ToList();
        Change(doc, () => { foreach (Element c in columns) c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("SAME"); });
        var save = new SaveAsOptions { OverwriteExistingFile = true };
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        doc.SaveAs(central, save);
        Sync(doc);
        doc.Close(false);

        Document a = OpenLocal(central, "local-A.rvt");
        List<Issue> found = Scan(a);
        List<Issue> fixable = found.Where(i => i.CanFix).ToList();
        Log($"shared: {found.Count} findings, {fixable.Count} fixable");
        Check("shared: checking reserves nothing", OwnedCount(a, found) == 0, $"{OwnedCount(a, found)} reserved");
        Log("shared: " + string.Join(", ", fixable.GroupBy(i => i.Fix).Select(g => $"{g.Count()} x {g.Key}")));
        Check("shared: every kind of fix is tried", new[] { FixKind.SetMark, FixKind.ApplyViewTemplate, FixKind.Pin }.All(k => fixable.Any(i => i.Fix == k)));
        _reject = true;
        List<FixResult> done = Fix(a, fixable);
        _reject = false;
        Check("shared: a rejected batch says that elements may stay reserved", done.All(r => r.Outcome.Contains("Nothing was changed") && r.Outcome.Contains("may still be reserved")), $"{Summary(done)}; {OwnedCount(a, fixable)} reserved");
        done = Fix(a, fixable);
        Check("shared: all fixes work in a fresh local copy", done.Count > 0 && done.All(r => r.Outcome == FixResult.Fixed), Summary(done));
        Sync(a);
        Check("shared: fixes are still there after syncing", Scan(a).Count(i => i.CanFix) == 0);
        a.Close(false);

        // Copy B is opened before A's next change is synced, so B's view of the model becomes out of date.
        Document b = OpenLocal(central, "local-B.rvt");
        List<Element> bColumns = Columns(b).Take(4).ToList();
        Change(b, () => { foreach (Element c in bColumns) c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("AGAIN"); });
        Sync(b);
        List<Issue> stale = Scan(b).Where(i => i.CanFix).ToList();
        b.Save();
        b.Close(false);

        Document c2 = OpenLocal(central, "local-C.rvt");
        ElementId changed = new(stale[0].ElementId), deleted = new(stale[1].ElementId);
        Change(c2, () =>
        {
            c2.GetElement(changed).get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS).Set("changed by someone else");
            c2.Delete(deleted);
        });
        Sync(c2);
        c2.Close(false);

        b = _app.OpenDocumentFile(Path.Combine(_folder, "local-B.rvt"));
        List<Issue> again = Scan(b).Where(i => i.CanFix).ToList();
        Log($"shared: out-of-date copy has {again.Count} fixable; changed status {WorksharingUtils.GetModelUpdatesStatus(b, changed)}, deleted status {WorksharingUtils.GetModelUpdatesStatus(b, deleted)}");
        done = Fix(b, again);
        FixResult? One(ElementId id) => done.FirstOrDefault(r => r.ElementId == id.Value);
        Check("shared: element changed in central is skipped with a reason", One(changed)?.Outcome.StartsWith("Skipped: changed in the central model") == true, One(changed)?.Outcome ?? "no result");
        Check("shared: element deleted in central is skipped with a reason", One(deleted)?.Outcome.StartsWith("Skipped: deleted in the central model") == true, One(deleted)?.Outcome ?? "no result");
        Check("shared: the other fixes in the batch still work", done.Where(r => r.ElementId != changed.Value && r.ElementId != deleted.Value) is var rest
            && rest.Any() && rest.All(r => r.Outcome == FixResult.Fixed), Summary(done));
        foreach (FixResult r in done.Where(r => r.ElementId != changed.Value && r.ElementId != deleted.Value && r.Outcome != FixResult.Fixed))
        {
            var id = new ElementId(r.ElementId);
            CheckoutStatus status = WorksharingUtils.GetCheckoutStatus(b, id, out string owner);
            Log($"shared: why? status {status}, owner is me: {owner == _app.Username}, owner blank: {owner.Length == 0}, "
                + $"updates {WorksharingUtils.GetModelUpdatesStatus(b, id)}, alone: {WorksharingUtils.CheckoutElements(b, new[] { id }.ToHashSet()).Contains(id)}");
        }
        Sync(b);
        Check("shared: after syncing, everything left can be fixed", Fix(b, Scan(b).Where(i => i.CanFix)).All(r => r.Outcome == FixResult.Fixed));
        CloseQuietly(b);
    }

    // ---- Elements held elsewhere. Run "shared" first, then "hold", then "held" ("held" also under another Revit user name). ----

    private string HeldNote => Path.Combine(_folder, "held.txt");

    private void Hold()
    {
        Document doc = OpenLocal(Path.Combine(_folder, "central.rvt"), "local-holder.rvt");
        List<Element> columns = Columns(doc).Skip(20).Take(6).ToList();
        Change(doc, () => { foreach (Element c in columns) c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("HELD"); });
        Sync(doc);
        ICollection<ElementId> held = WorksharingUtils.CheckoutElements(doc, columns.Skip(1).Take(2).Select(c => c.Id).ToList());
        File.WriteAllLines(HeldNote, held.Select(i => i.Value.ToString()).Prepend(_app.Username));
        Log($"hold: {held.Count} elements held by this copy");
        doc.Save();
        CloseQuietly(doc);

        // A link whose workset holds only a wall, which this copy keeps reserved.
        doc = Blank();
        doc.SaveAs(Path.Combine(_folder, "held-link.rvt"), Overwrite());
        doc.Close(false);
        doc = Blank();
        doc.SaveAs(Path.Combine(_folder, "held-source.rvt"), Overwrite());
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        Wall wall = null!;
        Workset own = null!;
        Change(doc, () => own = Workset.Create(doc, "Link"));
        doc.GetWorksetTable().SetActiveWorksetId(own.Id);
        Change(doc, () =>
        {
            RevitLinkInstance.Create(doc, RevitLinkType.Create(doc, ModelPathUtils.ConvertUserVisiblePathToModelPath(Path.Combine(_folder, "held-link.rvt")), new RevitLinkOptions(false)).ElementId);
            wall = Wall.Create(doc, Line.CreateBound(XYZ.Zero, new XYZ(10, 0, 0)), First<Level>(doc).Id, false);
        });
        string central = Path.Combine(_folder, "held-link-central.rvt");
        SaveAsOptions save = Overwrite();
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        doc.SaveAs(central, save);
        Sync(doc);
        doc.Close(false);
        // The second copy is made first, so that it is also out of date with what the holder does next.
        Document stale = OpenLocal(central, "held-link-stale.rvt");
        CloseQuietly(stale);
        doc = OpenLocal(central, "held-link-holder.rvt");
        ElementId id = First<Wall>(doc).Id;
        Change(doc, () => doc.GetElement(id).get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("MOVED"));
        Sync(doc);
        Log($"hold: {WorksharingUtils.CheckoutElements(doc, new[] { id }).Count} wall beside a link held by this copy");
        doc.Save();
        CloseQuietly(doc);
    }

    private void Held()
    {
        string[] note = File.ReadAllLines(HeldNote);
        HashSet<long> theirs = note.Skip(1).Select(long.Parse).ToHashSet();
        // Revit tells owners apart by user name only, so the same person may edit from a second copy.
        bool sameUser = note[0] == _app.Username;
        string who = sameUser ? "held (same user, other copy)" : "held (another user)", expected = sameUser ? FixResult.Fixed : "Skipped: in use by ";
        if (sameUser) Log("held: elements held by another user were not tested. Run again with -Only held -Folder under another Revit user name.");
        Document doc = OpenLocal(Path.Combine(_folder, "central.rvt"), $"local-{Guid.NewGuid():N}.rvt");
        List<FixResult> done = Fix(doc, Scan(doc).Where(i => i.CanFix));
        List<FixResult> onHeld = done.Where(r => theirs.Contains(r.ElementId)).ToList(), rest = done.Except(onHeld).ToList();
        string Hide(string text) => text.Replace(note[0], "<the holder>");
        Check($"{who}: held elements are {expected.ToLowerInvariant()}", onHeld.Count == theirs.Count && onHeld.All(r => r.Outcome.StartsWith(expected)), Hide(Summary(onHeld)));
        Check($"{who}: the other fixes in the batch still work", rest.Count > 0 && rest.All(r => r.Outcome == FixResult.Fixed), Hide(Summary(rest)));
        foreach (string copy in new[] { "held-link-stale.rvt", $"link-{Guid.NewGuid():N}.rvt" })
        {
            Document linked = copy.Contains("stale") ? _app.OpenDocumentFile(Path.Combine(_folder, copy)) : OpenLocal(Path.Combine(_folder, "held-link-central.rvt"), copy);
            CheckResult r = new Scanner(linked, Rule("'check':'linkWorksets'")).Run()[0];
            Wall wall = First<Wall>(linked);
            Check($"{who}: a wall beside a link never gives PASS ({(copy.Contains("stale") ? "out of date" : "new")} copy)", r.Status != "PASS" && r.Issues.Count == 1,
                $"{r.Status}; workset of the wall fixed: {wall.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM).IsReadOnly}, {WorksharingUtils.GetCheckoutStatus(linked, wall.Id)}, {WorksharingUtils.GetModelUpdatesStatus(linked, wall.Id)}");
            CloseQuietly(linked);
        }
        // Closed without syncing, so the same test can be run again.
        WorksharingUtils.RelinquishOwnership(doc, new RelinquishOptions(true), new TransactWithCentralOptions());
        CloseQuietly(doc);
    }

    // ---- Many findings ----

    private void Large()
    {
        Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "large.rvt");
        var seed = (FamilyInstance)Columns(doc).First(c => c is FamilyInstance { Location: LocationPoint });
        var level = (Level)new FilteredElementCollector(doc).OfClass(typeof(Level)).First();
        var data = Enumerable.Range(0, 5000).Select(i => new Autodesk.Revit.Creation.FamilyInstanceCreationData(
            new XYZ(600 + i % 100 * 10, i / 100 * 10, 0), seed.Symbol, level, StructuralType.Column)).ToList();
        ICollection<ElementId> made = null!;
        Change(doc, () => made = doc.Create.NewFamilyInstances2(data));
        doc.Save(); // the unfixed copy is kept for trying the window by hand
        var timer = Stopwatch.StartNew();
        List<Issue> found = Scan(doc);
        Log($"large: {made.Count} columns added, {found.Count} findings in {timer.Elapsed.TotalSeconds:0.0} s");
        Check("large: check takes under 10 s", timer.Elapsed.TotalSeconds < 10);
        timer.Restart();
        List<FixResult> done = Fix(doc, found.Where(i => i.CanFix));
        Check("large: thousands of fixes work together", done.Count >= 5000 && done.All(r => r.Outcome == FixResult.Fixed), $"{Summary(done)} in {timer.Elapsed.TotalSeconds:0.0} s");
        doc.Close(false);
    }

    // ---- Every sample model with every supplied rule file ----

    private void Samples()
    {
        List<RuleSet> all = Directory.GetFiles(Path.Combine(App.Folder, "rules"), "*.json").Select(f => RuleSet.Load(f, Scanner.CategoryNames)).ToList();
        foreach (string file in Directory.GetFiles(_samples, "*.rvt").OrderBy(f => new FileInfo(f).Length))
        {
            string name = Path.GetFileName(file);
            try
            {
                Document doc = OpenCopy(name, "sample.rvt");
                bool wasModified = doc.IsModified;
                foreach (RuleSet rules in all)
                {
                    var timer = Stopwatch.StartNew();
                    List<CheckResult> results = new Scanner(doc, rules).Run();
                    Check($"samples: {name} / {rules.Name}", results.Count == rules.Requirements.Count,
                        $"{results.Sum(r => r.Issues.Count)} findings, {timer.Elapsed.TotalSeconds:0.0} s: {string.Join(" ", results.Select(r => r.Status[0]))}");
                }
                Options(doc, name);
                Check($"samples: {name} not changed by checking", doc.IsModified == wasModified);
                doc.Close(false);
            }
            catch (Exception ex) { Check($"samples: {name}", false, ex.Message); }
        }
    }

    // ---- Helpers ----

    private void Section(string name, Action test)
    {
        var timer = Stopwatch.StartNew();
        try { test(); }
        catch (Exception ex)
        {
            Check($"{name}: ran to the end", false, $"{ex.GetType().Name}: {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("SignoffBIM"))?.Trim()}");
            foreach (Document open in _app.Documents.Cast<Document>().Where(d => !d.IsLinked).ToList())
                CloseQuietly(open);
        }
        _keepWarnings = false;
        Log($"-- {name}: {timer.Elapsed.TotalSeconds:0} s");
    }

    /// <summary>No one is there to click, so note what Revit reports and answer as Cancel would.</summary>
    private void OnFailures(object? sender, FailuresProcessingEventArgs e)
    {
        FailuresAccessor f = e.GetFailuresAccessor();
        bool error = false;
        foreach (FailureMessageAccessor m in f.GetFailureMessages())
        {
            if (m.GetSeverity() == FailureSeverity.Warning) { if (!_keepWarnings) f.DeleteWarning(m); continue; }
            error = true;
            _revitMessages.Add(m.GetDescriptionText());
        }
        if (error || _reject) e.SetProcessingResult(FailureProcessingResult.ProceedWithRollBack);
    }

    private List<Issue> Scan(Document doc) => new Scanner(doc, _rules).Run().SelectMany(r => r.Issues).ToList();

    private List<FixResult> Fix(Document doc, IEnumerable<Issue> issues)
    {
        _revitMessages.Clear();
        List<Issue> list = issues.ToList();
        try { return Fixer.Apply(doc, list); }
        catch (Exception ex)
        {
            string why = $"BATCH LOST: {ex.Message} [{string.Join(" | ", _revitMessages.Distinct())}]";
            return list.Select(i => new FixResult(DateTime.Now, i.ElementId, i.Element, i.Fix, i.Current, i.Proposed, why, UniqueId: i.UniqueId)).ToList();
        }
    }

    private Document OpenCopy(string sample, string name)
    {
        string path = Path.Combine(_folder, name);
        File.Copy(Path.Combine(_samples, sample), path, true);
        File.SetAttributes(path, FileAttributes.Normal);
        return _app.OpenDocumentFile(path);
    }

    private Document OpenLocal(string central, string name)
    {
        string path = Path.Combine(_folder, name);
        if (File.Exists(path)) File.Delete(path);
        WorksharingUtils.CreateNewLocal(ModelPathUtils.ConvertUserVisiblePathToModelPath(central), ModelPathUtils.ConvertUserVisiblePathToModelPath(path));
        return _app.OpenDocumentFile(path);
    }

    /// <summary>Revit sometimes makes a reopened local copy active, and will not close that one from code.</summary>
    private void CloseQuietly(Document doc)
    {
        try { doc.Close(false); }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { Log("(a test copy stayed open)"); }
    }

    private static void Sync(Document doc)
    {
        var options = new SynchronizeWithCentralOptions();
        options.SetRelinquishOptions(new RelinquishOptions(true));
        doc.SynchronizeWithCentral(new TransactWithCentralOptions(), options);
    }

    private static void Change(Document doc, Action work)
    {
        using var tx = new Transaction(doc, "Self test setup");
        tx.Start();
        work();
        if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Test setup was rolled back.");
    }

    private static IEnumerable<Element> Columns(Document doc) => new FilteredElementCollector(doc)
        .OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType()
        .Where(e => e.GroupId == ElementId.InvalidElementId && e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is { IsReadOnly: false })
        .OrderBy(e => e.Id.Value);

    private static bool InGroup(Document doc, Issue i) => doc.GetElement(new ElementId(i.ElementId))?.GroupId is { } g && g != ElementId.InvalidElementId;
    private static int OwnedCount(Document doc, IEnumerable<Issue> issues) => issues.Count(i => WorksharingUtils.GetCheckoutStatus(doc, new ElementId(i.ElementId)) == CheckoutStatus.OwnedByCurrentUser);
    private static int Count<T>(Document doc) where T : Element => new FilteredElementCollector(doc).OfClass(typeof(T)).GetElementCount();
    private static Dictionary<long, string> Members(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(Group)).Cast<Group>()
        .SelectMany(g => g.GetMemberIds()).Distinct().OrderBy(i => i.Value).ToDictionary(i => i.Value, i => $"{Scanner.MarkOf(doc.GetElement(i))}|{doc.GetElement(i).Pinned}");
    private static string Summary(IEnumerable<FixResult> done) => string.Join("; ", done.GroupBy(r => r.Outcome).Select(g => $"{g.Count()} x {g.Key}"));

    private void Check(string name, bool ok, string detail = "") => Log($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? $"  ({detail})" : "")}");
    private void Log(string line) => File.AppendAllText(Path.Combine(_folder, "results.txt"), line + Environment.NewLine);
}
#endif
