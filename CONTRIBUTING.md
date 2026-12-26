# Contributing

Bug reports and rule files help as much as code.

## Report something
[Open an issue](../../issues/new/choose). Never attach a client's model or a report you have not checked: other people can read issues.

## Change the code
1. For anything larger than a small fix, open an issue first so we can agree on it.
2. Build with `./build.ps1`. It needs Windows and the .NET 8 SDK, not Revit. It also runs the logic tests.
3. If you change checks or fixes, also run the [tests inside Revit](README.md#test-inside-revit). Say in the pull request which Revit version you used, or that you could not run it.

Changes must keep these promises:
- Checking never changes the model or reserves elements.
- Every fix is shown first, and one Undo reverses a batch.
- PASS appears only when everything the requirement covers was judged.
- One element that cannot be fixed never stops the others.
- Nothing leaves the user's computer.

## Add a client's rules
Follow the [rule file guide](docs/rule-files.md), then [offer the file](../../issues/new?template=rule-file.yml) or open a pull request that adds it to `src/rules`. Use only published documents, and give the title, version and section in `source` and `clause`. Write each requirement in your own words. If SignoffBIM can check only part of it, set `partlyChecked`. If it cannot check it at all, use `manual`. A false PASS is worse than a manual step.

## Release a version
1. Review each change against [REVIEW.md](REVIEW.md) before it is merged. Review the corrections too.
2. Run all tests inside Revit, and update [the results](docs/test-results.md).
3. Run `./build.ps1 -Release` on the committed code. It also checks that the project pages name the new version.
4. With that installer, update an installed earlier version and check that the user's own rule file is kept.
5. Publish exactly that installer.

## Licence
By contributing, you agree that your work is released under the [MIT licence](LICENSE).
