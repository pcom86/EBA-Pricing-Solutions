"""
build_category_master.py
-------------------------
Builds tender_tool_category_master.xlsx — the human-editable master workbook for every
Category Inputs (per-product benefit) field, dropdown option list, numeric cap, and
cross-field dependency in the PySide6 Tender Summary Tool.

This follows the same architecture already adopted for the Scheme page
(shared/master-data/scheme/tender_tool_master_validations.xlsx ->
pyside6/tools/master_to_parquet.py -> *.parquet -> pyside6/rules/scheme_master_data.py):

    THIS shared workbook (human-editable)
        v
    pyside6/tools/category_to_parquet.py
        v
    category_fields.parquet / category_dropdowns.parquet / category_keyed_caps.parquet /
    category_cross_field_rules.parquet
        v
    pyside6/rules/category_master_data.py (loader, fails loudly if parquet missing)
        v
    pyside6/products/rules.py + pyside6/products/*.py + pyside6/ui/benefit_model.py
    + pyside6/ui/detail_page.py

Source data transcribed verbatim from the CURRENT live files (paste dated 2026-09-08):
  pyside6/rules/validation_lists.py, pyside6/products/rules.py, pyside6/products/*.py,
  pyside6/benefits/benefit_details.py, pyside6/ui/benefit_model.py,
  pyside6/ui/detail_page.py, pyside6/core/categories.py.

Every row below is traceable to one of those files. Rows/notes marked CONFLICT or GAP
correspond 1:1 to the diagnosis delivered in chat on 2026-09-08 and MUST be resolved
(business confirm, or a direct Tech Tool xlwings check) before this sheet is treated as
the new source of truth the way tender_tool_master_validations.xlsx is for the Scheme page.

This script is READ/WRITE only to its own output file. It never touches the live
tender_tool codebase.
"""
import sys

from pathlib import Path

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

import openpyxl
from openpyxl.styles import Font, PatternFill, Alignment, Border, Side
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.utils import get_column_letter
from datetime import datetime
from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR

OUT_PATH = CATEGORY_MASTER_DATA_DIR / "tender_tool_category_master.xlsx"

