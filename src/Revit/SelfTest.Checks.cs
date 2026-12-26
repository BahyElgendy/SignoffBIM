#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using SignoffBIM.Core;

namespace SignoffBIM.Revit;

/// <summary>Every automatic check on a case it must find and a case it must pass.</summary>
public sealed partial class SelfTest
{
    private bool _keepWarnings, _reject;

    private void WorksharingChecks()
    {
        string other = Path.Combine(_folder, "shared-check.rvt");
        Document doc = Blank();
        Expect(doc, "worksharing off", "'check':'worksharing'", "FAIL", 1);
        doc.SaveAs(other, Overwrite());
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        Expect(doc, "worksharing on", "'check':'worksharing'", "PASS", 0);
        doc.Close(false);
    }

    private void ViewChecks()
    {
        Document doc = Blank();
        ElementId planType = First<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.FloorPlan).Id;
        Level level = First<Level>(doc);
        ViewSheet sheet = null!;
        View parent = null!, a = null!, b = null!, template = null!;
        Change(doc, () =>
        {
            foreach (View v in Many<View>(doc).Where(v => !v.IsTemplate && v.ViewType is ViewType.FloorPlan or ViewType.EngineeringPlan or ViewType.CeilingPlan or ViewType.Elevation or ViewType.ThreeD).ToList())
                try { doc.Delete(v.Id); } catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            sheet = ViewSheet.Create(doc, ElementId.InvalidElementId);
        });
        List<string> left = new Scanner(doc, Rule("'check':'viewsNotOnSheets'")).Run()[0].Issues.Select(i => i.Element).ToList();
        Check("checks: no views left before the view tests", left.Count == 0, string.Join(", ", left));
        Expect(doc, "no views off sheets", "'check':'viewsNotOnSheets'", "PASS", 0);
        Expect(doc, "partly checked never passes", "'check':'viewsNotOnSheets','partlyChecked':true,'note':'n'", "MANUAL", 0);
        Change(doc, () =>
        {
            parent = ViewPlan.Create(doc, planType, level.Id);
            a = (View)doc.GetElement(parent.Duplicate(ViewDuplicateOption.AsDependent));
            b = (View)doc.GetElement(parent.Duplicate(ViewDuplicateOption.AsDependent));
        });
        Expect(doc, "parent and two dependents, none placed", "'check':'viewsNotOnSheets'", "FAIL", 3);
        Change(doc, () => Viewport.Create(doc, sheet.Id, a.Id, XYZ.Zero));
        Expect(doc, "only the dependent that is not placed", "'check':'viewsNotOnSheets'", "FAIL", 1, b.Name);
        Expect(doc, "partly checked still fails", "'check':'viewsNotOnSheets','partlyChecked':true,'note':'n'", "FAIL", 1);
        Expect(doc, "missing template: only the placed view", "'check':'viewTemplates'", "FAIL", 1, a.Name);
        Change(doc, () => Viewport.Create(doc, sheet.Id, b.Id, new XYZ(1, 0, 0)));
        Expect(doc, "all dependents placed", "'check':'viewsNotOnSheets'", "PASS", 0);

        string picture = Path.Combine(_folder, "picture.png");
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        Change(doc, () => ImageView.Create(doc, new ImageTypeOptions(picture, false, ImageTypeSource.Import)));
        Expect(doc, "a rendering off sheets", "'check':'viewsNotOnSheets'", "FAIL", 1);

        ViewFamilyType type = (ViewFamilyType)doc.GetElement(planType);
        Change(doc, () =>
        {
            foreach (ViewFamilyType t in Many<ViewFamilyType>(doc).ToList()) t.DefaultTemplateId = ElementId.InvalidElementId;
            doc.Delete(Many<View>(doc).Where(v => v.IsTemplate).Select(v => v.Id).ToList());
        });
        Expect(doc, "no templates", "'check':'unusedViewTemplates'", "PASS", 0);
        Change(doc, () => template = parent.CreateViewTemplate());
        Expect(doc, "unused template", "'check':'unusedViewTemplates'", "FAIL", 1, template.Name);
        Change(doc, () => type.DefaultTemplateId = template.Id);
        Expect(doc, "template that is only a default", "'check':'unusedViewTemplates'", "MANUAL", 0, template.Name);
        Change(doc, () => { foreach (View v in new[] { parent, a, b }) if (v.ViewTemplateId != template.Id) v.ViewTemplateId = template.Id; });
        Expect(doc, "template in use", "'check':'unusedViewTemplates'", "PASS", 0);
        Expect(doc, "placed views have a template", "'check':'viewTemplates'", "PASS", 0);

