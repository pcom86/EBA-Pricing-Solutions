"""The Age-Related Benefit Calculator dialog — a faithful, restyled port of the Combined
Tech Tool's frmAgeBenefit userform. It runs against the CURRENT member sheet's calculated
cover columns (the GLA / SP sheets), computing a cover amount per member of a chosen category
from their age (last or next birthday on a calculation date) via either age bands or a
formula. Nothing is written until 'Calculate'; the maths lives in the pure age_benefit.py."""
from datetime import date

from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (
    QDialog, QVBoxLayout, QHBoxLayout, QFormLayout, QGridLayout, QLabel, QComboBox,
    QLineEdit, QSpinBox, QRadioButton, QButtonGroup, QDateEdit, QPushButton, QFrame,
    QTabWidget, QWidget, QTableWidget, QTableWidgetItem, QHeaderView, QPlainTextEdit,
    QAbstractItemView, QMessageBox,
)

import calculators.age_benefit as AB
from core.coerce import as_num


def _card(title=""):
    frame = QFrame(); frame.setObjectName("card")
    v = QVBoxLayout(frame); v.setContentsMargins(16, 14, 16, 16); v.setSpacing(10)
    if title:
        h = QLabel(title); h.setObjectName("dashH2"); v.addWidget(h)
    return frame, v


