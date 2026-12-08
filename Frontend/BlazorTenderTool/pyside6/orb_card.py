
"""
ui/orb_card.py (DEV)

ORB rich-detail card builder for GLA / LSDB / CI product pages. Merges into
ui/detail_page.py's DetailBenefitPage class as a mixin -- same integration
seam as BD.GIPTIPBenefit / BD.ExtFCBenefit, NOT a separate standalone page.

INPUT-SIDE ONLY -- no pricing logic.

ARCHITECTURE NOTE (confirmed 2026-10-02 via direct inspection of
detail_page.py): one DetailBenefitPage instance = one product (self.code is
fixed, e.g. "GLA"/"LSDB"/"CI"). self.model_cls = BD.DETAIL_PRODUCTS.get(self.code)
resolves the rich-detail dataclass for that product; self._detail_for(cat) /
self._detail_or_new() store it as state.active_quote().benefit_details[code][cat]
-- ONE object per (product_code, category_code), same as GIPTIPBenefit/
ExtFCBenefit. This means ORB does NOT need a combined 5-column view (an
earlier draft of this module incorrectly assumed that) -- each product page
only ever needs its OWN ORB fields, exactly mirroring the existing isinstance
dispatch pattern in _render_benefits/_pull_rich.

The flat `include_orb` field (No/ORB/ORB Lite/Simple ORB/Simple ORB Lite)
already exists as a regular FieldSpec on GLA/LSDB/CI and is rendered by
_render_inputs -> _flat_field, which stores the real combo into
self._flat_w["include_orb"] = (spec, widget). This card's gating reads THAT
real combo -- it does not create its own include_orb control.

LSDB/CI variant (Standalone/Accelerator) is a per-category field
(obj.variant, read via _flat_obj()) -- NOT part of the storage key for
OrbProductDetail. A category is only ever one variant at a time, so the
app stores one OrbProductDetail per (product_code, category_code) exactly
like every other field on that category; switching a category's variant
carries its ORB fields over rather than resetting them. This is a
deliberate simplification versus the live TT's strict 5-separate-column
model -- flagged for awareness, not silently assumed.

Design goals (explicit "simplify vs the live TT" brief):
  1. Progressive disclosure, not "show everything greyed out": the 5
     Rand/Multiple-conditional fields stay disabled with a clear
     placeholder until rand_or_multiple is chosen; the Flexible Risk
     Benefits + FLEX Categories sections are hidden entirely (not just
     disabled) unless Benefit Structure is the Flex-options variant
     (confirmed via live GD macros: flex tables are only ever populated
     when Benefit_Structure contains "Flex Options"); Specified-Date
     Day/Month fields are hidden unless Age Definition == "Specified Date".
     These are deliberate APP-ONLY UX improvements, not live-TT mirrors --
     same precedent as _apply_extfc_gating's documented 2026-10-01 fix.
  2. The two "Core Cover Applicable?" fields are DELIBERATELY KEPT SEPARATE
     (not collapsed into one control) -- confirmed via live data that they
     can genuinely diverge (GLA Cat 1: row 26 = "Yes", row 58 = "No" for
     the same column). Labelled by section so the purpose is visible
     instead of looking like an accidental duplicate.
  3. The whole ORB card body is enabled/disabled as one unit based on the
     EXISTING flat include_orb combo (self._flat_w["include_orb"]) -- no
     separate ORB on/off control is created here.
"""

from __future__ import annotations

from typing import Optional

from PySide6.QtCore import Qt
from PySide6.QtGui import QColor, QBrush
from PySide6.QtWidgets import (
    QComboBox,
    QFormLayout,
    QFrame,
    QHeaderView,
    QLabel,
    QPushButton,
    QTableWidget,
    QTableWidgetItem,
    QVBoxLayout,
    QWidget,
)

import orb_master_data as OMD
from orb_details import MAX_AGE_BANDS, OrbFlexCategory, OrbProductDetail
from rules import age_band_validation as BAND_RULES

import ui.delegates as delegates


def _fmt_num(v) -> str:
    return "" if v is None else str(v)