        Expect(doc, "no 3D view with this name", "'check':'view3dNamed','name':'Navis'", "FAIL", 1);
        Change(doc, () => View3D.CreateIsometric(doc, First<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.ThreeDimensional).Id).Name = "navis");
        Expect(doc, "3D view with this name", "'check':'view3dNamed','name':'Navis'", "PASS", 0);
        doc.Close(false);
    }

    private void ElementChecks()
    {
        const string dup = "'check':'duplicateMarks','marks':[{'category':'OST_Walls','prefix':'W-'}]", miss = "'check':'missingMarks','marks':[{'category':'OST_Walls','prefix':'W-'}]";
        Document doc = Blank();
        Level level = First<Level>(doc);
        var walls = new List<Wall>();
        Change(doc, () => { for (int i = 0; i < 3; i++) walls.Add(Wall.Create(doc, Line.CreateBound(new XYZ(0, i * 20, 0), new XYZ(10, i * 20, 0)), level.Id, false)); });
        void Mark(params string[] marks) => Change(doc, () => { for (int i = 0; i < 3; i++) walls[i].get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set(marks[i]); });
        Mark("W-001", "W-002", "W-003");
        Expect(doc, "different marks", dup, "PASS", 0);
        Expect(doc, "all marks filled", miss, "PASS", 0);
        Mark("W-001", "w-001 ", "");
        Expect(doc, "duplicate mark", dup, "FAIL", 1);
        Expect(doc, "empty mark", miss, "FAIL", 1);
        Expect(doc, "marks where none can be edited", "'check':'missingMarks','marks':[{'category':'OST_Sheets'}]", "PASS", 0, note: "Nothing to check");
        Change(doc, () => ViewSheet.Create(doc, ElementId.InvalidElementId));
        Expect(doc, "a category without marks", "'check':'missingMarks','marks':[{'category':'OST_Sheets'}]", "MANUAL", 0, note: "1 of 1 elements in OST_Sheets");

        Expect(doc, "no groups", "'check':'groups'", "PASS", 0);
        Change(doc, () => doc.Create.NewGroup(new[] { walls[0].Id }));
        Expect(doc, "a group", "'check':'groups'", "FAIL", 1);

        // Pins, including a grid made of several segments.
        const string pins = "'check':'pinned','targets':['grids','levels']";
        ElementId bent = null!;
        Change(doc, () =>
        {
            Grid.Create(doc, Line.CreateBound(new XYZ(0, -10, 0), new XYZ(50, -10, 0)));
            var loop = new CurveLoop();
            loop.Append(Line.CreateBound(new XYZ(0, -20, 0), new XYZ(50, -20, 0)));
            loop.Append(Line.CreateBound(new XYZ(50, -20, 0), new XYZ(80, -50, 0)));
            bent = MultiSegmentGrid.Create(doc, doc.GetDefaultElementTypeId(ElementTypeGroup.GridType), loop, SketchPlane.Create(doc, level.Id).Id);
        });
        int levels = Many<Level>(doc).Count();
        Expect(doc, "a grid of two segments is one finding", pins, "FAIL", 2 + levels);
        List<FixResult> done = Fix(doc, new Scanner(doc, Rule(pins)).Run()[0].Issues);
        Check("checks: grids and levels can be pinned", done.Count == 2 + levels && done.All(r => r.Outcome == FixResult.Fixed) && doc.GetElement(bent).Pinned, Summary(done));
        Expect(doc, "everything pinned", pins, "PASS", 0);

        Expect(doc, "no design options", "'check':'designOptions'", "PASS", 0);
        doc.Close(false);
    }

    /// <summary>Revit asks about each kept warning, so choose OK twice. Run this last: the model stays open on screen.</summary>
    private void WarningChecks()
    {
        string file = Path.Combine(_folder, "warnings.rvt");
        Document doc = Blank();
        doc.SaveAs(file, Overwrite());
        doc.Close(false);
        doc = new Autodesk.Revit.UI.UIApplication(_app).OpenAndActivateDocument(file).Document;
        Level level = First<Level>(doc);
        var walls = new List<Wall>();
        Change(doc, () => { for (int i = 0; i < 2; i++) walls.Add(Wall.Create(doc, Line.CreateBound(new XYZ(0, i * 20, 0), new XYZ(10, i * 20, 0)), level.Id, false)); });
        Expect(doc, "no warnings", "'check':'warnings'", "PASS", 0);
        _keepWarnings = true;
        Change(doc, () => { foreach (Wall w in walls) w.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("SAME"); });
        Expect(doc, "duplicate mark warning", "'check':'warnings','match':['duplicate']", "FAIL", 1);
        Expect(doc, "other warnings not counted", "'check':'warnings','match':['stairs']", "PASS", 0);
        Expect(doc, "warning types outside English", "'check':'warnings','match':['stairs']", "MANUAL", 0, english: false);
        Expect(doc, "limit on warnings", "'check':'warnings','max':1", "PASS", 1);
        Change(doc, () => doc.Create.NewGroup(new[] { walls[0].Id }));
        Expect(doc, "a warning inside a group says so", "'check':'warnings'", "FAIL", 1, detail: "Inside a group");
        Change(doc, () =>
        {
            Phase phase = doc.Phases.get_Item(doc.Phases.Size - 1);
            foreach (int _ in new[] { 1, 2 }) doc.Create.NewRoom(phase).Number = "101";
        });
        Log("checks: warnings now: " + string.Join(" | ", doc.GetWarnings().Select(w => w.GetDescriptionText())));
        RuleSet umass = RuleSet.Load(Path.Combine(App.Folder, "rules", "UMass Chan - Final submission.json"));
        CheckResult rooms = new Scanner(doc, umass).Run()[0];
        Check("checks: UMass finds duplicate room numbers", rooms.Issues.Any(i => i.Detail.Contains("Number")), $"{rooms.Status}, {rooms.Count}");
    }

    private void ParameterChecks()
    {
        const string rule = "'check':'requiredParameters','max':5,'parameters':[{'category':'OST_Sheets','names':['Checked By']}]";
        string Names(string name, int max) => $"'check':'requiredParameters','max':{max},'parameters':[{{'category':'OST_Sheets','names':['{name}']}}]";
        Document doc = Blank();
        var sheets = new List<ViewSheet>();
        Change(doc, () =>
        {
            for (int i = 0; i < 3; i++) sheets.Add(ViewSheet.Create(doc, ElementId.InvalidElementId));
            foreach (ViewSheet s in sheets) s.LookupParameter("Checked By").Set("AB");
        });
        Expect(doc, "parameter filled", Names("Checked By", 0), "PASS", 0);
        Change(doc, () => { sheets[0].LookupParameter("Checked By").Set(""); sheets[1].LookupParameter("Checked By").Set("TBC"); });
        Expect(doc, "empty and placeholder values", Names("Checked By", 0), "FAIL", 2);
        Expect(doc, "empty values within the limit", rule, "PASS", 2);
        Expect(doc, "missing parameter counts elements", Names("Chekced By", 0), "FAIL", 3, detail: "No parameter called");
        Expect(doc, "a limit cannot hide a missing parameter", Names("Chekced By", 5), "MANUAL", 3);
        Expect(doc, "missing parameter outside English", Names("Chekced By", 0), "MANUAL", 0, english: false, note: "English Revit");

        Change(doc, () => { foreach (ViewSheet s in sheets) s.LookupParameter("Checked By").Set("AB"); });
        Change(doc, () => ViewSheet.CreatePlaceholder(doc));
        Expect(doc, "placeholder sheets are not checked", Names("Checked By", 0), "PASS", 0);
        Change(doc, () => First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate).CreateViewTemplate());
        List<long> found = new Scanner(doc, Rule("'check':'requiredParameters','parameters':[{'category':'OST_Views','names':['Nope']}]")).Run()[0].Issues.SelectMany(i => i.AllIds).ToList();
        Check("checks: view templates are not checked", found.Count > 0 && found.All(id => doc.GetElement(new ElementId(id)) is View { IsTemplate: false }), $"{found.Count} views");

        // A second parameter with the same name, left empty.
        string oldFile = _app.SharedParametersFilename, file = Path.Combine(_folder, "shared.txt");
        try
        {
            File.WriteAllText(file, "");
            _app.SharedParametersFilename = file;
            Definition made = _app.OpenSharedParameterFile().Groups.Create("Test").Definitions.Create(new ExternalDefinitionCreationOptions("Checked By", SpecTypeId.String.Text));
            var categories = new CategorySet();
            categories.Insert(doc.Settings.Categories.get_Item(BuiltInCategory.OST_Sheets));
            Change(doc, () => doc.ParameterBindings.Insert(made, new InstanceBinding(categories), GroupTypeId.IdentityData));
        }
        finally { _app.SharedParametersFilename = oldFile; }
        Expect(doc, "two parameters with one name, one empty", Names("Checked By", 0), "FAIL", 3, detail: "One of 2 parameters");
        Change(doc, () => { foreach (ViewSheet s in sheets) foreach (Parameter p in s.GetParameters("Checked By")) p.Set("AB"); });
        Expect(doc, "two parameters with one name, both filled", Names("Checked By", 0), "PASS", 0);
        doc.Close(false);
    }

    private void LinkChecks()
    {
        const string links = "'check':'pinned','targets':['links']", cad = "'check':'importedCad'";
        void LinkInto(Document d, string file) => Change(d, () =>
        {
            ElementId type = RevitLinkType.Create(d, ModelPathUtils.ConvertUserVisiblePathToModelPath(file), new RevitLinkOptions(false)).ElementId;
            ((RevitLinkType)d.GetElement(type)).AttachmentType = AttachmentType.Attachment;
            RevitLinkInstance.Create(d, type);
        });
        string inner = Path.Combine(_folder, "inner.rvt"), middle = Path.Combine(_folder, "middle.rvt");
        Document doc = Blank();
        View plan = First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        Change(doc, () => Wall.Create(doc, Line.CreateBound(XYZ.Zero, new XYZ(10, 0, 0)), First<Level>(doc).Id, false));
        doc.Export(_folder, "cad", new[] { plan.Id }, new DWGExportOptions());
        string dwg = Directory.GetFiles(_folder, "cad*.dwg").First();
        doc.SaveAs(inner, Overwrite());
        doc.Close(false);
        doc = Blank(); LinkInto(doc, inner); doc.SaveAs(middle, Overwrite()); doc.Close(false);

        doc = Blank();
        Expect(doc, "no links", links, "PASS", 0);
        LinkInto(doc, middle);
        Check("checks: the test model has a nested link", Count<RevitLinkInstance>(doc) == 2, $"{Count<RevitLinkInstance>(doc)} links");
        Expect(doc, "only the link that can be pinned here", links, "FAIL", 1);
        List<FixResult> done = Fix(doc, new Scanner(doc, Rule(links)).Run()[0].Issues);
        Expect(doc, "link pinned", links, "PASS", 0);
        Check("checks: a link can be pinned", done.Count == 1 && done[0].Outcome == FixResult.Fixed, Summary(done));

        // A grid in a group cannot be pinned by itself, and moves with the group.
        const string grids = "'check':'pinned','targets':['grids']";
        Group group = null!;
        Change(doc, () => group = doc.Create.NewGroup(new[] { Grid.Create(doc, Line.CreateBound(new XYZ(0, 50, 0), new XYZ(60, 50, 0))).Id }));
        Log($"links: the grid in the group says pinned {doc.GetElement(group.GetMemberIds()[0]).Pinned}, the group {group.Pinned}");
        Expect(doc, "a grid in a group that is not pinned", grids, "FAIL", 1, detail: "Inside a group");
        Change(doc, () => group.Pinned = true);
        Expect(doc, "a grid in a pinned group", grids, "PASS", 0);

        plan = First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        ElementId id = null!;
        Change(doc, () => doc.Link(dwg, new DWGImportOptions { ThisViewOnly = false }, plan, out id));
        Expect(doc, "linked CAD", cad, "PASS", 0);
        Change(doc, () => doc.GetElement(id).Pinned = false);
        Expect(doc, "linked CAD that is not pinned", links, "FAIL", 1);
        Change(doc, () => doc.Import(dwg, new DWGImportOptions { ThisViewOnly = false }, plan, out id));
        Expect(doc, "imported CAD", cad, "FAIL", 1, detail: "Imported in all views");
        Change(doc, () => { doc.GetElement(id).Pinned = false; doc.Create.NewGroup(new[] { id }); });
        Expect(doc, "imported CAD in a group says so", cad, "FAIL", 1, detail: "Inside a group");
        doc.Close(false);
    }

    private void WorksetChecks()
    {
        const string rule = "'check':'linkWorksets'";
        string small = Path.Combine(_folder, "ws-link.rvt"), outer = Path.Combine(_folder, "ws-outer.rvt"), central = Path.Combine(_folder, "ws-central.rvt"), local = Path.Combine(_folder, "ws-local.rvt");
        Document doc = Blank();
        View plan = First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        Change(doc, () => Wall.Create(doc, Line.CreateBound(XYZ.Zero, new XYZ(10, 0, 0)), First<Level>(doc).Id, false));
        doc.Export(_folder, "wscad", new[] { plan.Id }, new DWGExportOptions());
        string dwg = Directory.GetFiles(_folder, "wscad*.dwg").First();
        doc.SaveAs(small, Overwrite());
        doc.Close(false);
        ElementId LinkType(Document d, string file)
        {
            ElementId type = RevitLinkType.Create(d, ModelPathUtils.ConvertUserVisiblePathToModelPath(file), new RevitLinkOptions(false)).ElementId;
            ((RevitLinkType)d.GetElement(type)).AttachmentType = AttachmentType.Attachment;
            return type;
        }
        doc = Blank();
        Change(doc, () => RevitLinkInstance.Create(doc, LinkType(doc, small)));
        doc.SaveAs(outer, Overwrite());
        doc.Close(false);

        doc = Blank();
        doc.SaveAs(Path.Combine(_folder, "ws-source.rvt"), Overwrite());
        Expect(doc, "worksets: no links", rule, "PASS", 0, note: "Nothing to check");
        ElementId link = null!, copy = null!, cadA = null!, cadB = null!, inView = null!, wall = null!, grid = null!;
        Change(doc, () => { ElementId type = LinkType(doc, outer); link = RevitLinkInstance.Create(doc, type).Id; copy = RevitLinkInstance.Create(doc, type).Id; });
        Check("checks: worksets: the test model has a nested link", Many<RevitLinkInstance>(doc).Any(i => ((RevitLinkType)doc.GetElement(i.GetTypeId())).IsNestedLink));
        Expect(doc, "worksets: worksharing off", rule, "FAIL", 2, detail: "Worksharing is not enabled");
        Expect(doc, "worksets: a limit does not hide links when worksharing is off", rule + ",'max':1", "FAIL", 2);
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        plan = First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        Workset rvt = null!, cad = null!, other = null!;
        Change(doc, () =>
        {
            (rvt, cad, other) = (Workset.Create(doc, "Link RVT"), Workset.Create(doc, "Link CAD"), Workset.Create(doc, "Other"));
            wall = Wall.Create(doc, Line.CreateBound(new XYZ(0, 40, 0), new XYZ(10, 40, 0)), First<Level>(doc).Id, false).Id;
            grid = Grid.Create(doc, Line.CreateBound(new XYZ(0, 50, 0), new XYZ(60, 50, 0))).Id;
        });
        void Move(Workset to, params ElementId[] ids) => Change(doc, () => { foreach (ElementId i in ids) doc.GetElement(i).get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM).Set(to.Id.IntegerValue); });
        void Remove(ElementId cadId) => Change(doc, () => { Element e = doc.GetElement(cadId); e.Pinned = false; doc.Delete(e.GetTypeId()); });
        Workset main = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).First(w => w.Name == "Workset1");
        Move(main, link, copy, wall);
        Expect(doc, "worksets: links beside a wall and a grid", rule, "FAIL", 2, detail: "Shares workset 'Workset1' with 2 other");
        Move(rvt, link, copy);
        Expect(doc, "worksets: two copies of one link on their own workset", rule, "PASS", 0);
        Move(rvt, grid);
        Expect(doc, "worksets: a grid beside the links", rule, "FAIL", 2, detail: "Grid");
        Move(other, grid);
        ElementId second = null!, segments = null!, group = null!;
        Change(doc, () => second = RevitLinkInstance.Create(doc, LinkType(doc, small)).Id);
        Move(rvt, second);
        Expect(doc, "worksets: two different links share one", rule, "FAIL", 3, detail: "RVT Links");
        Move(other, second);
        Change(doc, () => doc.Delete(doc.GetElement(second).GetTypeId()));
        Expect(doc, "worksets: the different link is gone", rule, "PASS", 0);
        Change(doc, () =>
        {
            var loop = new CurveLoop();
            loop.Append(Line.CreateBound(new XYZ(0, -20, 0), new XYZ(50, -20, 0)));
            loop.Append(Line.CreateBound(new XYZ(50, -20, 0), new XYZ(80, -50, 0)));
            segments = MultiSegmentGrid.Create(doc, doc.GetDefaultElementTypeId(ElementTypeGroup.GridType), loop, SketchPlane.Create(doc, First<Level>(doc).Id).Id);
        });
        Move(rvt, segments);
        Expect(doc, "worksets: a multi-segment grid beside the links", rule, "FAIL", 2);
        Change(doc, () => doc.Delete(segments));
        // What a new group holds decides, not the group itself.
        doc.GetWorksetTable().SetActiveWorksetId(rvt.Id);
        Change(doc, () => group = doc.Create.NewGroup(new[] { link }).Id);
        Expect(doc, "worksets: a link in a group of its own", rule, "PASS", 0);
        Change(doc, () => { ((Group)doc.GetElement(group)).UngroupMembers(); });
        Move(rvt, wall);
        Change(doc, () => group = doc.Create.NewGroup(new[] { link, wall }).Id);
        Expect(doc, "worksets: a link grouped with a wall", rule, "FAIL", 2);
        Change(doc, () => { ((Group)doc.GetElement(group)).UngroupMembers(); });
        Move(other, wall);
        Expect(doc, "worksets: ungrouped again", rule, "PASS", 0);
        // Everything new goes to the active workset, with the helpers that Revit adds.
        doc.GetWorksetTable().SetActiveWorksetId(cad.Id);
        Change(doc, () => doc.Link(dwg, new DWGImportOptions { ThisViewOnly = false }, plan, out cadA));
        Expect(doc, "worksets: a CAD link on its own workset", rule, "PASS", 0);
        string dwg2 = Path.Combine(_folder, "second.dwg");
        File.Copy(dwg, dwg2, true);
        Change(doc, () => doc.Link(dwg2, new DWGImportOptions { ThisViewOnly = false }, plan, out cadB));
        Expect(doc, "worksets: two CAD links share one", rule, "MANUAL", 0, detail: "with other CAD links only", note: "2 CAD link(s) share");
        Move(cad, wall);
        Expect(doc, "worksets: two CAD links beside a wall", rule, "FAIL", 2, detail: "Wall");
        Move(other, wall);
        Move(cad, link, copy);
        Expect(doc, "worksets: CAD and Revit links together", rule, "FAIL", 4);
        Move(rvt, link, copy);
        Remove(cadB);
        Expect(doc, "worksets: one CAD link left", rule, "PASS", 0);
        Change(doc, () => doc.Link(dwg2, new DWGImportOptions { ThisViewOnly = true }, plan, out inView));
        Expect(doc, "worksets: a CAD link in one view only", rule, "MANUAL", 0, detail: "In one view only", note: "1 CAD link(s) are in one view");
        Remove(inView);
        ElementId moved = null!;
        Change(doc, () => { doc.Import(dwg, new DWGImportOptions { ThisViewOnly = false }, plan, out moved); });
        Expect(doc, "worksets: imported CAD beside linked CAD", rule, "FAIL", 1);
        Remove(moved);

        SaveAsOptions save = Overwrite();
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        doc.SaveAs(central, save);
        Move(rvt, wall);
        Sync(doc);
        doc.Close(false);
        doc = OpenLocal(central, "ws-local.rvt");
        CheckResult open = new Scanner(doc, Rule(rule)).Run()[0];
        Check("checks: worksets: found in a local copy, and nothing reserved or changed", open.Status == "FAIL" && open.Count == 2 && !doc.IsModified && OwnedCount(doc, open.Issues) == 0
            && new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).All(w => w.Owner.Length == 0), $"{open.Status}, {open.Count}, {OwnedCount(doc, open.Issues)} reserved");
        CheckResult levels = new Scanner(doc, Rule("'check':'copyMonitored','targets':['levels','grids']")).Run()[0];
        Check("checks: monitored: nothing reserved or changed in a local copy", levels.Status == "MANUAL" && !doc.IsModified
            && Many<Level>(doc).Concat<Element>(Many<Grid>(doc)).All(e => WorksharingUtils.GetCheckoutStatus(doc, e.Id) != CheckoutStatus.OwnedByCurrentUser), levels.Status);
        CloseQuietly(doc);
        doc = OpenClosed(local);
        Check("checks: worksets: all are closed", new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).All(w => !w.IsOpen));
        Expect(doc, "worksets: the same when all worksets are closed", rule, "FAIL", 2, detail: "Wall");
        CloseQuietly(doc);
    }

    /// <summary>Copy/monitor cannot be started from code, so this uses sample models that already have it.</summary>
    private void MonitoredChecks()
    {
        const string both = "'check':'copyMonitored','targets':['levels','grids']", grids = "'check':'copyMonitored','targets':['grids']", levels = "'check':'copyMonitored','targets':['levels']";
        Document doc = Blank();
        Expect(doc, "monitored: no grids", grids, "PASS", 0, note: "Nothing to check in grids");
        Expect(doc, "monitored: no links at all", both, "MANUAL", 0, note: "No level or grid here monitors");
        Expect(doc, "monitored: says that there are no grids", both, "MANUAL", 0, note: "Nothing to check in grids");
        doc.Close(false);

        doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "monitored.rvt");
        Expect(doc, "monitored: links, but nothing monitored", both, "MANUAL", 0, note: "No level or grid here monitors");
        doc.Close(false);

        doc = OpenCopy("Snowdon Towers Sample HVAC.rvt", "monitored.rvt");
        bool before = doc.IsModified;
        Expect(doc, "monitored: every level and grid", both, "PASS", 0);
        Check("checks: monitored: nothing changed", doc.IsModified == before);
        Level added = null!;
        Change(doc, () => { added = Level.Create(doc, 500); added.Name = "Not monitored"; });
        Expect(doc, "monitored: a level added by hand", both, "FAIL", 1, "Not monitored");
        Expect(doc, "monitored: only grids asked for", grids, "PASS", 0);
        Change(doc, () =>
        {
            doc.Delete(added.Id);
            var loop = new CurveLoop();
            loop.Append(Line.CreateBound(new XYZ(0, -20, 0), new XYZ(50, -20, 0)));
            loop.Append(Line.CreateBound(new XYZ(50, -20, 0), new XYZ(80, -50, 0)));
            MultiSegmentGrid.Create(doc, doc.GetDefaultElementTypeId(ElementTypeGroup.GridType), loop, SketchPlane.Create(doc, First<Level>(doc).Id).Id);
        });
        Expect(doc, "monitored: a multi-segment grid is not judged", both, "MANUAL", 0, detail: "Multi-segment grid", note: "1 multi-segment grid(s)");
        Expect(doc, "monitored: only levels asked for", levels, "PASS", 0);
        Change(doc, () =>
        {
            doc.Delete(Many<Grid>(doc).Select(g => g.Id).Concat(Many<MultiSegmentGrid>(doc).Select(g => g.Id)).ToList());
            Grid.Create(doc, Line.CreateBound(new XYZ(0, 50, 0), new XYZ(60, 50, 0)));
        });
        Expect(doc, "monitored: levels are, the only grid is not", grids, "FAIL", 1);
        doc.Close(false);

        doc = OpenCopy("Snowdon Towers Sample Plumbing.rvt", "monitored.rvt");
        string missed = Many<Level>(doc).Single(l => !l.IsMonitoringLinkElement()).Name;
        Expect(doc, "monitored: one level missed in Autodesk's own model", both, "FAIL", 1, missed);
        doc.Close(false);
    }

    private void UnusedChecks()
    {
        const string rule = "'check':'unusedFamilies'";
        CheckResult Look(Document d) => new Scanner(d, Rule(rule)).Run()[0];
        ISet<ElementId> Listed(Document d) => d.GetUnusedElements(new HashSet<ElementId>());
        Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "unused.rvt");
        HashSet<ElementId> placed = new FilteredElementCollector(doc).WhereElementIsNotElementType().Select(e => e.GetTypeId()).ToHashSet();
        ISet<ElementId> listed = Listed(doc);
        CheckResult found = Look(doc);
        List<Element> elements = found.Issues.Select(i => doc.GetElement(new ElementId(i.ElementId))).ToList();
        List<Family> families = elements.OfType<Family>().ToList();
        Check("checks: unused: every family that Revit lists is found", found.Status == "FAIL" && families.Count >= 101 && listed.Select(doc.GetElement).OfType<Family>().All(f => families.Any(x => x.Id == f.Id)), $"{families.Count} families, {elements.Count} rows");
        Check("checks: unused: no type of a found family is placed", families.All(f => !f.GetFamilySymbolIds().Any(placed.Contains)));
        Check("checks: unused: every other row is a type that Revit lists", elements.All(e => e is Family || (e is ElementType && listed.Contains(e.Id))) && elements.Select(e => e.Id).Distinct().Count() == elements.Count);
        List<ElementType> missed = listed.Select(doc.GetElement).OfType<ElementType>().Where(t => !elements.Any(e => e.Id == t.Id) && !families.Any(f => f.GetFamilySymbolIds().Contains(t.Id))).ToList();
        Check("checks: unused: only spare types of used families are left out", elements.OfType<MullionType>().Any() && missed.All(t => t is FamilySymbol { Family.IsEditable: true } s && s.Family.GetFamilySymbolIds().Any(i => !listed.Contains(i))), $"{missed.Count} left out");
        List<FamilySymbol> spare = listed.Select(doc.GetElement).OfType<FamilySymbol>().Where(s => s.Family.IsEditable && s.Family.GetFamilySymbolIds().Any(placed.Contains)).ToList();
        Check("checks: unused: spare types of used families are not reported", spare.Count > 0 && !elements.Any(e => spare.Any(s => s.Id == e.Id || s.Family.Id == e.Id)), $"{spare.Count} spare");
        Check("checks: unused: says to check again, and changes nothing", found.Note.Contains("check again afterwards") && !doc.IsModified, found.Note);
        doc.Close(false);

        doc = Blank();
        int rounds = 0;
        for (CheckResult r = Look(doc); r.Count > 0 && rounds < 10; r = Look(doc), rounds++)
            Change(doc, () => doc.Delete(r.Issues.Select(i => new ElementId(i.ElementId)).ToList()));
        Expect(doc, "unused: nothing left after purging", rule, "PASS", 0);
        Check("checks: unused: purging was needed, and Revit's own list is empty too", rounds > 0 && !Listed(doc).Select(doc.GetElement).Any(e => e is Family or ElementType), $"{rounds} round(s)");
        WallType extra = null!;
        Change(doc, () => extra = (WallType)Many<WallType>(doc).First(t => t.Kind == WallKind.Basic).Duplicate("Extra wall"));
        Expect(doc, "unused: a wall type nobody uses", rule, "FAIL", 1, "Extra wall", "not used");
        doc.SaveAs(Path.Combine(_folder, "unused-source.rvt"), Overwrite());
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        string central = Path.Combine(_folder, "unused-central.rvt"), local = Path.Combine(_folder, "unused-local.rvt");
        SaveAsOptions save = Overwrite();
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        doc.SaveAs(central, save);
        Sync(doc);
        Change(doc, () => Wall.Create(doc, Line.CreateBound(XYZ.Zero, new XYZ(10, 0, 0)), extra.Id, First<Level>(doc).Id, 10, 0, false, false));
        Expect(doc, "unused: the same type in use", rule, "PASS", 0);
        doc.Close(false);
        doc = OpenLocal(central, "unused-local.rvt");
        found = Look(doc);
        Check("checks: unused: nothing reserved or changed in a local copy", found.Count == 1 && !doc.IsModified && OwnedCount(doc, found.Issues) == 0, $"{found.Count}, {OwnedCount(doc, found.Issues)} reserved");
        CloseQuietly(doc);
        doc = OpenClosed(local);
        Expect(doc, "unused: closed worksets", rule, "MANUAL", 0, note: "Open all worksets");
        CloseQuietly(doc);
    }

    private Document OpenClosed(string file)
    {
        var closed = new OpenOptions();
        closed.SetOpenWorksetsConfiguration(new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets));
        return _app.OpenDocumentFile(ModelPathUtils.ConvertUserVisiblePathToModelPath(file), closed);
    }

    private void TagChecks()
    {
        const string rule = "'check':'emptyElevationTags'";
        Document doc = OpenCopy("Snowdon Towers Sample HVAC.rvt", "tags.rvt");
        Expect(doc, "tags: empty tags in Autodesk's own model", rule, "FAIL", 10, detail: "no elevation view");
        Check("checks: tags: nothing changed", !doc.IsModified);
        doc.Close(false);

        doc = OpenCopy("Snowdon Towers Sample Architectural.rvt", "tags.rvt");
        Expect(doc, "tags: tags with views and tags that only refer to one", rule, "PASS", 0);
        View plan = First<View>(doc, v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        ElementId type = Many<ElevationMarker>(doc).First(m => m.MaximumViewCount == 4).GetTypeId();
        ElevationMarker Tag(double x) => ElevationMarker.CreateElevationMarker(doc, type, new XYZ(x, 500, 0), 50);
        ElevationMarker Reference(double x, params ElementId[] views)
        {
            ElevationMarker m = ElevationMarker.CreateReferenceElevationMarker(doc, type, new XYZ(x, 500, 0), plan.Id);
            for (int i = 0; i < views.Length; i++) m.CreateReferenceElevation(doc, i, views[i]);
            return m;
        }
        ElementId kept = null!, going = null!;
        Change(doc, () => { kept = Tag(0).CreateElevation(doc, plan.Id, 0).Id; going = Tag(20).CreateElevation(doc, plan.Id, 0).Id; });
        Change(doc, () => { Reference(40, kept); Reference(60, going, kept); });
        Expect(doc, "tags: new tags in use", rule, "PASS", 0);
        Change(doc, () => { Tag(80); });
        Expect(doc, "tags: one empty tag", rule, "FAIL", 1, detail: "no elevation view");
        Change(doc, () => { Reference(100, going); doc.Delete(going); });
        CheckResult r = new Scanner(doc, Rule(rule)).Run()[0];
        Check("checks: tags: views deleted, and one of two references kept", r.Count == 3 && r.Issues.Count(i => i.Detail.Contains("refers to no view")) == 1, $"{r.Count}: {string.Join(" | ", r.Issues.Select(i => i.Detail))}");
        doc.Close(false);

        doc = Blank();
        Change(doc, () => ElevationMarker.CreateElevationMarker(doc, First<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.Elevation).Id, XYZ.Zero, 50));
        doc.SaveAs(Path.Combine(_folder, "tags-source.rvt"), Overwrite());
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        string central = Path.Combine(_folder, "tags-central.rvt");
        SaveAsOptions save = Overwrite();
        save.SetWorksharingOptions(new WorksharingSaveAsOptions { SaveAsCentral = true });
        doc.SaveAs(central, save);
        Sync(doc);
        doc.Close(false);
        doc = OpenLocal(central, "tags-local.rvt");
        r = new Scanner(doc, Rule(rule)).Run()[0];
        Check("checks: tags: nothing reserved in a local copy", r.Count == 1 && OwnedCount(doc, r.Issues) == 0 && !doc.IsModified, $"{r.Count}, {OwnedCount(doc, r.Issues)} reserved");
        CloseQuietly(doc);
        doc = OpenClosed(Path.Combine(_folder, "tags-local.rvt"));
        Expect(doc, "tags: the same when all worksets are closed", rule, "FAIL", 1);
        CloseQuietly(doc);
    }

    /// <summary>The largest sample model, made shared so that the workset check has work to do.</summary>
    private void SpeedOfNewChecks()
    {
        string largest = Directory.GetFiles(_samples, "*.rvt").OrderByDescending(f => new FileInfo(f).Length).First();
        Document doc = OpenCopy(Path.GetFileName(largest), "speed.rvt");
        doc.EnableWorksharing("Shared Levels and Grids", "Workset1");
        double all = 0;
        foreach (string rule in new[] { "'check':'copyMonitored','targets':['levels','grids']", "'check':'linkWorksets'", "'check':'unusedFamilies'", "'check':'emptyElevationTags'" })
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            CheckResult r = new Scanner(doc, Rule(rule)).Run()[0];
            all += timer.Elapsed.TotalSeconds;
            if (r.Requirement.Check == CheckKind.LinkWorksets) Check("checks: speed: there were links to check", r.Count > 0, $"{r.Count}");
            Log($"speed: {timer.Elapsed.TotalSeconds:0.00} s, {r.Status}, {r.Count} for {rule}");
        }
        Check("checks: speed: the four new checks take at most 10 s on the largest sample", all <= 10, $"{all:0.00} s, {Path.GetFileName(largest)}");
        doc.Close(false);
    }

    /// <summary>Design options cannot be made from code, so they are checked in the sample models that have them.</summary>
    private void Options(Document doc, string name)
    {
        List<DesignOption> options = Many<DesignOption>(doc).ToList();
        CheckResult open = new Scanner(doc, Rule("'check':'designOptions'")).Run()[0];
        Check($"samples: {name} design options", open.Issues.Count == options.Count && open.Status == (options.Count > 0 ? "FAIL" : "PASS"), $"{options.Count}");
        Check($"samples: {name} every design option names its set", new FilteredElementCollector(doc).WhereElementIsNotElementType().Where(e => e.DesignOption != null).All(e => Scanner.OptionSetOf(e) > 0));
        List<Element> walls = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType().ToList();
        List<Element> empty = walls.Where(w => w.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is { IsReadOnly: false } p && string.IsNullOrWhiteSpace(p.AsString())).ToList();
        int locked = walls.Count(w => w.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is not { IsReadOnly: false });
        CheckResult marks = new Scanner(doc, Rule("'check':'missingMarks','max':100000,'marks':[{'category':'OST_Walls','prefix':'W-'}]")).Run()[0];
        int named = marks.Issues.Count(i => i.Detail.Contains("In design option"));
        // A mark that only an element in a design option has must not be proposed. Undone afterwards.
        if (empty.FirstOrDefault(w => w.DesignOption != null && w.GroupId == ElementId.InvalidElementId) is { } inOption)
        {
            using var tx = new Transaction(doc, "Trial");
            tx.Start();
            inOption.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("W-002");
            List<string> proposed = new Scanner(doc, Rule("'check':'missingMarks','marks':[{'category':'OST_Walls','prefix':'W-'}]")).Run()[0].Issues.Select(i => i.Proposed).ToList();
            tx.RollBack();
            Check($"samples: {name} a mark used in an option is not proposed", proposed.Contains("W-001") && proposed.Contains("W-003") && !proposed.Contains("W-002"));
        }
        Check($"samples: {name} empty wall marks, options included", marks.Count == empty.Count && named == empty.Count(e => e.DesignOption != null) && marks.Status == (locked > 0 ? "MANUAL" : "PASS"),
            $"{marks.Count} of {walls.Count}, {named} in options, {locked} not judged");
    }

    // ---- Helpers ----

    private Document Blank() => _app.NewProjectDocument(UnitSystem.Metric);
    private static SaveAsOptions Overwrite() => new() { OverwriteExistingFile = true };
    private static IEnumerable<T> Many<T>(Document doc) where T : Element => new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>();
    private static T First<T>(Document doc, Func<T, bool>? which = null) where T : Element => Many<T>(doc).First(which ?? (_ => true));
    private static RuleSet Rule(string settings) => RuleSet.Parse($"{{ 'placeholderValues': [ 'TBC' ], 'requirements': [ {{ 'title': 't', {settings} }} ] }}".Replace('\'', '"'));

    private void Expect(Document doc, string name, string settings, string status, int count, string? element = null, string? detail = null, string? note = null, bool? english = null)
    {
        CheckResult r = new Scanner(doc, Rule(settings), english).Run()[0];
        bool ok = r.Status == status && r.Count == count && (element == null || r.Issues.Any(i => i.Element == element))
            && (detail == null || r.Issues.Count > 0 && r.Issues.All(i => i.Detail.Contains(detail))) && (note == null || r.Note.Contains(note));
        Check($"checks: {name}", ok, ok ? $"{r.Status}, {r.Count}" : $"wanted {status}, {count}; got {r.Status}, {r.Count}: {string.Join(" | ", r.Issues.Take(6).Select(i => $"{i.Category} {i.Element}: {i.Detail}"))} {r.Note}");
    }
}
#endif
