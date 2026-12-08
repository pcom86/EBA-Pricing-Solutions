# Tender Tool UI Visual Contract

## Purpose and scope

This contract records the PySide6 visual and interaction language that the Blazor
presentation should preserve. It is not a business-capability migration register.
UI-B1 through UI-B5 record the shell, core pages, Members, benefit editors, and secondary
workflows. UI-B6 records the final cross-application smoke and remaining evidence gaps.

The desktop reference is the `QMainWindow` shell in `ui/main_window.py` and the shared
stylesheet in `ui/style.py`. The reference window requests an initial size of 1200 x 800
pixels. Qt-native
font metrics and operating-system rendering can vary, so explicit stylesheet values are
authoritative; dimensions not fixed by the source are noted as estimates rather than
pixel-perfect requirements.

## PySide6 visual language

| Area | Reference contract |
|---|---|
| Application | 1200 x 800 initial window; page background `#F5F7F7`; white surfaces; zero outer root margins and zero gap between the top bars and workspace. |
| Top bar | Full-width navy `#232634`, no border; 18 px horizontal and 12 px vertical content margins, 10 px item gap. “Tender tool” is 13 pt / 600 weight; the current Scheme name is 10 pt in muted navy. |
| Quote bar | A separate white row below the top bar with a bottom `#E4E8E9` border; 14 px horizontal and 8 px vertical margins, 8 px item gap. Import/sample/CTR actions precede the quote tabs; rename/delete/new actions follow them. |
| Navigation | White, fixed 200 px sidebar, right border `#E4E8E9`, 8 px padding. It starts with the `SCHEME` group (Summary, Scheme, Setup, Members), followed by `PRODUCTS` and only the active quote’s selected products. |
| Navigation items | 8 px vertical / 12 px horizontal padding, 8 px corner radius. Hover uses `#F3F6F5`; selected uses `#E1F3EF` with `#00664F` text. Group labels are muted, 8 pt, bold, uppercase-style letter spacing. |
| Quote tabs | White background, `#E4E8E9` border, 14 px radius, 5 px / 14 px padding. Selected tabs use `#009677` with white text; hover uses `#F3F6F5`. |
| Typography | `"Segoe UI", "Inter", "SF Pro Text", "Helvetica Neue", Arial, sans-serif`; default 10 pt. Page titles are 16 pt / 600; field labels 8 pt / 600; helper text is smaller and secondary. |
| Palette | Primary green `#009677`; hover green `#00795F`; selected tint `#E1F3EF`; accent text `#00664F`; navy `#232634`; page `#F5F7F7`; surface `#FFFFFF`; alternate surface `#F3F6F5`; border `#E4E8E9`; strong control border `#D2D8D9`; text `#15181A`; secondary `#55606A`; muted `#97A0A6`. |
| Inputs | White, 1 px `#D2D8D9` border, 8 px radius, 6 px / 10 px padding and approximately 32 px total minimum height. Focus changes the border to the primary green without a heavy glow. Invalid fields use a red border and pale red `#FEF6F6` background. |
| Buttons | White secondary buttons with `#D2D8D9` border, 8 px radius and 6 px / 13 px padding. Primary buttons are green with white text. Disabled controls use muted text and neutral surfaces. |
| Feedback states | Idle, success, warning and error use compact rounded pills. Success uses `#E1F3EF` / `#00664F`; warning `#FBEFD7` / `#8A5A0B`; error `#FAE9EA` / `#A4262C`. |
| Tables | White surface, thin neutral grid lines, alternate-neutral headers, 8 px outer radius. Header cells use 8 px / 10 px padding. Selected cells use a pale green fill and green border while retaining dark text. |
| Other interaction | Native keyboard traversal remains available. Focus is visible; hover is subtle. Tooltips use a near-black surface and white text. Disabled and read-only states are visually distinct from validation errors. |

Reference locations:

- `ui/main_window.py:43-54` sets the initial window size, zero-gap shell, and 200 px navigation.
- `ui/main_window.py:115-144` builds the top and quote bars.
- `ui/main_window.py:163-185` builds the navigation groups and selected-product list.
- `ui/style.py:7-32` defines the palette and grid state colors.
- `ui/style.py:59-111` defines the global type, shell, navigation, quote tabs, buttons, and inputs.
- `ui/style.py:244-278` defines checkbox, table, scrollbar, and tooltip styling.

## UI-B1 shell convergence

