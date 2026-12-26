using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using SignoffBIM.Core;

namespace SignoffBIM.Revit;

/// <summary>Runs every requirement in a profile. Read-only: nothing here changes the model.</summary>
public sealed class Scanner
{
    // Views that normally carry a template when issued.
    private static readonly HashSet<ViewType> ModelViews = new()
    {
        ViewType.FloorPlan, ViewType.EngineeringPlan, ViewType.CeilingPlan, ViewType.AreaPlan,
        ViewType.Section, ViewType.Elevation, ViewType.Detail, ViewType.ThreeD
    };
    // Views that a client expects on a sheet or not at all.
    private static readonly HashSet<ViewType> SheetViews = new(ModelViews) { ViewType.DraftingView, ViewType.Rendering, ViewType.Walkthrough };

    private readonly Document _doc;
    private readonly RuleSet _profile;
    private readonly List<View> _allViews;
    private readonly HashSet<ElementId> _onSheet;
    private readonly bool _english;
    private readonly Dictionary<string, HashSet<string>> _proposedMarks = new();

    /// <param name="english">Whether Revit runs in English. Only the tests set it.</param>
    public Scanner(Document doc, RuleSet profile, bool? english = null)
    {
        _doc = doc;
        _profile = profile;
        _allViews = All<View>().ToList();
        _onSheet = All<Viewport>().Select(p => p.ViewId).ToHashSet();
        _english = english ?? doc.Application.Language is LanguageType.English_USA or LanguageType.English_GB;
    }

    public List<CheckResult> Run() => _profile.Requirements.Select(r =>
    {
        _notJudged.Clear();
        List<Issue> issues = Check(r).ToList();
        return new CheckResult { Requirement = r, Issues = issues, NotJudged = string.Join(" ", _notJudged), Caution = Caution(r, issues.Count) };
    }).ToList();

    /// <summary>What the check now running could not judge. Any entry stops it from passing.</summary>
    private readonly List<string> _notJudged = new();

    /// <summary>Every category name a rule file may use.</summary>
    public static IReadOnlySet<string> CategoryNames { get; } =
        Enum.GetNames<BuiltInCategory>().Where(n => n.StartsWith("OST_")).ToHashSet();

    /// <summary>A wrong but real category finds nothing and passes, so say when there was nothing to look at.</summary>
    private string Caution(Requirement r, int rows)
    {
        if (r.Check == CheckKind.UnusedFamilies && rows > 0) return "Purging can make more families unused, so check again afterwards.";
        if (r.Check == CheckKind.LinkWorksets && !Links().Any() && !OtherLinks().Any()) return "Nothing to check: no link is placed in this model.";
        if (r.Check == CheckKind.CopyMonitored && r.Targets.Distinct().Where(t => !Datums(t).Any()).ToList() is { Count: > 0 } none) return $"Nothing to check in {string.Join(", ", none)}: this model has none.";
        var empty = r.Marks.Select(m => m.Category).Concat(r.Parameters.Select(p => p.Category)).Distinct()
            .Where(c => !Collect(c).Any()).ToList();
        return empty.Count == 0 ? "" : $"Nothing to check in {string.Join(", ", empty)}: this model has no such elements.";
    }

