# SignoffBIM for Autodesk Revit

Checks a Revit model against a client's BIM requirements before you submit it. Each requirement is marked PASS, FAIL or MANUAL (needs a person). PASS appears only when SignoffBIM could judge everything the requirement covers.

**Status: 0.4.0 beta.** Tested in Revit 2025.4 on Autodesk's 12 sample models. See [test results](docs/test-results.md).

![SignoffBIM demo: check a model, zoom to a problem, review and apply fixes, and export the report](docs/images/demo.webp)

[Watch on YouTube](https://youtu.be/vgPiqAlwBco) or [download the video](../../raw/main/docs/SignoffBIM-demo.mp4) (72 seconds, with music).

![SignoffBIM showing that a model is not ready, with the failed requirements first](docs/images/check-results.png)

- **Check** against a client's rules or your office standard, then zoom to each problem. What needs work comes first.
- **Fix** duplicate or missing marks, unpinned links, levels and grids, and missing view templates. You see every change before it is made and the reason for each one skipped. One Undo reverses the batch.
- **Report** the results and a log of fixes to Excel.
- **Private:** SignoffBIM has no network code and collects nothing. See [Privacy](PRIVACY.md).

![List of 18 changes before they are applied](docs/images/fix-preview.png)

## What it can check
Revit warnings, duplicate or missing marks, imported CAD, pinned links, levels and grids, view templates, views not on sheets, unused view templates, unused families, empty elevation tags, copy/monitored levels and grids, links on their own workset, required parameters, design options, groups, worksharing, and a named 3D view. Anything else a client asks for can be listed as MANUAL, so it is not forgotten.

Three rule files are included: an example office standard, UMass Chan final submission and OC San Appendix E.

## Install
1. Download `SignoffBIM-<version>-Revit2025.msi` from [Releases](../../releases).
2. Close Revit and run it. No administrator rights are needed. The installer is not signed, so Windows may warn about an unknown publisher.
3. Start Revit 2025. It also warns that the add-in is unsigned; choose whether to load it.
4. Open a project, then **Add-Ins > SignoffBIM > Check Model**. The arrow below the button has **Help**, which works without the internet. This is a beta, so try it on a copy first.

To update, close Revit and run the newer installer. If you edited a supplied rule file, also read the [changes](CHANGELOG.md): your copy is kept, so it does not get corrections. To remove, use Windows Settings > Apps.

## Rules
In the window, **Rules > Edit rules** makes your own copy in `%APPDATA%\SignoffBIM\Rules` and opens it. Your copy is used instead of the supplied one, and updates or removal never touch it. To use the supplied rules again, delete your copy. **Rules > New rules...** starts a file for another client. **Rule Files**, under the arrow in Revit, opens the folder. The [rule file guide](docs/rule-files.md) explains every check. If a file has a mistake, SignoffBIM checks nothing and lists the first 10 mistakes with their line numbers.

The supplied client rules are unofficial readings of published documents. The client's own documents always decide.

## Limits
- In a shared model, applying fixes reserves those elements for you until you synchronize. Undo does not release them.
- Elements inside groups are reported but never changed.
- Copy/monitor: finds levels and grids that monitor nothing in a link, not whether they still match it. Use Coordination Review for that.
- "Views not on sheets" stands in for "unused views". Some may be needed.
- Warning types and Revit's own parameter names are matched in English. In other languages, what cannot be matched is marked MANUAL.
- The fix log is lost when the window closes or you check another model. Export the report first.
- Does not check inside linked models. It checks model quality, not structural design.
- The first click on the window after using Revit is occasionally ignored. Click again.

## Report a problem
[Open an issue](../../issues/new/choose). Other people can read issues, so leave out client, project and personal names, and do not attach the model.

## Build
Needs Windows and the .NET 8 SDK, not Revit. With only a newer SDK, install the .NET 8 runtime too.

    ./build.ps1

This runs the logic tests, compiles the tests that run inside Revit, and puts the installer in `dist`.

### Test inside Revit
Needs Revit 2025 with Autodesk's sample models. The tests use temporary copies.

1. Install SignoffBIM and close Revit.
2. Run `./test-in-revit.ps1`. It swaps in a test version, starts Revit and prints where the results go.
3. Choose **Load Once** when Revit warns about the add-in. The tests take about 7 minutes.
4. Revit shows two warnings about duplicate values near the end. Choose **OK** each time.
5. When the last line of `results.txt` is `WINDOW DONE`, close Revit without saving and run `./test-in-revit.ps1 -Restore`.

To run only some tests, name them: `./test-in-revit.ps1 -Only 'views,skips'`. They are finished when the last line is `DONE`. The names are in [SelfTest.cs](src/Revit/SelfTest.cs); `held` also needs `shared` and `hold`. The test version also has a button that plants known errors in a model with DEMO in its file name.

To change the code, see [Contributing](CONTRIBUTING.md). For security problems, see [Security](SECURITY.md).

## Licence
[MIT](LICENSE).
