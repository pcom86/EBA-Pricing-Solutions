"""FINAL-3 conditional-state persistence and CTR evidence against the PySide reference."""
from __future__ import annotations

import io
import os
import sys

import _support as S


def _export_workbook(state, quote):
    from dataio.ctr_export import export_ctr
    from openpyxl import load_workbook

    content = io.BytesIO()
    export_ctr(state, quote, content)
    content.seek(0)
    return load_workbook(content, data_only=False)


def _flat_column(code, variant, field):
    import dataio.ctr_catinput_layout as layout
    import dataio.ctr_export as exporter

    for column, (product_code, product_variant) in exporter._block_map().items():
        if (
            product_code == code
            and product_variant == variant
            and exporter._attr_for(layout.ROW3[column]) == field
        ):
            return column
    raise AssertionError(f"No CatInput mapping for {code}/{variant}/{field}")


def test_conditional_details_survive_state_roundtrip_and_ctr_export():
    from benefits.benefit_details import (
        AgeBand,
        ExtFCBenefit,
        GIPTIPBenefit,
    )
    from core.app_state import SchemeState
    from dataio.state_persistence import load_state_any, save_state_bytes
    from orb_details import OrbProductDetail, OrbFlexCategory
    import products
    import dataio.ctr_catinput_layout as layout
    import dataio.ctr_export as exporter

    state = SchemeState()
    category = state.add_category("FINAL-3 rich synthetic")
    quote = state.active_quote()
    quote.set_variant("LSDB", "standalone")
    quote.set_variant("CI", "standalone")
    for code in (
        "GIP", "TIP", "Extended Family Cover", "FC", "GLA", "LSDB", "CI",
        "Spouse - GLA", "Spouse - LSDB", "Terminal Illness Cover",
        "Accidental Death", "Accidental Disability", "Dismemberment",
        "Spouses & Children's Income Cover",
    ):
        quote.set_allocated(code, category.code, True)

    multiple_cases = (
        ("GLA", None),
        ("LSDB", "standalone"),
        ("CI", "standalone"),
        ("Spouse - GLA", None),
        ("Spouse - LSDB", None),
        ("Terminal Illness Cover", None),
        ("Accidental Death", None),
        ("Accidental Disability", None),
        ("Dismemberment", None),
    )
    for code, variant in multiple_cases:
        product = products.get(code)
        benefit = quote.benefit(code, category.code)
        cover_type = next(field for field in product.fields_for(variant) if field.key == "cover_type")
        multiple = next(field for field in product.fields_for(variant) if field.key == "benefit_multiple")
        benefit.cover_type = "Multiple"
        benefit.benefit_multiple = 7.25
        benefit.cover_type = next(choice for choice in cover_type.choices if choice != "Multiple")
        assert not multiple.is_enabled(benefit)

    for code in ("GLA", "Spouse - GLA", "Spouses & Children's Income Cover"):
        benefit = quote.benefit(code, category.code)
        benefit.deferred_retirals = True
        benefit.deferred_retirement_age = 99
        benefit.deferred_retirals = False
        age_field = next(field for field in products.get(code).fields if field.key == "deferred_retirement_age")
        assert not age_field.is_enabled(benefit)

    lsdb = quote.benefit("LSDB", category.code)
    installment = next(
        field for field in products.get("LSDB").fields_for("standalone")
        if field.key == "lsdb_installment_period"
    )
    lsdb.include_installments = True
    lsdb.lsdb_installment_period = next(choice for choice in installment.choices if choice != "40")
    lsdb.include_installments = False
    assert not installment.is_enabled(lsdb)

    ci = quote.benefit("CI", category.code)
    ci_fields = products.get("CI").fields_for("standalone")
    product_option = next(field for field in ci_fields if field.key == "product_option")
    conversion_option = next(field for field in ci_fields if field.key == "include_conversion_option")
    enabled_option = None
    restricted_option = None
    for choice in product_option.choices:
        ci.product_option = choice
        if conversion_option.is_enabled(ci):
            enabled_option = enabled_option or choice
        else:
            restricted_option = restricted_option or choice
    assert enabled_option is not None
    assert restricted_option is not None
    ci.product_option = enabled_option
    ci.include_conversion_option = True
    ci.product_option = restricted_option
    reinstatement = next(
        field for field in ci_fields if field.key == "reinstatement_period"
    )
    ci.reinstatement_of_gla_cover = True
    ci.reinstatement_period = next(choice for choice in reinstatement.choices if choice != "30 days")
    ci.reinstatement_of_gla_cover = False
    assert not conversion_option.is_enabled(ci)
    assert not reinstatement.is_enabled(ci)

    for code in ("GLA", "Spouse - GLA"):
        benefit = quote.benefit(code, category.code)
        benefit.include_conversion_option = True
        benefit.include_cover_to_continue = True
        benefit.ctc_definition = "Synergy 1 yr payout"
        benefit.include_conversion_option = False

    gip = GIPTIPBenefit(
        waiver_pct_specified="N/A",
        employer_waiver=21.25,
        employee_waiver=8.75,
    )
    gip.hcc.include = "No"
    gip.hcc.payment_period_months = 24
    gip.hcc.nominal_amount = 45678.25
    gip.hcc.escalation_pct = 2.5
    quote.benefit_details.setdefault("GIP", {})[category.code] = gip

    tip = GIPTIPBenefit(
        waiver_pct_specified="N/A",
        employer_waiver=13.5,
        employee_waiver=6.25,
    )
    tip.hcc.include = "No"
    tip.hcc.payment_period_months = 36
    tip.hcc.nominal_amount = 32109.75
    tip.hcc.escalation_pct = 1.75
    quote.benefit_details.setdefault("TIP", {})[category.code] = tip

    extended_family = ExtFCBenefit(
        ext_parents_selected="No",
        ext_other_fam_selected="No",
        extended_parent_dist_available="Yes",
        extended_family_dist_available="Yes",
        parent_bands=[AgeBand(30, 64, 12345.0)],
        family_bands=[AgeBand(6, 21, 23456.0)],
    )
    quote.benefit_details.setdefault("Extended Family Cover", {})[category.code] = extended_family

    family_cover = quote.benefit("FC", category.code)
    family_cover.family_unit = "Member, Spouse & Child"
    family_cover.insured_spouse = 53210
    family_cover.child_14_plus = 41234
    family_cover.child_6_13 = 32109
    family_cover.child_2_5 = 12345
    family_cover.child_under_2 = 11234
    family_cover.child_stillborn = 10123
    family_cover.family_unit = "Member"

    for code in ("GLA", "LSDB", "CI"):
        quote.benefit(code, category.code).include_orb = "ORB"
    orb_values = {
        "GLA": (-1.25, -2.5),
        "LSDB": (-4.25, -5.5),
        "CI": (-7.25, -8.5),
    }
    for code, (level_change, voluntary_flex) in orb_values.items():
        quote.benefit_details.setdefault(code, {})[category.code] = OrbProductDetail(
            max_level_change=level_change,
            max_voluntary_flex=voluntary_flex,
            flex_categories=[
                OrbFlexCategory("A", 3.75),
                OrbFlexCategory("B"),
                OrbFlexCategory("C"),
                OrbFlexCategory("D"),
            ],
        )
    for code in ("GLA", "LSDB", "CI"):
        quote.benefit(code, category.code).include_orb = "No"

    reopened = load_state_any(save_state_bytes(state))
    reopened_quote = reopened.active_quote()
    restored_gip = reopened_quote.benefit_details["GIP"][category.code]
    restored_tip = reopened_quote.benefit_details["TIP"][category.code]
    restored_extended_family = reopened_quote.benefit_details["Extended Family Cover"][category.code]
    restored_family_cover = reopened_quote.benefit("FC", category.code)
    restored_ci = reopened_quote.benefit("CI", category.code)
    restored_lsdb = reopened_quote.benefit("LSDB", category.code)
    restored_orbs = {
        code: reopened_quote.benefit_details[code][category.code]
        for code in ("GLA", "LSDB", "CI")
    }
    workbook = _export_workbook(reopened, reopened_quote)
    catinput = workbook["CatInput-Save"]

    assert restored_gip.employer_waiver == 21.25
    assert restored_gip.employee_waiver == 8.75
    assert restored_gip.hcc.include == "No"
    assert restored_gip.hcc.nominal_amount == 45678.25
    assert restored_tip.employer_waiver == 13.5
    assert restored_tip.hcc.include == "No"
    assert restored_tip.hcc.nominal_amount == 32109.75
    assert restored_extended_family.ext_parents_selected == "No"
    assert restored_extended_family.ext_other_fam_selected == "No"
    assert restored_extended_family.parent_bands[0].cover == 12345.0
    assert restored_extended_family.family_bands[0].cover == 23456.0

    assert catinput.cell(4, 180).value == 21.25
    assert catinput.cell(4, 181).value == 8.75
    assert catinput.cell(4, 240).value == "N/A"
    assert catinput.cell(4, 192).value == "No"
    assert catinput.cell(4, 193).value == 24
    assert catinput.cell(4, 195).value == 45678.25
    assert catinput.cell(4, 222).value == 13.5
    assert catinput.cell(4, 223).value == 6.25
    assert catinput.cell(4, 242).value == "N/A"
    assert catinput.cell(4, 234).value == "No"
    assert catinput.cell(4, 235).value == 36
    assert catinput.cell(4, 237).value == 32109.75
    assert catinput.cell(4, 245).value == "No"
    assert catinput.cell(4, 246).value == "No"
    assert catinput.cell(4, 249).value == "Yes"
    assert catinput.cell(4, 250).value == "Yes"
    assert catinput.cell(4, 251).value == "30, 64, 12345"
    assert catinput.cell(4, 252).value == "6, 21, 23456"
    assert [catinput.cell(4, column).value for column in range(148, 154)] == [
        53210, 41234, 32109, 12345, 11234, 10123
    ]
    for code, variant in multiple_cases:
        restored = reopened_quote.benefit(code, category.code)
        assert restored.benefit_multiple == 7.25
        assert catinput.cell(
            4,
            _flat_column(code, variant, "benefit_multiple"),
        ).value is None
    assert catinput.cell(4, _flat_column("GLA", None, "deferred_retirement_age")).value == 99
    for code in ("Spouse - GLA", "Spouses & Children's Income Cover"):
        restored = reopened_quote.benefit(code, category.code)
        assert restored.deferred_retirement_age == 99
        assert not any(
            mapped_code == code
            and exporter._attr_for(layout.ROW3[column]) == "deferred_retirement_age"
            for column, (mapped_code, _variant) in exporter._block_map().items()
        )
    assert restored_lsdb.lsdb_installment_period == lsdb.lsdb_installment_period
    assert catinput.cell(4, _flat_column("LSDB", "standalone", "lsdb_installment_period")).value == lsdb.lsdb_installment_period
    assert restored_ci.include_conversion_option
    assert restored_ci.reinstatement_period == ci.reinstatement_period
    assert catinput.cell(4, _flat_column("CI", "standalone", "include_conversion_option")).value == "Yes"
    assert catinput.cell(4, _flat_column("CI", "standalone", "reinstatement_period")).value == ci.reinstatement_period
    for code in ("GLA", "Spouse - GLA"):
        assert catinput.cell(4, _flat_column(code, None, "ctc_definition")).value == "Synergy 1 yr payout"

    assert restored_family_cover.family_unit == "Member"
    assert restored_family_cover.insured_spouse == 53210
    assert restored_orbs["GLA"].max_level_change == -1.25
    assert restored_orbs["GLA"].max_voluntary_flex == -2.5
    assert restored_orbs["GLA"].flex_categories[0].multiple == 3.75
    assert restored_orbs["LSDB"].max_level_change == -4.25
    assert restored_orbs["LSDB"].max_voluntary_flex == -5.5
    assert restored_orbs["CI"].max_level_change == -7.25
    assert restored_orbs["CI"].max_voluntary_flex == -8.5
    orb_values = [
        catinput.cell(row, column).value
        for row in range(27, 47)
        for column in range(1, 41)
    ]
    assert not {-1.25, -2.5, -4.25, -5.5, -7.25, -8.5}.intersection(orb_values)