    private IEnumerable<Issue> Check(Requirement r) => r.Check switch
    {
        CheckKind.Manual => Enumerable.Empty<Issue>(),
        CheckKind.Warnings => Warnings(r),
        CheckKind.DuplicateMarks => Marks(r, duplicates: true),
        CheckKind.MissingMarks => Marks(r, duplicates: false),
        CheckKind.ImportedCad => ImportedCad(),
        CheckKind.Pinned => Unpinned(r),
        CheckKind.ViewTemplates => MissingTemplates(),
        CheckKind.ViewsNotOnSheets => ViewsNotOnSheets(),
        CheckKind.UnusedViewTemplates => UnusedTemplates(),
        CheckKind.RequiredParameters => r.Parameters.SelectMany(EmptyParameters),
        CheckKind.DesignOptions => All<DesignOption>().Select(o => Row(o, "Design option still open. Accept the primary option.")),
        CheckKind.Groups => All<Group>().Select(g => Row(g, "Group has not been ungrouped")),
        CheckKind.Worksharing => _doc.IsWorkshared ? Enumerable.Empty<Issue>() : ModelRow("Worksharing is not enabled"),
        CheckKind.View3dNamed => HasView3d(r.Name) ? Enumerable.Empty<Issue>() : ModelRow($"There is no 3D view called '{r.Name}'"),
        CheckKind.CopyMonitored => NotMonitored(r),
        CheckKind.LinkWorksets => SharedLinkWorksets(),
        CheckKind.UnusedFamilies => UnusedFamilies(),
        CheckKind.EmptyElevationTags => All<ElevationMarker>().Where(m => !m.HasElevations()).Select(m => Row(m, m.IsReference
            ? "Elevation tag that refers to no view" : "Elevation tag with no elevation view")),
        _ => throw new InvalidOperationException($"Check '{r.Check}' has no code behind it.")
    };

    private IEnumerable<Issue> Warnings(Requirement r)
    {
        IList<FailureMessage> all = _doc.GetWarnings();
        // Rule files name warnings by their English text, so in another language none would match.
        if (r.Match.Count > 0 && all.Count > 0 && !_english) _notJudged.Add("Warning types can only be recognised in English Revit.");
        var matcher = new WarningMatcher(_profile, r);
        return all
            .Select(w => (Text: w.GetDescriptionText(), Ids: w.GetFailingElements().Concat(w.GetAdditionalElements()).Distinct().ToList()))
            .Where(w => matcher.Matches(w.Text))
            .GroupBy(w => w.Text)
            .OrderByDescending(g => g.Count())
            .SelectMany(g => g)
            .Select(w =>
            {
                List<Element> elements = w.Ids.Select(_doc.GetElement).Where(e => e != null).ToList();
                Element? first = elements.FirstOrDefault();
                return new Issue
                {
                    Category = first?.Category?.Name ?? "",
                    Element = w.Ids.Count > 1 ? $"{first?.Name} + {w.Ids.Count - 1} more" : first?.Name ?? "",
                    ElementId = first?.Id.Value ?? -1,
                    AllIds = w.Ids.Select(i => i.Value).ToList(),
                    Detail = elements.Any(IsInGroup) ? $"{w.Text} {GroupNote}" : w.Text, Group = w.Text
                };
            });
    }

    private IEnumerable<Issue> Marks(Requirement r, bool duplicates)
    {
        foreach (MarkRule rule in r.Marks)
        {
            List<Element> all = Collect(rule.Category).ToList();
            var elements = all.Where(e => e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is { IsReadOnly: false }).ToDictionary(e => e.Id.Value);
            if (elements.Count < all.Count)
                _notJudged.Add($"{all.Count - elements.Count} of {all.Count} elements in {rule.Category} have no Mark that can be edited, so they were not judged.");
            if (!_proposedMarks.TryGetValue(rule.Category, out HashSet<string>? proposed))
                // Marks that cannot be judged are still taken.
                _proposedMarks[rule.Category] = proposed = all.Select(MarkOf).Where(m => m.Trim().Length > 0).Select(m => m.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var items = elements.Values.Select(e => new MarkItem(e.Id.Value, MarkOf(e), IsInGroup(e), OptionSetOf(e), e.DesignOption?.Id.Value ?? 0));
            foreach (MarkProblem p in MarkPlanner.Plan(items, rule.Prefix, duplicates, !duplicates, proposed))
                yield return Row(elements[p.Id], p.IsDuplicate ? $"Mark '{p.Current}' is already used" : "Mark is empty",
                    FixKind.SetMark, p.Current, p.Proposed);
        }
    }

    internal static long OptionSetOf(Element e) => e.DesignOption?.get_Parameter(BuiltInParameter.OPTION_SET_ID)?.AsElementId().Value ?? 0;

    private IEnumerable<Issue> ImportedCad() =>
        All<ImportInstance>().Where(i => !i.IsLinked).Select(cad =>
        {
            string where = _doc.GetElement(cad.OwnerViewId) is View v ? $"in view '{v.Name}'" : "in all views (3D)";
            return new Issue
            {
                Category = "CAD", Element = cad.Category?.Name ?? "CAD import", ElementId = cad.Id.Value,
                Detail = $"Imported {where}. Delete it and use Link CAD.{(IsInGroup(cad) ? " " + GroupNote : "")}"
            };
        });

    private IEnumerable<Issue> Unpinned(Requirement r)
    {
        var found = new List<Element>();
        if (r.Targets.Contains("links")) { found.AddRange(Links()); NoteOtherLinks(); }
        if (r.Targets.Contains("levels")) found.AddRange(Datums("levels"));
        if (r.Targets.Contains("grids")) found.AddRange(Datums("grids"));
        return found.Where(e => !IsPinned(e)).Select(e => Row(e, "Not pinned, so it can be moved by accident", FixKind.Pin, "Not pinned", "Pinned"));
    }

    /// <summary>Revit and CAD links. A link inside another link can only be changed in its own model.</summary>
    private IEnumerable<Element> Links() =>
        All<RevitLinkInstance>().Where(i => !IsNested(i)).Concat<Element>(All<ImportInstance>().Where(i => i.IsLinked));

    /// <summary>Placed point clouds and coordination models. They are links too, but these checks were not made for them.</summary>
    private IEnumerable<Element> OtherLinks() => All<PointCloudInstance>()
        .Concat(new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_Coordination_Model).WhereElementIsNotElementType());

