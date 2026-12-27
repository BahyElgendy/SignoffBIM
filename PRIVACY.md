# Privacy

SignoffBIM has no network code, account, analytics or automatic update check. It collects nothing.

## What stays on your computer
- **Your model.** Checking reads it and changes nothing. Fixes are made only when you confirm them, and are saved only when you save the model.
- **Your rule files**, if you use **Rules > Edit rules** or **Rules > New rules...**, in `%APPDATA%\SignoffBIM\Rules`. The **Rule Files** button opens this folder, and creates it if it is missing. Removing SignoffBIM leaves it there.
- **Excel reports**, only when you export one, in the folder you choose.

## Before you share a report
A report contains the model name, the name and text of your rule file, the names of elements, views, sheets, CAD files, worksets and design options, marks, parameter values and element ids. In a shared model, the fix log can also contain the Revit user name of a colleague who holds an element. Revit usually adds your own user name to the name of a local copy, so the model name can contain it too. Check the report before sending it to anyone or attaching it to a public issue.

## Shared models
When you apply fixes in a shared model, SignoffBIM asks Revit to reserve those elements. Revit then contacts your central model, as it does when you edit by hand.

Revit, Windows, Excel and GitHub have their own privacy terms.