def test_pyside_conditional_widgets_disable_dependents_without_clearing_values():
    S.qt_app()
    from PySide6.QtCore import QModelIndex
    from PySide6.QtGui import QDoubleValidator, QValidator
    from PySide6.QtWidgets import (
        QComboBox,
        QLineEdit,
        QStyleOptionViewItem,
        QTableWidget,
        QTableWidgetItem,
    )
    from ui.detail_page import DetailBenefitPage
    from ui.delegates import InputTableCellDelegate
    from orb_card import OrbCardMixin
    from PySide6.QtWidgets import QFrame

    def combo(value):
        control = QComboBox()
        control.addItems(["N/A", "No", "Yes"])
        control.setCurrentText(value)
        return control

    income = type("IncomeGateProbe", (), {})()
    income._has_extended = True
    income._w_pct = combo("N/A")
    income._w_employer = QLineEdit("21.25")
    income._w_employee = QLineEdit("8.75")
    income._h_inc = combo("No")
    income._h_period = QLineEdit("24")
    income._h_ptype = combo("Nominal Amount")
    income._h_nom = QLineEdit("45678.25")
    income._h_esc_type = combo("Same as Core")
    income._h_esc_pct = QLineEdit("2.5")
    DetailBenefitPage._apply_giptip_gating(income)
    assert not income._w_employer.isEnabled()
    assert not income._w_employee.isEnabled()
    assert not income._h_period.isEnabled()
    assert not income._h_nom.isEnabled()
    assert income._w_employer.text() == "21.25"
    assert income._h_nom.text() == "45678.25"

    family = type("ExtendedFamilyGateProbe", (), {})()
    family._x_parents = combo("No")
    family._x_pdist = combo("Yes")
    family._x_ptbl = QTableWidget(1, 3)
    family._x_ptbl.setItem(0, 2, QTableWidgetItem("12345"))
    family._x_other = combo("No")
    family._x_fdist = combo("Yes")
    family._x_ftbl = QTableWidget(1, 3)
    DetailBenefitPage._apply_extfc_gating(family)
    assert not family._x_pdist.isEnabled()
    assert not family._x_ptbl.isEnabled()
    assert not family._x_fdist.isEnabled()
    assert not family._x_ftbl.isEnabled()
    assert family._x_pdist.currentText() == "Yes"
    assert family._x_ptbl.item(0, 2).text() == "12345"

    orb_sections = {
        key: QFrame()
        for key in ("_structure_card", "_age_rates_card", "_flex_risk_card", "_flex_categories_card")
    }
    orb_probe = type("OrbGateProbe", (), {})()
    orb_probe._orb_w = {
        **orb_sections,
        "include_orb_combo": combo("No"),
    }
    OrbCardMixin._apply_orb_gating(orb_probe)
    assert all(orb_probe._orb_w[key].isHidden() for key in orb_sections)

    gate_host = type("GateHost", (), {"_touch": lambda *_: None})()
    signed_input = DetailBenefitPage._num(gate_host, -1.25)
    signed_input.setText("-1.25")
    assert signed_input.validator() is None
    assert OrbCardMixin._orb_parse_float("-1.25") == -1.25

    flex_editor = InputTableCellDelegate().createEditor(
        None,
        QStyleOptionViewItem(),
        QModelIndex(),
    )
    flex_validator = flex_editor.validator()
    assert isinstance(flex_validator, QDoubleValidator)
    assert (flex_validator.bottom(), flex_validator.top(), flex_validator.decimals()) == (
        0.0, 1e9, 4
    )
    assert flex_validator.validate("-1.0", 4)[0] == QValidator.Invalid


