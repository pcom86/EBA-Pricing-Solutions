# Combined Tech Tool — layouts read from Combined_Tech_Tool.xlsb (for building the app)

> Historical workbook-layout notes; implementation status and paths may be outdated.

Captured by reading the workbook (converted xlsb→xlsx). Ground truth for the scheme sheet
and the GIP/TIP/Extended-FC benefit editors.

## Main Menu (drives the Scheme page — implemented)
Scheme Details: Quote Type (New Business), Quote Group, Quote Number, Doer, Checker,
Scheme Name, Effective date of Data, Calculation Date, Commencement Date,
Intermediary (Broker), Broker Name, Client Manager, Branch, Alexander Forbes Scheme (Y/N).
Commission: Commission Scale = Country Scale (South Africa) + % of Commission Applied;
commission bands (% of first/next.../balance, formula-driven); Initial Commission (Y/N),
Collection Commission (Y/N), Collection Fee % of API, Include VAT on Commission (Y/N),
Namibian Stamp Duty (Y/N).
Fees: Premium Frequency (Monthly), Fee Structure (Standard), GLA Fees = Annual Rand fee per
scheme + Admin fee % of API. (Per-product fee rows exist for GIP/FC/TIP too.)
Rating Selections: Industry Primary + Secondary; Region (Nationwide) + per-region Split
table (Nationwide, Gauteng, Western Cape, Kwazulu/Natal, Mpumalanga, North West, Limpopo,
OFS, Eastern Cape, Northern Cape, Namibia, eSwatini); Salary Definition (Pensionable);
PEAR/TGP %.
Products table at the bottom (GLA..TIP, Active + Scheme Code/Tender No) — EXCLUDED from the
Scheme page on purpose (products are chosen on the Setup grid).

## GIP - Benefits  /  TIP - Benefits  (identical structure — TO BUILD, master-detail)
One block per category (rows 5, 28, 51, ... i.e. 23 rows apart). Per category:
  Category Name, Category Flag (1000+).
  TWO parallel definitions side-by-side: "Initial Period" (cols B-E) and "Extended Period"
  (cols G-J):
    - Disability Type  (dropdown, e.g. "Own Occ, Any Empl", "Alt Occ, Any Empl")
    - Initial Period    (e.g. "24 months")
    - Waiver Included?  (Y/N)
    - 4 benefit layers, each: <percent> "of the first/next" <monthly-salary threshold>
    - plus an additional <percent> of the first <threshold> monthly salary
    - Overall maximum
  Waivers: Waiver % specified, Employer Waiver, Employee Waiver.
  HCC Waiver: Include HCC Waiver (Y/N), Payment Period (months), Payment Type
    (e.g. "Nominal Amount"), Nominal Amount, Escalation Type (e.g. "Same as Core"),
    Escalation %.
NOTE: the app's current gip.py / tip.py fields (nra, tax_options, pre_ex...) do NOT match
this and must be replaced with the above.

## Extended Family - Benefits  (TO BUILD, master-detail with age-band tables)
Per category (two categories side by side per block):
  Ext Other Fam Selected (Y/N), Ext Parents Selected (Y/N).
  Category Name, Category Flag.
  Proportion Males, Average Annual Salary.
  Extended Parent Dist available (Y/N), Extended Family Dist available (Y/N).
  Age Bands — Parents: rows of [Start Age, End Age, Cover Amount] (default 30-64, 65-74,
    75-100 all 10000).
  Age Bands — Extended Family: rows of [Start Age, End Age, Cover Amount] (default 0-5:2500,
    6-13:10000, 14-21:10000, 22-45:10000, 46-64:20000, 65-74:20000, 75-100:20000).
NOTE: the app's current extended_family.py (single `parents: bool`) must be replaced.

## Also present (relevant later): "ORB - Benefits", "Category Inputs", "CatInput-Save",
"Scheme Details - Save", the Member Data - GLA/SP/FC/GIP/TIP/Ext FC sheets.