class AgeBenefitDialog(QDialog):
    def __init__(self, sheet_name, columns, rows, categories, calc_date, parent=None):
        super().__init__(parent)
        self.setWindowTitle("Age-related benefit calculator")
        self.resize(720, 640)
        self.rows = rows
        self._calc_headers = [h for (a, h, k) in columns if k == "calc"]
        self._categories = list(categories)

        # results, read by the caller after exec()
        self.calculated = 0
        self.skipped = 0
        self.output_header = ""

        outer = QVBoxLayout(self); outer.setContentsMargins(22, 20, 22, 16); outer.setSpacing(12)
        title = QLabel("Age-related benefit calculator"); title.setObjectName("pageTitle")
        outer.addWidget(title)
        sub = QLabel(f"Sheet: {sheet_name}. Choose a category and an output column, then compute "
                     "each member's cover from their age using age bands or a formula. Values are "
                     "written when you click Calculate.")
        sub.setObjectName("pageSub"); sub.setWordWrap(True); outer.addWidget(sub)

        # -- top: category / output / date / basis --
        top_card, tv = _card()
        form = QFormLayout(); form.setSpacing(10); form.setLabelAlignment(Qt.AlignLeft)
        self.category = QComboBox()
        for c in self._categories:
            self.category.addItem(f"{c.name or f'Category {c.code}'}  ({c.code})", c.code)
        self.output = QComboBox()
        for h in self._calc_headers:
            self.output.addItem(h, h)
        self.calc_date = QDateEdit(); self.calc_date.setCalendarPopup(True)
        self.calc_date.setDisplayFormat("dd MMM yyyy")
        self.calc_date.setDate(QDate(calc_date.year, calc_date.month, calc_date.day))
        self.alb = QRadioButton("Last birthday"); self.alb.setChecked(True)
        self.anb = QRadioButton("Next birthday")
        grp = QButtonGroup(self); grp.addButton(self.alb); grp.addButton(self.anb)
        basis = QHBoxLayout(); basis.addWidget(self.alb); basis.addWidget(self.anb); basis.addStretch(1)
        basis_holder = QWidget(); basis_holder.setLayout(basis)
        form.addRow("Category:", self.category)
        form.addRow("Output column:", self.output)
        form.addRow("Calculation date:", self.calc_date)
        form.addRow("Age basis:", basis_holder)
        tv.addLayout(form)
        outer.addWidget(top_card)

        # -- method tabs --
        self.tabs = QTabWidget()
        self.tabs.addTab(self._bands_tab(), "Age bands")
        self.tabs.addTab(self._formula_tab(), "Formula")
        outer.addWidget(self.tabs, 1)

        # -- buttons --
        line = QFrame(); line.setFrameShape(QFrame.HLine); line.setStyleSheet("color:#E5E8EC;")
        outer.addWidget(line)
        buttons = QHBoxLayout(); buttons.addStretch(1)
        cancel = QPushButton("Cancel"); cancel.clicked.connect(self.reject)
        run = QPushButton("Calculate"); run.setObjectName("primary"); run.clicked.connect(self._calculate)
        buttons.addWidget(cancel); buttons.addWidget(run)
        outer.addLayout(buttons)
        run.setEnabled(bool(self._calc_headers))

    # ---------- age-bands tab ----------
    def _bands_tab(self):
        page = QWidget(); v = QVBoxLayout(page); v.setContentsMargins(4, 10, 4, 4); v.setSpacing(10)

        self.band_table = QTableWidget(0, 5)
        self.band_table.setHorizontalHeaderLabels(["Min age", "Max age", "Type", "Value", "Max cover"])
        self.band_table.verticalHeader().setVisible(False)
        self.band_table.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        self.band_table.setSelectionBehavior(QAbstractItemView.SelectRows)
        self.band_table.setSelectionMode(QAbstractItemView.SingleSelection)
        self.band_table.setEditTriggers(QAbstractItemView.NoEditTriggers)
        self.band_table.setMaximumHeight(190)
        v.addWidget(self.band_table)

        entry = QGridLayout(); entry.setHorizontalSpacing(8); entry.setVerticalSpacing(6)
        self.b_min = QSpinBox(); self.b_min.setRange(0, 120)
        self.b_max = QSpinBox(); self.b_max.setRange(0, 120); self.b_max.setValue(120)
        self.b_type = QComboBox(); self.b_type.addItems(AB.BAND_KINDS)
        self.b_value = QLineEdit(); self.b_value.setPlaceholderText("amount or multiple")
        self.b_cap = QLineEdit(); self.b_cap.setPlaceholderText("blank = no cap")
        self._value_lbl = QLabel("Amount:")
        self.b_type.currentTextChanged.connect(
            lambda k: self._value_lbl.setText("Multiple:" if k == AB.BAND_MULTIPLE else "Amount:"))
        entry.addWidget(QLabel("Min age:"), 0, 0); entry.addWidget(self.b_min, 0, 1)
        entry.addWidget(QLabel("Max age:"), 0, 2); entry.addWidget(self.b_max, 0, 3)
        entry.addWidget(QLabel("Type:"), 0, 4); entry.addWidget(self.b_type, 0, 5)
        entry.addWidget(self._value_lbl, 1, 0); entry.addWidget(self.b_value, 1, 1)
        entry.addWidget(QLabel("Max cover:"), 1, 2); entry.addWidget(self.b_cap, 1, 3)
        add = QPushButton("Add band"); add.clicked.connect(self._add_band)
        entry.addWidget(add, 1, 5)
        v.addLayout(entry)

        row = QHBoxLayout()
        rem = QPushButton("Remove selected"); rem.clicked.connect(self._remove_band)
        clr = QPushButton("Clear"); clr.clicked.connect(lambda: self.band_table.setRowCount(0))
        note = QLabel(
            "A Salary Multiple uses the member's annual salary; "
            "the cap limits the result. Age ranges are inclusive, "
            "so 0-15 followed by 15-20 overlaps. "
            "The next contiguous band would start at 16."
        )
        note.setObjectName("pageSub"); note.setWordWrap(True)
        row.addWidget(rem); row.addWidget(clr); row.addStretch(1)
        v.addLayout(row); v.addWidget(note); v.addStretch(1)
        return page

    def _add_band(self):
        value = as_num(
            self.b_value.text(),
            as_int=False,
        )

        if value is None:
            QMessageBox.warning(
                self,
                "Add band",
                "Enter a numeric value for the band.",
            )
            return

        cap_text = self.b_cap.text().strip()
        cap = as_num(
            cap_text,
            as_int=False,
        )

        if cap_text and cap is None:
            QMessageBox.warning(
                self,
                "Add band",
                "Max cover must be numeric or left blank.",
            )
            return

        candidate = AB.AgeBand(
            min_age=self.b_min.value(),
            max_age=self.b_max.value(),
            kind=self.b_type.currentText(),
            value=value,
            cap=cap,
        )

        # Validate the proposed complete band set before changing
        # the visible table.
        proposed = self._read_bands() + [candidate]
        problem = AB.validate_bands(proposed)

        if problem:
            QMessageBox.warning(
                self,
                "Add band",
                problem,
            )
            return

        row = self.band_table.rowCount()
        self.band_table.insertRow(row)

        cells = [
            str(candidate.min_age),
            str(candidate.max_age),
            candidate.kind,
            f"{candidate.value:g}",
            (
                ""
                if candidate.cap in (None, 0)
                else f"{candidate.cap:g}"
            ),
        ]

        for column, text in enumerate(cells):
            item = QTableWidgetItem(text)

            if column in (0, 1, 3, 4):
                item.setTextAlignment(
                    Qt.AlignRight
                    | Qt.AlignVCenter
                )

            self.band_table.setItem(
                row,
                column,
                item,
            )

    def _remove_band(self):
        r = self.band_table.currentRow()
        if r >= 0:
            self.band_table.removeRow(r)

    def _read_bands(self):
        def cell(r, c):
            it = self.band_table.item(r, c)
            return it.text() if it else ""
        return [AB.AgeBand(
            min_age=int(as_num(cell(r, 0), as_int=True) or 0),
            max_age=int(as_num(cell(r, 1), as_int=True) or 0),
            kind=cell(r, 2) or AB.BAND_FLAT,
            value=as_num(cell(r, 3), as_int=False) or 0.0,
            cap=as_num(cell(r, 4), as_int=False),
        ) for r in range(self.band_table.rowCount())]

    # ---------- formula tab ----------
    def _formula_tab(self):
        page = QWidget(); v = QVBoxLayout(page); v.setContentsMargins(4, 10, 4, 4); v.setSpacing(10)
        help_lbl = QLabel("Variables: age and salary. Functions: IF, MIN, MAX, ROUND, ABS, AND, OR, "
                          "NOT.\nExample:  IF(age<50, salary*3, salary*2)")
        help_lbl.setObjectName("pageSub"); help_lbl.setWordWrap(True); v.addWidget(help_lbl)

        self.formula = QPlainTextEdit()
        self.formula.setPlaceholderText("e.g. IF(age<55, salary*3, salary*2)")
        self.formula.setFixedHeight(90)
        v.addWidget(self.formula)

        cap_row = QHBoxLayout()
        cap_row.addWidget(QLabel("Max cover (cap):"))
        self.f_cap = QLineEdit(); self.f_cap.setPlaceholderText("blank = no cap"); self.f_cap.setMaximumWidth(160)
        cap_row.addWidget(self.f_cap); cap_row.addStretch(1)
        v.addLayout(cap_row)

        prev_card, pv = _card("Test")
        prev = QHBoxLayout()
        prev.addWidget(QLabel("Age:"))
        self.p_age = QSpinBox(); self.p_age.setRange(0, 120); self.p_age.setValue(35)
        prev.addWidget(self.p_age)
        prev.addWidget(QLabel("Salary:"))
        self.p_salary = QLineEdit("250000"); self.p_salary.setMaximumWidth(140)
        prev.addWidget(self.p_salary)
        test = QPushButton("Test"); test.clicked.connect(self._test_formula)
        prev.addWidget(test); prev.addStretch(1)
        pv.addLayout(prev)
        self.p_result = QLabel("Result: \u2014"); self.p_result.setObjectName("pageSub")
        pv.addWidget(self.p_result)
        v.addWidget(prev_card); v.addStretch(1)
        return page

    def _test_formula(self):
        salary = as_num(self.p_salary.text(), as_int=False) or 0.0
        try:
            value = AB.eval_formula(self.formula.toPlainText(), self.p_age.value(), salary)
        except AB.FormulaError as e:
            self.p_result.setText(str(e)); return
        value = AB.apply_cap(value, as_num(self.f_cap.text(), as_int=False))
        self.p_result.setText(f"Result: {value:,.2f}")

    # ---------- calculate ----------
    def _build_calculator(self):
        """Return (calc, needs_salary) for the active tab, or raise ValueError with a message."""
        if self.tabs.currentIndex() == 0:
            bands = self._read_bands()
            problem = AB.validate_bands(bands)
            if problem:
                raise ValueError(problem)
            return AB.make_band_calculator(bands)
        expr = self.formula.toPlainText()
        try:                                     # validate once, up front, with sample values
            AB.eval_formula(expr, 35, 250000.0)
        except AB.FormulaError as e:
            raise ValueError(str(e)) from e
        return AB.make_formula_calculator(expr, as_num(self.f_cap.text(), as_int=False))

    def _calculate(self):
        if self.category.currentIndex() < 0:
            QMessageBox.warning(self, "Calculate", "Select a category."); return
        if self.output.currentIndex() < 0:
            QMessageBox.warning(self, "Calculate", "Select an output column."); return
        try:
            calc, needs_salary = self._build_calculator()
        except ValueError as e:
            QMessageBox.warning(self, "Calculate", str(e)); return

        code = self.category.currentData()
        header = self.output.currentData()
        qd = self.calc_date.date()
        result = AB.compute(self.rows, code, date(qd.year(), qd.month(), qd.day()),
                            self.anb.isChecked(), calc, needs_salary)

        for i in result.matched:                 # clear this category's cells, then write successes
            self.rows[i].computed.pop(header, None)
        for i, value in result.values.items():
            self.rows[i].computed[header] = value

        self.calculated, self.skipped, self.output_header = result.calculated, result.skipped, header
        if not result.matched:
            QMessageBox.information(self, "Calculate", "No members are in that category on this sheet.")
            return
        self.accept()