# ============================================================================
# 1. FIELDS — one row per (product, field key). Mirrors the Scheme page's "Fields" sheet.
# ============================================================================
# columns: product_code, product_label, variant, field_key, label, section, kind, numtype,
#          option_group, min, max, cap_group (for KeyedTables lookups), editable, default,
#          enabled_when, notes
FIELDS = [
    # --- GLA ---------------------------------------------------------------
    ("GLA", "Group Life Assurance", "", "pensioner_category", "Pensioner category", "Benefit structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:GLA", "", "", "cover_type_uses_multiple", ""),
    ("GLA", "Group Life Assurance", "", "cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "include_orb", "Include ORB", "Benefit structure", "text", "", "INCLUDE_ORB", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", "CONFLICT: products/rules.py check_nra() hardcodes 40-75, ignoring this dropdown's 55-65 bound. See Open Items."),
    ("GLA", "Group Life Assurance", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("GLA", "Group Life Assurance", "", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "conversion_option_structure", "Conversion option structure", "Additional selections", "text", "", "CONVERSION_STRUCTURES", "", "", "", "", "", "include_conversion_option", ""),
    ("GLA", "Group Life Assurance", "", "include_waiver", "Include waiver", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("GLA", "Group Life Assurance", "", "ctc_definition", "CTC definition", "Additional selections", "text", "", "CTC_DEFS", "", "", "", "", "", "include_conversion_option", ""),

    # --- LSDB (variants: standalone / accelerator) --------------------------
    ("LSDB", "LSDB", "standalone", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:LSDB", "", "", "cover_type_uses_multiple", ""),
    ("LSDB", "LSDB", "standalone", "maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:LSDB", "", "", "", "cap is SOFT (warn, non-standard) not hard error — see KeyedTables"),
    ("LSDB", "LSDB", "standalone", "cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "include_orb", "Include ORB", "Benefit structure", "text", "", "INCLUDE_ORB", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("LSDB", "LSDB", "standalone", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("LSDB", "LSDB", "standalone", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "definition_of_disability", "Definition of disability", "Additional selections", "text", "", "DISABILITY_DEFS", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "waiting_period", "Waiting period (months)", "Additional selections", "num", "int", "WAITING_PERIODS_LSDB", "", "", "", "", "", "", "0 to 24 in multiples of 6"),
    ("LSDB", "LSDB", "standalone", "reduction_period", "Reduction period", "Additional selections", "text", "", "REDUCTION_PERIODS", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "include_installments", "Include installments", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("LSDB", "LSDB", "standalone", "lsdb_installment_period", "Installment period", "Additional selections", "text", "", "LSDB_INSTALLMENT_PERIODS", "", "", "", "", "", "include_installments", ""),
    ("LSDB", "LSDB", "standalone", "allow_backdating", "Allow backdating", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),

    # --- CI (variants: standalone / accelerator) ----------------------------
    ("CI", "Critical Illness", "standalone", "product_option", "Product option", "Benefit structure", "text", "", "CI_PRODUCT_OPTIONS", "", "", "", "", "", "", ""),
    ("CI", "Critical Illness", "standalone", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("CI", "Critical Illness", "standalone", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:CI", "", "", "cover_type_uses_multiple", ""),
    ("CI", "Critical Illness", "standalone", "maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", "float", "", 0, "", "CI_MAX_COVER:product_option", "", "", "", "GAP: cap silently disabled if product_option unrecognised — see Open Items"),
    ("CI", "Critical Illness", "standalone", "include_orb", "Include ORB", "Benefit structure", "text", "", "INCLUDE_ORB", "", "", "", "", "", "", ""),
    ("CI", "Critical Illness", "standalone", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("CI", "Critical Illness", "standalone", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("CI", "Critical Illness", "standalone", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("CI", "Critical Illness", "standalone", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "product_option!=Cancer_Protect", ""),
    ("CI", "Critical Illness", "standalone", "reinstatement_of_gla_cover", "Reinstatement of GLA cover", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("CI", "Critical Illness", "standalone", "reinstatement_period", "Reinstatement period", "Additional selections", "text", "", "CI_REINSTATEMENT_SA", "", "", "", "", "", "reinstatement_of_gla_cover", "variant=standalone only"),
    ("CI", "Critical Illness", "accelerator", "reinstatement_period", "Reinstatement period", "Additional selections", "text", "", "CI_REINSTATEMENT_ACC", "", "", "", "", "", "reinstatement_of_gla_cover", "variant=accelerator only (adds 12/24 months)"),
    ("CI", "Critical Illness", "standalone", "cover_to_continue", "Cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),

    # --- Spouse - GLA --------------------------------------------------------
    ("Spouse - GLA", "Spouse — GLA", "", "use_sp_member_data", "Use SP member data?", "Structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Spouse - GLA", "", "", "cover_type_uses_multiple", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Spouse - GLA", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - GLA", "Spouse — GLA", "", "ctc_definition", "CTC definition", "Additional selections", "text", "", "CTC_DEFS", "", "", "", "", "", "include_conversion_option", ""),

    # --- Spouse - LSDB -------------------------------------------------------
    ("Spouse - LSDB", "Spouse — LSDB", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Spouse - LSDB", "", "", "cover_type_uses_multiple", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Spouse - LSDB", "", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouse - LSDB", "Spouse — LSDB", "", "ctc_definition", "CTC definition", "Additional selections", "text", "", "CTC_DEFS", "", "", "", "", "", "include_conversion_option", ""),

    # --- FC (Family Cover) ---------------------------------------------------
    ("FC", "Family Cover", "", "pensioner_category", "Pensioner category", "Structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("FC", "Family Cover", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", 65, "", "GAP: validate_fields() never calls check_nra() for FC — comment incorrectly claims 'FC has no NRA'. See Open Items."),
    ("FC", "Family Cover", "", "maximum_no_of_spouses", "Maximum no. of spouses", "Structure", "num", "int", "FC_MAX_SPOUSES", "", "", "", "", "", "", "GAP: not validated against the FC_MAX_SPOUSES dropdown (1/2). See Open Items."),
    ("FC", "Family Cover", "", "include_cover_to_continue", "Include cover to continue", "Structure", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "paid_up_benefits", "Paid-up benefits", "Paid-up", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "death_paid_up_benefits", "Death paid-up benefits", "Paid-up", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "lsdb_paid_up_benefits", "LSDB paid-up benefits", "Paid-up", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "death_and_lsdb_paid_up_benefits", "Death & LSDB paid-up benefits", "Paid-up", "bool", "", "", "", "", "", "", "", "", ""),
    ("FC", "Family Cover", "", "family_unit", "Family unit", "Structure", "text", "", "FAMILY_UNITS", "", "", "", "", "", "", "GAP: not validated against FAMILY_UNITS dropdown compliance. See Open Items."),
    ("FC", "Family Cover", "", "primary_insured_person", "Primary insured person", "Cover amounts", "num", "float", "", 5000, 100000, "", "", "", "", ""),
    ("FC", "Family Cover", "", "insured_spouse", "Insured spouse", "Cover amounts", "num", "float", "", 0, 100000, "", "", "", "", ""),
    ("FC", "Family Cover", "", "child_14_plus", "Child 14+", "Cover amounts", "num", "float", "", 0, 100000, "", "", "", "", "GAP: never validated (no positivity check). See Open Items."),
    ("FC", "Family Cover", "", "child_6_13", "Child 6-13", "Cover amounts", "num", "float", "", 0, 50000, "", "", "", "", "GAP: never validated. See Open Items."),
    ("FC", "Family Cover", "", "child_2_5", "Child 2-5", "Cover amounts", "num", "float", "", 0, 20000, "", "", "", "", "GAP: never validated. See Open Items."),
    ("FC", "Family Cover", "", "child_under_2", "Child under 2", "Cover amounts", "num", "float", "", 0, 20000, "", "", "", "", "GAP: never validated. See Open Items."),
    ("FC", "Family Cover", "", "child_stillborn", "Stillborn child", "Cover amounts", "num", "float", "", 0, 20000, "", "", "", "", "GAP: never validated. See Open Items."),
    ("FC", "Family Cover", "", "parents_cover", "Parents cover", "Cover amounts", "num", "float", "", 0, 12000, "", "", "", "", "OPEN Q: cols 140/141 'Parents'/'Parents In-Law' in v39 CatInput-Save — legacy-only or need a real field? (Open Items E)"),

    # --- GIP ------------------------------------------------------------------
    ("GIP", "Group Income Protection", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_GIPTIP", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES_GIPTIP", "", "", "", "TRUE", "", "", "55, or 60-65, or Custom"),
    ("GIP", "Group Income Protection", "", "tax_options", "Tax options", "Options", "text", "", "TAX_OPTIONS", "", "", "", "", "", "", "GAP: not range/dropdown-checked in validate_fields (UI-restricted only)."),
    ("GIP", "Group Income Protection", "", "escalation_type", "Escalation type", "Options", "text", "", "ESCALATION_TYPES_GIPTIP", "", "", "", "", "", "", "NOTE: name collision with benefit_details.py's different ESCALATION_TYPES list — kept distinct as ESCALATION_TYPES_GIPTIP here."),
    ("GIP", "Group Income Protection", "", "escalation_pct", "Escalation %", "Options", "text", "", "ESCALATION_PCTS", "", "", "", "", "", "", "0-12% by 0.5%, or Uncapped"),
    ("GIP", "Group Income Protection", "", "waiting_period", "Waiting period", "Options", "text", "", "WAITING_PERIODS_GIPTIP", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "backdating", "Backdating", "Options", "text", "", "BACKDATING", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "include_conversion_option", "Include conversion option", "Options", "bool", "", "", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "pre_ex_before", "Pre-existing (before)", "Options", "text", "", "PRE_EX", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "pre_ex_after", "Pre-existing (after)", "Options", "text", "", "PRE_EX", "", "", "", "", "", "", ""),
    ("GIP", "Group Income Protection", "", "initial_period_months", "Initial period (months)", "Options", "text", "", "", "", "", "", "", "", "", "free text — possible overlap with rich model's initial.initial_period; worth reconciling"),

    # --- TIP --------------------------------------------------------------------
    ("TIP", "Temporary Income Protection", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_GIPTIP", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES_GIPTIP", "", "", "", "TRUE", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "tax_options", "Tax options", "Options", "text", "", "TAX_OPTIONS", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "escalation_type", "Escalation type", "Options", "text", "", "ESCALATION_TYPES_GIPTIP", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "escalation_pct", "Escalation %", "Options", "text", "", "ESCALATION_PCTS", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "waiting_period", "Waiting period", "Options", "text", "", "WAITING_PERIODS_GIPTIP", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "backdating", "Backdating", "Options", "text", "", "BACKDATING", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "payment_period", "Payment period", "Options", "text", "", "PAYMENT_PERIODS_TIP", "", "", "", "", "", "", "1-30 months"),
    ("TIP", "Temporary Income Protection", "", "pre_ex_before", "Pre-existing (before)", "Options", "text", "", "PRE_EX", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "pre_ex_after", "Pre-existing (after)", "Options", "text", "", "PRE_EX", "", "", "", "", "", "", ""),
    ("TIP", "Temporary Income Protection", "", "initial_period_months", "Initial period (months)", "Options", "text", "", "", "", "", "", "", "", "", ""),

    # --- Education (variants: eac / guardian) ------------------------------------
    ("Education", "Education", "eac", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_EAC", "", "", "", "", "Multiple", "", "variant=eac only"),
    ("Education", "Education", "guardian", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_GUARDIAN", "", "", "", "", "Guardian", "", "variant=guardian only; fixed value"),
    ("Education", "Education", "eac", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "EDU_BENEFIT_MULTIPLES", "", "", "", "", "", "cover_type_uses_multiple", "variant=eac only; hidden entirely for guardian"),
    ("Education", "Education", "eac", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Education", "", "", "", "variant=eac only; hidden entirely for guardian"),
    ("Education", "Education", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("Education", "Education", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("Education", "Education", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("Education", "Education", "", "include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),

    # --- Extended Family Cover (flat model only — real fields are in DetailFields) --
    ("Extended Family Cover", "Extended Family Cover", "", "parents", "Parents", "Structure", "bool", "", "", "", "", "", "", "", "", "GAP (confirmed): appears orphaned/vestigial — real editable equivalents live in the rich ExtFCBenefit model (ext_other_fam_selected/ext_parents_selected). Never meaningfully populated. See Open Items."),

    # --- Accidental Death ----------------------------------------------------------
    ("Accidental Death", "Accidental Death", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("Accidental Death", "Accidental Death", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Accidental Death", "", "", "cover_type_uses_multiple", ""),
    ("Accidental Death", "Accidental Death", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Accidental Death", "", "", "", ""),

    # --- Accidental Disability -------------------------------------------------------
    ("Accidental Disability", "Accidental Disability", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("Accidental Disability", "Accidental Disability", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Accidental Disability", "", "", "cover_type_uses_multiple", ""),
    ("Accidental Disability", "Accidental Disability", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Accidental Disability", "", "", "", ""),

    # --- Dismemberment ------------------------------------------------------------------
    ("Dismemberment", "Dismemberment", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_STD", "", "", "", "", "", "", ""),
    ("Dismemberment", "Dismemberment", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Dismemberment", "", "", "cover_type_uses_multiple", ""),
    ("Dismemberment", "Dismemberment", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Dismemberment", "", "", "", ""),

    # --- Spouses & Children's Income Cover (S&C) -----------------------------------------
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_SC", "", "", "", "", "Cover in Member Data", "", "fixed to member-data only"),
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "include_conversion_option", "Include conversion option", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "nra", "NRA", "NRA", "num", "int", "NRA_CHOICES", "", "", "", "TRUE", "", "", ""),
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "deferred_retirals", "Deferred retirals", "NRA", "bool", "", "", "", "", "", "", "", "", ""),
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "DEFERRED_NRA_CHOICES", 60, 99, "", "", "", "deferred_retirals", ""),
    ("Spouses & Children's Income Cover", "S&C Income Cover", "", "include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),

    # --- Terminal Illness Cover --------------------------------------------------------------
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "cover_type", "Cover type", "Benefit structure", "text", "", "COVER_TYPES_TIC", "", "", "", "", "Set equal to GLA Cover", "", ""),
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "", 0, "", "BENEFIT_MULTIPLE_MAX:Terminal Illness Cover", "", "", "cover_type_uses_multiple", ""),
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "maximum_cover", "Maximum cover", "Cover amounts", "num", "float", "", 0, "", "MAX_COVER_CAP:Terminal Illness Cover", "", "", "", ""),
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "first_year_of_cover", "First year of cover", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "spread_initial_year_cost", "Spread initial-year cost", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),
    ("Terminal Illness Cover", "Terminal Illness Cover", "", "initial_year_cost_spread_already", "Initial-year cost already spread", "Additional selections", "bool", "", "", "", "", "", "", "", "", ""),

    # --- Premium Refund Option (PRO) — scheme-level, keyed per product (GLA/LSDB/CI/GIP/TIP/FC) ---
    # VERIFIED 2026-09-08 via direct xlwings read of the live TT. Resolves OpenItems #11.
    # Not a per-category field like the rest of this sheet — one PRO block exists per product
    # that has PRO enabled, living in Category Inputs' top mini-table (rows ~19-28), consumed
    # today by ui/setup_page.py's Premium Refund card per the HANDOVER.md navigation table.
    ("PRO", "Premium Refund Option", "", "period", "Period", "PRO", "text", "", "PRO_PERIOD", "", "", "", "", "", "", "Discrete {1,2,3}, not 0-50 continuous"),
    ("PRO", "Premium Refund Option", "", "premium_definition", "Premium Definition", "PRO", "text", "", "PRO_PREMIUM_DEFINITION", "", "", "", "", "", "", "2-item text dropdown, not numeric"),
    ("PRO", "Premium Refund Option", "", "share_pct", "Share %", "PRO", "text", "", "PRO_SHARE_PCT", "", "", "", "", "", "", "Discrete list 25-100% by 5%, not continuous"),
    ("PRO", "Premium Refund Option", "", "pct_of_premium", "% of Premium", "PRO", "text", "", "PRO_PCT_OF_PREMIUM", "", "", "", "", "", "", "Discrete list 75-100% by 2.5%, not continuous"),
    ("PRO", "Premium Refund Option", "", "losses_carried_forward", "Losses Carried Forward", "PRO", "bool", "", "", "", "", "", "", "", "", ""),
    ("PRO", "Premium Refund Option", "", "pro_loading", "PRO Loading", "PRO", "num", "float", "", "", "", "", "", "", "", "No list validation found in TT — free-typed decimal (e.g. 0.03). No confirmed cap yet."),
]
FIELDS_HEADER = ["product_code", "product_label", "variant", "field_key", "label", "section",
                 "kind", "numtype", "option_group", "min", "max", "cap_group", "editable",
                 "default", "enabled_when", "notes"]

# ============================================================================
# 2. DETAIL FIELDS — the rich per-category GIP/TIP + Extended Family Cover models
#    (benefits/benefit_details.py). Currently NEVER validated (see Open Items #5).
# ============================================================================
DETAIL_FIELDS = [
    ("GIP/TIP", "initial", "disability_type", "Disability definition (initial)", "text", "DISABILITY_TYPES", "", ""),
    ("GIP/TIP", "initial", "initial_period", "Period length (initial)", "text", "INITIAL_PERIODS", "", ""),
    ("GIP/TIP", "initial", "waiver_included", "Waiver included (initial)", "text", "YES_NO", "", ""),
    ("GIP/TIP", "initial", "layers[0..3].pct", "Benefit % layers 1-4 (initial)", "num", "", "float", "4 rows; default layer 1 = 0.75"),
    ("GIP/TIP", "initial", "layers[0..3].threshold", "Salary-band thresholds 1-4 (initial)", "num", "", "float", "default layer 1 threshold = 99,999,999"),
    ("GIP/TIP", "initial", "plus_additional_pct", "Plus additional % (initial)", "num", "", "float", ""),
    ("GIP/TIP", "initial", "plus_additional_threshold", "On salary above (initial)", "num", "", "float", ""),
    ("GIP/TIP", "initial", "overall_maximum", "Overall maximum (initial)", "num", "", "float", "default 300,000"),
    ("GIP/TIP", "extended", "disability_type", "Disability definition (extended)", "text", "EXTENDED_DISABILITY_TYPES", "", ""),
    ("GIP/TIP", "extended", "initial_period", "Period length (extended)", "text", "INITIAL_PERIODS", "", ""),
    ("GIP/TIP", "extended", "waiver_included", "Waiver included (extended)", "text", "YES_NO", "", ""),
    ("GIP/TIP", "extended", "layers[0..3].pct", "Benefit % layers 1-4 (extended)", "num", "", "float", ""),
    ("GIP/TIP", "extended", "layers[0..3].threshold", "Salary-band thresholds 1-4 (extended)", "num", "", "float", ""),
    ("GIP/TIP", "extended", "plus_additional_pct", "Plus additional % (extended)", "num", "", "float", ""),
    ("GIP/TIP", "extended", "plus_additional_threshold", "On salary above (extended)", "num", "", "float", ""),
    ("GIP/TIP", "extended", "overall_maximum", "Overall maximum (extended)", "num", "", "float", ""),
    ("GIP/TIP", "", "waiver_pct_specified", "Waiver % specified", "text", "WAIVER_PCT_SPECIFIED", "", ""),
    ("GIP/TIP", "", "employer_waiver", "Employer waiver %", "num", "", "float", "gated on waiver_pct_specified=Yes"),
    ("GIP/TIP", "", "employee_waiver", "Employee waiver %", "num", "", "float", "gated on waiver_pct_specified=Yes"),
    ("GIP/TIP", "hcc", "include", "Include HCC waiver", "text", "YES_NO", "", ""),
    ("GIP/TIP", "hcc", "payment_period_months", "HCC payment period (months)", "num", "", "int", "default 12; gated on hcc.include=Yes"),
    ("GIP/TIP", "hcc", "payment_type", "HCC payment type", "text", "PAYMENT_TYPES", "", "gated on hcc.include=Yes"),
    ("GIP/TIP", "hcc", "nominal_amount", "HCC nominal amount", "num", "", "float", "gated on hcc.include=Yes"),
    ("GIP/TIP", "hcc", "escalation_type", "HCC escalation type", "text", "ESCALATION_TYPES_HCC", "", "NOTE: different list from GIP/TIP flat escalation_type — see Fields sheet note"),
    ("GIP/TIP", "hcc", "escalation_pct", "HCC escalation %", "num", "", "float", "gated on hcc.include=Yes"),
    ("Extended Family Cover", "", "ext_other_fam_selected", "Ext Other Fam selected", "text", "YES_NO", "", ""),
    ("Extended Family Cover", "", "ext_parents_selected", "Ext Parents selected", "text", "YES_NO", "", ""),
    ("Extended Family Cover", "", "proportion_males", "Proportion males", "num", "", "float", ""),
    ("Extended Family Cover", "", "average_annual_salary", "Average annual salary", "num", "", "float", ""),
    ("Extended Family Cover", "", "extended_parent_dist_available", "Extended Parent Dist available", "text", "YES_NO", "", ""),
    ("Extended Family Cover", "", "extended_family_dist_available", "Extended Family Dist available", "text", "YES_NO", "", ""),
    ("Extended Family Cover", "parent_bands", "start_age/end_age/cover", "Age bands — Parents (3 rows)", "table", "", "int/int/float", "defaults: 30-64,65-74,75-100 @ 10,000 each"),
    ("Extended Family Cover", "family_bands", "start_age/end_age/cover", "Age bands — Extended family (7 rows)", "table", "", "int/int/float", "defaults: 0-5@2500, 6-13/14-21/22-45@10000, 46-64/65-74/75-100@20000"),
]
DETAIL_HEADER = ["product_group", "sub_block", "field_key", "label", "kind", "option_group", "numtype", "notes"]

print("Field/detail-field tables defined:", len(FIELDS), "flat fields,", len(DETAIL_FIELDS), "detail fields.")

# ============================================================================
# 3. DROPDOWN OPTIONS — one named column per option group, transcribed verbatim
#    from rules/validation_lists.py and benefits/benefit_details.py.
# ============================================================================
def _nums(vals):
    out = []
    for v in vals:
        out.append(str(int(v)) if float(v).is_integer() else str(v))
    return out

DROPDOWNS = {
    "COVER_TYPES_STD": ["Multiple", "Age Bands (Cover in Member Data)", "Cover in Member Data"],
    "COVER_TYPES_TIC": ["Set equal to GLA Cover", "Multiple", "Cover in Member Data"],
    "COVER_TYPES_EAC": ["Multiple", "Cover in Member Data"],
    "COVER_TYPES_SC": ["Cover in Member Data"],
    "COVER_TYPES_GIPTIP": ["Flat", "Scaled"],
    "COVER_TYPES_GUARDIAN": ["Guardian"],
    "INCLUDE_ORB": ["No", "ORB", "ORB Lite", "Simple ORB", "Simple ORB Lite"],
    "DISABILITY_DEFS": ["Any Occupation", "Own or Similar", "Own Occupation", "Bedridden"],
    "CONVERSION_STRUCTURES": ["Retirement and Withdrawal", "Withdrawal only"],
    "CTC_DEFS": ["Synergy 1 yr payout", "Synergy 2 yr payout", "Other disability"],
    # -- VERIFIED 2026-09-08 via direct xlwings read of the live Combined Tech Tool --
    # 'Input Lists'!$R$8:$R$19 resolves to exactly this: 11 numeric values + literal "Custom".
    # NOT an open-ended typed range (products/rules.py's old 40-75 bound has no basis here).
    "NRA_CHOICES": _nums(range(55, 66)) + ["Custom"],
    # 'Input Lists'!$AI$9:$AI$16 resolves to exactly this: 7 numeric values (55, 60-65) +
    # literal "Custom NRA" (note: different literal text from the main NRA list's "Custom").
    "NRA_CHOICES_GIPTIP": _nums([55] + list(range(60, 66))) + ["Custom NRA"],
    # Deferred_NRA named range confirmed 60-99 inclusive (40 values) — matches exactly, no change.
    "DEFERRED_NRA_CHOICES": _nums(range(60, 100)),
    "WAITING_PERIODS_LSDB": _nums(range(0, 25, 6)),
    "REDUCTION_PERIODS": ["0", "36", "60", "96", "120", "Income Tapering"],
    "LSDB_INSTALLMENT_PERIODS": ["40", "60", "80", "100", "120", "Annual for 5 years"],
    "CI_PRODUCT_OPTIONS": ["Cancer_Protect", "Core", "Essential", "Comprehensive",
                           "Comprehensive_Plus", "Extensive", "Extensive_Plus"],
    "CI_REINSTATEMENT_SA": ["30 days", "60 days", "90 days", "180 days"],
    "CI_REINSTATEMENT_ACC": ["30 days", "60 days", "90 days", "180 days", "12 months", "24 months"],
    "TAX_OPTIONS": ["Apply net-of-tax maximum", "Tax-Replicator", "None"],
    "ESCALATION_TYPES_GIPTIP": ["Escalation: smaller of CPI and", "Escalation g'teed >=3%",
                                "Flat escalation (No CPI limit)", "Escalation of CPI +"],
    "ESCALATION_PCTS": _nums([x / 2 for x in range(0, 25)]) + ["Uncapped"],
    "WAITING_PERIODS_GIPTIP": [f"{n} month" if n == 1 else f"{n} months" for n in list(range(1, 13)) + [18, 24]],
    "BACKDATING": ["none"] + [f"{n} month" if n == 1 else f"{n} months" for n in range(1, 13)],
    "PAYMENT_PERIODS_TIP": [f"{n} month" if n == 1 else f"{n} months" for n in range(1, 31)],
    "PRE_EX": ["6 months", "12 months", "3 years", "5 years"],
    "FC_MAX_SPOUSES": ["1", "2"],
    "EDU_BENEFIT_MULTIPLES": _nums([0.5, 1, 1.5, 2]),
    "FAMILY_UNITS": ["Member", "Member, Spouse & Child", "Member & Spouse", "Member & Child"],
    # -- rich benefit_details.py option groups --
    "DISABILITY_TYPES": ["Own Occ, Any Empl", "Own Occ, Own Empl", "Alt Occ, Any Empl",
                        "Alt Occ, Own Empl", "Any Occ, Any Empl"],
    "EXTENDED_DISABILITY_TYPES": ["Alt Occ, Any Empl", "Any Occ, Any Empl"],
    "INITIAL_PERIODS": ["6 months", "9 months", "12 months", "15 months",
                        "18 months", "21 months", "24 months"],
    "YES_NO": ["No", "Yes"],
    "WAIVER_PCT_SPECIFIED": ["N/A", "Same For All", "As Per Data"],
    "HCC_PAYMENT_PERIODS": ["12", "24"],
    "PAYMENT_TYPES": ["As Per Member Data", "Nominal Amount"],
    "ESCALATION_TYPES_HCC": ["Same as Core", "Indemnify", "Other"],
    "MEMBER_GENDER": ["M", "F"],
    "MEMBER_STATUS": ["A", "DB", "P", "IH", "S"],
    "MEMBER_JUDGEMENT": ["Allow", "Investigate"],
    # -- Premium Refund Option (PRO), VERIFIED 2026-09-08 via direct xlwings read --
    # Resolves Open Item #11. Real TT validation is entirely discrete-list, NOT the
    # continuous 0-50 / 0-100% ranges previously guessed for setup_page.py.
    "PRO_PERIOD": ["1", "2", "3"],
    "PRO_PREMIUM_DEFINITION": ["Gross Premium", "Gross Premium Less CO and Cost of PRO"],
    "PRO_SHARE_PCT": _nums([25 + 5 * i for i in range(16)]),      # 25%..100% in 5% steps (16 values)
    "PRO_PCT_OF_PREMIUM": _nums([75 + 2.5 * i for i in range(11)]),  # 75%..100% in 2.5% steps (11 values)
}

# ============================================================================
# 4. KEYED TABLES — per-option / per-product numeric caps.
# ============================================================================
# 4a. CI max cover, keyed by product_option
CI_MAX_COVER = [
    ("Cancer_Protect", 3_000_000), ("Core", 1_750_000), ("Essential", 3_000_000),
    ("Comprehensive", 1_750_000), ("Comprehensive_Plus", 3_000_000),
    ("Extensive", 1_750_000), ("Extensive_Plus", 3_000_000),
]
# 4b. Benefit multiple max, keyed by product
BENEFIT_MULTIPLE_MAX = [
    ("GLA", 10.0), ("LSDB", 5.0), ("CI", 3.0), ("Spouse - GLA", 2.0), ("Spouse - LSDB", 2.0),
    ("Accidental Death", 5.0), ("Accidental Disability", 2.0), ("Dismemberment", 5.0),
    ("Terminal Illness Cover", 10.0), ("Education", 2.0),
]
# 4c. Maximum cover cap, keyed by product; soft=TRUE means "warn, non-standard", not a hard error
MAX_COVER_CAP = [
    ("LSDB", 8_500_000, "TRUE"),
    ("Spouse - GLA", 2_000_000, "FALSE"),
    ("Spouse - LSDB", 1_000_000, "FALSE"),
    ("Terminal Illness Cover", 45_000_000, "FALSE"),
    ("Accidental Death", 50_000_000, "FALSE"),
    ("Accidental Disability", 5_000_000, "FALSE"),
    ("Dismemberment", 5_000_000, "FALSE"),
    ("Education", 20_000_000, "FALSE"),
]
# 4d. NRA — RESOLVED 2026-09-08 via direct xlwings read of the live TT (see OpenItems #1,
#     now marked RESOLVED). The field is discrete LIST validation, not a typed numeric range:
#     'Input Lists'!$R$8:$R$19 = {65,64,...,55,"Custom"}; 'Input Lists'!$AI$9:$AI$16 (GIP/TIP)
#     = {55,60,61,62,63,64,65,"Custom NRA"}. products/rules.py's old NRA_MIN/MAX=40/75 has NO
#     basis anywhere in the TT and should be replaced by list-membership checks against
#     DropdownOptions.NRA_CHOICES / NRA_CHOICES_GIPTIP (see category_master_data.py). Kept here
#     as a single resolved audit row rather than a conflict table.
NRA_RESOLUTION = [
    ("main NRA (GLA/LSDB/CI/Spouse/FC/S&C/Education)", "list membership", "NRA_CHOICES",
     "55-65 plus literal 'Custom' — NOT a 40-75 typed range as products/rules.py previously "
     "enforced. Selecting 'Custom' routes NRA entry to the per-MEMBER level on the census "
     "sheets instead (user-confirmed 2026-09-08, OpenItems #1b) — it is not a typed value on "
     "this cell at all, so no numeric range check applies here once 'Custom' is selected."),
    ("GIP/TIP NRA", "list membership", "NRA_CHOICES_GIPTIP",
     "55, 60-65 plus literal 'Custom NRA' — different literal text from the main NRA list's "
     "'Custom', SAME per-member routing behaviour confirmed above."),
]

# ============================================================================
# 5. CROSS-FIELD RULES — enabled_when / visible_when dependencies, transcribed
#    from each product's FieldSpec(enabled_when=...) lambda.
# ============================================================================
CROSS_FIELD_RULES = [
    ("ALL (GLA/LSDB/CI/Spouse-GLA/Spouse-LSDB/AccDeath/AccDisability/Dismemberment/TIC/Education)",
     "benefit_multiple", "enabled_when", "cover_type", "== Multiple",
     "Cell greyed/locked until Cover type is set to Multiple."),
    ("GLA/LSDB/CI/Spouse-GLA/Spouse-LSDB/FC/S&C/Education", "deferred_retirement_age",
     "enabled_when", "deferred_retirals", "== True",
     "Greyed until Deferred retirals is ticked Yes."),
    ("GLA/Spouse-GLA/Spouse-LSDB", "conversion_option_structure / ctc_definition",
     "enabled_when", "include_conversion_option", "== True",
     "Greyed until Include conversion option is ticked Yes."),
    ("LSDB", "lsdb_installment_period", "enabled_when", "include_installments", "== True",
     "Greyed until Include installments is ticked Yes."),
    ("CI", "include_conversion_option", "enabled_when (disables)", "product_option", "!= Cancer_Protect",
     "Cancer_Protect product option disables/blocks the conversion option entirely."),
    ("CI", "reinstatement_period", "enabled_when", "reinstatement_of_gla_cover", "== True",
     "Greyed until Reinstatement of GLA cover is ticked Yes; option list also varies standalone vs accelerator."),
    ("Education", "benefit_multiple / maximum_cover", "variant-hidden", "variant", "== eac (hidden for guardian)",
     "These two fields do not appear at all for the Education Guardian variant."),
    ("GIP/TIP (rich benefit_details)", "employer_waiver / employee_waiver", "enabled_when (UI-only)",
     "waiver_pct_specified", "== Yes",
     "UI-level enable/disable only (_apply_giptip_gating) — NOT enforced in validate_fields()."),
    ("GIP/TIP (rich benefit_details)", "hcc.payment_period_months / payment_type / nominal_amount / escalation_type / escalation_pct",
     "enabled_when (UI-only)", "hcc.include", "== Yes",
     "UI-level enable/disable only — NOT enforced in validate_fields()."),
    ("Spouse - GLA / Spouse - LSDB", "nra (effective value when Custom)", "cross-sheet lookup (RESOLVED, TT-confirmed)",
     "nra", "== Custom",
     "CONFIRMED via live TT formula (OpenItems #15): when Custom is selected, the effective "
     "NRA is NOT entered on a spouse-specific sheet — it is looked up from that SAME member's "
     "row on 'Member Data - GLA' (matched by member, per the formula's MATCH/INDEX against the "
     "GLA sheet). Do not add a new per-member NRA field to the SP member sheet; instead the "
     "pricing/export layer must resolve Spouse Custom NRA via the member's own GLA NRA."),
]
CROSS_FIELD_HEADER = ["applies_to", "field", "rule_type", "depends_on_field", "condition", "notes"]

# 4e. Premium Refund Option (PRO) — RESOLVED 2026-09-08 via direct TT read (see KeyedTables
# and OpenItems #11). Keyed per-product (GLA/LSDB/CI/GIP/TIP/FC each get their own PRO block
# row in the live TT's mini-table, Category Inputs rows ~22-28).
PRO_TABLES = [
    ("Period", "PRO_PERIOD", "Discrete list {1, 2, 3} — NOT a 0-50 continuous range as previously guessed."),
    ("Premium Definition", "PRO_PREMIUM_DEFINITION", "2-item text dropdown: 'Gross Premium' / 'Gross Premium Less CO and Cost of PRO' — NOT numeric at all."),
    ("Share %", "PRO_SHARE_PCT", "Discrete list, 16 values, 25%-100% in 5% steps — NOT a continuous 0-100% spin."),
    ("% of Premium", "PRO_PCT_OF_PREMIUM", "Discrete list, 11 values, 75%-100% in 2.5% steps — NOT a continuous 0-100% spin."),
    ("Losses Carried Forward", "YES_NO", "Simple Yes/No flag."),
    ("PRO Loading", "(free entry)", "No list validation found on this cell in the live TT — appears to be a free-typed decimal (e.g. 0.03 seen for TIP). No cap confirmed; still open if a business bound is needed."),
]

# ============================================================================
# 6. OPEN ITEMS — the diagnosis delivered in chat on 2026-09-08. Status column
#    should be updated (Open -> Resolved) as each is actually fixed/confirmed.
# ============================================================================
OPEN_ITEMS = [
    ("1", "RESOLVED", "NRA bounds mismatch", "RESOLVED 2026-09-08",
     "Confirmed via direct xlwings read of the live TT: NRA is discrete LIST validation "
     "('Input Lists'!$R$8:$R$19 = 55-65 plus literal 'Custom'; GIP/TIP's $AI$9:$AI$16 = 55, "
     "60-65 plus literal 'Custom NRA'), NOT a typed 40-75 numeric range. "
     "products/rules.py's NRA_MIN/MAX=40/75 has no basis anywhere in the TT and should be "
     "replaced with list-membership checks against DropdownOptions.NRA_CHOICES / "
     "NRA_CHOICES_GIPTIP (see rules/category_master_data.py). See Open Item #1b for the one "
     "remaining sub-question this doesn't answer."),
    ("1b", "RESOLVED", "NRA 'Custom' selection — confirmed business behaviour", "RESOLVED 2026-09-08",
     "User-confirmed 2026-09-08: selecting 'Custom'/'Custom NRA' on the category page does NOT "
     "mean 'type any number in this cell'. It means NRA is instead entered PER-MEMBER on the "
     "member/census sheets — the category-level NRA field itself carries no numeric value at "
     "all once Custom is chosen; it is a routing flag, not an input. Implications for the "
     "PySide6 rebuild: (1) products/rules.py's check_nra() should skip/alter its numeric check "
     "entirely when nra=='Custom' or 'Custom NRA' rather than trying to range-validate a typed "
     "number that was never meant to exist at this level; (2) validation instead needs to "
     "confirm that a per-member NRA column exists/is populated in rules/member_data.py's "
     "census validator whenever any category on the scheme has Custom NRA selected — this is a "
     "NEW cross-sheet validation requirement, not present in current member_data.py to our "
     "knowledge; worth a direct check of that file next. (3) ctr_export.py should be checked "
     "for whether it currently has any handling at all for a per-member NRA override column."),
    ("2", "RESOLVED", "CI cap silently disabled for unrecognised product_option", "RESOLVED 2026-09-08",
     "Fixed in products/ci.py: an unrecognised product_option now raises an explicit Issue "
     "naming the valid CI_PRODUCT_OPTIONS instead of silently falling through to "
     "check_amount(maximum=None), which previously performed no cap check at all. Verified via "
     "direct test (recognised option within/above cap behaves as before; unrecognised option "
     "now raises) and the full test_selection_variants.py suite (8/8 pass). Promoted to live."),
    ("3", "RESOLVED", "FC's NRA never range-validated", "RESOLVED 2026-09-08",
     "Fixed in products/fc.py: added the missing rules.check_nra() call and removed the "
     "factually-incorrect 'FC has no NRA' comment. Composes correctly with check_deferred()'s "
     "existing >=NRA comparison and with the Item #1 Custom-NRA handling (a 'Custom' nra value "
     "is accepted without a numeric check). Verified via direct test and the full test suite "
     "(8/8 pass). Promoted to live."),
    ("4", "RESOLVED", "FC amount/flag fields unvalidated", "RESOLVED 2026-09-08",
     "Fixed in products/fc.py: all 8 amount fields now validated (was 3 of 8) — added the 5 "
     "child-band amounts (child_14_plus/6_13/2_5/under_2/stillborn); added "
     "maximum_no_of_spouses dropdown-compliance (vs FC_MAX_SPOUSES) and family_unit "
     "dropdown-compliance (vs FAMILY_UNITS), neither of which existed before. Paid-up-benefit "
     "flag mutual-exclusivity was NOT added — no evidence found that the TT enforces any such "
     "rule; left as-is rather than inventing a constraint. Verified via direct test (8 cases, "
     "including a fully-valid baseline with zero false positives) and the full test suite (8/8 "
     "pass). Promoted to live."),
    ("5", "GAP", "GIP/TIP rich benefit_details never validated", "OPEN",
     "validation.py's validate_quote() only validates the flat category object; "
     "quote.benefit_details[...] (Initial/Extended period layers, waivers, HCC block) has zero "
     "validation coverage. calculators/age_benefit.py's validate_bands() could be reused for "
     "Extended Family Cover's age-band checks."),
    ("6", "GAP", "Extended Family Cover's flat 'parents' field looks orphaned (confirmed)", "OPEN",
     "ExtendedFamilyCategory only has a 'parents' bool, never meaningfully populated from a "
     "tile. The real editable equivalents (ext_other_fam_selected, ext_parents_selected) live "
     "entirely in the rich ExtFCBenefit model. Consider removing the flat field or wiring it "
     "to something real."),
    ("7", "PARTIALLY RESOLVED — see #17", "Duplicate variant-inference logic", "PARTIAL 2026-09-08",
     "ci.py and lsdb.py both defined an identical _variant_from(tile) function (byte-for-byte "
     "same code) — deduplicated into a single products.rules.variant_from() this session; both "
     "products/ci.py and products/lsdb.py now call the shared function. Verified via direct "
     "test that both give identical results for the same tile. HOWEVER: importer.py's own copy "
     "(_variant_from_tile) was checked this session and found to be MATERIALLY DIFFERENT, not "
     "just a stylistic duplicate — see new Item #17. Consolidating all three into one function "
     "is NOT safe until #17 is resolved, since the two implementations may currently disagree "
     "on real tender-JSON data."),
    ("17", "CONFLICT (new, needs investigation)", "importer.py's variant inference reads different tile keys than products.rules.variant_from()", "OPEN",
     "Confirmed via direct grep 2026-09-08: importer.py's _variant_from_tile(tile) reads "
     "top-level tile keys lsdb_type / ci_type / variant (uses substring 'in' matching, and "
     "also resolves 'guardian' for Education) — this matches the tender extraction prompt's "
     "actual JSON contract, confirmed elsewhere this session: 'lsdb_type/ci_type are tile "
     "top-level (siblings of product), NOT inside fields.' By contrast, products.rules."
     "variant_from(tile) (the function ci.py/lsdb.py's from_tile() now call, consolidated "
     "this session under Item #7) reads ONLY tile.get('variant') or tile['fields']['basis'] "
     "(startswith 'acc' matching) — it NEVER checks lsdb_type/ci_type at all. If a real "
     "JSON-imported LSDB/CI tile sets lsdb_type/ci_type but not fields.basis (which per the "
     "extraction prompt's own contract is the NORMAL case, not an edge case), "
     "products.rules.variant_from() would silently default to 'standalone' even when the tile "
     "says 'Accelerator' — a real, possibly pre-existing bug, NOT introduced by this session's "
     "Item #7 dedup (the dedup only unified ci.py/lsdb.py's own already-matching logic; it did "
     "not touch importer.py or change which tile keys get read). NOT fixed this session — "
     "needs careful investigation of exactly how importer.py hands tiles to each product's "
     "from_tile() and whether _variant_from_tile()'s result is discarded, reused, or never "
     "actually reaches CICategory/LSDBCategory.variant at all. Deferred to next session, "
     "grouped with Item #5/#6 (also importer.py/tile-handling issues) and #14."),
    ("8", "RESOLVED", "Dead code: check_cover_type() / ALLOWED_COVER_TYPES", "RESOLVED 2026-09-08",
     "Removed from products/rules.py as part of the Item #1 (NRA) rewrite this session, after "
     "re-confirming zero call sites across every products/*.py file. ALLOWED_COVER_TYPES = "
     "['Multiple', 'Fixed Amount', 'Flat'] never matched any real cover-type list in use."),
    ("9", "RESOLVED", "Dead code: check_pct() / PCT_MIN/PCT_MAX", "RESOLVED 2026-09-08",
     "Removed from products/rules.py as part of the Item #1 (NRA) rewrite this session, after "
     "re-confirming zero call sites across every products/*.py file."),
    ("10", "NOTE (no action needed)", "ESCALATION_TYPES naming collision across modules", "REVIEWED — NOT A BUG",
     "rules/validation_lists.py's ESCALATION_TYPES (GIP/TIP flat field) and "
     "benefits/benefit_details.py's ESCALATION_TYPES (HCC waiver) are two completely different "
     "option lists sharing the same name in different modules. Confirmed NOT a functional bug — "
     "different Python namespaces, never actually collide at runtime. Kept as two distinct "
     "DropdownOptions columns here (ESCALATION_TYPES_GIPTIP / ESCALATION_TYPES_HCC) purely to "
     "avoid the same reader-confusion downstream. No code change needed; documentation-only, "
     "closed as reviewed."),
    ("11", "RESOLVED", "Premium Refund Option numeric ranges undocumented", "RESOLVED 2026-09-08",
     "Confirmed via direct xlwings read of the live TT — NONE of the PRO fields are "
     "continuous ranges as previously guessed (pro_period 0-50, two 0-100% spins). Real "
     "validation: Period = discrete {1,2,3}; Premium Definition = 2-item TEXT dropdown "
     "('Gross Premium' / 'Gross Premium Less CO and Cost of PRO'), not numeric at all; "
     "Share % = discrete list 25-100% by 5% (16 values); % of Premium = discrete list "
     "75-100% by 2.5% (11 values); Losses Carried Forward = Yes/No. setup_page.py's PRO card "
     "should be rebuilt as dropdowns, not free-range spinners. ONE sub-item remains open: "
     "PRO Loading itself (e.g. 0.03 for TIP) shows no list validation in the TT — appears to "
     "be a genuinely free-typed decimal with no confirmed cap; benefits/premium_refund.py "
     "has not yet been reviewed to confirm what (if anything) the Python app enforces on it."),
    ("12", "RESOLVED", "FC Parents/Parents In-Law CatInput-Save cols 140/141", "RESOLVED 2026-09-08",
     "Confirmed via direct grep of dataio/ctr_export.py's own code: it self-documents columns "
     "140/141 with the comment \"FC 'Parents' (140) / 'Parents In-Law' (141): blank in the "
     "tool (no formula)\" and explicitly skips writing anything to them (if c in (140, 141)). "
     "These columns are legacy/blank-by-design in the live TT — confirmed NOT something the "
     "Python app needs to populate. No code change needed."),
    ("", "RESOLVED", "Include ORB option count", "RESOLVED",
     "Confirmed as the correct 5-option list (No/ORB/ORB Lite/Simple ORB/Simple ORB Lite) in "
     "the current rules/validation_lists.py — earlier concern this was only a 2-option (No/Yes) "
     "field was based on a superseded snapshot."),
    ("", "RESOLVED", "CI per-option max-cover caps", "RESOLVED",
     "validation_lists.CI_MAX_COVER matches the docx spec and the live v39 Comprehensive_Plus "
     "figure (3,000,000) exactly."),
    ("", "RESOLVED", "GIP/TIP NRA choices", "RESOLVED",
     "NRA_CHOICES_GIPTIP (55, or 60-65, or Custom) matches the docx spec exactly."),
    ("14", "GAP (deferred to next session, merged with #5/#6)", "Custom-NRA per-member override exists but is unvalidated", "OPEN",
     "RE-SCOPED 2026-09-08 after a deeper check: validate_census() is currently only ever "
     "called on the MASTER_SHEET (see rules/validation.py's validate_quote()), and the master "
     "sheet's own columns (_MASTER_COLS) do NOT include an 'nra' field at all — only the "
     "per-product sheets (Member Data - GLA/FC/GIP/TIP) do. Adding a range-check for nra "
     "*inside* validate_census() today would be syntactically fine but functionally INERT — "
     "it would only ever see master-sheet rows where nra is always None, since nothing "
     "currently calls validate_census() on the per-product sheets at all. Rather than ship "
     "validation logic with zero runtime effect, this is deliberately deferred and merged with "
     "Item #5/#6 (importer -> benefit_details wiring) for the next session, since both are the "
     "same underlying question: which sheets/objects actually get validated, and how does "
     "category-level state (e.g. Custom NRA selected) reach the census validator. Real fix "
     "will need: (1) validate_census() extended to also run against the per-product sheets, "
     "or a new per-product-sheet validator; (2) the NRA range-check itself (straightforward, "
     "reuses rules/category_master_data.is_valid_nra()/nra_is_custom() already built for Item "
     "#1); (3) the harder 'required when category is Custom' cross-sheet rule, which needs "
     "each member's allocated category's own NRA setting piped in from "
     "quote.benefit(product_code, category_code).nra."),
    ("15", "RESOLVED", "Spouse Custom NRA — confirmed by design, not missing", "RESOLVED 2026-09-08",
     "User found and confirmed the live TT formula (Category Inputs sheet, Spouse-GLA NRA "
     "output cell): =IF(INDEX('Category Inputs'!$D$105:$W$105,1,B4)=\"Custom\", "
     "INDEX('Member Data - GLA'!A:U,A4+2,MATCH($O$3,'Member Data - GLA'!$2:$2,0)), "
     "INDEX('Category Inputs'!$D$105:$W$105,1,B4)). This proves the SP member sheet's lack of "
     "its own 'nra' column is DELIBERATE, not a gap: when a Spouse-GLA or Spouse-LSDB category "
     "has Custom NRA selected, the engine does NOT look for a spouse-specific per-member NRA "
     "at all — it reaches into 'Member Data - GLA' and reuses that SAME member's own GLA NRA "
     "value instead (a spouse's NRA is inherited from the underlying member's GLA cover, not "
     "entered independently). Implication for the PySide6 rebuild: when validating/pricing a "
     "Spouse - GLA or Spouse - LSDB category with Custom NRA, rules/member_data.py or the "
     "pricing/export layer must look up that member's GLA-sheet nra value (matched by member "
     "row), NOT require or expect a new nra field on the SP sheet. No new column should be "
     "added to _SP_COLS — that would be architecturally wrong per this confirmed TT behaviour."),
    ("16", "RESOLVED", "PREMIUM_DEFINITIONS hardcoded wrong in benefits/premium_refund.py", "RESOLVED 2026-09-08",
     "Fixed via a single targeted string replacement in benefits/premium_refund.py: "
     "PREMIUM_DEFINITIONS = ['Gross Premium', 'Net Premium'] -> ['Gross Premium', 'Gross "
     "Premium Less CO and Cost of PRO'], matching the live TT's actual dropdown exactly. "
     "Verified the corrected list loads cleanly, the dataclass default ('Gross Premium') still "
     "resolves against it, and the full test suite passes (8/8). Promoted to live."),
    ("", "RESOLVED", "PRO applies to exactly 6 products, not all 15", "RESOLVED",
     "benefits/premium_refund.py's PRO_PRODUCTS = ['GLA','LSDB','CI','GIP','FC','TIP'] matches "
     "the live TT's Category Inputs structure exactly (rows ~19-27 show one PRO sub-row per "
     "product for precisely these 6) — no discrepancy found."),
    ("13", "RESOLVED", "Cover Type option text — casing/spacing differs from live TT", "RESOLVED 2026-09-08",
     "Fixed via two targeted string replacements in rules/validation_lists.py: "
     "COVER_IN_MEMBER_DATA and COVER_AGE_BANDS now match the live TT's Cover_Type/Cover_TI "
     "named ranges exactly ('Cover in member data', 'Age Bands(Cover in Member data)'). Since "
     "every product file imports these as VL.COVER_TYPES_STD etc. rather than re-typing the "
     "string, the fix propagated automatically to every product — no other file needed "
     "touching. Verified via direct re-import (all 3 affected lists show TT-exact text) and "
     "the full test suite (8/8 pass). Promoted to live."),
]
OPEN_ITEMS_HEADER = ["ref", "category", "title", "status", "detail"]

print("Dropdown groups:", len(DROPDOWNS), "| Cross-field rules:", len(CROSS_FIELD_RULES),
      "| Open items:", len(OPEN_ITEMS))

# ============================================================================
# WORKBOOK BUILD
# ============================================================================
HEADER_FILL = PatternFill("solid", fgColor="00664F")
HEADER_FONT = Font(color="FFFFFF", bold=True)
CONFLICT_FILL = PatternFill("solid", fgColor="FFC7CE")   # red-ish
GAP_FILL = PatternFill("solid", fgColor="FFEB9C")        # amber
RESOLVED_FILL = PatternFill("solid", fgColor="C6EFCE")   # green
THIN = Side(style="thin", color="D0D0D0")
BORDER = Border(left=THIN, right=THIN, top=THIN, bottom=THIN)


def _write_table(ws, header, rows, start_row=1, freeze=True, wrap_cols=None):
    wrap_cols = wrap_cols or set()
    for c, h in enumerate(header, start=1):
        cell = ws.cell(row=start_row, column=c, value=h)
        cell.fill = HEADER_FILL
        cell.font = HEADER_FONT
        cell.border = BORDER
        cell.alignment = Alignment(horizontal="center", vertical="center", wrap_text=True)
    for r, row in enumerate(rows, start=start_row + 1):
        for c, val in enumerate(row, start=1):
            cell = ws.cell(row=r, column=c, value=val)
            cell.border = BORDER
            wrap = (c - 1) in wrap_cols
            cell.alignment = Alignment(vertical="top", wrap_text=wrap)
    if freeze:
        ws.freeze_panes = ws.cell(row=start_row + 1, column=1)
    return start_row + len(rows)


def _autosize(ws, widths):
    for i, w in enumerate(widths, start=1):
        ws.column_dimensions[get_column_letter(i)].width = w


def build_workbook():
    wb = openpyxl.Workbook()
    wb.remove(wb.active)

    # ---- ReadMe ----
    ws = wb.create_sheet("ReadMe")
    lines = [
        "Tender Tool — Category Inputs Master Validation Workbook",
        f"Generated: {datetime.now():%Y-%m-%d %H:%M}",
        "",
        "Purpose: single human-editable source of truth for every Category Inputs (per-product",
        "benefit) field, dropdown option list, numeric cap, and cross-field dependency in the",
        "PySide6 Tender Summary Tool. Mirrors the architecture already built for the Scheme page:",
        "",
        "  THIS workbook (edit here)",
        "      -> category_to_parquet.py (converter)",
        "      -> category_fields.parquet / category_detail_fields.parquet /",
        "         category_dropdowns.parquet / category_keyed_caps.parquet /",
        "         category_cross_field_rules.parquet",
        "      -> rules/category_master_data.py (loader, fails loudly if parquet missing)",
        "      -> products/rules.py + products/*.py + ui/benefit_model.py + ui/detail_page.py",
        "",
        "Sheets:",
        "  Fields            - one row per (product, field). Cover Type, Benefit Multiple, NRA,",
        "                      Include ORB, etc. for all 15 registered products.",
        "  DetailFields      - the rich per-category GIP/TIP + Extended Family Cover fields",
        "                      (benefits/benefit_details.py) — currently UNVALIDATED, see OpenItems #5.",
        "  DropdownOptions   - one column per named option group referenced from Fields/DetailFields.",
        "  KeyedTables       - numeric caps that vary by another field's value (e.g. CI's maximum",
        "                      cover depends on Product option; Benefit Multiple max depends on",
        "                      product); also the NRA-bounds CONFLICT laid out side by side.",
        "  CrossFieldRules   - enabled_when / visible_when dependencies (which field greys out",
        "                      until another field is set).",
        "  OpenItems         - every confirmed conflict, gap, dead-code note, and business-confirm",
        "                      question found during the 2026-09-08 diagnosis. Update the Status",
        "                      column as each is actually resolved — do NOT delete rows, so the",
        "                      history of what was found/fixed stays intact.",
        "",
        "Colour key (OpenItems sheet): red = CONFLICT (code actively disagrees with itself),",
        "amber = GAP (missing validation), green = RESOLVED.",
        "",
        "IMPORTANT: several OpenItems are still OPEN and need either a direct Tech Tool xlwings",
        "check or a business-side confirmation before this sheet should be treated as fully",
        "authoritative the way tender_tool_master_validations.xlsx now is for the Scheme page.",
    ]
    for i, line in enumerate(lines, start=1):
        cell = ws.cell(row=i, column=1, value=line)
        if i == 1:
            cell.font = Font(bold=True, size=14)
        elif line.strip() == "":
            pass
        elif not line.startswith(" "):
            cell.font = Font(bold=True)
    _autosize(ws, [110])

    # ---- Fields ----
    ws = wb.create_sheet("Fields")
    _write_table(ws, FIELDS_HEADER, FIELDS, wrap_cols={14, 15})  # notes, enabled_when wrap
    _autosize(ws, [22, 26, 12, 26, 26, 20, 8, 8, 26, 8, 8, 28, 9, 14, 22, 60])

    # ---- DetailFields ----
    ws = wb.create_sheet("DetailFields")
    _write_table(ws, DETAIL_HEADER, DETAIL_FIELDS, wrap_cols={7})
    _autosize(ws, [22, 14, 30, 34, 8, 22, 12, 55])

    # ---- DropdownOptions (one named column per group, self-check COUNTA row) ----
    ws = wb.create_sheet("DropdownOptions")
    groups = sorted(DROPDOWNS.keys())
    for c, g in enumerate(groups, start=1):
        cell = ws.cell(row=1, column=c, value=g)
        cell.fill = HEADER_FILL; cell.font = HEADER_FONT
        cell.alignment = Alignment(horizontal="center", wrap_text=True)
        cell.border = BORDER
    max_len = max(len(v) for v in DROPDOWNS.values())
    for c, g in enumerate(groups, start=1):
        vals = DROPDOWNS[g]
        for r, v in enumerate(vals, start=2):
            cell = ws.cell(row=r, column=c, value=v)
            cell.border = BORDER
        col_letter = get_column_letter(c)
        # self-check row: COUNTA formula just under the header block, well below any data
        chk_row = max_len + 3
        ws.cell(row=chk_row, column=c,
                 value=f"=COUNTA({col_letter}2:{col_letter}{max_len + 1})").border = BORDER
    ws.cell(row=max_len + 3, column=0 + 1 if groups else 1)  # noop guard
    ws.cell(row=1, column=len(groups) + 2, value="<- self-check row (COUNTA) a few rows below the longest list")
    _autosize(ws, [24] * len(groups) + [4, 60])
    ws.freeze_panes = "A2"

    # ---- KeyedTables ----
    ws = wb.create_sheet("KeyedTables")
    r = _write_table(ws, ["product_option", "max_cover"], CI_MAX_COVER, start_row=2)
    ws.cell(row=1, column=1, value="CI_MAX_COVER — keyed by Product option").font = Font(bold=True, size=12)
    r2 = r + 3
    _write_table(ws, ["product", "benefit_multiple_max"], BENEFIT_MULTIPLE_MAX, start_row=r2 + 1)
    ws.cell(row=r2, column=1, value="BENEFIT_MULTIPLE_MAX — keyed by product").font = Font(bold=True, size=12)
    r3 = r2 + 1 + len(BENEFIT_MULTIPLE_MAX) + 3
    _write_table(ws, ["product", "max_cover", "soft_warn_not_hard_error"], MAX_COVER_CAP, start_row=r3 + 1)
    ws.cell(row=r3, column=1, value="MAX_COVER_CAP — keyed by product (soft=TRUE means warn/non-standard, not a hard block)").font = Font(bold=True, size=12)
    r4 = r3 + 1 + len(MAX_COVER_CAP) + 3
    _write_table(ws, ["field", "validation_type", "option_group", "notes"], NRA_RESOLUTION, start_row=r4 + 1, wrap_cols={3})
    ws.cell(row=r4, column=1, value="NRA — RESOLVED 2026-09-08. Discrete list, not a typed numeric range. See OpenItems #1 (now Resolved).").font = Font(bold=True, size=12)
    for cell_row in (r4,):
        ws.cell(row=cell_row, column=1).fill = RESOLVED_FILL
    r5 = r4 + 1 + len(NRA_RESOLUTION) + 3
    _write_table(ws, ["field", "options_group", "notes"], PRO_TABLES, start_row=r5 + 1, wrap_cols={2})
    ws.cell(row=r5, column=1, value="Premium Refund Option (PRO) — RESOLVED 2026-09-08 via direct TT read. See OpenItems #11 (now Resolved).").font = Font(bold=True, size=12)
    for cell_row in (r5,):
        ws.cell(row=cell_row, column=1).fill = RESOLVED_FILL
    _autosize(ws, [46, 20, 30, 60])

    # ---- CrossFieldRules ----
    ws = wb.create_sheet("CrossFieldRules")
    _write_table(ws, CROSS_FIELD_HEADER, CROSS_FIELD_RULES, wrap_cols={0, 1, 5})
    _autosize(ws, [55, 45, 20, 20, 30, 65])

    # ---- OpenItems ----
    ws = wb.create_sheet("OpenItems")
    last_row = _write_table(ws, OPEN_ITEMS_HEADER, OPEN_ITEMS, wrap_cols={4})
    for i, row in enumerate(OPEN_ITEMS, start=2):
        category = row[1]
        status = row[3]
        fill = None
        if status == "RESOLVED":
            fill = RESOLVED_FILL
        elif category == "CONFLICT":
            fill = CONFLICT_FILL
        elif category in ("GAP", "CLEANUP", "BUSINESS CONFIRM"):
            fill = GAP_FILL
        if fill:
            for c in range(1, len(OPEN_ITEMS_HEADER) + 1):
                ws.cell(row=i, column=c).fill = fill
    _autosize(ws, [6, 16, 42, 18, 90])

    wb.save(OUT_PATH)
    print(f"\nSaved: {OUT_PATH}")
    print(f"Sheets: {wb.sheetnames}")


if __name__ == "__main__":
    build_workbook()