The shared shell now follows the reference composition: a 48 px navy header, a separate
quote/action row, a fixed 200 px desktop sidebar, and the page workspace. The sidebar is
ordered as Summary, Scheme, Setup, Members, then selected products from the active quote.
Quotes and Progress remain reachable through their existing shell actions rather than a
duplicate Workspace sidebar group. Product links are derived from active-quote allocation
and registered product metadata.

The quote row provides Import JSON, Save CTR, quote tabs, and Rename/Delete/New quote
actions. The header provides Save Progress and Open Progress with a local-only indicator.
At desktop widths the quote row remains below the sticky header while scrolling; the
sidebar begins below both rows and uses the remaining viewport height.
Quote changes and edits continue to use the existing quote service and editor navigation
guard; no quote workflow is duplicated in the shell. At 768 px, the menu toggle reveals
the navigation without horizontal page overflow.

Browser verification also exposed a pending-input defect in benefit editors: an unparseable
non-empty numeric draft was converted to `null`, clearing the previous value while allowing
quote switching. Numeric drafts now preserve non-empty invalid text as a typed value so the
existing editor rejects it, retains the stored value, and blocks navigation. Empty input
still clears the field, preserving the existing validation contract.

### Remaining shell differences

- PySide presents Load sample, Validate, and a validation-count status in its quote/action
  area. No equivalent shell actions/status are currently exposed by Blazor; no placeholder
  controls were added.
- The PySide Summary shows extracted tender structure and reallocation actions. The existing
  Blazor Summary is a read-only import surface. This is page-level convergence work, not a
  shell redesign.
- Qt and browser font rasterization differ; compare grouping, hierarchy, density, and
  placement rather than demanding identical glyph pixels.

## Paired screenshot workflow and UI-B1 verification

Capture the PySide reference at the logical desktop size:

```powershell
python scripts\capture_pyside_reference.py C:\temp\tt-pyside-summary.png --width 1200 --height 800
```

For Blazor, run the web project with an isolated local database, open Summary in the browser,
set the viewport to 1200 x 800 CSS pixels in the same Playwright call that captures the PNG.
The integrated browser may write at device scale (1500 x 1000 at DPR 1.25); normalize it
without changing aspect ratio:

```powershell
powershell -NoProfile -File scripts\normalize_blazor_screenshot.ps1 `
  -InputPath C:\temp\tt-blazor-raw.png `
  -OutputPath C:\temp\tt-blazor-summary.png `
  -Width 1200 -Height 800
