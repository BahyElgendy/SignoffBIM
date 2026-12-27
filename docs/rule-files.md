# Write a rule file

A rule file is a text file that lists what a client asks for. SignoffBIM reads it and marks each line PASS, FAIL or MANUAL. You do not need to program.

## Make one
1. In the SignoffBIM window choose **Rules > New rules...** and name the file after the client. It opens in Notepad with examples to change.
2. Keep one line per requirement from the client's document. Copy the examples below.
3. Save, then choose **Check again**.

To change a supplied file instead, pick it and choose **Rules > Edit rules**. That makes your own copy.

Your files are in `%APPDATA%\SignoffBIM\Rules`. To give one to a colleague, send them the file to put in the same folder on their computer.

## A complete file
```json
{
  // Lines that start with // are notes for people.
  "name": "Example client, stage 3",
  "source": "Unofficial summary of: Example BIM Standard v2, 2026",
  "placeholderValues": [ "Author", "Checker", "TBC", "-" ],
  "ignoreViewPrefixes": [ "WIP", "{3D" ],
  "requirements": [
    { "title": "Fewer than 100 warnings", "clause": "4.1", "check": "warnings", "max": 99 },
    { "title": "Links are pinned", "clause": "4.2", "check": "pinned", "targets": [ "links" ] },
    { "title": "Origin agreed with the surveyor", "clause": "4.3", "check": "manual" }
  ]
}
```

| Setting at the top | Meaning |
|---|---|
| `name` | Shown in the report |
| `source` | The document, version and date the rules come from |
| `placeholderValues` | Text that counts as empty in `requiredParameters`, such as "TBC". Not used for marks |
| `ignoreViewPrefixes` | Views whose names start with these are left out of the view checks |
| `requirements` | The list of requirements |

## Settings for every requirement
| Setting | Meaning |
|---|---|
| `title` | Needed. What the client asks for, in a few words |
| `check` | Needed. One of the checks below |
| `clause` | The section of the client's document |
| `note` | A remark shown with the result |
| `partlyChecked` | `true` if SignoffBIM covers only part of what the client asks. It then shows FAIL when it finds more than `max`, and MANUAL otherwise, never PASS. It needs a `note` that says what is not checked. Not for `manual` |
| `max` | How many findings are still acceptable. 0 if left out. "Below 100" is `99`. Not for `manual`, `worksharing` or `view3dNamed` |

```json
{ "title": "All unused views removed", "check": "viewsNotOnSheets", "partlyChecked": true, "note": "Schedules and legends are not checked." }
```

SignoffBIM also shows MANUAL, with the reason, when it could not judge everything a check covers.

## Checks
Checks marked **Fix** can also correct what they find.

### `manual`
SignoffBIM cannot check it, so a person must. Use this whenever you are unsure: a false PASS is worse than a manual step.
```json
{ "title": "Survey point agreed with the surveyor", "check": "manual" }
```

### `warnings`
Counts Revit's warnings. Add `match` to count only some of them.
```json
{ "title": "Fewer than 100 warnings", "check": "warnings", "max": 99 }
```
```json
{ "title": "No room or overlapping wall warnings", "check": "warnings", "match": [ "\\brooms?\\b", "walls overlap" ] }
```
`match` looks for these words in Revit's English warning text. Capitals do not matter. Plain words are enough for most cases. For more, use [.NET regular expressions](https://learn.microsoft.com/dotnet/standard/base-types/regular-expression-language-quick-reference) and write every backslash twice. In other Revit languages a requirement with `match` becomes MANUAL when the model has warnings. If the patterns of one requirement take longer than 5 seconds together, or 1 second for one warning, the check stops and names the line of the slowest.

### `duplicateMarks` (Fix)
Finds elements in one category that share a Mark. The fix numbers them with your prefix.
```json
{ "title": "No duplicate column marks", "check": "duplicateMarks", "marks": [ { "category": "OST_StructuralColumns", "prefix": "C-" } ] }
```
Elements in different options of one design option set may share a Mark, because only one of them is kept. Some categories, such as sheets, have no Mark. The result is then MANUAL.

Many offices give identical members the same Mark on purpose. Leave this check out if yours does.

### `missingMarks` (Fix)
Finds elements with an empty Mark. The fix numbers them with your prefix.
```json
{ "title": "Every foundation has a mark", "check": "missingMarks", "marks": [ { "category": "OST_StructuralFoundation", "prefix": "F-" } ] }
```

### `requiredParameters`
Finds parameters that are empty or still hold a placeholder. Write each name exactly as in Revit's Properties, including capitals. Type parameters work too. An element without the parameter counts as one finding. A type parameter is read only when the element itself has no parameter with that name. If one element has several parameters with this name, all of them must be filled in. Placeholder sheets and view templates are left out. Revit translates its own parameter names, so in another language a name that is not found gives MANUAL.
```json
{ "title": "Sheets have Drawn By and Checked By", "check": "requiredParameters", "parameters": [ { "category": "OST_Sheets", "names": [ "Drawn By", "Checked By" ] } ] }
```

