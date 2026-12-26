#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SignoffBIM.Revit;

/// <summary>Plants known errors so the demo always has something to find. Refuses to touch non-demo files.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class DemoErrorsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        Document doc = data.Application.ActiveUIDocument.Document;
        if (!Path.GetFileName(doc.PathName).Contains("DEMO", StringComparison.OrdinalIgnoreCase))
        {
            TaskDialog.Show("Plant demo errors", "This only runs on a demo copy.\n\nUse Save As and put DEMO in the file name first.");
            return Result.Cancelled;
        }

        var done = new List<string>();
        using (var tx = new Transaction(doc, "Plant demo errors"))
        {
            tx.Start();

            List<Element> columns = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType()
                .Where(e => e.GroupId == ElementId.InvalidElementId
                            && e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is { IsReadOnly: false })
                .OrderBy(e => e.Id.Value).Take(5).ToList();
            for (int i = 0; i < columns.Count; i++)
                columns[i].get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set(i < 3 ? "C-DEMO" : "");
            done.Add($"{Math.Min(3, columns.Count)} columns given the same mark, {Math.Max(0, columns.Count - 3)} marks cleared");

            HashSet<ElementId> placed = new FilteredElementCollector(doc).OfClass(typeof(Viewport))
                .Cast<Viewport>().Select(v => v.ViewId).ToHashSet();
            // Take from a type that has at least two, so the checker can still learn the usual template.
            View? view = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && placed.Contains(v.Id) && v.ViewTemplateId != ElementId.InvalidElementId)
                .Where(v => v.ViewType is ViewType.EngineeringPlan or ViewType.FloorPlan or ViewType.Section)
                .GroupBy(v => v.ViewType).Where(g => g.Count() > 1).SelectMany(g => g).FirstOrDefault();
            if (view != null)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
                done.Add($"template removed from '{view.Name}'");
            }

            ViewFamilyType? drafting = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>().FirstOrDefault(t => t.ViewFamily == ViewFamily.Drafting);
            if (drafting != null)
            {
                ViewDrafting sketch = ViewDrafting.Create(doc, drafting.Id);
                sketch.Name = $"Old detail - delete me {DateTime.Now:HHmmss}";
                done.Add($"unplaced view '{sketch.Name}' added");
                done.Add(ImportCad(doc, sketch) ? "CAD file imported into that view" : "CAD import did not work: use Insert > Import CAD by hand");
            }

            Grid? grid = new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>().FirstOrDefault(g => g.Pinned);
            if (grid != null)
            {
                grid.Pinned = false;
                done.Add($"grid {grid.Name} unpinned");
            }

            if (tx.Commit() != TransactionStatus.Committed)
            {
                message = "Revit rolled the demo errors back.";
                return Result.Failed;
            }
        }
        TaskDialog.Show("Plant demo errors", "Planted:\n- " + string.Join("\n- ", done));
        return Result.Succeeded;
    }

    private static bool ImportCad(Document doc, View view)
    {
        string path = Path.Combine(Path.GetTempPath(), "Consultant background.dxf");
        try
        {
            string Line(int x1, int y1, int x2, int y2) =>
                $"0\nLINE\n8\nA-WALL\n10\n{x1}\n20\n{y1}\n30\n0\n11\n{x2}\n21\n{y2}\n31\n0\n";
            File.WriteAllText(path, "0\nSECTION\n2\nENTITIES\n" + Line(0, 0, 6000, 0) + Line(6000, 0, 6000, 4000)
                + Line(6000, 4000, 0, 4000) + Line(0, 4000, 0, 0) + "0\nENDSEC\n0\nEOF\n");
            var options = new DWGImportOptions { ThisViewOnly = true, Unit = ImportUnit.Millimeter };
            return doc.Import(path, options, view, out ElementId id) && id != ElementId.InvalidElementId;
        }
        catch (Exception) { return false; }
    }
}
#endif
