# Review checklist

Each question comes from a fault that a review or test found in SignoffBIM.

- **Can it wrongly show PASS?** Try a rule with `max` above 0, and a row that stands for many elements.
- **Is anything skipped silently?** Look for element types, design options, nested links, closed worksets and point clouds that the check does not cover. They need a reason and MANUAL.
- **What happens inside a group?** Test an element in a group, in a pinned group, and beside other elements in the same group.
- **What happens in a shared model?** Consider elements that a colleague has reserved or changed, and what stays reserved after a failure.
- **Does the test prove it?** It must fail without the change. A test that accepts zero findings proves nothing.
- **Does the text still match?** Read the guide, starter file, `PRIVACY.md`, `CHANGELOG.md`, client notes and screenshots against the change.