    private void NoteOtherLinks()
    {
        if (OtherLinks().Count() is > 0 and var n) _notJudged.Add($"{n} linked point cloud(s) or coordination model(s) were not judged. Check them by hand.");
    }

    private bool IsNested(Element e) => _doc.GetElement(e.GetTypeId()) is RevitLinkType { IsNestedLink: true };

    /// <summary>Levels or grids. The segments of a multi-segment grid belong together, so they count as one.</summary>
    private IEnumerable<Element> Datums(string target) => target == "levels" ? All<Level>()
        : All<Grid>().Where(g => MultiSegmentGrid.GetMultiSegementGridId(g) == ElementId.InvalidElementId).Concat<Element>(All<MultiSegmentGrid>());

    private IEnumerable<Issue> NotMonitored(Requirement r)
    {
        ILookup<bool, Element> found = r.Targets.Distinct().SelectMany(Datums).ToLookup(e => e is MultiSegmentGrid);
        // The model that the others copy from monitors nothing, and Revit does not say which model that is.
        bool copies = Datums("levels").Concat(Datums("grids")).Any(e => e.IsMonitoringLinkElement());
        if (!copies && found[false].Any())
            _notJudged.Add("No level or grid here monitors a linked model. That is right for the model the others copy from, and wrong for any other.");
        if (found[true].Any()) _notJudged.Add($"{found[true].Count()} multi-segment grid(s) were not judged, because Revit cannot copy/monitor them.");
        return found[false].Where(e => copies && !e.IsMonitoringLinkElement()).Select(e => Row(e, "Does not monitor a level or grid in a linked model"))
            .Concat(found[true].Select(e => Row(e, "Multi-segment grid: compare it with the linked model by hand", count: 0)));
    }

