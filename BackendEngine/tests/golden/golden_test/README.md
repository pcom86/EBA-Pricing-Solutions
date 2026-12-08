# Golden Pricing Baseline

This directory is the authoritative regression baseline for
`golden_test.ctr`.

## Source of truth

The primary oracle is the GAP pricing engine output captured
after reconciliation against the legacy Combined Tech Tool.

Each active product has a member-level Parquet snapshot in
`products/`.

`product_totals.json` provides a lightweight product and
aggregate gate before detailed member-level comparison.

## Tech Tool

`techtool_reference.json` preserves selected legacy workbook
values and reconciliation conclusions.

The Tech Tool is not required for routine future regression
testing. It is retained as provenance for why this baseline is
trusted.

## Comparison policy

Use the `compare_to_baseline_v2` approach:

- exact schema/identity checks where appropriate;
- floating-point comparisons with tolerance;
- member-level and product-level reconciliation;
- aggregate checks as a fast initial gate.

Do not replace the member-level baseline with aggregate-only
checks. Equal grand totals can hide offsetting member-level
regressions.

## Reconciled scope

- 10 active GLA-family products
- Ext-FC
- FC
- GIP
- TIP
- 14 active engine products in the quote