class OrbCardMixin:
    """Mixin providing the ORB card builder + gating for GLA/LSDB/CI pages.
    Merge these methods onto DetailBenefitPage -- do not instantiate
    standalone. Assumes the host class already provides _collapsible /
    _combo / _num / _wrapped_row / _touch (same as the existing
    GIPTIPBenefit/ExtFCBenefit builders in detail_page.py)."""

    # ------------------------------------------------------------------
    # Entry point -- called from _render_benefits when
    # isinstance(d, OrbProductDetail), exactly like the GIPTIPBenefit /
    # ExtFCBenefit branches. Returns the host widget to add to benefits_slot.
    # ------------------------------------------------------------------
    def _build_orb(self, hv, d: OrbProductDetail) -> None:
        """hv is the QHBoxLayout passed in by _render_benefits (same
        convention as _build_extfc(self, hv, d))."""
        w: dict = {}
        self._orb_w = w

        outer = QWidget()
        ov = QVBoxLayout(outer)
        ov.setContentsMargins(0, 0, 0, 0)
        ov.setSpacing(14)

        structure_card = self._orb_structure_card(d, w)
        w["_structure_card"] = self._orb_wrap_collapsible(structure_card, "ORB - benefit structure")
        ov.addWidget(w["_structure_card"])

        age_rates_card = self._orb_age_rates_card(d, w)
        w["_age_rates_card"] = self._orb_wrap_collapsible(age_rates_card, "ORB - age banded rates")
        ov.addWidget(w["_age_rates_card"])

        flex_card = self._orb_flex_risk_card(d, w)
        w["_flex_risk_card"] = self._orb_wrap_collapsible(flex_card, "ORB - flexible risk benefits")
        ov.addWidget(w["_flex_risk_card"])

        cats_card = self._orb_flex_categories_card(d, w)
        w["_flex_categories_card"] = self._orb_wrap_collapsible(cats_card, "ORB - flex categories")
        ov.addWidget(w["_flex_categories_card"])

        ov.addStretch(1)
        w["_outer"] = outer

        hv.addWidget(outer, 1)

        include_orb_pair = self._flat_w.get("include_orb")
        w["include_orb_combo"] = include_orb_pair[1] if include_orb_pair else None
        if w["include_orb_combo"] is not None:
            w["include_orb_combo"].currentTextChanged.connect(
                lambda *_: self._apply_orb_gating()
            )
        self._apply_orb_gating()

    # ------------------------------------------------------------------
    # Section 1: ORB structure (rows 9-15 in the live sheet)
    # ------------------------------------------------------------------
    def _orb_structure_card(self, d: OrbProductDetail, w: dict) -> QFrame:
        card = QFrame()
        card.setObjectName("card")
        g = QVBoxLayout(card)
        g.setSpacing(8)
        cap = QLabel("ORB \u2014 benefit structure")
        cap.setObjectName("fieldLabel")
        g.addWidget(cap)

        form = QFormLayout()
        form.setSpacing(10)
        form.setLabelAlignment(Qt.AlignRight)
        form.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        form.setRowWrapPolicy(QFormLayout.WrapLongRows)

        w["benefit_structure"] = self._combo(
            OMD.options("benefit_structure"), d.benefit_structure, editable=False
        )
        w["rand_or_multiple"] = self._combo(
            OMD.options("rand_or_multiple"), d.rand_or_multiple, editable=False
        )
        w["max_total_flex_cover"] = self._conditional_combo(
            d.max_total_flex_cover, "max_total_flex_cover"
        )
        w["max_on_joining"] = self._conditional_combo(d.max_on_joining, "max_on_joining")
        w["max_at_anniversary"] = self._conditional_combo(
            d.max_at_anniversary, "max_at_anniversary"
        )
        w["max_life_event"] = self._conditional_combo(d.max_life_event, "max_life_event")

        self._wrapped_row(form, "Benefit structure", w["benefit_structure"])
        self._wrapped_row(form, "Rand amount or multiple of salary", w["rand_or_multiple"])
        self._wrapped_row(form, "Maximum total flexible cover electable", w["max_total_flex_cover"])
        self._wrapped_row(form, "Maximum electable on joining", w["max_on_joining"])
        self._wrapped_row(form, "Maximum electable at policy anniversary", w["max_at_anniversary"])
        self._wrapped_row(form, "Maximum election for any life event", w["max_life_event"])
        g.addLayout(form)

        w["rand_or_multiple"].currentTextChanged.connect(lambda *_: self._apply_orb_gating())
        w["benefit_structure"].currentTextChanged.connect(lambda *_: self._apply_orb_gating())
        return card

    # ------------------------------------------------------------------
    # Section 2: Age Banded Rates (rows 19-49)
    # ------------------------------------------------------------------
    def _orb_age_rates_card(self, d: OrbProductDetail, w: dict) -> QFrame:
        card = QFrame()
        card.setObjectName("card")
        g = QVBoxLayout(card)
        g.setSpacing(8)
        cap = QLabel("ORB \u2014 age banded rates")
        cap.setObjectName("fieldLabel")
        g.addWidget(cap)

        form = QFormLayout()
        form.setSpacing(10)
        form.setLabelAlignment(Qt.AlignRight)
        form.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        form.setRowWrapPolicy(QFormLayout.WrapLongRows)

        w["age_definition"] = self._combo(
            OMD.options("age_definition"), d.age_definition, editable=False
        )
        w["specified_date_day"] = self._combo(
            [str(x) for x in OMD.options("specified_date_day")],
            d.specified_date_day, editable=False,
        )
        w["specified_date_month"] = self._combo(
            OMD.options("specified_date_month"), d.specified_date_month, editable=False
        )
        w["increments_offered"] = self._conditional_combo(
            d.increments_offered, "increments_offered"
        )
        w["core_cover_applicable_1"] = self._combo(
            OMD.options("core_cover_applicable_1"), d.core_cover_applicable_1, editable=False
        )
        w["separate_core_orb_combination_1"] = self._combo(
            OMD.options("separate_core_orb_combination_1"),
            d.separate_core_orb_combination_1, editable=False,
        )

        self._wrapped_row(form, "Age definition for age bands", w["age_definition"])
        day_row_label = QLabel("Specified date \u2014 day")
        month_row_label = QLabel("Specified date \u2014 month")
        form.addRow(day_row_label, w["specified_date_day"])
        form.addRow(month_row_label, w["specified_date_month"])
        w["_specified_date_labels"] = [day_row_label, month_row_label]

        self._wrapped_row(form, "Increments offered", w["increments_offered"])
        self._wrapped_row(
            form, "Core cover applicable? (age-banded rates)", w["core_cover_applicable_1"]
        )
        self._wrapped_row(
            form,
            "Separate core/ORB policy combination? (age-banded rates)",
            w["separate_core_orb_combination_1"],
        )
        # 2026-10-05 UI FIX: the age bands table (the part the user actually needs to fill
        # in repeatedly) was squeezed into whatever space was left under this 5-row settings
        # form, making the card feel cramped. Reuses DetailBenefitPage._collapsible() --
        # the exact same collapsible-section convention already used for Initial/Extended
        # period and Waiver cards elsewhere on this page -- to tuck these settings behind a
        # toggle (collapsed by default, since they are set-once-then-forget fields), freeing
        # up vertical room for the bands table below. Does not change the fields' own
        # construction, defaults, or gating -- display/layout only.
        form_host = QWidget()
        form_host.setLayout(form)
        g.addWidget(self._collapsible("Age band settings", form_host, expanded=False))

        bands_host = QWidget()
        bands_lay = QVBoxLayout(bands_host)
        bands_lay.setContentsMargins(0, 0, 0, 0)
        bands_lay.setSpacing(8)
        w["age_bands_table"] = self._orb_age_band_table(d.age_bands)
        bands_lay.addWidget(w["age_bands_table"])

        add_btn = QPushButton("+ Add age band")
        add_btn.clicked.connect(self._orb_add_age_band_row)
        bands_lay.addWidget(add_btn)
        w["_add_band_btn"] = add_btn
        g.addWidget(self._collapsible("Age bands (start age for each band)", bands_host, expanded=True))

        w["age_definition"].currentTextChanged.connect(lambda *_: self._apply_orb_gating())
        return card

    def _orb_age_band_table(self, bands: list) -> QTableWidget:
        # 2026-10-05 UI FIX: the table was a single unlabeled column of blank numeric boxes
        # with no row numbering and no indication of what age range each row actually covers
        # -- a user with no TT background had no way to tell "band 1" from "band 2" or see the
        # resulting range at a glance. Adds (a) a visible vertical header labelling each row
        # "Band 1"/"Band 2"/etc., and (b) a second, read-only "Applies to ages" column that
        # live-computes the actual covered range from this row's and the previous row's start
        # age -- purely a UI/presentation layer change, no effect on OrbAgeBand/validation.
        row_count = max(len(bands), 5)
        tbl = QTableWidget(row_count, 2)
        tbl.setHorizontalHeaderLabels(["Start age (<=)", "Applies to ages"])
        tbl.verticalHeader().setVisible(True)
        tbl.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        tbl.setItemDelegateForColumn(0, delegates.InputTableCellDelegate(tbl))
        tbl.cellClicked.connect(
            lambda r, c: tbl.edit(tbl.model().index(r, c)) if c == 0 else None
        )
        tbl.setMaximumHeight(220)
        for r in range(row_count):
            tbl.setVerticalHeaderItem(r, QTableWidgetItem(f"Band {r + 1}"))
            val = bands[r].start_age if r < len(bands) else None
            tbl.setItem(r, 0, QTableWidgetItem(_fmt_num(val)))
            preview_item = QTableWidgetItem("")
            preview_item.setFlags(preview_item.flags() & ~Qt.ItemIsEditable)
            tbl.setItem(r, 1, preview_item)
        tbl.cellChanged.connect(lambda *_: self._orb_refresh_age_band_preview(tbl))
        tbl.cellChanged.connect(lambda *_: self._touch())
        self._orb_refresh_age_band_preview(tbl)
        return tbl

    def _orb_refresh_age_band_preview(self, tbl: QTableWidget) -> None:
        """Recompute the read-only 'Applies to ages' column from column 0's values.
        Blocked signals while writing column 1 so this doesn't recursively retrigger
        cellChanged (which is what calls this in the first place). Uses a whole-number-
        aware formatter (25.0 -> '25') scoped to this preview text only -- column 0's own
        stored-value display via _fmt_num() is untouched/pre-existing."""
        def _fmt_age(v: float) -> str:
            return str(int(v)) if v == int(v) else str(v)

        tbl.blockSignals(True)
        try:
            prev_val = None
            for r in range(tbl.rowCount()):
                item = tbl.item(r, 0)
                text = item.text().strip() if item else ""
                val = self._orb_parse_float(text) if text else None
                preview_item = tbl.item(r, 1)
                if preview_item is None:
                    preview_item = QTableWidgetItem("")
                    preview_item.setFlags(preview_item.flags() & ~Qt.ItemIsEditable)
                    tbl.setItem(r, 1, preview_item)
                if val is None:
                    preview_item.setText("")
                elif prev_val is None:
                    preview_item.setText(f"Up to age {_fmt_age(val)}")
                else:
                    preview_item.setText(f"Over {_fmt_age(prev_val)} up to {_fmt_age(val)}")
                if val is not None:
                    prev_val = val

            # Clear previous threshold-validation marks.
            for row in range(tbl.rowCount()):
                source_item = tbl.item(row, 0)

                if source_item is not None:
                    source_item.setBackground(QBrush())
                    source_item.setToolTip("")

            threshold_values = []

            for row in range(tbl.rowCount()):
                source_item = tbl.item(row, 0)

                threshold_values.append(
                    source_item.text().strip()
                    if source_item is not None
                    else ""
                )

            findings = BAND_RULES.validate_increasing_thresholds(
                threshold_values,
                require_at_least_one=False,
                require_whole_ages=False,
            )

            for finding in findings:
                if finding.row < 0:
                    continue

                source_item = tbl.item(
                    finding.row,
                    0,
                )

                if source_item is None:
                    continue

                source_item.setBackground(
                    QColor("#FDECEC")
                )

                source_item.setToolTip(
                    finding.message
                )

                if finding.other_row is not None:
                    other_item = tbl.item(
                        finding.other_row,
                        0,
                    )

                    if other_item is not None:
                        other_item.setBackground(
                            QColor("#FDECEC")
                        )

                        if not other_item.toolTip():
                            other_item.setToolTip(
                                finding.message
                            )
        finally:
            tbl.blockSignals(False)

    def _orb_add_age_band_row(self) -> None:
        tbl = self._orb_w["age_bands_table"]
        if tbl.rowCount() >= MAX_AGE_BANDS:
            return
        tbl.insertRow(tbl.rowCount())
        new_r = tbl.rowCount() - 1
        tbl.setVerticalHeaderItem(new_r, QTableWidgetItem(f"Band {new_r + 1}"))
        tbl.setItem(new_r, 0, QTableWidgetItem(""))
        preview_item = QTableWidgetItem("")
        preview_item.setFlags(preview_item.flags() & ~Qt.ItemIsEditable)
        tbl.setItem(new_r, 1, preview_item)
        self._orb_refresh_age_band_preview(tbl)
        self._touch()

    # ------------------------------------------------------------------
    # Section 3: Flexible Risk Benefits Inputs (rows 53-59) -- only
    # relevant when benefit_structure is the Flex-options variant.
    # ------------------------------------------------------------------
    def _orb_flex_risk_card(self, d: OrbProductDetail, w: dict) -> QFrame:
        card = QFrame()
        card.setObjectName("card")
        g = QVBoxLayout(card)
        g.setSpacing(8)
        cap = QLabel("ORB \u2014 flexible risk benefit inputs")
        cap.setObjectName("fieldLabel")
        g.addWidget(cap)

        form = QFormLayout()
        form.setSpacing(10)
        form.setLabelAlignment(Qt.AlignRight)
        form.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        form.setRowWrapPolicy(QFormLayout.WrapLongRows)

        w["flexible_increments_allowed"] = self._combo(
            OMD.options("flexible_increments_allowed"),
            d.flexible_increments_allowed, editable=False,
        )
        w["max_level_change"] = self._num(d.max_level_change)
        w["total_insured_eoh_display_based_on"] = self._combo(
            OMD.options("total_insured_eoh_display_based_on"),
            d.total_insured_eoh_display_based_on, editable=False,
        )
        w["max_voluntary_flex"] = self._num(d.max_voluntary_flex)
        w["core_cover_applicable_2"] = self._combo(
            OMD.options("core_cover_applicable_2"), d.core_cover_applicable_2, editable=False
        )
        w["separate_core_orb_combination_2"] = self._combo(
            OMD.options("separate_core_orb_combination_2"),
            d.separate_core_orb_combination_2, editable=False,
        )

        self._wrapped_row(form, "Flexible increments allowed", w["flexible_increments_allowed"])
        self._wrapped_row(form, "Maximum level change", w["max_level_change"])
        self._wrapped_row(
            form, "Total insured/EOH display based on", w["total_insured_eoh_display_based_on"]
        )
        self._wrapped_row(form, "Maximum voluntary flex", w["max_voluntary_flex"])
        self._wrapped_row(
            form, "Core cover applicable? (flexible risk benefits)", w["core_cover_applicable_2"]
        )
        self._wrapped_row(
            form,
            "Separate core/ORB policy combination? (flexible risk benefits)",
            w["separate_core_orb_combination_2"],
        )
        g.addLayout(form)
        return card

    # ------------------------------------------------------------------
    # Section 4: FLEX Categories A/B/C/D (rows 63-66) -- same visibility
    # condition as the Flexible Risk Benefits card.
    # ------------------------------------------------------------------
    def _orb_flex_categories_card(self, d: OrbProductDetail, w: dict) -> QFrame:
        card = QFrame()
        card.setObjectName("card")
        g = QVBoxLayout(card)
        g.setSpacing(8)
        cap = QLabel("ORB \u2014 FLEX categories (multiple of core cover)")
        cap.setObjectName("fieldLabel")
        g.addWidget(cap)

        tbl = QTableWidget(len(d.flex_categories), 2)
        tbl.setHorizontalHeaderLabels(["Category", "Multiple"])
        tbl.verticalHeader().setVisible(False)
        tbl.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        tbl.setItemDelegate(delegates.InputTableCellDelegate(tbl))
        tbl.cellClicked.connect(lambda r, c: tbl.edit(tbl.model().index(r, c)) if c == 1 else None)
        for r, fc in enumerate(d.flex_categories):
            label_item = QTableWidgetItem(fc.label)
            label_item.setFlags(label_item.flags() & ~Qt.ItemIsEditable)
            tbl.setItem(r, 0, label_item)
            tbl.setItem(r, 1, QTableWidgetItem(_fmt_num(fc.multiple)))
        tbl.cellChanged.connect(lambda *_: self._touch())
        g.addWidget(tbl)
        w["flex_categories_table"] = tbl
        return card

    # ------------------------------------------------------------------
    # Shared helper: a dropdown whose option list depends on
    # rand_or_multiple's current value. Starts disabled/placeholder;
    # repopulated by _apply_orb_gating whenever rand_or_multiple changes.
    # ------------------------------------------------------------------
    def _conditional_combo(self, val, field_key: str) -> QComboBox:
        cb = QComboBox()
        cb.setEditable(False)
        cb.setProperty("_orb_field_key", field_key)
        if val is not None:
            cb.addItem(str(val))
            cb.setCurrentIndex(0)
        else:
            self._orb_set_locked(cb, True)
            cb.setPlaceholderText("Select Rand/Multiple first")
        cb.setMinimumWidth(200)
        cb.currentTextChanged.connect(self._touch)
        return cb

    def _orb_set_locked(self, widget, locked: bool) -> None:
        # Disable/enable AND set cellState together, so _mark() (which skips
        # cellState == "locked") never tints a locked ORB field red/amber.
        # On unlock only a "locked" widget is reset to "editable"; any other
        # state is left for the next _apply_marks() pass to decide.
        widget.setEnabled(not locked)
        if locked:
            widget.setProperty("cellState", "locked")
            widget.setProperty("invalid", "false")
            widget.setToolTip("")
        elif widget.property("cellState") == "locked":
            widget.setProperty("cellState", "editable")
        st = widget.style()
        st.unpolish(widget)
        st.polish(widget)

    def _orb_wrap_collapsible(self, card, fallback_title: str):
        # Wrap a whole ORB tile in the host's _collapsible(). Title is taken from
        # the card's own caption label so it matches what the tile already says.
        cap = card.findChild(QLabel, "fieldLabel")
        title = cap.text().strip() if cap is not None else ""
        if cap is not None:
            cap.setVisible(False)   # toggle header already shows this title
        return self._collapsible(title or fallback_title, card, expanded=True)

    def _refresh_conditional_combo(self, combo: QComboBox, rand_or_multiple_value: Optional[str]) -> None:
        field_key = combo.property("_orb_field_key")
        current = combo.currentText()
        combo.blockSignals(True)
        combo.clear()
        if not rand_or_multiple_value:
            self._orb_set_locked(combo, True)
            combo.setPlaceholderText("Select Rand/Multiple first")
            combo.blockSignals(False)
            return
        try:
            choices = OMD.conditional_options(field_key, rand_or_multiple_value)
        except (KeyError, ValueError, RuntimeError):
            self._orb_set_locked(combo, True)
            combo.setPlaceholderText("Option list unavailable")
            combo.blockSignals(False)
            return
        combo.addItems(choices)
        self._orb_set_locked(combo, False)
        idx = combo.findText(current)
        combo.setCurrentIndex(idx if idx >= 0 else -1)
        if idx < 0:
            combo.setPlaceholderText("Select\u2026")
        combo.blockSignals(False)

    # ------------------------------------------------------------------
    # Master gating entry point for this page's ORB card. Called whenever
    # the real include_orb flat combo, rand_or_multiple, age_definition,
    # or benefit_structure changes.
    # ------------------------------------------------------------------
    def _apply_orb_gating(self) -> None:
        w = self._orb_w
        include_orb_combo = w.get("include_orb_combo")
        include_orb_value = (
            include_orb_combo.currentText().strip().lower() if include_orb_combo else ""
        )
        orb_active = include_orb_value not in ("no", "")

        # 2026-10-02 UI FIX: hide the ORB cards entirely while Include ORB is
        # "No", rather than leaving them visible-but-disabled. A page full of
        # unstyled, disabled "Select..." placeholders reads as broken rather
        # than "not applicable yet" -- same reasoning as GIP/TIP's collapsed-
        # by-default Extended period / HCC waiver cards. Tiles only open once
        # ORB is actually selected.
        w["_structure_card"].setVisible(orb_active)
        w["_age_rates_card"].setVisible(orb_active)
        if not orb_active:
            w["_flex_risk_card"].setVisible(False)
            w["_flex_categories_card"].setVisible(False)
            return

        rand_or_multiple_value = w["rand_or_multiple"].currentText().strip() or None
        for key in (
            "max_total_flex_cover", "max_on_joining", "max_at_anniversary",
            "max_life_event", "increments_offered",
        ):
            self._refresh_conditional_combo(w[key], rand_or_multiple_value)

        age_def = w["age_definition"].currentText().strip()
        show_specified_date = age_def == "Specified Date"
        w["specified_date_day"].setVisible(show_specified_date)
        w["specified_date_month"].setVisible(show_specified_date)
        for lbl in w["_specified_date_labels"]:
            lbl.setVisible(show_specified_date)

        benefit_structure = w["benefit_structure"].currentText().strip()
        is_flex = benefit_structure == "Optional Insurance with Flex Options"
        w["_flex_risk_card"].setVisible(is_flex)
        w["_flex_categories_card"].setVisible(is_flex)

    # ------------------------------------------------------------------
    # Pull: read widget state back into the OrbProductDetail object.
    # Called from _pull_rich() when isinstance(d, OrbProductDetail).
    # ------------------------------------------------------------------
    def _pull_orb(self, d: OrbProductDetail) -> None:
        w = self._orb_w
        d.benefit_structure = w["benefit_structure"].currentText() or None
        d.rand_or_multiple = w["rand_or_multiple"].currentText() or None
        d.max_total_flex_cover = self._orb_parse_float(w["max_total_flex_cover"].currentText())
        d.max_on_joining = self._orb_parse_float(w["max_on_joining"].currentText())
        d.max_at_anniversary = self._orb_parse_float(w["max_at_anniversary"].currentText())
        d.max_life_event = self._orb_parse_float(w["max_life_event"].currentText())

        d.age_definition = w["age_definition"].currentText() or None
        day_text = w["specified_date_day"].currentText()
        d.specified_date_day = int(day_text) if day_text.strip().isdigit() else None
        d.specified_date_month = w["specified_date_month"].currentText() or None
        d.increments_offered = self._orb_parse_float(w["increments_offered"].currentText())
        d.core_cover_applicable_1 = w["core_cover_applicable_1"].currentText() or None
        d.separate_core_orb_combination_1 = (
            w["separate_core_orb_combination_1"].currentText() or None
        )

        d.age_bands = self._orb_pull_age_bands(w["age_bands_table"])

        d.flexible_increments_allowed = w["flexible_increments_allowed"].currentText() or None
        d.max_level_change = self._orb_parse_float(w["max_level_change"].text())
        d.total_insured_eoh_display_based_on = (
            w["total_insured_eoh_display_based_on"].currentText() or None
        )
        d.max_voluntary_flex = self._orb_parse_float(w["max_voluntary_flex"].text())
        d.core_cover_applicable_2 = w["core_cover_applicable_2"].currentText() or None
        d.separate_core_orb_combination_2 = (
            w["separate_core_orb_combination_2"].currentText() or None
        )

        d.flex_categories = self._orb_pull_flex_categories(w["flex_categories_table"])

    @staticmethod
    def _orb_parse_float(text: str) -> Optional[float]:
        text = (text or "").strip()
        if not text:
            return None
        try:
            return float(text)
        except ValueError:
            return None

    def _orb_pull_age_bands(self, tbl: QTableWidget) -> list:
        from orb_details import OrbAgeBand

        out = []
        for r in range(tbl.rowCount()):
            item = tbl.item(r, 0)
            text = item.text().strip() if item else ""
            if not text:
                continue
            out.append(OrbAgeBand(start_age=self._orb_parse_float(text)))
        return out

    def _orb_pull_flex_categories(self, tbl: QTableWidget) -> list:
        out = []
        for r in range(tbl.rowCount()):
            label_item = tbl.item(r, 0)
            mult_item = tbl.item(r, 1)
            label = label_item.text().strip() if label_item else ""
            mult_text = mult_item.text().strip() if mult_item else ""
            out.append(OrbFlexCategory(label=label, multiple=self._orb_parse_float(mult_text)))
        return out
