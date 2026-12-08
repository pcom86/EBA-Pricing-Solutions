"""The Scheme page — one scheme sheet PER QUOTE, mirroring the Combined Tech Tool's Main
Menu (Scheme Details, Commission, Fees, Rating Selections), excluding the product-selection
table at the bottom (products are chosen on the Setup grid instead). Laid out in cards inside
a scroll area so nothing compresses; dropdown fields use the same option lists as the tool.

All dropdown options, the Doer/Checker-by-Quote-Type lists, the Industry->Secondary Industry
filter, and the commission-band lookup are sourced live from rules/scheme_master_data.py (which
reads parquet files built from the real Combined Tech Tool Main Menu / Assumptions sheets). Do
NOT hardcode option lists here — if the Tech Tool changes, update
tender_tool_master_validations.xlsx and re-run master_to_parquet.py instead."""
from datetime import date

from PySide6.QtCore import Qt, QDate, QTimer, Signal
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QFormLayout, QLabel, QLineEdit,
    QComboBox, QDateEdit, QFrame, QScrollArea,
)

from core.models import SchemeInputs
from core.coerce import as_num
from rules import scheme_master_data as smd

YES_NO = ["No", "Yes"]                                  # matches Input Lists!B4:B5 (Yes/No); No first for a sane default
QUOTE_TYPES = smd.options("Quote Type")                 # TT Main Menu row 4
QUOTE_GROUPS = smd.options("Quote Group")                # TT Main Menu row 5
QUOTE_NUMBERS = [str(int(v)) for v in smd.options("Quote Number")]  # TT Main Menu row 6
BRANCHES = smd.options("Branch")                          # TT Main Menu row 19
INTERMEDIARIES = smd.options("Intermediary")              # TT Main Menu row 16
COUNTRY_SCALES = smd.options("Commission Scale")          # TT Main Menu row 24
PREMIUM_FREQ = smd.options("Premium Frequency")           # TT Main Menu row 42
FEE_STRUCTURES = smd.options("Fee Structure")             # TT Main Menu row 44
SALARY_DEFS = smd.options("Salary Definition")            # TT Main Menu row 68
INDUSTRIES = smd.options("Industry")                      # TT Assumptions!B97:B122
REGIONS = smd.options("Region")                           # TT Assumptions!B83:B95 (includes Mixed Region)

_MIN_DATE = smd.field_min_date("Calculation Date", default=date(2022, 1, 1))  # TT Main Menu rows 12-14


def _combo(options, editable=False, min_width=None):
    cb = QComboBox(); cb.addItems(options); cb.setEditable(editable)
    if editable:
        cb.setCurrentText("")
    if editable:
        # Editable combos hold free-typed/long TT values (e.g. "Farming, Hunting and Related
        # Activities" is ~208px of text) — give them real room so a near-fit doesn't clip a
        # character or two even when the cursor IS correctly at position 0. A fixed 260px
        # floor is a deliberate, generous default; specific long-value fields below widen
        # further based on their actual longest known option.
        cb.setMinimumWidth(min_width or 260)
    return cb


def _date(min_date=None):
    d = QDateEdit(); d.setCalendarPopup(True); d.setDisplayFormat("dd MMM yyyy")
    d.setDate(QDate.currentDate()); d.setMinimumWidth(150)
    if min_date:
        d.setMinimumDate(QDate(min_date.year, min_date.month, min_date.day).addDays(-1))
        d.setSpecialValueText("Not set")
    return d