def test_python_ctr_dependency_edges_export_without_gla_prerequisite():
    from core.app_state import SchemeState
    import dataio.ctr_catinput_layout as layout

    edges = (
        ("Terminal Illness Cover", None, 11),
        ("Accidental Death", None, 12),
        ("Accidental Disability", None, 13),
        ("Dismemberment", None, 14),
        ("LSDB", "accelerator", 3),
        ("CI", "accelerator", 4),
    )
    for product, variant, column in edges:
        state = SchemeState()
        category = state.add_category(f"FINAL-3 {product}")
        quote = state.active_quote()
        if variant is not None:
            quote.set_variant(product, variant)
        quote.set_allocated(product, category.code, True)
        workbook = _export_workbook(state, quote)
        catinput = workbook["CatInput-Save"]
        row = layout.CAT_ROW0 + 1
        assert catinput.cell(row, 2).value == "No"
        assert catinput.cell(row, column).value == "Yes"

        quote.set_allocated("GLA", category.code, True)
        workbook = _export_workbook(state, quote)
        catinput = workbook["CatInput-Save"]
        assert catinput.cell(row, 2).value == "Yes"
        assert catinput.cell(row, column).value == "Yes"

        quote.set_allocated("GLA", category.code, False)
        workbook = _export_workbook(state, quote)
        catinput = workbook["CatInput-Save"]
        assert catinput.cell(row, 2).value == "No"
        assert catinput.cell(row, column).value == "Yes"


