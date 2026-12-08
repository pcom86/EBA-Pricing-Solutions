"""Shared, cross-cutting constants. Product-specific ranges live in each product file."""
MAX_QUOTES = 6
MAX_CATEGORIES = 20   # workbook hard rule: category codes 1000..1019
FIRST_CATEGORY_CODE = 1000   # workbook hard rule: internal category codes 1000..1019

# NOTE: COUNTRY_SUGGESTIONS, REGION_SUGGESTIONS and BUSINESS_TYPES were removed here
# (2026-09-08). All three had exactly zero usages anywhere else in the codebase — dead
# placeholder constants left over from before the Scheme page was wired to the real Combined
# Tech Tool data (rules/scheme_master_data.py). REGION_SUGGESTIONS in particular contained
# stale/wrong values (Botswana, Lesotho) that do not appear in the real TT Region list. If a
# region/country suggestion list is ever needed again, source it from
# rules.scheme_master_data.options(...) — do NOT reintroduce a hardcoded list here.