def _reset_cursor_deferred(combo):
    """Reset an editable combo's QLineEdit view to show the START of the text, not wherever
    the cursor last landed. Two independent things can hide the front of a value:

    1) setCursorPosition(0) alone does not reliably stick straight after setCurrentText() —
       Qt's internal completer/popup machinery for an editable QComboBox can re-scroll the
       view AFTER our call, later in the same event-loop turn. Deferring the reset via
       QTimer.singleShot(0, ...) runs it after that settles. le.home(False) is used instead
       of / alongside setCursorPosition(0) because home() always forces Qt to recompute the
       internal scroll offset via its cursor-movement code path, where a bare
       setCursorPosition() call to an already-0 position is sometimes a no-op internally.
    2) Even with the cursor genuinely at 0, a box that is close-but-not-quite wide enough for
       the text can still visually clip a character or two. See _combo() — affected editable
       fields are now given a sane setMinimumWidth() so this is a rarer edge case rather than
       the everyday one it was before.
    """
    if not (combo.isEditable() and combo.lineEdit()):
        return
    le = combo.lineEdit()

    def _do_reset():
        le.home(False)          # forces Qt's cursor-movement path to recompute scroll offset
        le.setCursorPosition(0)  # belt-and-braces — cheap, and covers any path home() misses
        le.deselect()

    _do_reset()
    QTimer.singleShot(0, _do_reset)


