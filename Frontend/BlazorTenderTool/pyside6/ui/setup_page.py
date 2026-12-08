"""The Setup page — the one grid that replaces separate product / category / allocation
screens. Products are rows; the scheme's categories are editable column headers; each
cell is a tick that puts that product in that category. The scheme code and the variant
(Standalone/Accelerator, Educate a Child/Guardian) are chosen inline per product. A
product is in scope as soon as one of its cells is ticked."""
import re

from PySide6.QtCore import Qt, Signal
from PySide6.QtGui import QColor
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QLabel, QFrame, QSpinBox, QComboBox,
    QTableWidget, QTableWidgetItem, QHeaderView, QAbstractItemView, QLineEdit,
    QCheckBox, QGridLayout, QDoubleSpinBox, QSizePolicy, QStyledItemDelegate,
)

import products
from benefits.premium_refund import PREMIUM_DEFINITIONS, PRO_PRODUCTS
from rules import category_master_data as CMD
from rules import product_availability as PA
from ui.style import ACCENT_TINT, ACCENT_TEXT
from core.constants import MAX_CATEGORIES

FIXED = ["Product", "Scheme code", "Variant"]
NCOL0 = len(FIXED)

# Category headers read "Name  (1000)". The flag is shown but is NOT editable — when the
# header is edited only the name part is; this strips a trailing "  (1000)" before editing
# and before saving so the flag can never be changed by hand.
_FLAG_SUFFIX = re.compile(r"\s*\(\d+\)\s*$")


def _name_only(text: str) -> str:
    return _FLAG_SUFFIX.sub("", text or "").strip()



# 2026-09-28 FIX pt.3: the Variant column's combo is placed via setCellWidget(), which
# (like a regular editor) has its on-screen geometry positioned through the item
# delegate's updateEditorGeometry() - this table never assigned a custom delegate, so it
# fell back to QStyledItemDelegate's default, which sizes from the style's
# SE_ItemViewItemFocusRect sub-element rather than the true cell rect. On this app's style
# that sub-element is inset a few pixels from the cell boundary, leaving a visible gap of
# bare cell background around the combo/its open popup - the exact same class of bug
# already fixed for product-grid editors in ui/delegates.py's FieldDelegate. This mirrors
# that same fix, scoped to just this one column via setItemDelegateForColumn().
class _VariantCellDelegate(QStyledItemDelegate):
    def updateEditorGeometry(self, editor, option, index):
        editor.setGeometry(option.rect)

class EditableHeaderView(QHeaderView):
    """Horizontal header whose category sections (from `first_editable`) rename on double-click.
    Only the category name is editable; the flag suffix is stripped from the editor."""
    nameEdited = Signal(int, str)

    def __init__(self, first_editable, parent=None):
        super().__init__(Qt.Horizontal, parent)
        self.first_editable = first_editable
        self._editor = None
        self.setSectionsClickable(True)
        self.sectionDoubleClicked.connect(self._begin)

    def _begin(self, section):
        if section < self.first_editable:
            return
        self._discard()
        ed = QLineEdit(self.viewport())
        ed.setGeometry(self.sectionViewportPosition(section), 0, self.sectionSize(section), self.height())
        model = self.model()
        # edit the NAME only — never the (flag) suffix
        ed.setText(_name_only(str(model.headerData(section, Qt.Horizontal) or "")) if model else "")
        ed.selectAll(); ed.setFocus()
        ed.editingFinished.connect(lambda s=section, e=ed: self._commit(s, e))
        ed.show()
        self._editor = ed

    def _commit(self, section, ed):
        if getattr(ed, "_done", False):
            return
        ed._done = True
        self._editor = None
        self.nameEdited.emit(section, _name_only(ed.text()))
        ed.deleteLater()

    def _discard(self):
        if self._editor is not None:
            e = self._editor; self._editor = None; e.deleteLater()