def test_ctc_blanks_are_not_required_and_disabled_values_still_export():
    import products
    from core.app_state import SchemeState
    from dataio.state_persistence import load_state_any, save_state_bytes
    import dataio.ctr_catinput_layout as layout

    state = SchemeState()
    stale_category = state.add_category("FINAL-3 CTC stale")
    blank_category = state.add_category("FINAL-3 CTC blank")
    quote = state.active_quote()
    ctc_specs = {}
    for code in ("GLA", "Spouse - GLA"):
        product = products.get(code)
        ctc_spec = next(field for field in product.fields if field.key == "ctc_definition")
        ctc_specs[code] = ctc_spec
        assert ctc_spec.choices
        quote.set_allocated(code, stale_category.code, True)
        stale = quote.benefit(code, stale_category.code)
        stale.include_conversion_option = True
        stale.include_cover_to_continue = True
        stale.ctc_definition = "Synergy 1 yr payout"
        stale.include_conversion_option = False

        quote.set_allocated(code, blank_category.code, True)
        blank = quote.benefit(code, blank_category.code)
        blank.include_conversion_option = False
        blank.include_cover_to_continue = True
        blank.ctc_definition = ""

        assert not ctc_spec.is_enabled(stale)
        assert not ctc_spec.is_enabled(blank)
        for benefit in (stale, blank):
            assert not any(
                issue.field == "ctc_definition"
                for issue in product.validate_fields(benefit, stale_category.code)
            )

    reopened = load_state_any(save_state_bytes(state))
    workbook = _export_workbook(reopened, reopened.active_quote())
    catinput = workbook["CatInput-Save"]
    expected_cells = ((31, "GLA"), (68, "Spouse - GLA"))
    for column, code in expected_cells:
        assert catinput.cell(4, column).value == "Synergy 1 yr payout"
        assert catinput.cell(5, column).value == layout.CATINPUT_DEFAULTS[column]
