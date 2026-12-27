# Changes

## 0.4.0 beta (27 December 2026)
SignoffBIM has a new look and a new place in Revit. The checks, fixes and rule files work as in 0.3.0.

**In Revit**
- **Check Model** is now in the SignoffBIM panel on the **Add-Ins** tab. SignoffBIM no longer has a tab of its own.
- The arrow below it opens your **Rule Files** folder, **Help**, and **About SignoffBIM**. Help is installed with SignoffBIM and works without the internet. F1 on a SignoffBIM button opens it too.

**Window**
- The overall result comes first: **Not ready**, **To confirm** or **Passed**. It is green only when every requirement was judged and passed.
- What failed is listed first, then what a person must confirm. The Excel report keeps the order of the rule file.
- **Review fixes...** replaces **Apply ticked fixes...** and shows how many fixes are ticked in all requirements. **Clear** unticks them all. You still see every change before it is made.
- One box ticks or unticks all findings shown.
- **Edit rules** and **New rules...** are now under **Rules**.
- Follows Revit's light or dark theme.
- Everything can be done with the keyboard. The space bar ticks a finding and Enter zooms to it.

**Installer**
- Shows the SignoffBIM icon, also in the list of installed apps in Windows.

## 0.3.0 beta (27 December 2026)
SubmitCheck is now called **SignoffBIM**. The checks, fixes and rule files work as in 0.2.0.

- The installer replaces an installed SubmitCheck.
- Your own rule files are now read from `%APPDATA%\SignoffBIM\Rules`. If you have some in `%APPDATA%\SubmitCheck\Rules`, copy them there. They are not moved or deleted.
- The entries below use the new name for the earlier versions too.

## 0.2.0 beta (27 December 2026)
Four requirements that had to be checked by hand now have an automatic check.

**New checks**
- **Links on their own workset** (`linkWorksets`): finds Revit and CAD links that share a workset with something else.
- **Copy/monitored levels and grids** (`copyMonitored`): finds levels and grids that monitor nothing in a linked model, when others do.
- **Unused families** (`unusedFamilies`): finds what Purge Unused in Revit lists, but not materials, or spare types of loadable families that are in use.
- **Empty elevation tags** (`emptyElevationTags`): finds tags with no elevation view and no reference to another view.

What a check cannot judge gives MANUAL with the reason, for example unused families while a workset is closed. The [rule file guide](docs/rule-files.md) explains each check.

**Supplied rules**
- OC San Appendix E uses the first two checks, and UMass Chan final submission the other two.

**If you use your own copy of a supplied rule file**, updating does not change it. In your copy, replace the `manual` lines with the same titles by these:

OC San:
```json
{ "title": "Each link is on its own workset", "clause": "Table E.1", "check": "linkWorksets" },
{ "title": "Levels and grids are copy/monitored", "clause": "Table E.1", "check": "copyMonitored", "targets": [ "levels", "grids" ] },
```
UMass Chan:
```json
{ "title": "Unused families purged", "clause": "4.3", "check": "unusedFamilies" },
{ "title": "Empty elevation tags purged", "clause": "4.3", "check": "emptyElevationTags" },
```

**Changed checks**
- **Pinned links** (`pinned`): linked point clouds and coordination models were ignored without saying so, so the result could be PASS. They now give MANUAL.

**Window**
- Zooming to a family or type says that it has no place in the model.

## 0.1.3 beta (26 December 2026)
Corrects results. Please update: 0.1.2 could show PASS for the cases below. If you relied on one of them, check that model again.

**Checks that could wrongly pass in 0.1.2**
- **Required parameters:** however many elements lacked a parameter, they counted as one finding, so a rule with a `max` could pass. Elements in design options other than the main one were skipped. A placeholder with a space around it was not recognised. When two parameters had the same name, only one was read.
- **Marks:** elements in design options other than the main one were skipped. Elements whose Mark cannot be edited were left out without saying so.
- **Views not on sheets:** unplaced dependent views, renderings and walkthroughs were not reported.
- **Unused view templates:** a template used only as a default for new views was not mentioned.
- **Pinned:** a link, level or grid inside a group that is not pinned counted as pinned.
- **Warnings:** on computers with Turkish or similar regional settings, a rule with `match` could miss warnings that contain the letter I.
- **UMass Chan rules:** duplicate values other than Mark and Type Mark, such as room numbers, were not reported.
- **OC San and UMass Chan rules:** four requirements about views and imported CAD that SignoffBIM checks only in part could pass. They now show FAIL or MANUAL.

**If you use your own copy of a supplied rule file**, updating does not change it. Compare it with the [new supplied files](src/rules) and copy the corrections. Or, if you do not need your own edits, delete your copy in `%APPDATA%\SignoffBIM\Rules`.

**Checks that could wrongly fail in 0.1.2**
- Grids made of several segments and links inside other links were reported as not pinned, although Revit does not let you pin them there.
- Parent views that are not on a sheet were reported as missing a view template.
- Placeholder sheets and view templates were checked for required parameters.
- In Revit in other languages, parameters with translated names were reported as missing.

**Marks set by 0.1.2**
A new mark could repeat one that an element in another design option, or one whose Mark cannot be edited, already had. If you used **Apply ticked fixes...** for marks, check that model for duplicate marks again.

**Fixes**
- Every ticked change is listed before fixing, and every skipped fix is listed with its reason.
- Before each fix, SignoffBIM makes sure it is still the same element, not only the same element id.
- A mark that was used since the check is not given out again.
- A change made, undone and made again appears once in the fix log.
- Fixes chosen for one model can no longer reach another model that was checked in the meantime.
- Closing the window cancels fixes that are still waiting for Revit.

**Window and report**
- Old results disappear when the rule file or model cannot be checked.
- The report names the SignoffBIM version and the rule file, writes dates the same way on every computer, and shortens text that is too long for Excel.
- A failed export leaves the existing report unchanged.

**Rule files**
- New setting `partlyChecked`.
- Rule files made for 0.1.2 still work, unless a `prefix` starts with a space, which could hide duplicates. That is now listed as a mistake.
- Two titles in the example office standard now say exactly what is checked.

## 0.1.2 beta (26 December 2026)
First public beta, for Revit 2025.

- Checks a model against a rule file and marks each requirement PASS, FAIL or MANUAL.
- Fixes marks, pins and view templates after a preview, with one Undo.
- Exports results and a fix log to Excel.
- Skips elements that cannot be edited in shared models, with the reason, and fixes the rest.
- Reports elements inside groups but never changes them.
- Starts a rule file for a new client, and lists every mistake in a rule file by line.