class SetupPage(QWidget):
    changed = Signal()

    def __init__(self, state):
        super().__init__()
        self.state = state
        self._loading = False
        self._variant_combos = {}

        outer = QVBoxLayout(self); outer.setContentsMargins(28, 24, 28, 24); outer.setSpacing(16)
        header = QHBoxLayout()
        title = QLabel("Products and categories"); title.setObjectName("pageTitle")
        header.addWidget(title); header.addStretch(1)
        header.addWidget(QLabel("Categories:"))
        self.count = QSpinBox(); self.count.setRange(1, MAX_CATEGORIES); self.count.setValue(max(1, state.categories.count))
        self.count.valueChanged.connect(self._count_changed)
        header.addWidget(self.count)
        outer.addLayout(header)

        sub = QLabel("Double-click a category heading to rename it. Tick a cell to put that "
                     "product in that category. Green cells were allocated from the tender and are "
                     "locked here — to change those, use “Re-allocate categories” on the Summary.")
        sub.setObjectName("pageSub"); sub.setWordWrap(True); outer.addWidget(sub)

        card = QFrame(); card.setObjectName("card")
        cl = QVBoxLayout(card); cl.setContentsMargins(12, 12, 12, 12)
        self.table = QTableWidget(0, 0)
        self.table.setItemDelegateForColumn(2, _VariantCellDelegate(self.table))
        self.header = EditableHeaderView(NCOL0, self.table)
        self.table.setHorizontalHeader(self.header)
        self.header.nameEdited.connect(self._rename_category)
        self.table.verticalHeader().setVisible(False)
        self.table.setSelectionMode(QAbstractItemView.SingleSelection)
        self.table.setSelectionBehavior(QAbstractItemView.SelectItems)
        self.table.itemChanged.connect(self._item_changed)
        cl.addWidget(self.table)
        outer.addWidget(card, 1)

        outer.addWidget(self._build_pro_card())

    # ------------------------------------------------------------------ #
    # Premium Refund Option — mirrors the workbook's C42:F49 block.
    #
    # Layout rationale (redesign):
    #   • The whole block hangs off a single toggle (progressive disclosure).
    #   • Two clearly-titled panels sit side by side and share the full width:
    #       - "Settings": a 2-column form. Labels sit ABOVE their fields so the
    #         inputs stretch to fill their column (no ragged right-hand gap), and
    #         six fields collapse into three rows instead of six.
    #       - "PRO applies to": a compact 2-column checkbox grid.
    #   • Column stretch (3:2) keeps the two panels balanced with no dead space
    #     stranded in the middle.
    # ------------------------------------------------------------------ #
    def _build_pro_card(self):
        card = QFrame(); card.setObjectName("card")
        v = QVBoxLayout(card); v.setContentsMargins(16, 14, 16, 16); v.setSpacing(0)

        # toggle header — the whole block hangs off this
        hdr = QHBoxLayout(); hdr.setSpacing(10)
        self.pro_enabled = QCheckBox(); self.pro_enabled.toggled.connect(self._pro_changed)
        hdr.addWidget(self.pro_enabled)
        hdr.addWidget(self._h2("Premium Refund Option"))
        hdr.addStretch(1)
        v.addLayout(hdr)

        # everything below is revealed only when the option is on
        self.pro_details = QWidget()
        grid = QGridLayout(self.pro_details)
        grid.setContentsMargins(0, 14, 0, 0)
        grid.setHorizontalSpacing(32)
        grid.setVerticalSpacing(0)
        grid.addWidget(self._build_settings_panel(), 0, 0)
        grid.addWidget(self._build_applies_panel(), 0, 1)
        grid.setColumnStretch(0, 3)   # settings panel wider
        grid.setColumnStretch(1, 2)   # applies panel
        v.addWidget(self.pro_details)
        return card

    def _build_settings_panel(self):
        """The PRO settings, laid out as a compact 2-column form with stacked
        label-over-field cells so inputs fill the available width."""
        panel = QFrame()
        outer = QVBoxLayout(panel); outer.setContentsMargins(0, 0, 0, 0); outer.setSpacing(12)
        outer.addWidget(self._h2("Settings"))

        # 2026-09-10: rebuilt as TT-backed dropdowns (OpenItems #11) - Period/Share %/% of
        # Premium were previously continuous spinboxes with no basis in the live TT, which
        # only ever offers these as discrete lists (Category Inputs rows 22-29). Premium
        # Definition is now non-editable so a user can't type outside the 2-item list.
        self.pro_period = QComboBox()
        self.pro_period.addItems(CMD.pro_options("period"))
        self.pro_period.currentTextChanged.connect(self._pro_changed)
        self.pro_premium_def = QComboBox()
        self.pro_premium_def.addItems(CMD.pro_options("premium_definition"))
        self.pro_premium_def.currentTextChanged.connect(self._pro_changed)
        self.pro_share = self._pct_combo(CMD.pro_options("share_pct"))
        self.pro_pct = self._pct_combo(CMD.pro_options("pct_of_premium"))
        self.pro_lcf = QComboBox(); self.pro_lcf.addItems(["Yes", "No"])
        self.pro_lcf.currentTextChanged.connect(self._pro_changed)
        self.pro_loading = self._pct_spin()  # unchanged: no TT list validation exists (OpenItems #11)

        fields = [("Period", self.pro_period), ("Premium definition", self.pro_premium_def),
                  ("Share %", self.pro_share), ("% of premium", self.pro_pct),
                  ("Losses carried forward", self.pro_lcf), ("PRO loading", self.pro_loading)]

        grid = QGridLayout(); grid.setHorizontalSpacing(20); grid.setVerticalSpacing(14)
        for i, (label, widget) in enumerate(fields):
            r, c = divmod(i, 2)               # 3 rows x 2 columns
            grid.addLayout(self._field(label, widget), r, c)
        grid.setColumnStretch(0, 1); grid.setColumnStretch(1, 1)

        outer.addLayout(grid); outer.addStretch(1)
        return panel

    def _build_applies_panel(self):
        """"PRO applies to" as a titled panel of checkboxes in a balanced 2-column grid."""
        panel = QFrame()
        outer = QVBoxLayout(panel); outer.setContentsMargins(0, 0, 0, 0); outer.setSpacing(12)
        outer.addWidget(self._h2("PRO applies to"))

        grid = QGridLayout(); grid.setHorizontalSpacing(24); grid.setVerticalSpacing(14)
        self.pro_applies = {}
        ncols = 2
        per_col = (len(PRO_PRODUCTS) + ncols - 1) // ncols   # fill down each column evenly
        for i, code in enumerate(PRO_PRODUCTS):
            cb = QCheckBox(code); cb.setMinimumHeight(28)
            cb.toggled.connect(self._pro_changed)
            self.pro_applies[code] = cb
            grid.addWidget(cb, i % per_col, i // per_col)
        for c in range(ncols):
            grid.setColumnStretch(c, 1)

        outer.addLayout(grid); outer.addStretch(1)
        return panel

    def _field(self, label, widget):
        """A single label-over-field cell; the field expands to fill its grid column."""
        box = QVBoxLayout(); box.setContentsMargins(0, 0, 0, 0); box.setSpacing(5)
        lab = QLabel(label); lab.setObjectName("fieldLabel")
        widget.setMinimumHeight(30)
        widget.setSizePolicy(QSizePolicy.Expanding, QSizePolicy.Fixed)
        box.addWidget(lab); box.addWidget(widget)
        return box

    def _pct_spin(self):
        sb = QDoubleSpinBox(); sb.setRange(0.0, 100.0); sb.setDecimals(2); sb.setSuffix(" %")
        sb.valueChanged.connect(self._pro_changed)
        return sb

    def _pct_combo(self, values):
        """Dropdown of TT-confirmed discrete percentage options (Share %/% of Premium),
        displayed as '25%' etc. Paired with _pct_combo_set/_pct_combo_value for nearest-
        match loading (tolerant of float drift like 0.49999999999999994) and exact-string
        writing back."""
        cb = QComboBox()
        cb.addItems([f"{v}%" for v in values])
        cb.currentTextChanged.connect(self._pro_changed)
        return cb

    @staticmethod
    def _pct_combo_set(combo, fraction):
        if fraction is None:
            combo.setCurrentIndex(0); return
        target = float(fraction) * 100
        best_i, best_d = 0, None
        for i in range(combo.count()):
            try:
                v = float(combo.itemText(i).rstrip("%"))
            except ValueError:
                continue
            d = abs(v - target)
            if best_d is None or d < best_d:
                best_d, best_i = d, i
        combo.setCurrentIndex(best_i)

    @staticmethod
    def _pct_combo_value(combo):
        try:
            return float(combo.currentText().rstrip("%")) / 100.0
        except ValueError:
            return 0.0

    def _h2(self, text):
        lab = QLabel(text); lab.setObjectName("dashH2"); return lab

    def refresh(self):
        self._loading = True
        self._variant_combos = {}
        q = self.state.active_quote()
        cats = self.state.categories.items
        self.count.blockSignals(True); self.count.setValue(max(1, len(cats))); self.count.blockSignals(False)

        cols = NCOL0 + len(cats)
        self.table.setColumnCount(cols)
        self.table.setHorizontalHeaderLabels(
            FIXED + [f"{c.name or f'Category {c.code}'}  ({c.code})" for c in cats])
        self.table.setRowCount(len(products.PRODUCTS))
        self.table.horizontalHeader().setSectionResizeMode(0, QHeaderView.Stretch)
        for ci in range(1, cols):
            self.table.horizontalHeader().setSectionResizeMode(ci, QHeaderView.ResizeToContents)
        self.table.verticalHeader().setDefaultSectionSize(34)

        for r, p in enumerate(products.PRODUCTS):
            name = QTableWidgetItem(p.name); name.setFlags(Qt.ItemIsEnabled)
            self.table.setItem(r, 0, name)

            code = QTableWidgetItem(q.scheme_codes.get(p.code, ""))
            code.setFlags(Qt.ItemIsEnabled | Qt.ItemIsEditable | Qt.ItemIsSelectable)
            self.table.setItem(r, 1, code)

            if p.has_variants():
                combo = QComboBox()
                # 2026-09-28 FIX: match every other in-grid dropdown (see ui/delegates.py's
                # FieldDelegate.createEditor() + ui/style.py's gridEditor QSS rule) - without
                # this property the combo keeps its normal 8px-rounded corners, which clash
                # visibly against the flat, square table cell it sits inside (rounded corners
                # don't fully cover the square cell background, so it peeks through at each
                # corner).
                combo.setProperty("gridEditor", True)
                # 2026-09-28 FIX pt.2: a dynamic property set via setProperty() is NOT
                # automatically picked up by the QSS engine's [property="value"] selector on
                # a widget that has never been polished yet - Qt needs an explicit
                # unpolish()/polish() cycle to re-evaluate which stylesheet rules apply (same
                # fix already applied to NRA's editable combo in ui/delegates.py's
                # createEditor(), for the exact same reason). Without this, the property is
                # set correctly but the corners stayed visibly rounded regardless.
                combo.style().unpolish(combo)
                combo.style().polish(combo)
                for v in p.variants:
                    combo.addItem(v.label, v.key)
                idx = combo.findData(q.variant_of(p.code))
                combo.setCurrentIndex(idx if idx >= 0 else 0)
                combo.currentIndexChanged.connect(lambda _=0, pc=p.code, cb=combo: self._variant_changed(pc, cb))
                self.table.setCellWidget(r, 2, combo)
                self._variant_combos[p.code] = combo
            else:
                blank = QTableWidgetItem("—"); blank.setFlags(Qt.ItemIsEnabled)
                blank.setForeground(Qt.gray); blank.setTextAlignment(Qt.AlignCenter)
                self.table.setItem(r, 2, blank)

            for ci, cat in enumerate(cats, start=NCOL0):
                cell = QTableWidgetItem("")
                cell.setTextAlignment(Qt.AlignCenter)
                if q.is_locked(p.code, cat.code):
                    # allocated from the tender — shown ticked (green) but not un-tickable here
                    cell.setFlags(Qt.ItemIsEnabled | Qt.ItemIsSelectable)
                    cell.setCheckState(Qt.Checked)
                    cell.setBackground(QColor(ACCENT_TINT))
                    cell.setForeground(QColor(ACCENT_TEXT))
                    cell.setToolTip("Allocated from the tender. To remove it, use "
                                    "“Re-allocate categories” on the Summary and un-assign it there.")
                else:
                    available = PA.product_available(q, p.code)
                    allocated = q.is_allocated(p.code, cat.code)

                    if available:
                        cell.setFlags(
                            Qt.ItemIsUserCheckable
                            | Qt.ItemIsEnabled
                            | Qt.ItemIsSelectable
                        )
                    else:
                        # Keep stale/imported allocations visible, but block
                        # further editing until the dependency is satisfied.
                        cell.setFlags(Qt.ItemIsSelectable)
                        reason = PA.product_unavailable_reason(q, p.code)
                        if reason:
                            cell.setToolTip(reason)

                    cell.setCheckState(
                        Qt.Checked if allocated else Qt.Unchecked
                    )

                self.table.setItem(r, ci, cell)
        # 2026-09-28 FIX pt.4: fit the Variant column to its widest saved label on initial
        # load too (previously only happened on a live selection change via
        # _variant_changed()), so a long label already saved in state (e.g. "Educate a
        # Child"/"Guardian") isn't clipped before the user ever touches the dropdown.
        self.table.resizeColumnToContents(2)
        self._refresh_variant_availability(q)
        self._refresh_pro(q)
        self._loading = False

    def _set_variant_item_enabled(self, combo, index, enabled, reason=""):
        """Enable/disable one combo item without removing it."""
        model = combo.model()
        item = model.item(index) if hasattr(model, "item") else None

        if item is None:
            return

        item.setEnabled(bool(enabled))

        if reason and not enabled:
            item.setToolTip(reason)
        else:
            item.setToolTip("")

    def _refresh_variant_availability(self, q=None):
        """Refresh LSDB/CI Accelerator availability against current GLA scope."""
        q = q or self.state.active_quote()

        for pcode, combo in self._variant_combos.items():

            for i in range(combo.count()):
                variant_key = combo.itemData(i)

                available = PA.variant_available(
                    q,
                    pcode,
                    variant_key
                )

                reason = PA.variant_unavailable_reason(
                    q,
                    pcode,
                    variant_key
                )

                self._set_variant_item_enabled(
                    combo,
                    i,
                    available,
                    reason
                )

            current_key = combo.currentData()

            reason = PA.variant_unavailable_reason(
                q,
                pcode,
                current_key
            )

            # Existing invalid imported/stale state is retained rather
            # than silently changing Accelerator to Standalone.
            combo.setToolTip(reason)

    def _refresh_product_availability(self):
        """Re-render product allocation availability after GLA changes.

        refresh() reads the same quote state and does not mutate allocation.
        """
        self.refresh()

    def _refresh_pro(self, q):
        """Load the PRO block from the active quote (called inside refresh, so _loading is
        True and these assignments don't fire _pro_changed)."""
        pr = q.premium_refund
        self.pro_enabled.setChecked(bool(pr.enabled))
        self.pro_period.setCurrentText(str(int(pr.period)) if pr.period is not None else "")
        self.pro_premium_def.setCurrentText(pr.premium_definition or "")
        self._pct_combo_set(self.pro_share, pr.share_pct)
        self._pct_combo_set(self.pro_pct, pr.pct_of_premium)
        self.pro_lcf.setCurrentText(pr.losses_carried_forward or "Yes")
        self.pro_loading.setValue((pr.pro_loading or 0.0) * 100)
        for code, cb in self.pro_applies.items():
            cb.setChecked(pr.applies_to(code))
        self._sync_pro_visible()

    def _sync_pro_visible(self):
        """Reveal the PRO settings + applies panels only when the option is ticked."""
        self.pro_details.setVisible(self.pro_enabled.isChecked())

    def _pro_changed(self, *_):
        if self._loading:
            return
        pr = self.state.active_quote().premium_refund
        pr.enabled = self.pro_enabled.isChecked()
        pr.period = int(self.pro_period.currentText()) if self.pro_period.currentText() else None
        pr.premium_definition = self.pro_premium_def.currentText()
        pr.share_pct = self._pct_combo_value(self.pro_share)
        pr.pct_of_premium = self._pct_combo_value(self.pro_pct)
        pr.losses_carried_forward = self.pro_lcf.currentText()
        pr.pro_loading = self.pro_loading.value() / 100.0
        for code, cb in self.pro_applies.items():
            pr.applies[code] = cb.isChecked()
        self._sync_pro_visible()
        self.changed.emit()

    def _cat_code(self, col):
        cats = self.state.categories.items
        i = col - NCOL0
        return cats[i].code if 0 <= i < len(cats) else None

    def _item_changed(self, item):
        if self._loading:
            return
        q = self.state.active_quote()
        r, c = item.row(), item.column()
        if r >= len(products.PRODUCTS):
            return
        pcode = products.PRODUCTS[r].code
        if c == 1:
            q.scheme_codes[pcode] = item.text()
            self.changed.emit()
        elif c >= NCOL0:
            code = self._cat_code(c)
            if code is None:
                return
            if q.is_locked(pcode, code):
                # locked (tender) cell — ignore any change; keep it ticked
                if item.checkState() != Qt.Checked:
                    self._loading = True
                    item.setCheckState(Qt.Checked)
                    self._loading = False
                return
            q.set_allocated(
                pcode,
                code,
                item.checkState() == Qt.Checked
            )

            if pcode == "GLA":
                self._refresh_product_availability()

            self.changed.emit()

    def _variant_changed(self, pcode, combo):
        if self._loading:
            return

        q = self.state.active_quote()
        variant_key = combo.currentData()

        if not PA.variant_available(
            q,
            pcode,
            variant_key
        ):
            # Preserve whatever valid/stale value is already held by the
            # model. Re-render instead of silently substituting a variant.
            self.refresh()
            return

        q.set_variant(
            pcode,
            variant_key
        )
        # 2026-09-28 FIX: the Variant column holds a cell WIDGET (not model data), so
        # switching its selection never fires itemChanged/dataChanged - the signals
        # ResizeToContents listens for. Without this, the column stays sized to whatever
        # fit at initial load (e.g. "Standalone") even after picking a longer label (e.g.
        # "Educate a Child"), clipping the new text. Re-fit explicitly on every change.
        self.table.resizeColumnToContents(2)
        self.changed.emit()

    def _count_changed(self, n):
        if self._loading:
            return
        self.state.set_category_count(n)
        self.refresh(); self.changed.emit()

    def _rename_category(self, section, text):
        code = self._cat_code(section)
        if code is None:
            return
        self.state.rename_category(code, text)
        it = self.table.horizontalHeaderItem(section)
        if it:
            it.setText(f"{text or f'Category {code}'}  ({code})")
        self.changed.emit()