```

The helper rejects aspect-ratio mismatches. Compare the normalized Blazor screenshot beside
the 1200 x 800 PySide capture. Do not compare screenshots captured at different viewport
sizes or include member data.

Confirmed UI-B1 evidence:

- PySide screenshot helper captured exactly 1200 x 800; Segoe UI is loaded and Qt's
  offscreen scale factor is fixed for deterministic rendering.
- The empty Summary states were captured at 1200 x 800 each and compared side by side.
  The Blazor page reports a 1200 x 800 CSS viewport, a 48 px header, a 49 px quote row,
  and a 200 x 703 px sidebar; the empty state has no document overflow.
- A long Setup page scrolls vertically while the header, quote row, and navigation remain
  at the top. At 768 px the navigation toggle opens the menu without horizontal overflow.
- Browser exercised New quote, quote switching, Rename, and Delete. Save/Open Progress and
  Save CTR continue to reach their existing routes.
- Setup allocated GLA and the selected-product link appeared and opened the GLA editor.
- The focused shell/editor test selection passed 351/351; the invalid numeric draft cases
  passed 3/3. The final solution build passed with 0 warnings/errors, the full .NET suite
  passed 1,055/1,055, and code standards passed with 0 errors and 1 advisory long-file warning
  for `Setup.razor.cs`. The Python reference suite had passed 187/187 after the screenshot
  capture helper was added; Python application code was not changed in this batch.
- A focused Scheme name survived quote switching. A focused nonnumeric benefit draft blocked
  switching, displayed the validation error, and retained its text; correcting it allowed
  switching and the corrected value remained in the original quote.

This evidence is limited to the application shell and shared pending-input behavior. It is
not visual verification of Scheme, Setup, Members, Summary content, or benefit-page content.

## UI-B2 Summary, Scheme, and Setup convergence

The Summary follows the PySide content hierarchy: tender facts in a navy surface, the
extracted-category/product matrix, category cross-reference, quote variations, assumptions,
and analyst-attention notices. The empty state retains the matrix heading and empty structure
surface. Scheme uses the same four section order as PySide and explicit desktop grid rows to
preserve the reference's left/right field sequence. Setup places category count in the page
header and category-name editors in the allocation-table headings; imported allocations
retain their locked, pale-green treatment.

### Confirmed browser evidence

The PySide reference helper captured Summary, Scheme, and Setup at exactly 1200 x 800.
The retained Blazor PNGs are 1500 x 1000 device-pixel captures (1.25 scale), despite their
1200 x 800 logical-size filenames. Normalized review copies reveal that the rendered
Blazor content occupies a narrower area with unused white canvas to the right; the reported
1200 x 800 CSS viewport could not be independently confirmed. The Blazor images prove
workflow states, but are not valid paired desktop visual comparisons. Evidence is in the
current session files directory and is not committed:

- PySide: `ui-b2-pyside-summary-1200x800.png`, `ui-b2-pyside-scheme-1200x800.png`,
  `ui-b2-pyside-setup-1200x800.png`.
- Blazor: `ui-b2-blazor-summary-empty-1200x800.png`,
  `ui-b2-blazor-summary-populated-1200x800.png`,
  `ui-b2-blazor-scheme-validation-1200x800.png`,
  `ui-b2-blazor-setup-empty-1200x800.png`,
  `ui-b2-blazor-setup-populated-1200x800.png`.

The populated browser-only states use a synthetic tender based on the repository's existing
sample shape. It contains no member records or personal data. Import and assignment produced
eight Summary facts, three extracted-category rows, and active-product navigation. Setup
showed eight locked allocation cells. A category-name edit made while the input remained
focused survived keyboard navigation to Scheme and back to Setup. Clearing Scheme name
displayed `Scheme name is required.`; restoring the value removed that field error and the
page reported a successful local save.

The empty Summary, three-category Setup, and Scheme required-field images were inspected as
state evidence. Their desktop viewport match is not established, so this batch does not claim
verified visual parity. Scheme's field sequence and section order appear aligned with the
PySide reference; Setup retains its existing allocation and variant controls. No domain,
application, persistence, or validation behavior was changed.

Verification:

- `dotnet test dotnet\TenderTool.Tests\TenderTool.Tests.csproj --filter "FullyQualifiedName~Scheme|FullyQualifiedName~Setup|FullyQualifiedName~Dashboard"` — 136 passed.
- `python .migration\tools\code_standards.py --baseline --changed-since HEAD` — PASS, 0 errors/warnings.
- `dotnet build dotnet\TenderTool.sln` — passed, 0 warnings/errors.
- `dotnet test dotnet\TenderTool.sln --no-build` — 1,055 passed.
- `python -m tests.run_tests` — 187 passed, 0 skipped.

### Remaining visual differences

- The Blazor Summary still presents the import form inline beneath the shell's Import JSON
  action. PySide opens import from the quote bar and keeps the Summary focused on extracted
  tender information; the inline form adds a second import surface and pushes the content
  lower.
- PySide's Summary has an Overview tab row and a Re-allocate categories action beside the
  extracted matrix; Blazor uses the shared Summary navigation item and does not show that
  action in the empty state.
- PySide renames Setup categories by double-clicking a table heading. Blazor displays
  editable category-name inputs in the headings. The existing edit/commit handlers are
  preserved, but the affordance is different.
- PySide Setup includes a Scheme code column; Blazor Setup retains its existing Product,
  Variant, and category-allocation columns. No new business mapping was introduced to
  recreate that display.
- Native browser date/select controls and Qt controls differ in glyphs and focus rendering.
  The state images suggest similar form grouping and field order, but desktop density and
  exact control rendering remain unverified until the browser capture viewport is reliable.

This evidence covers UI-B2 only. Members, benefit editors, dialogs, and secondary workflows
remain unverified by these captures.

## UI-B3 Members and data-grid convergence

The Members page now groups the active sheet, attention filter, and validation action in its
header; places CSV import in a compact row; and keeps member actions, validation feedback,
member count, and the spreadsheet-style grid together in one workspace. Grid rows and cells
use compact sizing, keyboard focus uses the PySide green selection treatment, and invalid
editable values retain red/warning cell states. Confirmations and member workflows use a
shared modal presentation without changing their existing handlers.

The PySide reference was captured at 1200 x 800 for empty, populated, and invalid-data states.
Synthetic browser data was imported from CSV, locally saved, edited, checked, filtered, and
used to exercise add/remove, copy, clear, cleanup, and age-benefit dialogs. Invalid date and
salary values appeared in red cells; correcting them returned validation to `Verified`.
Screenshots are retained outside the repository in the session files directory:

- PySide: `ui-b3-pyside-members-empty-1200x800.png`,
  `ui-b3-pyside-members-populated-1200x800.png`,
  `ui-b3-pyside-members-validation-1200x800.png`.
- Blazor: `ui-b3-blazor-members-empty-1200x800.png`,
  `ui-b3-blazor-members-populated-1200x800.png`,
  `ui-b3-blazor-members-validation-1200x800.png`.

The Blazor page was configured and measured at a 1200 x 800 CSS viewport before capture.
However, the integrated browser resets the page to approximately 878 x 586 CSS pixels when
capturing; its 1500 x 1000 raw images therefore do not show the full desktop layout. These
are useful state and interaction evidence, but are **not** valid paired 1200 x 800 visual
comparisons. UI-B3 visual parity remains partial until the browser capture workflow can
produce the full viewport.

Verification after the presentation changes:

- Focused Members tests: 161 passed.
- Full .NET suite: 1,055 passed.
- Solution build: passed with 0 warnings/errors.
- Python reference suite: 187 passed, 0 skipped.
- Code standards: passed; one advisory long-file warning remains for `Members.razor.cs`.

Remaining differences include the incomplete desktop screenshot comparison, browser-native
control rendering, and different placement/content of shell-level actions. The member grid
is horizontally scrollable, as in the PySide spreadsheet, but only its left columns are
visible in the integrated-browser captures.

## UI-B4 benefit-editor convergence

All 15 routed benefit editors now share the category-tab presentation and common editor
layout. The tabs retain each editor's existing category-selection callback and disabled
state; copy, save, validation, and product-specific detail controls remain in their
existing components. GIP/TIP, ORB, and Extended Family detail sections use shared styling
rather than product-specific copies. The Spouses & Children's Income route now also accepts
the shell's existing selected-product URL.

The deterministic PySide reference helper derives available products from the product
registry and captures the selected editor with allocated categories. Reference captures
for GLA, GIP, and Extended Family were written to `C:\temp\b4-pyside-*-1200x800.png`.
Blazor captures were written to `C:\temp\b4-blazor-*-final-1200x800.png`. Although the
Playwright page reported a 1200 x 800 viewport, inspection of the rendered DOM showed an
actual layout viewport of approximately 868 x 586 CSS pixels. Normalizing the resulting
images to 1200 x 800 only resizes the smaller capture; it does not make it a valid desktop
comparison. Treat these Blazor images as state evidence, not paired desktop visual-regression
evidence. The deterministic full-size browser comparison remains blocked by the integrated
browser viewport limitation already recorded for UI-B3.

Recreate a PySide reference, for example:

```powershell
python scripts\capture_pyside_benefit_reference.py C:\temp\tt-pyside-gla.png `
  --product GLA --categories 2 --width 1200 --height 800
```

