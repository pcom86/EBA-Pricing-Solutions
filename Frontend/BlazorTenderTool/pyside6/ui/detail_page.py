"""The product page for GIP / TIP / Extended Family Cover.

Instead of the fields-vs-categories grid, this page edits ONE category at a time, chosen with
pill buttons at the top (like the quote tabs). Only categories actually allocated to this
product on the Setup page appear. For the chosen category it shows:

  Category inputs   — the flat product fields, in two columns.
  Benefit structure — the rich per-category benefit form, in two columns.

Both save as you type (flat fields into Quote.benefit(code, cat); rich fields into
Quote.benefit_details[code][cat]) and emit `changed` so the app can re-validate.

2026-09-08 FIX (tender_tool_category_master.xlsx OpenItems #1b/#14/UI-layer): _pull_flat()'s
choices branch previously ran ANY 'num'-kind field's current combo text through as_num()
unconditionally, with no exception for a field whose choices include a non-numeric literal
sentinel (NRA's "Custom" / "Custom NRA"). as_num("Custom", as_int=True) returns None, so
selecting "Custom" from GIP/TIP's NRA dropdown was silently discarded on every keystroke/save
— the selection could never actually be made to stick. Fixed by checking, when the parsed
number is None and the field has choices, whether the raw combo text is itself one of those
choices, and storing it as a string in that case. Numeric selections/typed values are
completely unaffected. This mirrors the equivalent fix already applied to
ui/benefit_model.py's setData() this same session — same bug, two different files.
"""
from copy import deepcopy
from PySide6.QtCore import Qt, Signal, QTimer
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QFormLayout, QGridLayout, QLabel, QFrame, QScrollArea,
    QPushButton, QButtonGroup, QCheckBox, QComboBox, QLineEdit, QSizePolicy,
    QTableWidget, QTableWidgetItem, QHeaderView,
)

from core.coerce import as_num
from rules import category_master_data as CMD
import benefits.benefit_details as BD
import ui.delegates as delegates
from orb_card import OrbCardMixin  # ORB PATCH 2026-10-02
from orb_details import OrbProductDetail  # ORB PATCH 2026-10-02

# Two-column layout of the flat "Category Inputs" fields, per product. Each entry is a list of
# (section title, [field keys]); a blank title means no header. Fields not listed stay in the
# data model (and export) but aren't shown here.
INPUT_GROUPS = {
    "GIP": {
        "left_keys":  ["nra", None, "include_conversion_option", "pre_ex_before", "pre_ex_after"],
        "right_keys": ["cover_type", "tax_options", "escalation_type", "escalation_pct",
                       "waiting_period", "backdating"],
    },
    "TIP": {
        "left_keys":  ["nra", None, "pre_ex_before", "pre_ex_after"],
        "right_keys": ["cover_type", "tax_options", "escalation_type", "escalation_pct",
                       "waiting_period", "backdating", "payment_period"],
    },
}



def _fmt_num(v):
    """2026-09-30 UI FIX: format a plain (non-percent) number for display - never
    scientific notation, thousands-separated, no forced decimals. None -> "". This only
    changes how existing TT-default values (e.g. 99999999.0, 300000) are DRAWN on screen;
    the stored value is completely untouched."""
    if v is None:
        return ""
    f = float(v)
    if f == int(f) and abs(f) < 1e15:
        return f"{int(f):,}"
    s = f"{f:,.6f}".rstrip("0").rstrip(".")
    return s


def _fmt_pct(v):
    """2026-09-30 UI FIX: format a stored 0-1 fraction as a percent string for display,
    e.g. 0.75 -> '75%'. None -> ''."""
    if v is None:
        return ""
    pct = float(v) * 100
    if pct == int(pct):
        return f"{int(pct)}%"
    s = f"{pct:.4f}".rstrip("0").rstrip(".")
    return f"{s}%"


def _parse_pct(text):
    """2026-09-30 UI FIX: inverse of _fmt_pct - '75%' or '75' -> 0.75. Blank/unparseable
    -> None. Tolerates a missing '%' sign so an edited value still parses."""
    if text is None:
        return None
    t = str(text).strip()
    if not t:
        return None
    if t.endswith("%"):
        t = t[:-1]
    v = as_num(t, as_int=False)
    return None if v is None else v / 100.0


def _reset_cursor_deferred(combo):
    """2026-09-30 UI FIX: ported from ui/scheme_page.py's proven fix for the identical
    clipped-editable-combo bug (Quote Group/Doer/Checker/Branch/Industry/Country there;
    Disability definition/Escalation type/etc. here). A single immediate
    setCursorPosition(0) (the original 2026-09-30 attempt in _combo()) is not reliable on
    its own for two reasons:
<br>
    1) Qt's internal completer/popup machinery for an editable QComboBox can re-scroll the
       line edit's view AFTER our call, later in the same event-loop turn - so the fix
       appears to work, then gets silently undone once Qt finishes laying out/showing the
       widget. Deferring a second reset via QTimer.singleShot(0, ...) runs it after that
       settles. le.home(False) is used alongside setCursorPosition(0) because home() always
       forces Qt to recompute the internal scroll offset via its cursor-movement code path,
       where a bare setCursorPosition() call to an already-0 position can be a silent no-op.
    2) Even with the cursor genuinely at 0, a box that is close-but-not-quite wide enough for
       the text can still visually clip a character or two - see _combo()'s setMinimumWidth
       call below for the companion fix."""
    if not (combo.isEditable() and combo.lineEdit()):
        return
    le = combo.lineEdit()

    def _do_reset():
        le.home(False)           # forces Qt's cursor-movement path to recompute scroll offset
        le.setCursorPosition(0)  # belt-and-braces - cheap, and covers any path home() misses
        le.deselect()

    _do_reset()
    QTimer.singleShot(0, _do_reset)

