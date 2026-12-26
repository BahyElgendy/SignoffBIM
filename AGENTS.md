# SignoffBIM

A Revit 2025 add-in that checks a model against a client's BIM requirements. C#, .NET 8, WPF, with a WiX installer. Rule files are JSON.

## Policy

- Keep the promises in `CONTRIBUTING.md`. Above all, never show PASS unless everything was judged.
- Never commit client models, exported reports, Autodesk files or personal details. Use temporary copies of Autodesk's sample models.
- Never add network access. Nothing leaves the user's computer.
- List a Revit version as supported only after testing in it.
- Take client requirements from a published document, and cite its section. Leave what you cannot confirm as `manual`.
- Commit, push, tag or publish only when the maintainer asks.

## Commits

- Every commit is the maintainer's own work. Use the author name and email already set in Git, and never change them.
- Never add a co-author. No `Co-authored-by`, `Generated with`, `Signed-off-by` or similar line, for any person, assistant or tool.
- Never name the editor, assistant, computer, operating system account or other tool used to make a change. This covers commit messages, tags, pull requests, release notes, code comments and files.
- Describe only what changed and why.

## Where things are

- Changing code or sending a change: follow `CONTRIBUTING.md`.
- Reviewing a change: check `REVIEW.md`.
- Adding or changing a check: update `docs/rule-files.md`; the logic tests run its examples. A new check also needs `CheckKind` in `src/Core/RuleSet.cs`, its settings in `src/Core/RuleReader.cs`, its code in `src/Revit/Scanner.cs`, the starter file in `src/Core/RuleLibrary.cs`, and a case in `src/Revit/SelfTest.Checks.cs`.
- Changing what a report or the add-in stores: update `PRIVACY.md`.
- Handling a security problem: follow `SECURITY.md`.

## Running and verifying

- Run `./build.ps1` for the logic tests, both builds and the installer. It does not need Revit, and does not run the tests inside Revit.
- After changing checks, fixes or the window, run the tests inside Revit too. The steps are in `README.md`. Use `-Only` while working and the full run before a release.
- Close Revit without saving after a test run, then run `./test-in-revit.ps1 -Restore`. Until then the test version stays installed.
- Before starting Revit, compile the test code with `./build.ps1`. Revit never starts if it does not compile.

## Conventions that differ from defaults

- Keep `src/Core` free of Revit types. The logic tests compile it without Revit.
- Change a user's model only in `src/Revit/Fixer.cs`, inside its single transaction. `Scanner.cs` only reads.
- Send work from the window to Revit through `RevitBridge`.
- Put test-only code inside `#if DEMO_TOOL`, so it never ships.
- Give a row that stands for several elements its true `Count`. Use `Count = 0` for information only.
- Raise the version only in `Directory.Build.props`, once for each installer that is shared.

## Known pitfalls

- Revit and WPF share type names, such as `FormattedText` and `Profile`. Use a full name or an alias when both namespaces are imported.
- Try what Revit really does on a small model before writing a check. Four expected faults were disproved this way.
- Revit tells owners in a shared model apart by user name only. A second copy under the same name does not test a colleague's elements.