class SchemePage(QWidget):
    changed = Signal()

    def __init__(self):
        super().__init__()
        self._rows = {}          # key -> (widget, error label)
        self._loading = False

        outer = QVBoxLayout(self); outer.setContentsMargins(28, 24, 28, 24); outer.setSpacing(14)
        header = QHBoxLayout()
        title = QLabel("Scheme"); title.setObjectName("pageTitle")
        self.status = QLabel("Not checked"); self.status.setObjectName("pill"); self.status.setProperty("state", "idle")
        header.addWidget(title); header.addStretch(1); header.addWidget(self.status)
        outer.addLayout(header)

        sub = QLabel("Scheme setup for this quote — the Main Menu inputs from the Combined Tech Tool. "
                     "Each quote has its own scheme sheet; products are chosen on the Setup page.")
        sub.setObjectName("pageSub"); sub.setWordWrap(True); outer.addWidget(sub)

        scroll = QScrollArea(); scroll.setWidgetResizable(True); scroll.setFrameShape(QFrame.NoFrame)
        inner = QWidget(); il = QVBoxLayout(inner); il.setContentsMargins(0, 0, 0, 0); il.setSpacing(16)
        scroll.setWidget(inner); outer.addWidget(scroll, 1)

        # -- widgets --
        self.quote_type = _combo(QUOTE_TYPES)
        self.quote_group = _combo(QUOTE_GROUPS, editable=True)
        self.quote_number = _combo(QUOTE_NUMBERS)
        # Doer/Checker option lists depend on Quote Type (see _refresh_doer_checker_options);
        # start populated for the default Quote Type so the page never opens empty.
        self.doer = _combo(smd.doer_checker_options("Doer", QUOTE_TYPES[0] if QUOTE_TYPES else ""), editable=True)
        self.checker = _combo(smd.doer_checker_options("Checker", QUOTE_TYPES[0] if QUOTE_TYPES else ""), editable=True)
        self.scheme_name = QLineEdit(); self.scheme_name.setPlaceholderText("e.g. RFG Foods (Pty) Ltd")
        self.effective_date_of_data = _date(_MIN_DATE)
        self.calc_date = _date(_MIN_DATE)
        self.commencement = _date(_MIN_DATE)
        self.intermediary = _combo(INTERMEDIARIES)
        self.broker = QLineEdit(); self.broker.setPlaceholderText("e.g. NBC Holdings")
        self.client_manager = QLineEdit(); self.branch = _combo(BRANCHES, editable=True)
        self.alexander_forbes_scheme = _combo(YES_NO)

        self.commission_scale_country = _combo(COUNTRY_SCALES, editable=False)
        self.pct_commission_applied = QLineEdit(); self.pct_commission_applied.setPlaceholderText("e.g. 1")
        self.initial_commission = _combo(YES_NO)
        self.collection_commission = _combo(YES_NO)
        self.collection_fee_pct_api = QLineEdit()
        self.include_vat_on_commission = _combo(YES_NO)
        self.namibian_stamp_duty = _combo(YES_NO)
        self._commission_band_rows_layout = None   # set by _build_commission_preview_panel()

        self.premium_frequency = _combo(PREMIUM_FREQ)
        self.fee_structure = _combo(FEE_STRUCTURES)
        self.gla_annual_rand_fee = QLineEdit()
        self.gla_admin_fee_pct_api = QLineEdit()

        # Primary Industry's longest option is "Public Administration & Defence; Compulsory
        # Social Security" (59 chars, ~394px) — widen accordingly rather than clip it.
        self.industry = _combo(INDUSTRIES, editable=True, min_width=400)
        self.industry.lineEdit().setPlaceholderText("primary industry")
        # Secondary Industry's longest option is "Libraries, Archives, Museums and Other
        # Cultural Activities" (58 chars, ~388px). Options depend on the chosen Primary
        # Industry (see _refresh_secondary_industry_options); start empty until a primary is
        # picked/loaded, but keep the width fixed so the box doesn't visually jump/resize as
        # different (shorter/longer) primary industries are selected.
        self.secondary_industry = _combo([], editable=True, min_width=400)
        self.secondary_industry.lineEdit().setPlaceholderText("secondary industry")
        self.country = _combo(REGIONS, editable=True)      # rating Region
        self.salary_definition = _combo(SALARY_DEFS, editable=False)
        self.pear_tgp_pct = QLineEdit()

        # -- sections --
        il.addWidget(self._section("Scheme Details", [
            ("quote_type", "Quote type", self.quote_type),
            ("quote_group", "Quote group", self.quote_group),
            ("quote_number", "Quote number", self.quote_number),
            ("doer", "Doer", self.doer),
            ("checker", "Checker", self.checker),
            ("scheme_name", "Scheme name", self.scheme_name),
            ("effective_date_of_data", "Effective date of data", self.effective_date_of_data),
            ("calc_date", "Calculation date", self.calc_date),
            ("commencement", "Commencement date", self.commencement),
            ("intermediary", "Intermediary", self.intermediary),
            ("broker", "Broker name", self.broker),
            ("client_manager", "Client manager", self.client_manager),
            ("branch", "Branch", self.branch),
            ("alexander_forbes_scheme", "Alexander Forbes scheme", self.alexander_forbes_scheme),
        ]))
        commission_card = self._section("Commission", [
            ("commission_scale_country", "Commission scale (country)", self.commission_scale_country),
            ("pct_commission_applied", "% of commission applied", self.pct_commission_applied),
            ("initial_commission", "Initial commission", self.initial_commission),
            ("collection_commission", "Collection commission", self.collection_commission),
            ("collection_fee_pct_api", "Collection fee % of API", self.collection_fee_pct_api),
            ("include_vat_on_commission", "Include VAT on commission", self.include_vat_on_commission),
            ("namibian_stamp_duty", "Namibian stamp duty", self.namibian_stamp_duty),
        ])
        commission_card.layout().addWidget(self._build_commission_preview_panel())
        il.addWidget(commission_card)
        il.addWidget(self._section("Fees", [
            ("premium_frequency", "Premium frequency", self.premium_frequency),
            ("fee_structure", "Fee structure", self.fee_structure),
            ("gla_annual_rand_fee", "GLA annual Rand fee per scheme", self.gla_annual_rand_fee),
            ("gla_admin_fee_pct_api", "GLA admin fee % of API", self.gla_admin_fee_pct_api),
        ]))
        il.addWidget(self._section("Rating Selections", [
            ("industry", "Industry (primary)", self.industry),
            ("secondary_industry", "Industry (secondary)", self.secondary_industry),
            ("country", "Region", self.country),
            ("salary_definition", "Salary definition", self.salary_definition),
            ("pear_tgp_pct", "PEAR/TGP %", self.pear_tgp_pct),
        ]))
        il.addStretch(1)

        # -- change signals --
        for w in self._rows.values():
            widget = w[0]
            if isinstance(widget, QLineEdit):
                widget.textChanged.connect(self._emit)
            elif isinstance(widget, QComboBox):
                widget.currentTextChanged.connect(self._emit)
            elif isinstance(widget, QDateEdit):
                widget.dateChanged.connect(self._emit)

        # -- live commission-band preview: recompute whenever scale or intermediary changes --
        self.commission_scale_country.currentTextChanged.connect(self._update_commission_preview)
        self.intermediary.currentTextChanged.connect(self._update_commission_preview)
        self._update_commission_preview()

        # -- Doer/Checker options depend on Quote Type (TT: Assumptions!W82/AD82 FILTER on
        # Business_Type = Main Menu!C4). Refresh the option lists (not just re-validate) whenever
        # Quote Type changes, keeping the current text if it's still valid for the new list. --
        self.quote_type.currentTextChanged.connect(self._refresh_doer_checker_options)

        # -- Secondary Industry depends on Primary Industry (TT: Assumptions!O83 FILTER on
        # Industry_Selected = Main Menu!C52). editTextChanged fires on typing too, since Industry
        # is an editable combo; that's fine, it just means the secondary list only actually
        # changes when the typed text matches a known primary industry. --
        self.industry.editTextChanged.connect(self._refresh_secondary_industry_options)

    def _emit(self, *_):
        if not self._loading:
            self.changed.emit()

    def _refresh_doer_checker_options(self, quote_type=None):
        quote_type = quote_type or self.quote_type.currentText()
        for combo, role in ((self.doer, "Doer"), (self.checker, "Checker")):
            current = combo.currentText()
            new_options = smd.doer_checker_options(role, quote_type)
            was_loading, self._loading = self._loading, True
            combo.blockSignals(True)
            combo.clear()
            combo.addItems(new_options)
            # keep the current value if it's still valid for the new Quote Type; otherwise
            # clear rather than silently keeping a name that no longer belongs to this list
            combo.setCurrentText(current if current in new_options else "")
            _reset_cursor_deferred(combo)
            combo.blockSignals(False)
            self._loading = was_loading
        if not self._loading:
            self.changed.emit()

    def _refresh_secondary_industry_options(self, primary_text=None):
        primary_text = primary_text if primary_text is not None else self.industry.currentText()
        new_options = smd.secondary_industry_options(primary_text)
        current = self.secondary_industry.currentText()
        was_loading, self._loading = self._loading, True
        self.secondary_industry.blockSignals(True)
        self.secondary_industry.clear()
        self.secondary_industry.addItems(new_options)
        self.secondary_industry.setCurrentText(current if current in new_options else "")
        _reset_cursor_deferred(self.secondary_industry)
        self.secondary_industry.blockSignals(False)
        self._loading = was_loading
        if not self._loading:
            self.changed.emit()

    def _build_commission_preview_panel(self):
        """A dedicated full-width panel for the resolved commission bands, sitting below the
        two-column field grid rather than squeezed into a single form row — the wrapped
        multi-line band text was being clipped/overlapping the next field when it shared a
        QLineEdit-sized row with the rest of the Commission section."""
        panel = QFrame(); panel.setObjectName("card")
        v = QVBoxLayout(panel); v.setContentsMargins(16, 12, 16, 14); v.setSpacing(6)
        header = QLabel("Resolved commission bands"); header.setObjectName("fieldLabel")
        v.addWidget(header)
        self._commission_band_rows_layout = QVBoxLayout()
        self._commission_band_rows_layout.setSpacing(2)
        self._commission_band_rows_layout.setContentsMargins(0, 0, 0, 0)
        v.addLayout(self._commission_band_rows_layout)
        return panel

    def _clear_layout(self, layout):
        while layout.count():
            item = layout.takeAt(0)
            w = item.widget()
            if w:
                w.deleteLater()

    def _update_commission_preview(self, *_):
        if self._commission_band_rows_layout is None:
            return  # panel not built yet (called once during __init__ wiring, before the section exists)
        self._clear_layout(self._commission_band_rows_layout)
        country = self.commission_scale_country.currentText()
        intermediary = self.intermediary.currentText()
        bands = smd.commission_band(country, intermediary)
        if not bands:
            lbl = QLabel("No commission band data for this combination.")
            lbl.setObjectName("pageSub")
            self._commission_band_rows_layout.addWidget(lbl)
            return
        for b in bands:
            thr = b.get("threshold")
            pct_txt = f"{b['rate'] * 100:.2f}%"
            if thr is None:
                text = f"{pct_txt}  of balance"
            elif b["band"] == 1:
                text = f"{pct_txt}  of first R{thr:,.0f}"
            else:
                text = f"{pct_txt}  of next R{thr:,.0f}"
            lbl = QLabel(text)
            self._commission_band_rows_layout.addWidget(lbl)

    def _section(self, title, fields):
        card = QFrame(); card.setObjectName("card")
        v = QVBoxLayout(card); v.setContentsMargins(24, 18, 24, 20); v.setSpacing(10)
        h = QLabel(title); h.setObjectName("dashH2"); v.addWidget(h)
        cols = QHBoxLayout(); cols.setSpacing(40)
        left = QFormLayout(); right = QFormLayout()
        for f in (left, right):
            f.setSpacing(14); f.setLabelAlignment(Qt.AlignLeft)
            f.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        cols.addLayout(left, 1); cols.addLayout(right, 1)
        v.addLayout(cols)
        half = (len(fields) + 1) // 2
        for i, (key, label, widget) in enumerate(fields):
            form = left if i < half else right
            err = QLabel(""); err.setObjectName("fieldError"); err.setVisible(False)
            box = QVBoxLayout(); box.setSpacing(3); box.setContentsMargins(0, 0, 0, 0)
            box.addWidget(widget); box.addWidget(err)
            holder = QWidget(); holder.setLayout(box)
            form.addRow(QLabel(label + ":"), holder)
            self._rows[key] = (widget, err)
        return card

    # -- value helpers --
    def _set_date(self, w, d):
        if d is None:
            w.setDate(w.minimumDate())
        else:
            w.setDate(max(QDate(d.year, d.month, d.day), w.minimumDate().addDays(1)))

    def _get_date(self, w):
        q = w.date()
        return None if q == w.minimumDate() else date(q.year(), q.month(), q.day())

    def _set_editable(self, cb, text):
        """setCurrentText() on an editable combo leaves the cursor at the end of the text,
        which scrolls the internal QLineEdit so the START of a long value (e.g. 'Superfund')
        is hidden off the left edge. Reset the cursor to 0 so the value is readable."""
        cb.setCurrentText(text)
        _reset_cursor_deferred(cb)

    def collect(self) -> SchemeInputs:
        yn = lambda w: w.currentText() == "Yes"
        num = lambda w: as_num(w.text(), as_int=False)
        return SchemeInputs(
            quote_type=self.quote_type.currentText(),
            quote_group=self.quote_group.currentText(),
            quote_number=int(as_num(self.quote_number.currentText(), as_int=True) or 1),
            doer=self.doer.currentText(),
            checker=self.checker.currentText(),
            scheme_name=self.scheme_name.text(),
            effective_date_of_data=self._get_date(self.effective_date_of_data),
            calc_date=self._get_date(self.calc_date),
            commencement=self._get_date(self.commencement),
            intermediary=self.intermediary.currentText(),
            broker=self.broker.text(),
            client_manager=self.client_manager.text(),
            branch=self.branch.currentText(),
            alexander_forbes_scheme=yn(self.alexander_forbes_scheme),
            commission_scale_country=self.commission_scale_country.currentText(),
            pct_commission_applied=num(self.pct_commission_applied),
            initial_commission=yn(self.initial_commission),
            collection_commission=yn(self.collection_commission),
            collection_fee_pct_api=num(self.collection_fee_pct_api),
            include_vat_on_commission=yn(self.include_vat_on_commission),
            namibian_stamp_duty=yn(self.namibian_stamp_duty),
            premium_frequency=self.premium_frequency.currentText(),
            fee_structure=self.fee_structure.currentText(),
            gla_annual_rand_fee=num(self.gla_annual_rand_fee),
            gla_admin_fee_pct_api=num(self.gla_admin_fee_pct_api),
            industry=self.industry.currentText(),
            secondary_industry=self.secondary_industry.currentText(),
            country=self.country.currentText(),
            salary_definition=self.salary_definition.currentText(),
            pear_tgp_pct=num(self.pear_tgp_pct),
        )

    def load(self, s: SchemeInputs):
        self._loading = True
        num_txt = lambda v: "" if v is None else f"{v:g}"
        self.quote_type.setCurrentText(s.quote_type or "New Business")
        self._set_editable(self.quote_group, s.quote_group or "")
        self.quote_number.setCurrentText(str(s.quote_number or 1))
        # Refresh Doer/Checker option lists to match the loaded Quote Type BEFORE setting the
        # loaded name, so the name isn't rejected/cleared by a stale (pre-refresh) option list.
        self._refresh_doer_checker_options(s.quote_type or "New Business")
        self._set_editable(self.doer, s.doer or ""); self._set_editable(self.checker, s.checker or "")
        self.scheme_name.setText(s.scheme_name or "")
        self._set_date(self.effective_date_of_data, s.effective_date_of_data)
        self._set_date(self.calc_date, s.calc_date)
        self._set_date(self.commencement, s.commencement)
        self.intermediary.setCurrentText(s.intermediary or "Broker")
        self.broker.setText(s.broker or "")
        self.client_manager.setText(s.client_manager or ""); self._set_editable(self.branch, s.branch or "")
        self.alexander_forbes_scheme.setCurrentText("Yes" if s.alexander_forbes_scheme else "No")
        self.commission_scale_country.setCurrentText(s.commission_scale_country or "South Africa")
        self.pct_commission_applied.setText(num_txt(s.pct_commission_applied))
        self.initial_commission.setCurrentText("Yes" if s.initial_commission else "No")
        self.collection_commission.setCurrentText("Yes" if s.collection_commission else "No")
        self.collection_fee_pct_api.setText(num_txt(s.collection_fee_pct_api))
        self.include_vat_on_commission.setCurrentText("Yes" if s.include_vat_on_commission else "No")
        self.namibian_stamp_duty.setCurrentText("Yes" if s.namibian_stamp_duty else "No")
        self.premium_frequency.setCurrentText(s.premium_frequency or "Monthly")
        self.fee_structure.setCurrentText(s.fee_structure or "Standard")
        self.gla_annual_rand_fee.setText(num_txt(s.gla_annual_rand_fee))
        self.gla_admin_fee_pct_api.setText(num_txt(s.gla_admin_fee_pct_api))
        self._set_editable(self.industry, s.industry or "")
        # Refresh Secondary Industry options to match the loaded Primary Industry BEFORE setting
        # the loaded secondary value, for the same reason as Doer/Checker above.
        self._refresh_secondary_industry_options(s.industry or "")
        self._set_editable(self.secondary_industry, s.secondary_industry or "")
        self._set_editable(self.country, s.country or "")
        self.salary_definition.setCurrentText(s.salary_definition or "Pensionable")
        self.pear_tgp_pct.setText(num_txt(s.pear_tgp_pct))
        self._update_commission_preview()
        self._loading = False
        # NOTE: no changed.emit() here — load() is a programmatic (re)bind, not a user edit.
        # Emitting would re-enter _scheme_changed -> validate while pages are mid-rebuild.

    def show_errors(self, by_field):
        for key, (widget, err) in self._rows.items():
            msg = by_field.get(key)
            err.setText(msg or ""); err.setVisible(bool(msg))
            widget.setProperty("invalid", bool(msg))
            widget.style().unpolish(widget); widget.style().polish(widget)

    def focus_field(self, key):
        if key in self._rows:
            self._rows[key][0].setFocus()