### Confirmed browser and test evidence

- The browser rendered category tabs for two allocated categories and changed the active
  category while preserving the existing editor behavior. The shell's selected-product
  navigation was exercised across all 15 routes; GIP, TIP, and Extended Family detail
  editors were also smoke-tested.
- GLA, GIP, and Extended Family were captured alongside corresponding PySide references.
  The PySide captures are exactly 1200 x 800; the Blazor captures do not meet that viewport
  contract and are not claimed as visual parity evidence.
- The focused tab component tests passed 2/2 after correcting the rendered ARIA boolean
  casing. The final build passed with 0 warnings/errors, the full .NET suite passed
  1,057/1,057, and the code-standards gate passed with 0 errors/warnings.
- The Python reference suite passed 187/187 after the PySide screenshot capture helper was
  added. The helper uses only synthetic category data and no member data.

### Remaining benefit-editor differences

- A reliable 1200 x 800 browser capture is still needed before declaring desktop visual
  parity. The current integrated browser captures cannot establish matched content density,
  vertical positioning, or full-page comparison.
- PySide controls use a pale-green editable-field treatment and pill-like selected category
  tabs. Blazor retains browser-native inputs and a shared tab treatment; exact control
  appearance and focus rendering remain platform differences to verify in a valid paired
  capture.
- Product-specific detail tables and conditional controls remain distinct where their
  existing workflows require them; no pricing, validation, or benefit behavior was changed.

## UI-B5 dialogs and secondary workflows

