"""
DEV integration tests for age-band validation.
"""

import os
import sys
import importlib.util
from dataclasses import dataclass
from datetime import date

from _support import PYTHON_APP_ROOT

ROOT = str(PYTHON_APP_ROOT)


from PySide6.QtWidgets import (
    QApplication,
    QMessageBox,
    QTableWidget,
    QTableWidgetItem,
)

from core.app_state import SchemeState
from core.categories import CategorySet
from benefits import benefit_details as BD
from orb_details import OrbAgeBand, OrbProductDetail
from rules import age_band_integration as INTEGRATION


def load_module(name, relative_path):
    path = os.path.join(
        ROOT,
        relative_path,
    )

    spec = importlib.util.spec_from_file_location(
        name,
        path,
    )

    module = importlib.util.module_from_spec(
        spec
    )

    sys.modules[name] = module
    spec.loader.exec_module(module)

    return module


validation = load_module(
    "validation_dev_age_bands_test",
    os.path.join(
        "rules",
        "validation.py",
    ),
)

age_dialog = load_module(
    "age_benefit_dialog_dev_age_bands_test",
    os.path.join(
        "ui",
        "age_benefit_dialog.py",
    ),
)

orb_card = load_module(
    "orb_card_dev_age_bands_test",
    "orb_card.py",
)


app = (
    QApplication.instance()
    or QApplication([])
)


def issue_messages(issues):
    return [
        issue.message
        for issue in issues
    ]


def test_extfc_valid_defaults():
    detail = BD.ExtFCBenefit()

    issues = INTEGRATION.validate_extfc_bands(
        "Extended Family Cover",
        detail,
        1000,
    )

    assert issues == []


def test_extfc_parent_shared_boundary_overlap():
    detail = BD.ExtFCBenefit()

    detail.parent_bands = [
        BD.AgeBand(30, 64, 10000),
        BD.AgeBand(64, 74, 15000),
    ]

    issues = INTEGRATION.validate_extfc_bands(
        "Extended Family Cover",
        detail,
        1000,
    )

    assert any(
        "Band 2 overlaps Band 1"
        in message
        for message in issue_messages(issues)
    )

    assert any(
        issue.field.startswith("parent_bands.1")
        for issue in issues
    )


def test_extfc_family_reverse_range():
    detail = BD.ExtFCBenefit()

    detail.family_bands = [
        BD.AgeBand(20, 10, 10000),
    ]

    issues = INTEGRATION.validate_extfc_bands(
        "Extended Family Cover",
        detail,
        1000,
    )

    assert any(
        "must not exceed"
        in message
        for message in issue_messages(issues)
    )


def test_extfc_partial_row():
    detail = BD.ExtFCBenefit()

    detail.parent_bands = [
        BD.AgeBand(30, None, 10000),
    ]

    issues = INTEGRATION.validate_extfc_bands(
        "Extended Family Cover",
        detail,
        1000,
    )

    assert any(
        "requires an end age"
        in message
        for message in issue_messages(issues)
    )


def test_extfc_gap_allowed():
    detail = BD.ExtFCBenefit()

    detail.family_bands = [
        BD.AgeBand(0, 5, 10000),
        BD.AgeBand(7, 10, 20000),
    ]

    issues = INTEGRATION.validate_extfc_bands(
        "Extended Family Cover",
        detail,
        1000,
    )

    assert issues == []


def test_orb_valid_thresholds():
    detail = OrbProductDetail(
        age_bands=[
            OrbAgeBand(15),
            OrbAgeBand(20),
            OrbAgeBand(30),
        ]
    )

    issues = INTEGRATION.validate_orb_age_bands(
        "GLA",
        detail,
        1000,
    )

    assert issues == []


def test_orb_duplicate_threshold():
    detail = OrbProductDetail(
        age_bands=[
            OrbAgeBand(15),
            OrbAgeBand(15),
            OrbAgeBand(30),
        ]
    )

    issues = INTEGRATION.validate_orb_age_bands(
        "GLA",
        detail,
        1000,
    )

    assert any(
        "must be greater"
        in message
        for message in issue_messages(issues)
    )

    assert any(
        issue.field == "age_bands.1.start_age"
        for issue in issues
    )


def test_orb_internal_blank_threshold():
    detail = OrbProductDetail(
        age_bands=[
            OrbAgeBand(15),
            OrbAgeBand(None),
            OrbAgeBand(30),
        ]
    )

    issues = INTEGRATION.validate_orb_age_bands(
        "GLA",
        detail,
        1000,
    )

    assert any(
        "blank between populated thresholds"
        in message
        for message in issue_messages(issues)
    )