class DetailBenefitPage(OrbCardMixin, QWidget):  # ORB PATCH 2026-10-02
    changed = Signal()

    def __init__(self, product, state):
        super().__init__()
        self.product = product
        self.state = state
        self.code = product.code
        self.model_cls = BD.DETAIL_PRODUCTS.get(self.code)
        self._cat = None            # selected category code
        self._building = False
        self._flat_w = {}           # field key -> (spec, widget)
        self._last_issues = []
        self._pills = {}            # category code -> QPushButton

        outer = QVBoxLayout(self); outer.setContentsMargins(28, 24, 28, 24); outer.setSpacing(12)

        header = QHBoxLayout()
        title = QLabel(product.name); title.setObjectName("pageTitle")
        self.status = QLabel("Not checked"); self.status.setObjectName("pill"); self.status.setProperty("state", "idle")
        header.addWidget(title); header.addStretch(1); header.addWidget(self.status)
        outer.addLayout(header)

        self.hint = QLabel("Pick a category, then set its inputs and benefit structure below.")
        self.hint.setObjectName("pageSub"); self.hint.setWordWrap(True); outer.addWidget(self.hint)

        # category pills (scroll horizontally if there are many)
        self.pillbar = QWidget(); self.pillrow = QHBoxLayout(self.pillbar)
        self.pillrow.setContentsMargins(0, 0, 0, 0); self.pillrow.setSpacing(8)
        self.pillgroup = QButtonGroup(self); self.pillgroup.setExclusive(True)
        pill_scroll = QScrollArea(); pill_scroll.setWidgetResizable(True); pill_scroll.setFrameShape(QFrame.NoFrame)
        pill_scroll.setFixedHeight(48); pill_scroll.setVerticalScrollBarPolicy(Qt.ScrollBarAlwaysOff)
        pill_scroll.setWidget(self.pillbar)

        # Copy the currently selected category's product values into the
        # next category allocated to THIS product.  Navigation and copying
        # deliberately share _allocated() as their single authority, so an
        # unallocated/global category can never become a destination.
        pill_line = QHBoxLayout()
        pill_line.setContentsMargins(0, 0, 0, 0)
        pill_line.setSpacing(10)
        pill_line.addWidget(pill_scroll, 1)

        self.copy_next_btn = QPushButton("Copy to next category")
        self.copy_next_btn.setToolTip(
            "Copy this category's values to the next allocated category."
        )
        self.copy_next_btn.clicked.connect(self._copy_to_next_category)
        self.copy_next_btn.setEnabled(False)
        pill_line.addWidget(self.copy_next_btn)

        outer.addLayout(pill_line)

        # everything below the pills scrolls, so a long benefit structure is always reachable
        scroll = QScrollArea(); scroll.setWidgetResizable(True); scroll.setFrameShape(QFrame.NoFrame)
        content = QWidget(); cv = QVBoxLayout(content)
        cv.setContentsMargins(0, 6, 10, 8); cv.setSpacing(14)

        cv.addWidget(self._section("Category inputs"))
        self.inputs_slot = QVBoxLayout(); cv.addLayout(self.inputs_slot)
        cv.addSpacing(6)
        cv.addWidget(self._section("Benefit structure"))
        self.benefits_slot = QVBoxLayout(); cv.addLayout(self.benefits_slot)

        self.empty = QLabel("Not allocated to any category yet — tick some on the Setup page.")
        self.empty.setObjectName("pageSub"); self.empty.setVisible(False)
        cv.addWidget(self.empty)
        cv.addStretch(1)

        scroll.setWidget(content)
        outer.addWidget(scroll, 1)

        self.refresh()

    # ---- small builders ----
    def _section(self, text):
        lab = QLabel(text); lab.setObjectName("dashH2"); return lab

    def _slot_set(self, slot, widget):
        while slot.count():
            it = slot.takeAt(0)
            w = it.widget()                 # capture once — after setParent it may vanish
            if w is not None:
                # 2026-09-30 UI FIX: calling setParent(None) on a widget that is currently
                # VISIBLE (which it is - it's part of the page being replaced, e.g. when
                # switching between GIP and TIP) immediately detaches it into its own
                # top-level OS window. Qt does NOT auto-hide it just because it was
                # reparented - it keeps whatever visibility state it already had. Since no
                # setWindowTitle() was ever called on this internal widget, Qt falls back
                # to the interpreter's own name ("python") as the title, and for one frame -
                # until deleteLater() actually destroys it on the next event-loop tick - it
                # is a genuine floating blank window (this is exactly the "python"-titled
                # box(es) flashing open/closed on every GIP<->TIP switch: one from
                # _render_inputs's host, one from _render_benefits's host - matching the
                # 'medium' and 'big' sizes reported). hide() first so it's already invisible
                # before the reparent happens - the standard, documented fix for this
                # well-known Qt/PySide behaviour.
                w.hide()
                w.setParent(None)
                w.deleteLater()
        if widget is not None:
            slot.addWidget(widget)

    def _combo(self, options, val, editable=True):
        cb = QComboBox(); cb.addItems([str(o) for o in options])
        if editable:
            cb.setEditable(True)
        sval = "" if val is None else str(val)
        i = cb.findText(sval)
        if i >= 0:
            cb.setCurrentIndex(i)
        elif editable:
            cb.setCurrentText(sval)
            if not sval:
                cb.lineEdit().setPlaceholderText("Select or type a value")
        else:
            # 2026-09-30 UI FIX: previously always inserted a literal blank item and
            # selected it, which rendered as a totally empty box - indistinguishable
            # from a disabled/broken control (this was the root cause of Tax options /
            # Escalation type / etc. looking blank with no cue in the Category Inputs
            # screenshot). Qt's native placeholder (shown only while currentIndex==-1,
            # i.e. genuinely unset) still reads currentText()=="" on pull exactly as
            # before, so no data/round-trip behaviour changes - purely visual. Stacks
            # with _mark()'s existing red "invalid" border: a required-and-unset field
            # now shows red border + "Select..." placeholder together; an optional-and-
            # unset field shows just the grey placeholder with a normal border.
            if sval:
                cb.insertItem(0, sval); cb.setCurrentIndex(0)
            else:
                cb.setCurrentIndex(-1)
                cb.setPlaceholderText("Select…")
        if editable:
            # 2026-09-30 UI FIX (superseding the earlier same-day immediate-only attempt):
            # a bare setCursorPosition(0) right after setCurrentText() did not reliably
            # stick - Qt's own completer/popup machinery can re-scroll the view straight
            # afterwards, in the same event-loop turn, silently undoing it (this is why
            # "Own Occ, Any Empl"/"Alt Occ, Any Emp"/"Same as Coi" kept clipping despite
            # the earlier fix). Ported the proven fix from ui/scheme_page.py instead: a
            # deferred reset (QTimer.singleShot) plus a real minimum width so a near-fit
            # box can't clip a character or two even with the cursor genuinely at 0.
            cb.setMinimumWidth(200)
            _reset_cursor_deferred(cb)
        cb.currentTextChanged.connect(self._touch)
        return cb

    def _num(self, v, readonly=False, pct=False):
        e = QLineEdit()
        if v is not None:
            e.setText(_fmt_pct(v) if pct else _fmt_num(v))
        if readonly:
            e.setReadOnly(True)
            e.setToolTip("Always computed from the FC member census - not editable "
                         "(matches the live Tech Tool, which has no input cell here).")
        else:
            e.editingFinished.connect(self._touch)
        return e

    # ---- category pills ----
    def _allocated(self):
        q = self.state.active_quote()
        return [c for c in self.state.categories.items if q.is_allocated(self.code, c.code)]

    def _rebuild_pills(self):
        for b in list(self.pillgroup.buttons()):
            self.pillgroup.removeButton(b)
        while self.pillrow.count():
            it = self.pillrow.takeAt(0)
            w = it.widget()                 # capture once (spacer items return None)
            if w is not None:
                # 2026-09-30 UI FIX: same hide-before-reparent fix as _slot_set() above,
                # applied here for consistency (imperceptible for these small pill buttons,
                # but the same latent bug pattern).
                w.hide()
                w.setParent(None)
                w.deleteLater()
        self._pills = {}
        cats = self._allocated()
        for c in cats:
            b = QPushButton(c.name or f"Category {c.code}"); b.setObjectName("qtab"); b.setCheckable(True)
            b.clicked.connect(lambda _=False, code=c.code: self._select(code))
            self.pillgroup.addButton(b); self.pillrow.addWidget(b)
            self._pills[c.code] = b
        self.pillrow.addStretch(1)
        return cats

    # ---- selection / rendering ----
    def _select(self, cat):
        self._cat = cat
        for code, b in self._pills.items():
            b.setChecked(code == cat)
        self._render_inputs(cat)
        self._render_benefits(cat)
        self._apply_marks(self._last_issues)
        self._refresh_copy_next_button()

    def _next_allocated_category(self):
        """Return the next allocated category code after self._cat.

        Allocation, not the global category spine, is authoritative.
        """
        if self._cat is None:
            return None

        codes = [c.code for c in self._allocated()]

        try:
            i = codes.index(self._cat)
        except ValueError:
            return None

        return codes[i + 1] if i + 1 < len(codes) else None

    def _refresh_copy_next_button(self):
        """Update Copy-to-next text/state for the current category."""
        dest = self._next_allocated_category()

        if dest is None:
            self.copy_next_btn.setText("Copy to next category")
            self.copy_next_btn.setEnabled(False)
            return

        name = self.state.categories.name_of(dest) or f"Category {dest}"

        self.copy_next_btn.setText(
            f"Copy to next category -> {name}"
        )
        self.copy_next_btn.setEnabled(True)

    def _copy_to_category(self, source, destination):
        """Copy one product/category configuration.

        Both source and destination must already be allocated to this
        product.  This method never allocates or creates a new category.

        The shared category name/identity is intentionally NOT copied.
        """
        allocated = {c.code for c in self._allocated()}

        if source not in allocated:
            raise ValueError(
                f"Source category {source} is not allocated to {self.code}."
            )

        if destination not in allocated:
            raise ValueError(
                f"Destination category {destination} is not allocated "
                f"to {self.code}."
            )

        if source == destination:
            raise ValueError(
                "Source and destination categories must differ."
            )

        q = self.state.active_quote()

        # ----- ordinary flat product/category object -----
        src_obj = q.benefit(self.code, source)

        if src_obj is None:
            raise ValueError(
                f"Source category {source} has no {self.code} benefit object."
            )

        old_dest_obj = q.benefit(self.code, destination)
        new_dest_obj = deepcopy(src_obj)

        # category_name belongs to the destination category identity.
        # Preserve the destination object's existing value where possible.
        if hasattr(new_dest_obj, "category_name"):

            dest_name = (
                getattr(old_dest_obj, "category_name", None)
                if old_dest_obj is not None
                else None
            )

            if not dest_name:
                dest_name = self.state.categories.name_of(destination) or ""

            new_dest_obj.category_name = dest_name

        q.benefits.setdefault(self.code, {})[destination] = new_dest_obj

        # ----- optional rich product/category detail -----
        #
        # Only copy rich detail if the source actually has one.
        # For ordinary products there is nothing to copy here.
        product_details = q.benefit_details.setdefault(self.code, {})

        if source in product_details:
            product_details[destination] = deepcopy(
                product_details[source]
            )

        # IMPORTANT:
        # If source has no rich detail object, remove a stale destination
        # detail rather than leaving old destination values behind.
        else:
            product_details.pop(destination, None)

    def _copy_to_next_category(self):
        """Copy current category values to the next allocated category."""
        source = self._cat
        destination = self._next_allocated_category()

        if source is None or destination is None:
            self._refresh_copy_next_button()
            return

        # Defensive re-check inside _copy_to_category protects against
        # stale UI state if allocation changed since the button was drawn.
        self._copy_to_category(source, destination)

        # Move forward immediately: configure -> Copy -> tweak -> Copy.
        self._select(destination)

        # Let MainWindow run its normal validation/save-dirty pathway.
        self.changed.emit()

    def _flat_obj(self):
        return self.state.active_quote().benefit(self.code, self._cat) if self._cat is not None else None

    def _flat_field(self, spec, obj):
        val = getattr(obj, spec.key, None)
        if spec.kind == "bool":
            w = QCheckBox(); w.setChecked(bool(val)); w.toggled.connect(self._touch)
        elif spec.choices is not None:
            w = self._combo(spec.choices, val, editable=bool(getattr(spec, "editable", False)))
        elif spec.kind == "num":
            w = self._num(val)
        else:
            w = QLineEdit(); w.setText("" if val is None else str(val)); w.editingFinished.connect(self._touch)
        if not isinstance(w, QCheckBox):
            w.setSizePolicy(QSizePolicy.Expanding, QSizePolicy.Fixed)
        self._flat_w[spec.key] = (spec, w)
        # 2026-10-02 UI FIX: give DetailBenefitPage's flat fields (GLA/LSDB/CI/etc.) the
        # same green/white "ready/locked" visual language the BenefitTableModel grid has
        # always had (see ui/benefit_model.py's data() BackgroundRole) -- this page never
        # had any tinting at all before, which read as visually inconsistent with the rest
        # of the app. Reuses the exact same spec.is_enabled(obj) dependency check the grid
        # uses, not a new/parallel one. Locked state is applied here immediately (reflects
        # the field's state the moment it is built); ready/warn/error states are applied
        # afterwards by _apply_marks(), which runs on every validation pass.
        locked = spec.enabled_when is not None and not spec.is_enabled(obj)
        w.setEnabled(not locked)
        w.setProperty("cellState", "locked" if locked else "editable")
        return w

    def _render_inputs(self, cat):
        self._building = True
        self._flat_w = {}
        obj = self._flat_obj()
        # 2026-10-02 FIX: variant-filtered fields, not the raw unfiltered list. LSDB/CI
        # model some fields (e.g. benefit_multiple, deferred_retirement_age) as TWO
        # separate FieldSpec entries -- one per variant (accelerator/standalone), each
        # restricted via `variants={...}` -- exactly mirroring the grid's own
        # BenefitTableModel.rebuild(), which calls self.product.fields_for(variant) for
        # this same reason. Previously this fallback used self.product.fields directly
        # (the raw, BOTH-variants list), so every variant-split field rendered TWICE on
        # this page -- a bug that could never surface before this session, since GLA/
        # LSDB/CI never rendered via DetailBenefitPage prior to the ORB integration
        # (they always used the grid, which was already correct).
        variant = self.state.active_quote().selection.variant(self.code)
        fields_for_variant = self.product.fields_for(variant)
        by_key = {f.key: f for f in fields_for_variant}
        groups = INPUT_GROUPS.get(self.code)
        if groups and obj is not None:
            left, right = groups["left_keys"], groups["right_keys"]
        elif obj is not None:
            left, right = [f.key for f in fields_for_variant], []
        else:
            left, right = [], []

        card = QFrame(); card.setObjectName("card")
        grid = QGridLayout(card); grid.setContentsMargins(18, 16, 18, 16)
        grid.setHorizontalSpacing(16); grid.setVerticalSpacing(12)
        grid.setColumnStretch(1, 1); grid.setColumnStretch(4, 1); grid.setColumnMinimumWidth(2, 36)

        def place(keys, lab_col, field_col):
            for r, k in enumerate(keys):
                if not k:
                    continue                       # a blank row -> the "row's space" between groups
                spec = by_key.get(k)
                if spec is None:
                    continue
                lab = QLabel(spec.label); lab.setAlignment(Qt.AlignRight | Qt.AlignVCenter)
                grid.addWidget(lab, r, lab_col)
                grid.addWidget(self._flat_field(spec, obj), r, field_col)

        place(left, 0, 1)
        place(right, 3, 4)

        # 2026-09-28 FIX: TT-confirmed ('GIP - Benefits'/'TIP - Benefits' conditional
        # formatting keyed on this exact Cover Type cell) - the salary-band layer table
        # needs to react live whenever Cover Type changes, so wire it here (the benefits
        # panel itself is built afterwards in _render_benefits, which also applies the
        # gating once for the initial render).
        ct_pair = self._flat_w.get("cover_type")
        if ct_pair is not None:
            ct_pair[1].currentTextChanged.connect(lambda *_: self._apply_cover_type_gating())

        host = QWidget(); hv = QVBoxLayout(host); hv.setContentsMargins(0, 0, 0, 0); hv.addWidget(card)
        self._slot_set(self.inputs_slot, host)
        self._building = False

    # ---- rich benefit form ----
    def _detail_for(self, cat):
        return self.state.active_quote().benefit_details.setdefault(self.code, {}).get(cat)

    def _detail_or_new(self):
        # Products without a rich benefit-detail model still use this page
        # for the category-pill + flat FieldSpec UI. They simply have no
        # separate object to create in benefit_details.
        if self.model_cls is None:
            return None
        d = self.state.active_quote().benefit_details.setdefault(self.code, {})
        if self._cat not in d:
            d[self._cat] = self.model_cls()
        return d[self._cat]

    def _render_benefits(self, cat):
        self._building = True
        stored = self._detail_for(cat)
        d = stored if stored is not None else (self.model_cls() if self.model_cls else None)
        host = QWidget(); hv = QHBoxLayout(host); hv.setContentsMargins(0, 0, 0, 0); hv.setSpacing(14)
        if isinstance(d, BD.GIPTIPBenefit):
            left = QWidget(); lv = QVBoxLayout(left); lv.setContentsMargins(0, 0, 0, 0); lv.setSpacing(14)
            lv.addWidget(self._collapsible("Initial period", self._period_card("Initial period", d.initial, "initial"), expanded=True))
            lv.addWidget(self._collapsible("Premium waiver", self._waivers_card(d), expanded=True)); lv.addStretch(1)
            self._has_extended = (self.code != "TIP")
            if self._has_extended:
                right = QWidget(); rv = QVBoxLayout(right); rv.setContentsMargins(0, 0, 0, 0); rv.setSpacing(14)
                rv.addWidget(self._collapsible("Extended period", self._period_card("Extended period", d.extended, "extended"), expanded=False))
                rv.addWidget(self._collapsible("HCC waiver", self._hcc_card(d), expanded=False)); rv.addStretch(1)
                hv.addWidget(left, 1); hv.addWidget(right, 1)
            else:
                self._ext_w, self._ext_tbl = None, None
                hv.addWidget(left, 1)
            self._apply_giptip_gating()
            self._apply_cover_type_gating()
        elif isinstance(d, BD.ExtFCBenefit):
            self._build_extfc(hv, d)
            self._apply_extfc_gating()
        elif isinstance(d, OrbProductDetail):  # ORB PATCH 2026-10-02
            self._build_orb(hv, d)
        self._slot_set(self.benefits_slot, host)
        self._building = False


    def _wrapped_row(self, form, label_text, widget):
        """2026-09-30 UI FIX: form.addRow(str, widget) auto-creates a plain QLabel with
        no word-wrap - fine when the card has the full page width, but these benefit-
        structure cards (Initial/Extended period, Premium waiver, HCC waiver) are laid
        out two-per-row (see _render_benefits' left/right split), so each card only gets
        roughly half the page width. Once squeezed that far, a longer label (e.g.
        'Include HCC waiver', 'Payment period (months)') or a longer combo selection had
        nowhere to go and got visually cut off. Building the label explicitly with
        setWordWrap(True) - paired with the form's WrapLongRows policy set by the caller,
        which stacks label-above-field only when a row genuinely doesn't fit - makes every
        row reflow instead of clipping, in either direction."""
        lab = QLabel(label_text); lab.setWordWrap(True)
        lab.setAlignment(Qt.AlignRight | Qt.AlignVCenter)
        form.addRow(lab, widget)

    def _period_card(self, title, p, which):
        card = QFrame(); card.setObjectName("card"); card.setMinimumWidth(260)
        g = QVBoxLayout(card); g.setSpacing(8)
        cap = QLabel(title); cap.setObjectName("fieldLabel"); g.addWidget(cap)
        form = QFormLayout(); form.setSpacing(10)
        form.setLabelAlignment(Qt.AlignRight); form.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        # 2026-09-30 UI FIX: autofit - wrap label above field only when the row genuinely
        # doesn't fit this card's (roughly half-page-width) column, instead of clipping.
        form.setRowWrapPolicy(QFormLayout.WrapLongRows)
        # 2026-09-29 FIX (TIP audit): Extended Period's disability-type choices differ
        # by product. GIP-confirmed narrower list (Assumptions!C536:C537); TIP has no
        # DV on this cell in the live TT. In practice TIP no longer renders an
        # Extended Period card at all (see _render_benefits FIX below), so this only
        # ever applies to GIP - kept product-aware regardless, for correctness.
        if which == "extended" and self.code == "GIP":
            disability_choices = CMD.options("EXTENDED_DISABILITY_TYPES")
        else:
            disability_choices = CMD.options("DISABILITY_TYPES")
        w = {
            "disability_type": self._combo(disability_choices, p.disability_type),
            "initial_period": self._combo(CMD.options("INITIAL_PERIODS"), p.initial_period),
            "waiver_included": self._combo(CMD.options("YES_NO"), p.waiver_included),
        }
        self._wrapped_row(form, "Disability definition", w["disability_type"])
        self._wrapped_row(form, "Period length", w["initial_period"])
        self._wrapped_row(form, "Waiver included", w["waiver_included"])
        g.addLayout(form)
        note = QLabel("Benefit % of monthly salary, by salary band.")
        note.setObjectName("pageSub"); note.setWordWrap(True); g.addWidget(note)
        tbl = QTableWidget(4, 2); tbl.setHorizontalHeaderLabels(["Benefit %", "Of salary band (R)"])
        tbl.verticalHeader().setVisible(False); tbl.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        tbl.setMaximumHeight(168)
        # 2026-09-30 UI FIX: give the layer grid the same input-box look + single-click-
        # to-edit behaviour the product grids already have (2026-09-28 fix) - previously
        # these cells had no delegate at all and painted as bare labels, so e.g. the
        # 0.75 default Benefit % looked read-only even though it was always editable.
        tbl.setItemDelegate(delegates.InputTableCellDelegate(tbl))
        tbl.cellClicked.connect(lambda r, c: tbl.edit(tbl.model().index(r, c)))
        for r in range(4):
            layer = p.layers[r] if r < len(p.layers) else BD.BenefitLayer()
            tbl.setItem(r, 0, QTableWidgetItem(_fmt_pct(layer.pct)))
            tbl.setItem(r, 1, QTableWidgetItem(_fmt_num(layer.threshold)))
        tbl.cellChanged.connect(lambda *_: self._touch())
        g.addWidget(tbl)
        extra = QFormLayout(); extra.setSpacing(10)
        extra.setLabelAlignment(Qt.AlignRight); extra.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        extra.setRowWrapPolicy(QFormLayout.WrapLongRows)
        w["plus_additional_pct"] = self._num(p.plus_additional_pct, pct=True)
        w["plus_additional_threshold"] = self._num(p.plus_additional_threshold)
        w["overall_maximum"] = self._num(p.overall_maximum)
        self._wrapped_row(extra, "Plus additional %", w["plus_additional_pct"])
        self._wrapped_row(extra, "On salary above (R)", w["plus_additional_threshold"])
        self._wrapped_row(extra, "Overall maximum (R)", w["overall_maximum"])
        g.addLayout(extra)
        if which == "initial":
            self._init_w, self._init_tbl = w, tbl
        else:
            self._ext_w, self._ext_tbl = w, tbl
        return card

    def _collapsible(self, title, inner_widget, expanded=True):
        """2026-09-30 UI FIX: wraps an already-built card widget behind a toggle header,
        so a category with several stacked benefit-structure cards (Initial period,
        Extended period, Premium waiver, HCC waiver) doesn't have to show all of them at
        once - addressing the 'everything in one place' feedback. Pure display/interaction
        wrapper: does not touch the wrapped widget's own construction, fields, or TT
        default values in any way - only its visibility.

        2026-09-30 FOLLOW-UP FIX (root cause of the flashing 'python'-titled windows that
        the earlier same-day _slot_set()/hide-before-reparent fix did NOT resolve): the
        original version of this method called inner_widget.setVisible(expanded) BEFORE
        inner_widget had been added to any layout - i.e. while it was still parentless.
        Confirmed via a targeted reproduction test (spying on the real, unmodified
        QWidget.setVisible via monkeypatch, called through this exact method): calling
        setVisible(True) on a parentless QWidget makes Qt immediately create a REAL native
        OS window for it (windowHandle() returns an actual QWindow, not None) - this is a
        genuine top-level, paintable window, not just internal Qt bookkeeping. Since
        'Initial period' and 'Premium waiver' both default to expanded=True, this fired
        for both of them on every single product-page render, exactly matching the two
        blank, title-less ('python') windows reported. The one-line _slot_set() fix
        earlier today addressed a DIFFERENT bug (a visible widget being torn down without
        hide() first) and was necessary but not sufficient - this is a second, distinct
        instance of the same underlying Qt rule ('never touch visibility on a still-
        parentless widget'). Fix: reorder so wv.addWidget(inner_widget) - which parents
        it - always runs BEFORE the first setVisible() call."""
        from PySide6.QtWidgets import QToolButton
        wrap = QWidget(); wv = QVBoxLayout(wrap); wv.setContentsMargins(0, 0, 0, 0); wv.setSpacing(4)
        btn = QToolButton(); btn.setObjectName("collapseToggle")
        btn.setCheckable(True); btn.setChecked(expanded)
        btn.setToolButtonStyle(Qt.ToolButtonTextBesideIcon)
        btn.setArrowType(Qt.DownArrow if expanded else Qt.RightArrow)
        btn.setText(f" {title}")
        wv.addWidget(btn); wv.addWidget(inner_widget)   # parent BEFORE any setVisible() call
        inner_widget.setVisible(expanded)
        def _toggle(checked):
            inner_widget.setVisible(checked)
            btn.setArrowType(Qt.DownArrow if checked else Qt.RightArrow)
        btn.toggled.connect(_toggle)
        return wrap

    def _waivers_card(self, d):
        wc = QFrame(); wc.setObjectName("card"); wc.setMinimumWidth(260)
        wl = QVBoxLayout(wc); wl.setSpacing(8)
        cap = QLabel("Premium waiver"); cap.setObjectName("fieldLabel"); wl.addWidget(cap)
        wf = QFormLayout(); wf.setSpacing(10)
        wf.setLabelAlignment(Qt.AlignRight); wf.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        wf.setRowWrapPolicy(QFormLayout.WrapLongRows)
        self._w_pct = self._combo(CMD.options("WAIVER_PCT_SPECIFIED"), d.waiver_pct_specified)
        self._w_employer = self._num(d.employer_waiver, pct=True)
        self._w_employee = self._num(d.employee_waiver, pct=True)
        self._wrapped_row(wf, "Waiver % specified", self._w_pct)
        self._wrapped_row(wf, "Employer waiver %", self._w_employer)
        self._wrapped_row(wf, "Employee waiver %", self._w_employee)
        wl.addLayout(wf)
        self._w_pct.currentTextChanged.connect(lambda *_: self._apply_giptip_gating())
        return wc

    def _hcc_card(self, d):
        hc = QFrame(); hc.setObjectName("card"); hc.setMinimumWidth(260)
        hl = QVBoxLayout(hc); hl.setSpacing(8)
        cap = QLabel("HCC waiver"); cap.setObjectName("fieldLabel"); hl.addWidget(cap)
        hf = QFormLayout(); hf.setSpacing(10)
        hf.setLabelAlignment(Qt.AlignRight); hf.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        hf.setRowWrapPolicy(QFormLayout.WrapLongRows)
        self._h_inc = self._combo(CMD.options("YES_NO"), d.hcc.include)
        self._h_period = self._num(d.hcc.payment_period_months)
        self._h_ptype = self._combo(CMD.options("PAYMENT_TYPES"), d.hcc.payment_type)
        self._h_nom = self._num(d.hcc.nominal_amount)
        self._h_esc_type = self._combo(CMD.options("ESCALATION_TYPES_HCC"), d.hcc.escalation_type)
        self._h_esc_pct = self._num(d.hcc.escalation_pct, pct=True)
        self._wrapped_row(hf, "Include HCC waiver", self._h_inc)
        self._wrapped_row(hf, "Payment period (months)", self._h_period)
        self._wrapped_row(hf, "Payment type", self._h_ptype)
        self._wrapped_row(hf, "Nominal amount (R)", self._h_nom)
        self._wrapped_row(hf, "Escalation type", self._h_esc_type)
        self._wrapped_row(hf, "Escalation %", self._h_esc_pct)
        hl.addLayout(hf)
        self._h_inc.currentTextChanged.connect(lambda *_: self._apply_giptip_gating())
        return hc

    def _apply_giptip_gating(self):
        def _on(combo):
            return combo.currentText().strip().lower() in ("yes", "y", "true", "1")
        for wdg in (self._w_employer, self._w_employee):
            wdg.setEnabled(_on(self._w_pct))
        if getattr(self, "_has_extended", True):
            for wdg in (self._h_period, self._h_ptype, self._h_nom, self._h_esc_type, self._h_esc_pct):
                wdg.setEnabled(_on(self._h_inc))

    def _is_flat(self):
        """True when the flat category's Cover Type is 'Flat' (vs 'Scaled')."""
        pair = self._flat_w.get("cover_type")
        if pair is None:
            return False
        return pair[1].currentText().strip().lower() == "flat"

    def _apply_cover_type_gating(self):
        """2026-09-28: TT-confirmed ('GIP - Benefits'/'TIP - Benefits' conditional
        formatting on C10:E13 and C11:E13's B column too, keyed on
        ='Category Inputs'!$D$278="Flat"') - when Cover Type is Flat, only the first
        layer's Benefit % (row 10 col B / our table's row 0, col 0) stays usable; its
        own threshold and all three further layers (rows 11-13, both columns / our
        table's rows 1-3 plus column 1) become invisible, since a Flat benefit is
        defined by a single % with no salary banding. Scaled restores the full 4-row
        table. Applies identically to both the Initial and Extended period tables,
        which share the one Cover Type field."""
        is_flat = self._is_flat()
        for tbl in (getattr(self, "_init_tbl", None), getattr(self, "_ext_tbl", None)):
            if tbl is None:
                continue
            tbl.setColumnHidden(1, is_flat)
            for r in (1, 2, 3):
                tbl.setRowHidden(r, is_flat)

    # ---- Extended Family Cover benefits ----
    def _band_table(self, bands):
        tbl = QTableWidget(len(bands), 3)
        tbl.setHorizontalHeaderLabels(["Start age", "End age", "Cover amount (R)"])
        tbl.verticalHeader().setVisible(False); tbl.horizontalHeader().setSectionResizeMode(QHeaderView.Stretch)
        # 2026-09-30 UI FIX: same input-box look + single-click-to-edit as _period_card's
        # layer table - see that method for the full rationale.
        tbl.setItemDelegate(delegates.InputTableCellDelegate(tbl))
        tbl.cellClicked.connect(lambda r, c: tbl.edit(tbl.model().index(r, c)))
        for r, b in enumerate(bands):
            tbl.setItem(r, 0, QTableWidgetItem("" if b.start_age is None else str(b.start_age)))
            tbl.setItem(r, 1, QTableWidgetItem("" if b.end_age is None else str(b.end_age)))
            tbl.setItem(r, 2, QTableWidgetItem(_fmt_num(b.cover)))
        tbl.cellChanged.connect(lambda *_: self._touch())
        return tbl

    def _build_extfc(self, hv, d):
        # 2026-10-01 UI FIX: previously both Yes/No toggles sat together in one
        # "Membership" card while the two age-band tables they actually relate to sat
        # elsewhere (Parents table on the left, Family table on the right) - nothing
        # visually tied a toggle to the section it concerns, and both tables stayed fully
        # editable regardless of either toggle's value. Reworked so each toggle is now
        # grouped directly with its own dependent field + table in one card, and
        # _apply_extfc_gating() greys out (disables) that card's Dist-available field +
        # band table whenever its own toggle is "No" - mirroring the existing
        # _apply_giptip_gating() enabled/disabled convention elsewhere in this file. This
        # is a deliberate APP-ONLY UX improvement, not a live-TT mirror - confirmed via a
        # direct xlwings row-hidden-state scan of 'Extended Family - Benefits' that neither
        # age-band block is actually hidden there regardless of either toggle's value.
        # Every widget attribute name (_x_other, _x_parents, _x_prop, _x_avg, _x_pdist,
        # _x_fdist, _x_ptbl, _x_ftbl) is unchanged, so _pull_rich() needed zero changes.
        left = QWidget(); lv = QVBoxLayout(left); lv.setContentsMargins(0, 0, 0, 0); lv.setSpacing(14)

        # Population statistics - scheme-wide, read-only, unrelated to either toggle.
        stats = QFrame(); stats.setObjectName("card"); sl = QVBoxLayout(stats); sl.setSpacing(8)
        scap = QLabel("Population statistics (read-only)"); scap.setObjectName("fieldLabel"); sl.addWidget(scap)
        sform = QFormLayout(); sform.setSpacing(10)
        sform.setLabelAlignment(Qt.AlignRight); sform.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        self._x_prop = self._num(d.proportion_males, readonly=True)
        self._x_avg = self._num(d.average_annual_salary, readonly=True)
        sform.addRow("Proportion males", self._x_prop)
        sform.addRow("Average annual salary (R)", self._x_avg)
        sl.addLayout(sform); lv.addWidget(stats)

        # Parents cover - toggle + its own dependent field + its own age-band table.
        pc = QFrame(); pc.setObjectName("card"); pl = QVBoxLayout(pc); pl.setSpacing(8)
        pcap = QLabel("Parents cover"); pcap.setObjectName("fieldLabel"); pl.addWidget(pcap)
        pform = QFormLayout(); pform.setSpacing(10)
        pform.setLabelAlignment(Qt.AlignRight); pform.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        self._x_parents = self._combo(BD.YES_NO, d.ext_parents_selected)
        self._x_pdist = self._combo(BD.YES_NO, d.extended_parent_dist_available)
        pform.addRow("Ext Parents selected", self._x_parents)
        pform.addRow("Extended Parent Dist available", self._x_pdist)
        pl.addLayout(pform)
        pbcap = QLabel("Age bands — Parents"); pbcap.setObjectName("fieldLabel"); pl.addWidget(pbcap)
        self._x_ptbl = self._band_table(d.parent_bands); pl.addWidget(self._x_ptbl)
        lv.addWidget(pc); lv.addStretch(1)

        right = QWidget(); rv = QVBoxLayout(right); rv.setContentsMargins(0, 0, 0, 0); rv.setSpacing(14)

        # Extended family cover - toggle + its own dependent field + its own age-band table.
        fc = QFrame(); fc.setObjectName("card"); fl = QVBoxLayout(fc); fl.setSpacing(8)
        fcap = QLabel("Extended family cover"); fcap.setObjectName("fieldLabel"); fl.addWidget(fcap)
        fform = QFormLayout(); fform.setSpacing(10)
        fform.setLabelAlignment(Qt.AlignRight); fform.setFieldGrowthPolicy(QFormLayout.ExpandingFieldsGrow)
        self._x_other = self._combo(BD.YES_NO, d.ext_other_fam_selected)
        self._x_fdist = self._combo(BD.YES_NO, d.extended_family_dist_available)
        fform.addRow("Ext Other Fam selected", self._x_other)
        fform.addRow("Extended Family Dist available", self._x_fdist)
        fl.addLayout(fform)
        fbcap = QLabel("Age bands — Extended family"); fbcap.setObjectName("fieldLabel"); fl.addWidget(fbcap)
        self._x_ftbl = self._band_table(d.family_bands); fl.addWidget(self._x_ftbl)
        rv.addWidget(fc); rv.addStretch(1)

        hv.addWidget(left, 1); hv.addWidget(right, 1)

        self._x_parents.currentTextChanged.connect(lambda *_: self._apply_extfc_gating())
        self._x_other.currentTextChanged.connect(lambda *_: self._apply_extfc_gating())

    def _apply_extfc_gating(self):
        """2026-10-01 UI FIX: app-only UX improvement (NOT a live-TT mirror - confirmed via
        direct xlwings row-hidden-state scan of 'Extended Family - Benefits' that neither
        age-band block is actually hidden/greyed there regardless of either toggle's value).
        Greys out (disables) each section's own Dist-available field + age-band table
        whenever its own Yes/No toggle is 'No', so a category not offering Parents/Extended
        Family cover doesn't show a fully-editable, seemingly-relevant table with no visual
        cue that it's actually irrelevant. Mirrors the existing _apply_giptip_gating()
        enabled-when convention elsewhere in this file."""
        def _on(combo):
            return combo.currentText().strip().lower() in ("yes", "y", "true", "1")
        parents_on = _on(self._x_parents)
        self._x_pdist.setEnabled(parents_on)
        self._x_ptbl.setEnabled(parents_on)
        family_on = _on(self._x_other)
        self._x_fdist.setEnabled(family_on)
        self._x_ftbl.setEnabled(family_on)

    # ---- save-on-type ----
    def _touch(self, *_):
        if self._building or self._cat is None:
            return
        self._pull_flat()
        self._pull_rich()
        # 2026-10-02 UI FIX: re-evaluate every flat field's locked/editable state (and its
        # cellState tint) against the JUST-UPDATED obj, the same way the BenefitTableModel
        # grid's setData() -> _emit_column() repaints a whole column live whenever a
        # controlling field changes (e.g. Cover Type -> Benefit Multiple, Deferred retirals
        # -> Deferred retirement age). Previously this only ever ran ONCE at initial
        # _render_inputs() time, plus one hardcoded special case for cover_type -- every
        # other enabled_when dependency (deferred_retirals, include_conversion_option, etc.)
        # never refreshed after the controlling field was toggled, so a dependent field could
        # show stuck/stale locked (white) or editable (green) state. Reuses the EXACT SAME
        # spec.is_enabled(obj) rule already used by the grid and by _flat_field() at initial
        # render -- no new/parallel validation logic.
        self._apply_flat_gating()
        self.changed.emit()

    def _pull_flat(self):
        obj = self._flat_obj()
        if obj is None:
            return
        for key, (spec, w) in self._flat_w.items():
            if spec.kind == "bool":
                setattr(obj, key, w.isChecked())
            elif spec.choices is not None:
                txt = w.currentText().strip()
                if spec.kind == "num":
                    # 2026-09-08 FIX: was as_num(txt, ...) unconditionally — see module
                    # docstring. A recognised non-numeric choice (e.g. NRA's "Custom" /
                    # "Custom NRA") is now kept as that literal string instead of being
                    # silently discarded to None.
                    n = as_num(txt, as_int=(spec.numtype == "int"))
                    setattr(obj, key, txt if (n is None and txt in spec.choices) else n)
                else:
                    setattr(obj, key, txt)
            elif spec.kind == "num":
                setattr(obj, key, as_num(w.text(), as_int=(spec.numtype == "int")))
            else:
                setattr(obj, key, w.text())
        name = self.state.categories.name_of(self._cat)
        if name:
            obj.category_name = name

    def _pull_rich(self):
        if self.model_cls is None:
            return
        d = self._detail_or_new()
        if isinstance(d, BD.GIPTIPBenefit):
            self._pull_period(d.initial, self._init_w, self._init_tbl)
            d.waiver_pct_specified = self._w_pct.currentText()
            d.employer_waiver = _parse_pct(self._w_employer.text())
            d.employee_waiver = _parse_pct(self._w_employee.text())
            if getattr(self, "_has_extended", True):
                self._pull_period(d.extended, self._ext_w, self._ext_tbl)
                d.hcc.include = self._h_inc.currentText()
                d.hcc.payment_period_months = as_num(self._h_period.text(), as_int=True)
                d.hcc.payment_type = self._h_ptype.currentText()
                d.hcc.nominal_amount = as_num(self._h_nom.text(), as_int=False)
                d.hcc.escalation_type = self._h_esc_type.currentText()
                d.hcc.escalation_pct = _parse_pct(self._h_esc_pct.text())
        elif isinstance(d, OrbProductDetail):  # ORB PATCH 2026-10-02
            self._pull_orb(d)
        elif isinstance(d, BD.ExtFCBenefit):
            d.ext_other_fam_selected = self._x_other.currentText()
            d.ext_parents_selected = self._x_parents.currentText()
            # 2026-09-29 FIX: read-only display fields now (see _build_extfc) - the model's
            # stored value is never touched here; export computes the real figure fresh.
            d.extended_parent_dist_available = self._x_pdist.currentText()
            d.extended_family_dist_available = self._x_fdist.currentText()
            d.parent_bands = self._pull_bands(self._x_ptbl)
            d.family_bands = self._pull_bands(self._x_ftbl)

    def _pull_period(self, p, w, tbl):
        p.disability_type = w["disability_type"].currentText()
        p.initial_period = w["initial_period"].currentText()
        p.waiver_included = w["waiver_included"].currentText()
        layers = []
        for r in range(tbl.rowCount()):
            pct = _parse_pct(tbl.item(r, 0).text() if tbl.item(r, 0) else "")
            thr = as_num(tbl.item(r, 1).text() if tbl.item(r, 1) else "", as_int=False)
            layers.append(BD.BenefitLayer(pct, thr))
        p.layers = layers
        p.plus_additional_pct = _parse_pct(w["plus_additional_pct"].text())
        p.plus_additional_threshold = as_num(w["plus_additional_threshold"].text(), as_int=False)
        p.overall_maximum = as_num(w["overall_maximum"].text(), as_int=False)

    def _pull_bands(self, tbl):
        out = []
        for r in range(tbl.rowCount()):
            sa = as_num(tbl.item(r, 0).text() if tbl.item(r, 0) else "", as_int=True)
            ea = as_num(tbl.item(r, 1).text() if tbl.item(r, 1) else "", as_int=True)
            cov = as_num(tbl.item(r, 2).text() if tbl.item(r, 2) else "", as_int=False)
            out.append(BD.AgeBand(sa, ea, cov))
        return out

    # ---- public API used by BenefitPage / main_window ----
    def refresh(self):
        cats = self._rebuild_pills()
        has = bool(cats)
        self.empty.setVisible(not has)
        if not has:
            self._cat = None
            self.copy_next_btn.setText("Copy to next category")
            self.copy_next_btn.setEnabled(False)
            self._slot_set(self.inputs_slot, None)
            self._slot_set(self.benefits_slot, None)
            # The widgets above were just destroyed: drop every registry that points at them,
            # otherwise the next validate() -> _apply_marks() touches deleted C++ objects.
            self._flat_w = {}
            _orb = getattr(self, "_orb_w", None)
            if isinstance(_orb, dict):
                _orb.clear()
            return
        codes = [c.code for c in cats]
        target = self._cat if self._cat in codes else codes[0]
        self._select(target)

    def apply_issues(self, issues):
        self._last_issues = list(issues)
        self._apply_marks(self._last_issues)

    def _apply_marks(self, issues):
        for key, (spec, w) in self._flat_w.items():
            self._mark(w, None)
        orb_keys = [k for k in getattr(self, "_orb_w", {})
                    if not k.startswith("_") and k != "include_orb_combo"]
        for key in orb_keys:
            self._mark(self._orb_w[key], None)
        for i in issues:
            if i.area == self.code and i.index == self._cat:
                pair = self._flat_w.get(i.field)
                if pair:
                    self._mark(pair[1], (i.message, i.severity))
                elif i.field in orb_keys:
                    self._mark(self._orb_w[i.field], (i.message, i.severity))
        errs = sum(1 for i in issues if i.area == self.code and i.severity == "error")
        self.status.setText("Verified" if errs == 0 else f"{errs} to fix")
        self.status.setProperty("state", "ok" if errs == 0 else "bad")
        self.status.style().unpolish(self.status); self.status.style().polish(self.status)

    def _mark(self, w, v):
        try:
            from shiboken6 import isValid as _isv
        except Exception:
            _isv = None
        if _isv is not None and not _isv(w):
            import sys as _s
            print("[detail] _mark skipped dead widget", file=_s.stderr, flush=True)
            return
        # 2026-10-06 UI FIX (ALL products): a field that is not editable right now
        # must never show a validation state. "Locked" is derived from the widget itself
        # (isEnabledTo) instead of only the cellState property, so it covers flat fields,
        # ORB conditional combos, widgets inside a disabled card, and anything else a
        # gating rule disables. Previously the "invalid" property (red border) and the
        # tooltip were written BEFORE the locked check, so a locked field carrying a stale
        # issue still showed a red border. Unlock is handled by the next _apply_marks()
        # pass, which re-evaluates the widget from the validator's issues.
        locked = not w.isEnabledTo(w.window())
        if locked:
            w.setProperty("invalid", "false")
            w.setToolTip("")
            w.setProperty("cellState", "locked")
        else:
            w.setProperty("invalid", "true" if v else "false")
            w.setToolTip(v[0] if v else "")
            if v is None:
                w.setProperty("cellState", "editable")
            else:
                w.setProperty("cellState", "error" if v[1] == "error" else "warn")
        w.style().unpolish(w); w.style().polish(w)

    def _apply_flat_gating(self):
        """Re-evaluate every flat field's locked/unlocked state (spec.is_enabled(obj)) and
        cellState tint against the current obj, cascading live the moment ANY flat field
        changes -- mirrors ui/benefit_model.py's _emit_column() grid-repaint convention.
        Safe to call repeatedly; purely reads current state, no side effects on obj."""
        obj = self._flat_obj()
        if obj is None:
            return
        for key, (spec, w) in self._flat_w.items():
            locked = spec.enabled_when is not None and not spec.is_enabled(obj)
            was_locked = w.property("cellState") == "locked"
            w.setEnabled(not locked)
            if locked:
                w.setProperty("cellState", "locked")
            elif was_locked:
                # just unlocked this edit -- becomes plain editable; _apply_marks() (run by
                # the next validation pass) will immediately upgrade this to warn/error if
                # the now-unlocked value actually has an issue.
                w.setProperty("cellState", "editable")
            # else: already unlocked and NOT just-unlocked -- leave whatever _apply_marks()
            # last set (editable/warn/error) alone; this method only handles locking, not
            # validation state.
            w.style().unpolish(w); w.style().polish(w)
