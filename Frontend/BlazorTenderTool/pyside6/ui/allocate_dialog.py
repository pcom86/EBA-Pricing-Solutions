"""The 'Assign Categories to Slots' form — shown after Import JSON and from the Summary's
Re-allocate button. Laid out as one card PER PRODUCT (styled like the rest of the tool): each
product card has a per-quote Standalone/Accelerator selector where relevant, then a grid whose
rows are that product's extracted categories and whose columns are the quotes; each cell picks
the slot that category lands in for that quote (or leaves it out). Hovering a category shows its
benefits. A 'Number of categories' control sets how many slots exist. Nothing commits until Load."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (
    QDialog, QVBoxLayout, QHBoxLayout, QGridLayout, QLabel, QComboBox, QSpinBox,
    QPushButton, QFrame, QScrollArea, QWidget,
)

import products
from core.constants import MAX_CATEGORIES
from ui.style import ACCENT

_NONE_LABEL = "— not in quote —"


def _muted(text):
    lab = QLabel(text); lab.setObjectName("pageSub"); return lab


class AllocateDialog(QDialog):
    def __init__(self, allocations, category_names, quote_names, n_slots,
                 slot_by_quote, variant_by_quote, target_label, parent=None):
        super().__init__(parent)
        self.setWindowTitle("Assign Categories to Slots")
        self.resize(1040, 720)
        self._allocations = allocations
        self._quote_names = list(quote_names)
        self._n_quotes = len(quote_names)
        self._slot_combo = {}       # (tile_index, quote_index) -> slot QComboBox
        self._variant_combo = {}    # (product_code, quote_index) -> Type QComboBox

        outer = QVBoxLayout(self); outer.setContentsMargins(22, 20, 22, 16); outer.setSpacing(10)
        title = QLabel("Assign Categories to Slots"); title.setObjectName("pageTitle")
        outer.addWidget(title)
        sub = QLabel(f"Target: {target_label}. For each product, choose which slot each category "
                     "goes into per quote — or leave it out. Hover a category to see its benefits. "
                     "Pre-filled from the tender; change anything.")
        sub.setObjectName("pageSub"); sub.setWordWrap(True); outer.addWidget(sub)
        if any("—" in n or "-" in n for n in self._quote_names):
            legend = _muted("Quotes:   " + "      ".join(self._quote_names)); legend.setWordWrap(True)
            outer.addWidget(legend)

        top = QHBoxLayout()
        top.addWidget(QLabel("Number of categories (slots):"))
        self.count = QSpinBox(); self.count.setRange(1, MAX_CATEGORIES)
        self.count.setValue(max(1, min(MAX_CATEGORIES, n_slots)))
        self.count.valueChanged.connect(self._rebuild_slot_options)
        top.addWidget(self.count); top.addStretch(1)
        outer.addLayout(top)

        scroll = QScrollArea(); scroll.setWidgetResizable(True); scroll.setFrameShape(QFrame.NoFrame)
        host = QWidget(); hv = QVBoxLayout(host); hv.setContentsMargins(2, 4, 8, 4); hv.setSpacing(14)
        scroll.setWidget(host); outer.addWidget(scroll, 1)

        order = {p.code: i for i, p in enumerate(products.PRODUCTS)}
        by_prod = {}
        for ti, a in enumerate(allocations):
            by_prod.setdefault(a["code"], []).append((ti, a))
        for code in sorted(by_prod, key=lambda c: order.get(c, 999)):
            hv.addWidget(self._product_card(code, by_prod[code], n_slots, slot_by_quote, variant_by_quote))
        hv.addStretch(1)

        line = QFrame(); line.setFrameShape(QFrame.HLine); line.setStyleSheet("color:#E5E8EC;")
        outer.addWidget(line)
        buttons = QHBoxLayout(); buttons.addStretch(1)
        cancel = QPushButton("Cancel"); cancel.clicked.connect(self.reject)
        load = QPushButton("Load"); load.setObjectName("primary"); load.clicked.connect(self.accept)
        buttons.addWidget(cancel); buttons.addWidget(load)
        outer.addLayout(buttons)

    # -- helpers --
    def _short(self, qi):
        nm = self._quote_names[qi]
        for d in ("—", "–", "-"):
            if d in nm:
                return nm.split(d)[0].strip()
        return nm if len(nm) <= 12 else f"Quote {qi + 1}"

    def _benefit_tooltip(self, a):
        obj = a["object"]; prod = products.get(a["code"])
        lines = []
        for key in getattr(obj, "__dataclass_fields__", {}):
            if key in ("category_name", "variant"):
                continue
            v = getattr(obj, key, None)
            if v in (None, "", False):
                continue
            disp = "Yes" if v is True else (f"{v:g}" if isinstance(v, float) else str(v))
            lines.append(f"{key.replace('_', ' ').capitalize()}: {disp}")
        head = f"{prod.name if prod else a['code']} — {a['category_name']}"
        body = "<br>".join(lines) if lines else "(no benefit fields set)"
        return f"<b>{head}</b><br>{body}"

    def _fill_slot(self, cb, n):
        cb.addItem(_NONE_LABEL, None)
        for i in range(n):
            cb.addItem(f"Category {i + 1}", i)

    def _select(self, cb, data):
        idx = cb.findData(data) if data is not None else 0
        cb.setCurrentIndex(idx if idx >= 0 else 0)

    def _rebuild_slot_options(self, n):
        for cb in self._slot_combo.values():
            keep = cb.currentData()
            cb.blockSignals(True)
            cb.clear(); self._fill_slot(cb, n)
            self._select(cb, keep if (keep is not None and keep < n) else None)
            cb.blockSignals(False)

    def _product_card(self, code, tiles, n_slots, slot_by_quote, variant_by_quote):
        prod = products.get(code)
        card = QFrame(); card.setObjectName("card")
        v = QVBoxLayout(card); v.setContentsMargins(16, 14, 16, 16); v.setSpacing(10)
        hdr = QLabel(prod.name if prod else code); hdr.setObjectName("dashH2")
        v.addWidget(hdr)

        grid = QGridLayout(); grid.setHorizontalSpacing(12); grid.setVerticalSpacing(8)
        grid.setColumnStretch(0, 1)

        # main header row: Quote 1 / Quote 2 / Quote 3
        grid.addWidget(_muted("Category"), 0, 0)
        for qi in range(self._n_quotes):
            h = QLabel(self._short(qi)); h.setAlignment(Qt.AlignCenter)
            h.setToolTip(self._quote_names[qi])
            h.setStyleSheet("font-weight:600; color:#15181A;")
            grid.addWidget(h, 0, qi + 1)

        # sub-header row (variant products only): Standalone/Accelerator under each quote column
        first_cat_row = 1
        if prod is not None and prod.has_variants():
            grid.addWidget(_muted("Type"), 1, 0)
            for qi in range(self._n_quotes):
                cb = QComboBox(); cb.setMinimumWidth(150)
                for vv in prod.variants:
                    cb.addItem(vv.label, vv.key)
                cur = (variant_by_quote[qi].get(code) if qi < len(variant_by_quote) else None) or prod.default_variant()
                idx = cb.findData(cur); cb.setCurrentIndex(idx if idx >= 0 else 0)
                self._variant_combo[(code, qi)] = cb
                grid.addWidget(cb, 1, qi + 1)
            first_cat_row = 2

        # category rows with the slot dropdowns
        for r, (ti, a) in enumerate(tiles):
            gr = first_cat_row + r
            lab = QLabel(f'{a["category_name"]}  <span style="color:{ACCENT}; font-weight:700">&#9432;</span>')
            lab.setTextFormat(Qt.RichText); lab.setToolTip(self._benefit_tooltip(a))
            grid.addWidget(lab, gr, 0)
            for qi in range(self._n_quotes):
                cb = QComboBox(); cb.setMinimumWidth(150); self._fill_slot(cb, n_slots)
                s = slot_by_quote[qi][ti] if (qi < len(slot_by_quote) and ti < len(slot_by_quote[qi])) else None
                self._select(cb, s)
                self._slot_combo[(ti, qi)] = cb
                grid.addWidget(cb, gr, qi + 1)
        v.addLayout(grid)
        return card

    # -- result --
    def result_matrix(self):
        """Return (n_slots, slot_by_quote, variant_by_quote)."""
        n = self.count.value()
        slot_by_quote = []
        for qi in range(self._n_quotes):
            per = [self._slot_combo[(ti, qi)].currentData() if (ti, qi) in self._slot_combo else None
                   for ti in range(len(self._allocations))]
            slot_by_quote.append(per)
        variant_by_quote = []
        for qi in range(self._n_quotes):
            vm = {code: cb.currentData() for (code, q2), cb in self._variant_combo.items() if q2 == qi}
            variant_by_quote.append(vm)
        return n, slot_by_quote, variant_by_quote