### `pinned` (Fix)
Finds unpinned `links` (Revit and CAD), `levels` or `grids`. Linked point clouds and coordination models are not judged and give MANUAL. Links inside other links are left out, because they can only be pinned in their own model. What is inside a group counts as pinned when the group is.
```json
{ "title": "Levels and grids are pinned", "check": "pinned", "targets": [ "levels", "grids" ] }
```

### `importedCad`
Finds CAD that was imported instead of linked. CAD inside families is not checked.
```json
{ "title": "CAD is linked, not imported", "check": "importedCad" }
```

### `viewTemplates` (Fix)
Finds plans, sections, elevations, details and 3D views on sheets that have no view template. The fix applies the template that views of that type on sheets use most, if there is one.
```json
{ "title": "Views on sheets have a template", "check": "viewTemplates" }
```

### `viewsNotOnSheets`
Finds plans, sections, elevations, details, 3D views, drafting views, renderings and walkthroughs that are not on a sheet. A parent view counts as placed when one of its dependent views is. Schedules and legends are not checked.
```json
{ "title": "No leftover views", "check": "viewsNotOnSheets" }
```

### `unusedViewTemplates`
Finds view templates that no view uses. A template that is only a default for new views is listed too, but gives MANUAL, because you may want to keep it.
```json
{ "title": "Unused view templates purged", "check": "unusedViewTemplates" }
```

### `designOptions`
Finds design options that are still open.
```json
{ "title": "All design options accepted", "check": "designOptions" }
```

### `groups`
Finds every group in the model.
```json
{ "title": "All groups ungrouped", "check": "groups" }
```

### `worksharing`
Passes if worksharing is on.
```json
{ "title": "Worksharing is enabled", "check": "worksharing" }
```

### `view3dNamed`
Passes if a 3D view with this name exists. Capitals do not matter.
```json
{ "title": "A 3D view called Navis exists", "check": "view3dNamed", "name": "Navis" }
```

### `copyMonitored`
Finds `levels` or `grids` that do not monitor a linked model, when others in the model do.
```json
{ "title": "Levels and grids are copy/monitored", "check": "copyMonitored", "targets": [ "levels", "grids" ] }
```
If none of them monitors a link, the result is MANUAL: that is right for the model the others copy from, and wrong for any other. Multi-segment grids are listed but not judged, because Revit cannot copy/monitor them. The check does not say whether a level still matches the linked one. For that, use Coordination Review in Revit.

### `linkWorksets`
Finds Revit and CAD links that share their workset with something else. Copies of the same link may share one.
```json
{ "title": "Each link is on its own workset", "check": "linkWorksets" }
```
If worksharing is off, every placed link counts as a finding. CAD links that share a workset only with other CAD links are listed, and give MANUAL, because some clients allow this for similar links. So do CAD links in one view only, which cannot have their own workset, and linked point clouds and coordination models. The check looks at the workset of the placed link, not of its type.

### `unusedFamilies`
Finds loadable families with no type in use, and unused types of system families such as walls and dimensions. It uses Revit's own Purge Unused list.
```json
{ "title": "Unused families are purged", "check": "unusedFamilies" }
```
Unused types of a loadable family that is in use are not reported, and neither are materials. Purging can make more families unused, so check again afterwards. If a workset is closed, the result is MANUAL, because Revit cannot tell what that workset uses.

### `emptyElevationTags`
Finds elevation tags that hold no elevation view and do not refer to another view.
```json
{ "title": "Empty elevation tags are removed", "check": "emptyElevationTags" }
```
Such a tag is left behind when its views are deleted. A tag whose views are on no sheet is not empty. Use `viewsNotOnSheets` to find those views.

## Category names
`marks` and `parameters` need Revit's internal category names. They are the same in every language.

| In Revit | In the file |
|---|---|
| Structural Columns | `OST_StructuralColumns` |
| Columns (architectural) | `OST_Columns` |
| Structural Framing | `OST_StructuralFraming` |
| Structural Foundations | `OST_StructuralFoundation` |
| Walls, Floors, Roofs, Ceilings | `OST_Walls`, `OST_Floors`, `OST_Roofs`, `OST_Ceilings` |
| Doors, Windows, Rooms | `OST_Doors`, `OST_Windows`, `OST_Rooms` |
| Sheets | `OST_Sheets` |
| Mechanical, Electrical Equipment | `OST_MechanicalEquipment`, `OST_ElectricalEquipment` |
| Generic Models | `OST_GenericModel` |

Autodesk's Revit API documentation lists the rest under "BuiltInCategory".

If the model has nothing in a category, the requirement can pass with the note "Nothing to check". Make sure you did not pick a similar category by mistake.

## If the file has a mistake
SignoffBIM checks nothing and lists the first 10 mistakes by line, then how many remain. For example:

> Line 7: there is no check called "importCad". Did you mean "importedCad"?

Notepad shows the line number at the bottom of its window. The usual causes are a missing comma between two requirements, a missing quote, and a single backslash.

## Before you rely on it
Test the file on a model where you already know the answers. Make one requirement fail on purpose and see that SignoffBIM finds it.

## Share it
If the client's document is public, you can [offer the file to the project](../../../issues/new?template=rule-file.yml). Write the requirements in your own words, and never share a confidential standard or a file that names a private project.