    private IEnumerable<Issue> SharedLinkWorksets()
    {
        NoteOtherLinks();
        List<Element> links = Links().ToList(), placed = links.Where(l => !l.ViewSpecific).ToList();
        if (placed.Count < links.Count)
            _notJudged.Add($"{links.Count - placed.Count} CAD link(s) are in one view only. Revit keeps them with that view, so they cannot have their own workset.");
        foreach (Element l in links.Except(placed)) yield return Row(l, "In one view only, so it cannot have its own workset", count: 0);
        if (placed.Count == 0) yield break;
        if (!_doc.IsWorkshared)
        {
            foreach (Issue i in ModelRow("Worksharing is not enabled, so no link has its own workset", placed.Count)) yield return i;
            yield break;
        }
        int alike = 0, unknown = 0;
        foreach (IGrouping<WorksetId, Element> onWorkset in placed.GroupBy(l => l.WorksetId))
        {
            string workset = _doc.GetWorksetTable().GetWorkset(onWorkset.Key).Name;
            ILookup<bool, Element> all = new FilteredElementCollector(_doc).WherePasses(new ElementWorksetFilter(onWorkset.Key)).WhereElementIsNotElementType()
                .Where(HasOwnWorkset).ToLookup(e => e.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM).IsReadOnly);
            // Revit fixes the workset of its helpers. It may also do so for anything that someone else has reserved, so those are not known.
            var reserved = new Lazy<List<Element>>(() => all[true].Where(e => WorksharingUtils.GetCheckoutStatus(_doc, e.Id) == CheckoutStatus.OwnedByOtherUser).ToList());
            foreach (IGrouping<ElementId, Element> copies in onWorkset.GroupBy(l => l.GetTypeId()))
            {
                // A group counts for what is in it, so a link that is grouped or arrayed does not share with its own group.
                bool IsOther(Element e) => e is Group g ? g.GetMemberIds().Select(_doc.GetElement).Any(m => m != null && HasOwnWorkset(m) && IsOther(m))
                    : e.GetTypeId() != copies.Key;
                List<Element> others = all[false].Where(IsOther).ToList();
                bool onlyCad = copies.First() is ImportInstance && others.All(e => e is ImportInstance { IsLinked: true });
                bool uncertain = (others.Count == 0 || onlyCad) && reserved.Value.Any(IsOther);
                if (others.Count == 0 && !uncertain) continue;
                foreach (Element link in copies)
                {
                    if (uncertain) unknown++;
                    else if (onlyCad) alike++;
                    yield return uncertain ? Row(link, $"Someone else has reserved elements on workset '{workset}', so its content is not certain", count: 0)
                        : onlyCad ? Row(link, $"Shares workset '{workset}' with other CAD links only", count: 0)
                        : Row(link, $"Shares workset '{workset}' with {others.Count} other element(s), such as {others[0].Category.Name}: {others[0].Name}");
                }
            }
        }
        if (unknown > 0) _notJudged.Add($"{unknown} link(s) are on a workset where someone else has reserved elements. Check again after they synchronize and release them.");
        if (alike > 0) _notJudged.Add($"{alike} CAD link(s) share a workset with other CAD links only. Decide whether they belong together.");
    }

    /// <summary>
    /// What Purge Unused in Revit lists, without materials and their assets. A loadable family counts once, and only when none
    /// of its types is used: offices keep spare types of the families they use.
    /// </summary>
    private IEnumerable<Issue> UnusedFamilies()
    {
        if (_doc.IsWorkshared && new FilteredWorksetCollector(_doc).OfKind(WorksetKind.UserWorkset).Any(w => !w.IsOpen))
        {
            _notJudged.Add("Some worksets are closed, so Revit cannot tell which families are used. Open all worksets and check again.");
            yield break;
        }
        ISet<ElementId> unused = _doc.GetUnusedElements(new HashSet<ElementId>());
        var ofFamilies = new HashSet<ElementId>();
        foreach (Family f in All<Family>())
        {
            ISet<ElementId> types = f.GetFamilySymbolIds();
            bool none = unused.Contains(f.Id) || (f.IsEditable && types.Count > 0 && types.All(unused.Contains));
            // The types of a family that is built into Revit, such as a mullion, are judged one by one below.
            if (none || f.IsEditable) ofFamilies.UnionWith(types);
            if (none) yield return Row(f, "No type of this family is used", category: f.FamilyCategory?.Name);
        }
        foreach (ElementType t in unused.Where(i => !ofFamilies.Contains(i)).Select(_doc.GetElement).OfType<ElementType>().OrderBy(t => t.FamilyName).ThenBy(t => t.Name))
            yield return Row(t, $"Type of {t.FamilyName} that is not used", category: t.Category?.Name ?? t.FamilyName);
    }

    /// <summary>
    /// Worksets also hold helpers that Revit makes itself. They have no category, or a fixed workset, apart from the few
    /// named here. Parts of a group, stair or curtain wall also have a fixed workset: they follow their parent, which counts.
    /// </summary>
    private bool HasOwnWorkset(Element e) =>
        e.Category is { } c && c.BuiltInCategory != BuiltInCategory.OST_PreviewLegendComponents
        && e is not (GraphicsStyle or ProjectLocation or BaseArray or Dimension or Zone { IsDefaultZone: true }) && !IsNested(e)
        && e.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM) != null;

    /// <summary>Revit calls everything in a group pinned, but it moves with the group. So the outermost group decides.</summary>
    private bool IsPinned(Element e)
    {
        while (IsInGroup(e)) e = _doc.GetElement(e.GroupId);
        return e.Pinned;
    }

    private IEnumerable<Issue> ViewsNotOnSheets() =>
        CheckedViews(SheetViews)
            .Where(v => !_onSheet.Contains(v.Id) && !HasPlacedDependent(v))
            .Select(v => Row(v, "Not on a sheet. Place it, delete it, or rename it as a working view.", category: v.ViewType.ToString()));

    /// <summary>A parent view split over several sheets is used, although it is on no sheet itself.</summary>
    private bool HasPlacedDependent(View v) => v.GetDependentViewIds().Any(_onSheet.Contains);

    private IEnumerable<Issue> MissingTemplates()
    {
        List<View> issued = CheckedViews(ModelViews).Where(v => _onSheet.Contains(v.Id)).ToList();

        // Suggest whichever template the project already uses most for that type of view.
        Dictionary<ViewType, ElementId> usual = issued
            .Where(v => v.ViewTemplateId != ElementId.InvalidElementId)
            .GroupBy(v => v.ViewType)
            .ToDictionary(g => g.Key, g => g.GroupBy(v => v.ViewTemplateId).OrderByDescending(t => t.Count()).First().Key);

        foreach (View v in issued.Where(v => v.ViewTemplateId == ElementId.InvalidElementId))
        {
            bool canFix = usual.TryGetValue(v.ViewType, out ElementId? template) && v.IsValidViewTemplate(template);
            yield return Row(v, "On a sheet with no view template", canFix ? FixKind.ApplyViewTemplate : FixKind.None,
                "None", canFix ? _doc.GetElement(template!).Name : "", canFix ? template!.Value : -1, v.ViewType.ToString());
        }
    }

    private IEnumerable<Issue> UnusedTemplates()
    {
        HashSet<ElementId> used = _allViews.Where(v => !v.IsTemplate).Select(v => v.ViewTemplateId).ToHashSet();
        HashSet<ElementId> defaults = All<ViewFamilyType>().Select(t => t.DefaultTemplateId).ToHashSet();
        ILookup<bool, View> unused = _allViews.Where(v => v.IsTemplate && !used.Contains(v.Id)).ToLookup(v => defaults.Contains(v.Id));
        if (unused[true].Any())
            _notJudged.Add($"{unused[true].Count()} template(s) are used only as a default for new views. Decide whether to keep them.");
        // No ElementId: a template cannot be opened or zoomed to.
        return unused[false].Select(v => new Issue { Category = "View template", Element = v.Name, Detail = "No view uses this template" })
            .Concat(unused[true].Select(v => new Issue { Category = "View template", Element = v.Name, Count = 0, Detail = "Only a default for new views. Decide whether to keep it." }));
    }

    private IEnumerable<Issue> EmptyParameters(ParameterRule rule)
    {
        List<Element> elements = Collect(rule.Category).ToList();
        foreach (string name in rule.Names)
        {
            var notFound = new List<Element>();
            foreach (Element e in elements)
            {
                // Several parameters can share a name, and Revit does not say which one a client means, so all must be filled.
                IList<Parameter> found = e.GetParameters(name);
                if (found.Count == 0) found = _doc.GetElement(e.GetTypeId())?.GetParameters(name) ?? found;
                if (found.Count == 0) { notFound.Add(e); continue; }
                Parameter? blank = found.FirstOrDefault(IsBlank);
                if (blank == null) continue;
                string shown = blank.AsString() ?? "", which = found.Count > 1 ? $"One of {found.Count} parameters called '{name}'" : $"'{name}'";
                yield return Row(e, shown.Trim().Length > 0 ? $"{which} still has placeholder text '{shown}'" : $"{which} is empty", current: shown);
            }
            if (notFound.Count == 0) continue;
            if (!_english)
            {
                _notJudged.Add($"'{name}' was not found on {notFound.Count} element(s). Revit translates its own parameter names, so this can only be judged in English Revit.");
                continue;
            }
            // A limit on findings must not hide a parameter that does not exist at all.
            if (notFound.Count == elements.Count) _notJudged.Add($"No element in {rule.Category} has a parameter called '{name}'. Check the spelling, or load the parameter.");
            // One row, not hundreds: this usually means a missing shared parameter or a typo in the profile.
            List<string> options = notFound.Where(e => e.DesignOption != null).Select(e => $"'{e.DesignOption.Name}'").Distinct().ToList();
            yield return new Issue
            {
                Category = rule.Category, Element = $"{notFound.Count} element(s)", Count = notFound.Count,
                Detail = $"No parameter called '{name}'" + (options.Count > 0 ? $". Some are in design option {string.Join(", ", options)}" : ""),
                ElementId = notFound[0].Id.Value, AllIds = notFound.Select(e => e.Id.Value).ToList()
            };
        }
    }

    private bool IsBlank(Parameter p) => p.StorageType switch
    {
        StorageType.String => _profile.IsBlank(p.AsString()),
        StorageType.ElementId => p.AsElementId() == ElementId.InvalidElementId,
        _ => !p.HasValue
    };

    private bool HasView3d(string name) =>
        _allViews.Any(v => v is View3D && !v.IsTemplate && v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private IEnumerable<View> CheckedViews(HashSet<ViewType> types) =>
        _allViews.Where(v => !v.IsTemplate && !_profile.IsIgnoredView(v.Name) && types.Contains(v.ViewType));

    private IEnumerable<T> All<T>() where T : Element =>
        new FilteredElementCollector(_doc).OfClass(typeof(T)).Cast<T>();

    private IEnumerable<Element> Collect(string category)
    {
        if (!Enum.TryParse(category, out BuiltInCategory bic))
            throw new InvalidOperationException($"Profile '{_profile.Name}': '{category}' is not a Revit category name.");
        return new FilteredElementCollector(_doc).OfCategory(bic).WhereElementIsNotElementType()
            // Neither is ever issued: a placeholder is only a line in the sheet list, a template only settings.
            .Where(e => e is not (ViewSheet { IsPlaceholder: true } or View { IsTemplate: true }));
    }

    private static Issue Row(Element e, string detail, FixKind fix = FixKind.None, string current = "", string proposed = "",
        long proposedId = -1, string? category = null, int count = 1)
    {
        bool locked = IsInGroup(e);
        if (e.DesignOption is { } option) detail += $". In design option '{option.Name}'";
        return new Issue
        {
            Category = category ?? e.Category?.Name ?? "", Count = count,
            Element = e is ViewSheet s ? $"{s.SheetNumber} - {s.Name}" : e.Name,
            ElementId = e.Id.Value, UniqueId = e.UniqueId, Current = current, ProposedId = proposedId,
            Detail = locked ? $"{detail}. {GroupNote}" : detail,
            Fix = locked ? FixKind.None : fix,
            Proposed = locked ? "" : proposed
        };
    }

    private const string GroupNote = "Inside a group: edit the group to change it.";

    public static bool IsInGroup(Element e) => e.GroupId != ElementId.InvalidElementId;

    /// <param name="count">How many elements the row stands for, so that a rule's limit cannot hide them.</param>
    private static IEnumerable<Issue> ModelRow(string detail, int count = 1)
    {
        yield return new Issue { Category = "Model", Element = "Whole model", Detail = detail, Count = count };
    }

    public static string MarkOf(Element e) =>
        e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
}
