# Tender Summary Tool — build 11

> Historical build-11 notes. Use the root README for current setup and run commands.

Extract the package, then run `pyside6\run.bat` (installs PySide6 + openpyxl on first run)
or `python pyside6\main.py`. From a repository checkout, root `run.bat` is a
transitional delegate to `pyside6\run.bat`.

## Save CTR now matches the tool's real sheets
I converted the Tender Summary workbook and read the actual "CatInput-Save" and
"Scheme Details - Save" sheets, then reproduced them exactly:

  - CatInput: categories are ROWS (column A = 1..N from row 4; the ORB block from row 27),
    products/fields are COLUMNS — columns B..Q are a Yes/No product presence matrix and from
    column R each product/variant has its detail block (product on row 2, field on row 3)
    starting with Category Name + Category Flag. All 252 column headers, plus the ORB header,
    are byte-identical to CatInput-Save (verified in the tests). Per-category differences are
    preserved (e.g. GLA NRA 63 in one category, 65 in another).
  - Scheme Details: the horizontal "Scheme Details - Save" layout (row 2 headers, row 3
    values). All 111 headers match; scheme name, quote group, dates, broker, country,
    industry, scheme codes and the product Yes/No block are filled, and the template's fixed
    fee/rate constants are written.
  - Member Data + GLA/FC/GIP/TIP/SP sheets use the CopyDataToSheets column remap.

The column layout is extracted verbatim into ctr_catinput_layout.py, so it stays faithful.

## Tested headless
    cd pyside6
    python tests/test_restructure.py     # now also asserts the CTR CatInput layout
    python tests/test_selection_variants.py

## Note
The ORB / benefit-structure block (rows 27+) headers and category rows are written; its
derived values (ORB strings, benefit-structure tables) are computed downstream and left
blank. If the pricing engine needs any of those precomputed, tell me which and I'll add them.
