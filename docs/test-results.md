# Test results: SignoffBIM 0.4.0

Run on 27 December 2026 in Revit 2025.4 (English), on temporary copies of the sample models Autodesk supplies and on small models made by the tests. You can [run the same tests](../README.md#test-inside-revit).

| Area | What was tested | Result |
|---|---|---|
| Checks | Every check that SignoffBIM can make, on a model with a known problem and, where possible, one without | Each found the known problem, and nothing where there was none |
| Not judged | Marks that cannot be edited, a parameter that does not exist, templates used only as a default, unused families while worksets are closed, multi-segment grids, CAD links in one view | Shown as MANUAL with the reason, never PASS |
| Links on worksets | Links alone, copies of one link, two different links, links beside a wall, a grid or CAD, grouped links, nested links, all worksets closed | Only links that share with something else were reported |
| Copy/monitor | Autodesk's HVAC and Plumbing models, levels and grids added by hand, a model that monitors nothing | The one level missed in the Plumbing model and those added by hand were reported. Nothing monitored gave MANUAL |
| Unused families | Compared with Revit's own list. A small model purged until nothing was left | Every family on Revit's list was found. PASS only when Revit's list had no families or types left |
| Elevation tags | Empty tags, tags with views, tags that only refer to a view, and tags whose views were deleted | Only empty tags were reported |
| Speed of the four new checks | The largest sample model | 1.1 seconds together |
| Groups | Findings inside groups, mixed with others that can be fixed | The others fixed. Those in groups reported, not offered a fix, and unchanged |
| Changed after the check | Elements that were changed, deleted or grouped, and marks that were taken, between checking and fixing | Each skipped with its reason, the rest fixed |
| Two models | Fixes confirmed for one model while a check of its copy was waiting | Neither model changed, and a message said why |
| Shared model | 93 fixes in a fresh local copy, then synchronize | Checking reserved nothing. All fixed and still there afterwards |
| Shared model, out of date | One element changed and one deleted in the central model | Both skipped with the reason, the rest fixed |
| Shared model, detached | Fixing before and after saving the detached copy, with and without worksets | All fixed |
| Many findings | 5,000 added columns, 5,095 findings | Checked in 0.6 seconds, fixed together in about 6 seconds |
| Panel in Revit | The panel on the Add-Ins tab, its buttons, Help and Rule Files with no model open, icons in both themes | All worked |
| Look | Both themes, changing the theme while the window is open, the smallest window size, ticking and the count of fixes, a list of 5,000 findings | Results and ticks were kept, every column fitted, and the count was right |
| Window | Check, list of changes, cancel, apply, skipped fixes, one Undo, a rule file that breaks or disappears, a list of 5,000 changes, closing while Revit is busy | All worked as the README describes |
| Sample models | 12 models (English, German and Japanese), each with 3 rule files | All checks finished. No model changed |
| Installer | Installing over 0.3.0 and over SubmitCheck 0.1.2, installing an older version over it, removing | Replaced the older version, with one entry in Windows that shows the icon. The older version was refused. Nothing left in Revit's add-ins folder after removal, and the user's own rule file was kept |

## From an older version
- **Two users:** in 0.1.1, one user held 2 elements while another applied 6 fixes. The 2 were skipped as "in use by" that user, and the other 4 were fixed. This was on one computer, with two user names in turn. It was not repeated since, and other parts of applying fixes have changed.

## Not tested
- A real project, cloud models, or a central model that cannot be reached.
- Two people working at the same moment on two computers.
- Revit 2025.5, or Revit in another language. Another language was only simulated.
- Links beside elements that another user has reserved. SignoffBIM is written to show MANUAL, but this needs two user names.
- Levels and grids that monitor only their own model, linked point clouds and coordination models, because the tests cannot make them.
- Walkthrough views, because the tests cannot make one.
- Windows high contrast mode, or a screen reader.
- Clicking through all the installer screens. Only the first one was looked at. Installing, updating and removing were tested without them.

The findings in the sample models were not each checked by hand. The sample test shows that checking finishes and changes nothing, not that every finding is right.
