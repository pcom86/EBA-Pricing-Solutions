"""A product's benefit page for the active quote.

Detail products (GIP, TIP, Extended Family Cover) use DetailBenefitPage — a per-category page
with pill selectors and two-column inputs/benefits. Every other product uses the
fields-vs-categories grid. BenefitPage exposes a single `changed` signal that the main window
connects to re-validation, regardless of which kind of page it is.
"""
from PySide6.QtCore import Signal, Qt
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QLabel, QFrame,
    QTableView, QHeaderView, QAbstractItemView,
)

from ui.delegates import FieldDelegate
from ui.benefit_model import BenefitTableModel
from ui.detail_page import DetailBenefitPage
import benefits.benefit_details as BD


class BenefitPage(QWidget):
    changed = Signal()

    def __init__(self, product, state):
        super().__init__()
        self.product = product
        self.state = state
        # All product pages now use the category-pill/detail layout.
        # BD.DETAIL_PRODUCTS only determines whether the product ALSO has
        # a rich benefit-detail model; it no longer determines page shape.
        self._is_detail = True

        outer = QVBoxLayout(self); outer.setContentsMargins(0, 0, 0, 0); outer.setSpacing(0)

        if self._is_detail:
            self.model = None
            self.detail = DetailBenefitPage(product, state)
            self.detail.changed.connect(self.changed)
            outer.addWidget(self.detail)
        else:
            self.detail = None
            self.model = BenefitTableModel(product, state)
            self.model.dataChanged.connect(lambda *a: self.changed.emit())
            self._build_grid(outer)

    def _build_grid(self, outer):
        outer.setContentsMargins(28, 24, 28, 24); outer.setSpacing(14)
        header = QHBoxLayout()
        title = QLabel(self.product.name); title.setObjectName("pageTitle")
        self.variant_pill = QLabel(""); self.variant_pill.setObjectName("pageSub"); self.variant_pill.setVisible(False)
        self.status = QLabel("Not checked"); self.status.setObjectName("pill"); self.status.setProperty("state", "idle")
        header.addWidget(title); header.addSpacing(12); header.addWidget(self.variant_pill)
        header.addStretch(1); header.addWidget(self.status)
        outer.addLayout(header)

        self.sub = QLabel(""); self.sub.setObjectName("pageSub"); outer.addWidget(self.sub)
        self.legend = QLabel("Green = ready for input   ·   White = locked until the option it "
                             "depends on is set   ·   Red = needs attention (hover the cell to see why)")
        self.legend.setObjectName("pageSub"); self.legend.setWordWrap(True); outer.addWidget(self.legend)

        card = QFrame(); card.setObjectName("card")
        cl = QVBoxLayout(card); cl.setContentsMargins(12, 12, 12, 12)
        self.table = QTableView(); self.table.setModel(self.model)
        self.table.setItemDelegate(FieldDelegate(self.table))
        self.table.setSelectionMode(QAbstractItemView.SingleSelection)
        self.table.setSelectionBehavior(QAbstractItemView.SelectItems)
        self.table.verticalHeader().setSectionResizeMode(QHeaderView.Fixed)
        self.table.verticalHeader().setDefaultSectionSize(34)
        self.table.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        self.table.horizontalHeader().setMinimumSectionSize(120)
        self.table.setEditTriggers(QAbstractItemView.DoubleClicked
                                   | QAbstractItemView.EditKeyPressed | QAbstractItemView.AnyKeyPressed)
        # 2026-09-28 FIX: SelectedClicked only fires if the cell was ALREADY the current
        # selection before this click (Qt semantics), so clicking a DIFFERENT cell than the
        # one last selected needed a first click to select + a second click to edit - the
        # inconsistent "some cells need 2 clicks" behaviour. Connecting .clicked directly
        # below opens the editor unconditionally on the very first click, regardless of
        # prior selection state, matching the FieldDelegate auto-popup fix's original intent
        # ("one click and the list is open").
        self.table.clicked.connect(self._edit_on_first_click)
        cl.addWidget(self.table)
        outer.addWidget(card, 1)


    def _edit_on_first_click(self, index):
        """Open the editor immediately on the very first click on an editable cell,
        regardless of whether it was already the current selection (see 2026-09-28 fix
        note on setEditTriggers above)."""
        if index.flags() & Qt.ItemIsEditable:
            self.table.edit(index)

    def refresh(self):
        if self._is_detail:
            self.detail.refresh()
            return
        q = self.state.active_quote()
        if self.product.has_variants():
            key = q.selection.variant(self.product.code)
            basis = self.product.basis_for(key)
            self.variant_pill.setText(f"Variant: {self.product.variant_label(key)}"
                                      + (f"  ·  basis {basis}" if basis else ""))
            self.variant_pill.setVisible(True)
        else:
            self.variant_pill.setVisible(False)
        self.model.rebuild()
        n = self.model.columnCount()
        self.sub.setText("One column per allocated category — tick more on the Setup page."
                         if n else "Not allocated to any category yet — tick some on the Setup page.")

    def apply_issues(self, issues):
        if self._is_detail:
            self.detail.apply_issues(issues)
            return
        mapping = {}
        for i in issues:
            if i.area != self.product.code or i.index < 0:
                continue
            if i.field in self.model.row_of_key and i.index in self.model.cols:
                r = self.model.row_of_key[i.field]
                c = self.model.cols.index(i.index)
                mapping[(r, c)] = (i.message, i.severity)
        self.model.set_invalid(mapping)
        errs = sum(1 for i in issues if i.area == self.product.code and i.severity == "error")
        self.status.setText("Verified" if errs == 0 else f"{errs} to fix")
        self.status.setProperty("state", "ok" if errs == 0 else "bad")
        self.status.style().unpolish(self.status); self.status.style().polish(self.status)