PySide uses a modal assignment dialog with a fixed-width title area, a scrollable set of
product cards, per-quote assignment columns, and Cancel/Load actions. Blazor now presents
the existing assignment component in a shared modal surface, keeps the product/category
controls and callbacks intact, and scrolls the dialog body independently. Quote rename/delete,
quote-port, and member-removal dialogs share the same header, body, footer, border, radius,
and shadow treatment. Status and error surfaces use the shared compact feedback styles.

Progress-file selection keeps the browser's native file picker and download behavior. The
page makes replacement consequences explicit and requires acknowledgement before enabling
the existing open action. Quotes retains the current/all-CTR downloads and local recovery
workflow; an explicit empty-state message is shown when recovery data is absent.

Reference locations:

- `ui/allocate_dialog.py:24` defines the modal assignment workflow; its product cards,
  scroll area, and Cancel/Load actions are built in the same file.
- `ui/main_window.py:427` opens saved progress; `ui/main_window.py:452` starts JSON import;
  `ui/main_window.py:643` opens the category-assignment dialog.
- `dotnet/TenderTool.Web/wwwroot/app.css` contains the shared dialog, feedback, and empty
  state styles. Existing actions remain in their quote, import, progress, and member
  components.

### Confirmed browser evidence

Using the B5 preview and an isolated local database with a synthetic tender:

- Opened and cancelled the New Quote dialog; Quote 1 remained active afterward.
- Toggled the Progress replacement acknowledgement; the open action enabled only while
  acknowledged and returned to disabled when unchecked.
- Imported a synthetic one-category GLA tender. The assignment dialog displayed the
  imported category and its suggested slot; Cancel dismissed the dialog without applying
  an allocation, while the imported summary remained visible.
- Opened Quotes and confirmed the current-CTR and all-CTRs actions plus local recovery
  entries remained available. Progress, Quotes, and the assignment dialog were captured
  in the browser session.

The browser reports a 1200 x 800 Playwright viewport, but the captured PNG is 1500 x 1000
at device scale 1.25 and the rendered document measures 868 x 586 CSS pixels. These captures
are workflow/state evidence only, not valid paired 1200 x 800 visual comparisons.

Verification:

- Focused Import/Quotes/Progress tests: 204 passed.
- Code standards: PASS, 0 errors and 0 warnings.
- `dotnet build dotnet\TenderTool.sln`: passed, 0 warnings/errors.
- `dotnet test dotnet\TenderTool.sln --no-build`: 1,057 passed.
- Python production/reference code was not changed; the Python suite was not rerun.

Remaining differences include native browser file selection/download behavior versus Qt file
dialogs, and the lack of a reliable full-size browser screenshot for pixel-level comparison.

## UI-B6 final parity and readiness

The final browser smoke used an isolated database and the existing synthetic tender fixture.
Summary, Scheme, Setup, Members, Quotes/CTR, and Progress loaded. The four products selected
by the fixture (GLA, LSDB, Family Cover, and GIP) opened from the shell; all 15 canonical
benefit-editor routes and four retained route aliases rendered their expected page headings.
The assignment dialog, quote actions, CTR actions, and progress acknowledgement were also
exercised in the B5 verification. No business or validation behavior was changed in this pass.

For a final screenshot check, the browser was explicitly set to a 1200 x 800 Playwright
viewport. Its PNG measured 1500 x 1000 at device scale 1.25, while the document reported
1024 x 768 CSS pixels. Normalized B2 Summary, Scheme, and Setup review copies are retained
in the session files directory as `ui-b6-review-blazor-*-normalized-1200x800.png`; the
normalized images visibly retain unused canvas beside the narrower rendered page. They are
state evidence, not reliable paired desktop comparisons. The PySide reference images remain
1200 x 800. The capture mismatch prevented a defensible pixel-level polish pass, so no further
CSS changes were made without a valid side-by-side viewport.

### Remaining approved differences and readiness

- The Summary keeps its existing inline import surface; PySide opens import directly from the
  shell. PySide also exposes a Summary tab and reallocation action that Blazor does not.
- PySide exposes shell-level Load sample and Validate actions that are not duplicated by this
  presentation pass.
- Setup retains the existing Product/Variant/allocation grid; the PySide Scheme code column
  and double-click-to-rename affordance are not reproduced.
- Browser-native file pickers, downloads, date inputs, select controls, and font rasterization
  remain platform differences.
- B2 through B5 browser screenshots do not prove full-size visual parity. UI-B1's normalized
  paired shell capture is retained, but core-page, Members, benefit, and dialog comparisons
  still need a browser capture whose measured content viewport matches 1200 x 800.

