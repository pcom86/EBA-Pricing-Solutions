# Validation presentation

`ValidationTarget` identifies a form, a field path and, when needed, a stable
item ID. Paths come from validator field identifiers; collection indices are
valid only for the current validation snapshot. Use a stable row identity for
reorderable collections. Scope `ValidationState` to the current editor and
clear the scope when it is disposed.

Use `ValidationField` with a target and either a shared state scope or a list of
issues already known to belong to that field. Apply
`validation.Attributes(...)` to the editable element. The wrapper supplies
invalid styling, ARIA attributes and messages; it does not run validators or
change validation timing. Adapt legacy issues only when their field identity
is unambiguous. Keep other issues in the validation summary.

Existing controls must be migrated to this contract before they receive this
presentation. The foundation alone does not provide application-wide coverage.

The control guard tests check for shared validation attributes on editable
elements in `BenefitField`, `GipTipDetailEditor`, `OrbDetailEditor`, `SchemeChoice`,
`MemberSheetGrid` and `PremiumRefundEditor`. They do not check other components or prove that a
validator supplies the correct targets; add rendered-behavior tests when
integrating a new control.
