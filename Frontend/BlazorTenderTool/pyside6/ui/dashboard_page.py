"""The Summary dashboard — a READ-ONLY reflection of the imported tender JSON.

Everything here is a static snapshot of what was extracted from the tender: the client /
tender facts, the product x category grid AS EXTRACTED, and the quote variations,
assumptions and analyst-attention lists. The ONE dynamic element is the category
cross-reference, which shows what each extracted category name is now called in the quote
(and its 1000-1019 flag) so a rename or re-allocation is visible at a glance.

Nothing on this page edits the quote. Allocation is changed only on the Setup page — that
separation is deliberate: the Summary answering to live quote state (while also showing the
imported snapshot) was an unresolvable conflict, so the two are now cleanly split."""
from PySide6.QtCore import Qt, Signal
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QLabel, QFrame, QScrollArea, QTabWidget,
    QGridLayout, QTableWidget, QTableWidgetItem, QHeaderView, QAbstractItemView, QPushButton,
)

import products
from ui.style import (WARN_BG, WARN_FG, BAD_BG, BAD_FG, ACCENT_TINT, ACCENT_TEXT)


class DashboardPage(QWidget):
    # kept for backwards compatibility with main_window's connect; never emitted now that
    # the Summary is read-only (it no longer edits the quote).
    reallocate = Signal()   # user asked to re-allocate categories (opens the Setup grid)

    def __init__(self, state):
        super().__init__()
        self.state = state

        outer = QVBoxLayout(self); outer.setContentsMargins(0, 0, 0, 0)
        self.tabs = QTabWidget()
        outer.addWidget(self.tabs)

        self.overview = QWidget()
        scroll = QScrollArea(); scroll.setWidgetResizable(True); scroll.setFrameShape(QFrame.NoFrame)
        scroll.setWidget(self.overview)
        ov = QVBoxLayout(self.overview); ov.setContentsMargins(28, 24, 28, 24); ov.setSpacing(16)

        # tender facts (from JSON)
        self.header = QFrame(); self.header.setObjectName("dashHeader")
        self.header_grid = QGridLayout(self.header); self.header_grid.setContentsMargins(20, 16, 20, 16)
        self.header_grid.setHorizontalSpacing(26); self.header_grid.setVerticalSpacing(10)
        ov.addWidget(self.header)

        # deliberate re-allocation entry point (no live editing on this page)
        act = QHBoxLayout()
        self.realloc_btn = QPushButton("Re-allocate categories")
        self.realloc_btn.setObjectName("primary")
        self.realloc_btn.clicked.connect(self.reallocate.emit)
        act.addWidget(self.realloc_btn)
        act.addWidget(QLabel("Change the number of categories and which product covers which "
                             "category, per quote."))
        act.addStretch(1)
        ov.addLayout(act)

        # product x category AS EXTRACTED (static)
        self.ext_head = self._h2("Extracted structure (as read from the tender)")
        ov.addWidget(self.ext_head)
        ext_card = QFrame(); ext_card.setObjectName("card")
        ec = QVBoxLayout(ext_card); ec.setContentsMargins(12, 12, 12, 12)
        self.ext_matrix = self._read_only_table()
        ec.addWidget(self.ext_matrix)
        ov.addWidget(ext_card)
        self.ext_note = QLabel("A snapshot of which product was extracted for which category. "
                               "This does not change — adjust the live allocation on the Setup page.")
        self.ext_note.setObjectName("pageSub"); self.ext_note.setWordWrap(True); ov.addWidget(self.ext_note)

        # dynamic cross-reference: extracted name -> category in the quote (+ flag)
        self.map_head = self._h2("Category cross-reference")
        ov.addWidget(self.map_head)
        map_card = QFrame(); map_card.setObjectName("card")
        mc = QVBoxLayout(map_card); mc.setContentsMargins(12, 12, 12, 12)
        self.map_table = self._read_only_table()
        mc.addWidget(self.map_table)
        ov.addWidget(map_card)
        self.map_note = QLabel("The only live part of this page: what each extracted category is now "
                               "called in the quote, and its member-data flag (1000-1019).")
        self.map_note.setObjectName("pageSub"); self.map_note.setWordWrap(True); ov.addWidget(self.map_note)

        # JSON lists (static)
        self.var_head = self._h2("Quote variations"); ov.addWidget(self.var_head)
        self.var_box = QVBoxLayout(); ov.addLayout(self.var_box)
        self.assum_head = self._h2("Assumptions applied"); ov.addWidget(self.assum_head)
        self.assum_box = QVBoxLayout(); ov.addLayout(self.assum_box)
        self.att_head = self._h2("Needs analyst attention"); ov.addWidget(self.att_head)
        self.att_box = QVBoxLayout(); ov.addLayout(self.att_box)
        ov.addStretch(1)

        self.tabs.addTab(scroll, "Overview")

    # -- small helpers --
    def _h2(self, text):
        lab = QLabel(text); lab.setObjectName("dashH2"); return lab

    def _read_only_table(self):
        t = QTableWidget(0, 0)
        t.verticalHeader().setVisible(False)
        t.setEditTriggers(QAbstractItemView.NoEditTriggers)
        t.setSelectionMode(QAbstractItemView.NoSelection)
        t.setFocusPolicy(Qt.NoFocus)
        return t

    def _clear_box(self, box):
        # Deferred delete: never destroy a widget synchronously while Qt may still be
        # inside a layout/stylesheet/event pass that references it.
        while box.count():
            it = box.takeAt(0)
            w = it.widget()
            if w is not None:
                w.hide()
                w.deleteLater()

    # -- refresh (all read-only; nothing here mutates the quote) --
    def refresh(self):
        self._fill_header()
        self._fill_extracted()
        self._fill_mapping()
        self._fill_lists()

    def _extracted_products(self, tiles):
        """Distinct app product codes present in the tiles, in registry order, plus any
        raw product names that didn't resolve to an app product."""
        codes, unrec = [], []
        order = {p.code: i for i, p in enumerate(products.PRODUCTS)}
        for t in tiles:
            res = products.resolve(t.get("product"))
            prod = res[0] if isinstance(res, tuple) else res
            if prod is None:
                raw = str(t.get("product") or "?")
                if raw not in unrec:
                    unrec.append(raw)
            elif prod.code not in codes:
                codes.append(prod.code)
        codes.sort(key=lambda c: order.get(c, 999))
        return codes, unrec

    def _fill_header(self):
        for i in reversed(range(self.header_grid.count())):
            w = self.header_grid.itemAt(i).widget()
            if w:
                self.header_grid.removeWidget(w)
                w.hide()
                w.deleteLater()
        s = self.state.summary or {}
        if not s:
            lab = QLabel("No tender imported yet. Use “Import JSON” or “Load sample”. This page is a "
                         "read-only reflection of the imported tender.")
            lab.setObjectName("dashV"); lab.setWordWrap(True)
            self.header_grid.addWidget(lab, 0, 0)
            return
        client = s.get("client", {}) or {}
        meta = s.get("metadata", {}) or {}
        conf = (s.get("confidence_summary", {}) or {}).get("overall_confidence", "")
        broker = (meta.get("broker", {}) or {}).get("company") or (meta.get("broker", {}) or {}).get("name") or ""
        order = s.get("category_order") or []
        prod_codes, _ = self._extracted_products(s.get("tiles", []) or [])
        pairs = [
            ("Fund", client.get("fund_name") or client.get("name") or "—"),
            ("Broker", broker or "—"),
            ("Industry", client.get("industry_secondary") or client.get("industry_primary") or "—"),
            ("Location", client.get("country") or "—"),
            ("New / existing", "New" if meta.get("is_new_scheme")
             else ("Existing" if meta.get("is_new_scheme") is False else "—")),
            ("Categories extracted", str(len(order))),
            ("Products extracted", str(len(prod_codes))),
            ("Confidence", str(conf).title() or "—"),
        ]
        for col, (k, v) in enumerate(pairs):
            kk = QLabel(k.upper()); kk.setObjectName("dashK")
            vv = QLabel(str(v)); vv.setObjectName("dashV"); vv.setWordWrap(True)
            self.header_grid.addWidget(kk, 0, col)
            self.header_grid.addWidget(vv, 1, col)

    def _fill_extracted(self):
        s = self.state.summary or {}
        tiles = s.get("tiles", []) or []
        rows = list(s.get("category_order") or [])
        if not rows:
            seen = []
            for t in tiles:
                nm = str(t.get("category_name") or "").strip() or "Category"
                if nm not in seen:
                    seen.append(nm)
            rows = seen
        codes, unrec = self._extracted_products(tiles)
        ticks = set()
        for t in tiles:
            nm = str(t.get("category_name") or "").strip() or "Category"
            res = products.resolve(t.get("product"))
            prod = res[0] if isinstance(res, tuple) else res
            if prod is not None:
                ticks.add((nm, prod.code))

        tbl = self.ext_matrix
        tbl.clear()
        tbl.setColumnCount(1 + len(codes))
        tbl.setHorizontalHeaderLabels(["Category (member group)"] + codes)
        tbl.setRowCount(len(rows))
        tbl.horizontalHeader().setSectionResizeMode(0, QHeaderView.Stretch)
        for ci in range(1, tbl.columnCount()):
            tbl.horizontalHeader().setSectionResizeMode(ci, QHeaderView.ResizeToContents)
        for r, nm in enumerate(rows):
            name = QTableWidgetItem(nm); name.setFlags(Qt.ItemIsEnabled)
            tbl.setItem(r, 0, name)
            for ci, code in enumerate(codes, start=1):
                cell = QTableWidgetItem("✓" if (nm, code) in ticks else "")
                cell.setFlags(Qt.ItemIsEnabled)
                cell.setTextAlignment(Qt.AlignCenter)
                if (nm, code) in ticks:
                    cell.setForeground(Qt.darkGreen)
                tbl.setItem(r, ci, cell)
        self.ext_note.setText(
            "A snapshot of which product was extracted for which category. This does not change — "
            "adjust the live allocation on the Setup page."
            + (f"  Unrecognised product tiles: {', '.join(unrec)}." if unrec else ""))

    def _fill_mapping(self):
        s = self.state.summary or {}
        name_to_code = s.get("name_to_code") or {}
        order = list(s.get("category_order") or list(name_to_code.keys()))
        tbl = self.map_table
        tbl.clear()
        tbl.setColumnCount(2)
        tbl.setHorizontalHeaderLabels(["Extracted category", "In this quote"])
        tbl.setRowCount(len(order))
        tbl.horizontalHeader().setSectionResizeMode(0, QHeaderView.Stretch)
        tbl.horizontalHeader().setSectionResizeMode(1, QHeaderView.Stretch)
        for r, nm in enumerate(order):
            code = name_to_code.get(nm)
            if code is None:
                cur = "—"
            elif self.state.categories.get(code) is not None:
                cur = f"{self.state.categories.name_of(code) or f'Category {code}'}   (flag {code})"
            else:
                cur = f"removed (was flag {code})"
            a = QTableWidgetItem(str(nm)); a.setFlags(Qt.ItemIsEnabled)
            b = QTableWidgetItem(cur); b.setFlags(Qt.ItemIsEnabled)
            tbl.setItem(r, 0, a); tbl.setItem(r, 1, b)
        self.map_head.setVisible(bool(order))
        self.map_table.setVisible(bool(order))
        self.map_note.setVisible(bool(order))

    def _pill_row(self, box, tag, tag_kind, text):
        row = QFrame(); row.setObjectName("card")
        h = QHBoxLayout(row); h.setContentsMargins(12, 8, 12, 8); h.setSpacing(10)
        pill = QLabel(tag); pill.setObjectName("tagPill")
        bg, fg = {"amber": (WARN_BG, WARN_FG), "red": (BAD_BG, BAD_FG),
                  "acc": (ACCENT_TINT, ACCENT_TEXT)}.get(tag_kind, (ACCENT_TINT, ACCENT_TEXT))
        pill.setStyleSheet(f"background:{bg}; color:{fg}; border-radius:9px; padding:1px 8px; font-size:9pt; font-weight:600;")
        msg = QLabel(text); msg.setWordWrap(True)
        h.addWidget(pill, 0, Qt.AlignTop); h.addWidget(msg, 1)
        box.addWidget(row)

    def _fill_lists(self):
        s = self.state.summary or {}
        self._clear_box(self.var_box); self._clear_box(self.assum_box); self._clear_box(self.att_box)

        variations = s.get("quote_variations", [])
        for v in variations:
            self._pill_row(self.var_box, str(v.get("label") or f"Quote {v.get('id','')}"), "acc",
                           str(v.get("description") or ""))
        self.var_head.setVisible(bool(variations))

        assumptions = s.get("assumptions_applied", [])
        for a in assumptions:
            where = a.get("tile_id") or "tender"
            self._pill_row(self.assum_box, "assumed", "amber",
                           f"{where}: {a.get('field','')} — {a.get('value_assumed','')} ({a.get('reason','')})")
        self.assum_head.setVisible(bool(assumptions))

        attention = s.get("human_review_required", [])
        for h in attention:
            kind = str(h.get("category") or "review")
            self._pill_row(self.att_box, kind, "red",
                           f"{h.get('issue','')} — {h.get('detail','')}")
        self.att_head.setVisible(bool(attention))