The shared shell, page hierarchy, benefit layouts, dialogs, and status surfaces now use a
consistent PySide-inspired visual language, and the core navigation and editor routes passed
the final browser smoke. The application is suitable for a guided user pilot, but visual
parity and the goal of near-zero retraining should not be signed off until the browser capture
viewport is corrected and the Summary/Setup differences above receive an explicit product
decision.

Final verification:

- The final browser smoke loaded Summary, Scheme, Setup, Members, Quotes/CTR, Progress,
  all 15 canonical benefit routes, and four product-route aliases.
- `dotnet build dotnet\TenderTool.sln`: passed, 0 warnings/errors.
- `dotnet test dotnet\TenderTool.sln --no-build`: 1,057 passed, 0 skipped.
- Code standards: PASS; no changed C# files in UI-B6.
- `git diff --check`: passed. Python production/reference code was not changed or rerun.

## FINAL UAT + POLISH

The final synthetic UAT used isolated persistence/reference data and completed normal and
complex tender journeys, including quote save/recovery, representative product configuration,
validation, and CTR generation. All 15 canonical product routes loaded and displayed their
expected editor controls without browser alerts or captured component exceptions.

Change-your-mind checks confirmed that Family Cover spouse/child values remain stored while
their controls are disabled for Member-only cover; Extended Family band values remain stored
when the selection is disabled; and GIP/TIP Flat and Scaled selections switch their salary
controls as expected. Disabling GIP HCC retained its waiver amount in state. Removing GLA while
Terminal Illness remained selected surfaced the missing prerequisite and blocked CTR export.
GLA Benefit multiple `-1` displayed the domain range error. GLA ORB values `-2.5` and `-1.25`
survived navigation without HTML min/max restrictions.

The generated synthetic CTR was inspected at cell level: `AI4=3` for the GLA multiple,
`EQ4=40000`, `ER4=40000`, and `ES4=40000` for Family Cover, and `GJ4=No`, `GK4=12`,
`GL4=Nominal Amount`, and `GM4=12345` for GIP HCC detail state. The signed GLA ORB values
were not present in the CTR worksheet XML. This confirms those UI values are retained in the
editor state, not that they are part of the current CTR contract.

### Shared scale and Setup disclosure

The final shared sizing pass is token-driven in `dotnet/TenderTool.Web/wwwroot/app.css`:

- body font: 12 pt; labels: 9.5 pt; helper text: 10 pt; section titles: 12 pt;
- page titles: 18 pt;
- shared controls: 38 px; member rows: 33 px; table rows: 39 px.

Setup now uses native expandable product sections. Their collapsed summaries identify product
selection and availability; unavailable-product reasons remain visible, and the expanded
content contains the existing variant and category-allocation controls. A visible CSS disclosure
arrow indicates expandability and changes direction when expanded. Keyboard Enter opened a
section while retaining focus. At 1200, 800, and 480 CSS-pixel viewport widths, the Setup
document had no horizontal overflow.

The existing PySide/Blazor presentation differences remain: browser-native input/download
controls and rasterization differ from Qt, and the integrated-browser capture is not accepted
as a pixel-matched screenshot. The modest size and disclosure changes do not alter product,
validation, or persistence behavior.

Business decisions still requiring Mohamed/business-user confirmation are the FLEX multiple
semantics, GIP/TIP waiver-percentage gating, GLA CTC requiredness, and whether ORB age-band
validation runs while ORB is disabled. No semantics were changed for these ambiguities.

Final verification:

- `python .migration\tools\code_standards.py --baseline --changed-since caa37f1` — PASS,
  1 changed C# file checked, 0 errors and 0 warnings.
- `dotnet build dotnet\TenderTool.sln` — passed, 0 warnings/errors.
- `dotnet test dotnet\TenderTool.sln --no-build` — 1,066 passed, 0 skipped.
- `python -m tests.run_tests` — 191 passed, 0 skipped.
- Browser smoke after the final build — Setup rendered all 15 product sections; Enter expanded
  the first section while retaining focus; the page had no horizontal overflow and no alerts.
- `git diff --check` — passed.

No product or validation defects were confirmed or changed in this polish batch. No automated
tests were added because the changes are limited to presentation; the UI behavior was exercised
in the browser. The integrated browser did not provide a defensible pixel-matched PySide
screenshot, so visual parity remains unclaimed.