def test_validate_quote_extfc_integration():
    state = SchemeState()
    state.categories = CategorySet.of("Category A")

    category_code = state.categories.items[0].code
    quote = state.active_quote()

    quote.set_allocated(
        "Extended Family Cover",
        category_code,
        True,
    )

    detail = BD.ExtFCBenefit()

    detail.parent_bands = [
        BD.AgeBand(30, 64, 10000),
        BD.AgeBand(64, 74, 15000),
    ]

    quote.benefit_details.setdefault(
        "Extended Family Cover",
        {},
    )[category_code] = detail

    issues = validation.validate_quote(
        quote.scheme,
        state.categories,
        quote,
        include_members=False,
    )

    assert any(
        issue.area == "Extended Family Cover"
        and "overlaps" in issue.message
        for issue in issues
    )


def test_validate_quote_orb_integration():
    state = SchemeState()
    state.categories = CategorySet.of("Category A")

    category_code = state.categories.items[0].code
    quote = state.active_quote()

    quote.set_allocated(
        "GLA",
        category_code,
        True,
    )

    detail = OrbProductDetail(
        age_bands=[
            OrbAgeBand(15),
            OrbAgeBand(14),
        ]
    )

    quote.benefit_details.setdefault(
        "GLA",
        {},
    )[category_code] = detail

    issues = validation.validate_quote(
        quote.scheme,
        state.categories,
        quote,
        include_members=False,
    )

    assert any(
        issue.area == "GLA"
        and "must be greater" in issue.message
        for issue in issues
    )


def test_age_dialog_rejects_overlap_before_insert():
    @dataclass
    class Category:
        code: int
        name: str

    dialog = age_dialog.AgeBenefitDialog(
        sheet_name="GLA",
        columns=[
            (
                None,
                "GLA Cover",
                "calc",
            )
        ],
        rows=[],
        categories=[
            Category(
                1000,
                "Category A",
            )
        ],
        calc_date=date(
            2026,
            10,
            21,
        ),
    )

    warnings = []
    original_warning = QMessageBox.warning

    try:
        QMessageBox.warning = staticmethod(
            lambda *args: warnings.append(
                str(args[-1])
            )
        )

        dialog.b_min.setValue(0)
        dialog.b_max.setValue(15)
        dialog.b_value.setText("1000")
        dialog._add_band()

        assert dialog.band_table.rowCount() == 1

        dialog.b_min.setValue(14)
        dialog.b_max.setValue(20)
        dialog.b_value.setText("2000")
        dialog._add_band()

        assert dialog.band_table.rowCount() == 1

        assert any(
            "overlap" in warning.lower()
            for warning in warnings
        )

    finally:
        QMessageBox.warning = original_warning
        dialog.deleteLater()


class OrbPreviewHarness(
    orb_card.OrbCardMixin
):
    def _orb_parse_float(self, text):
        try:
            return float(text)
        except (TypeError, ValueError):
            return None


def make_orb_table(values):
    table = QTableWidget(
        len(values),
        2,
    )

    for row, value in enumerate(values):
        table.setItem(
            row,
            0,
            QTableWidgetItem(value),
        )

        table.setItem(
            row,
            1,
            QTableWidgetItem(""),
        )

    return table


def test_orb_preview_marks_duplicate_threshold():
    harness = OrbPreviewHarness()

    table = make_orb_table(
        [
            "15",
            "15",
            "30",
        ]
    )

    harness._orb_refresh_age_band_preview(
        table
    )

    assert (
        "must be greater"
        in table.item(1, 0).toolTip()
    )

    assert table.item(
        1,
        0,
    ).background().color().isValid()


def test_orb_preview_marks_internal_blank():
    harness = OrbPreviewHarness()

    table = make_orb_table(
        [
            "15",
            "",
            "30",
        ]
    )

    harness._orb_refresh_age_band_preview(
        table
    )

    assert (
        "blank between populated thresholds"
        in table.item(1, 0).toolTip()
    )


def test_orb_preview_accepts_increasing_thresholds():
    harness = OrbPreviewHarness()

    table = make_orb_table(
        [
            "15",
            "20",
            "30",
            "",
        ]
    )

    harness._orb_refresh_age_band_preview(
        table
    )

    assert table.item(
        0,
        1,
    ).text() == "Up to age 15"

    assert table.item(
        1,
        1,
    ).text() == "Over 15 up to 20"

    assert table.item(
        2,
        1,
    ).text() == "Over 20 up to 30"

    for row in range(4):
        assert (
            table.item(
                row,
                0,
            ).toolTip()
            == ""
        )


def run():
    tests = [
        value
        for name, value in sorted(
            globals().items()
        )
        if name.startswith("test_")
        and callable(value)
    ]

    for test in tests:
        test()
        print(
            "PASS",
            test.__name__,
        )

    print(
        f"\n{len(tests)} DEV integration tests passed"
    )


if __name__ == "__main__":
    run()
