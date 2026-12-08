"""Benefit grid model for one product in the active quote. Rows are the product's fields
(for its variant); columns are the scheme categories it is allocated to. Boolean fields
render as tickboxes (consistent with the allocation grid); everything is left-aligned for
a clean, non-ragged column. Cells read/write the per-(product, category) benefit object.

2026-09-08 FIX (tender_tool_category_master.xlsx OpenItems #1b/#14/UI-layer): setData()
previously ran EVERY 'num'-kind field's value through as_num(), with no exception for
fields whose choices include a non-numeric literal sentinel (NRA's "Custom" /
"Custom NRA"). as_num("Custom", as_int=True) returns None, so selecting "Custom" from the
NRA dropdown was silently discarded — the selection could never actually be made to stick.
Fixed by checking, when a value fails as_num() and the field has choices, whether the raw
text is itself one of those choices (a literal sentinel) and storing it as a string in that
case, instead of unconditionally coercing to a number. Numeric selections/typed values are
completely unaffected — this only changes behaviour for the specific case of a recognised
non-numeric choice string."""
from PySide6.QtCore import Qt, QAbstractTableModel, QModelIndex
from PySide6.QtGui import QColor

from core.coerce import as_num
from ui.style import (INVALID_TINT, WARN_TINT, INVALID_FG, WARN_FG_C,
                      LOCKED_TINT, DISABLED_FG, EDITABLE_TINT)

# 2026-09-10: a locked (dependency-unmet) cell is plain white with muted text and cannot be
# edited. EVERY cell that can currently be typed/selected into - regardless of whether it has
# a dependency at all - is green (EDITABLE_TINT), so "you can act on this" is the one visual
# state that stands out on the page, rather than being just one of several pale section-
# banding colours."""


def _format_num_display(v):
    """2026-09-10: display formatting for a numeric cell. f"{v:g}" (the previous approach)
    switches to scientific notation once a value gets large enough (2000000 -> "2e+06") -
    affects every large-amount field across every migrated product (LSDB/CI/Spouse caps
    etc.), not just one. Whole numbers get comma-grouped with no decimals (2000000.0 ->
    "2,000,000"); genuine fractional values (e.g. a 2.5 benefit multiple) keep only as many
    decimals as they actually need, trimmed of trailing zeros."""
    f = float(v)
    if f == int(f):
        return f"{int(f):,}"
    s = f"{f:,.6f}".rstrip("0").rstrip(".")
    return s


def _edit_num_value(v):
    """2026-09-10: the EditRole value for a numeric cell - deliberately PLAIN (no comma
    grouping), since this is what the QLineEdit editor shows while typing and what
    QIntValidator/QDoubleValidator parse; comma-formatted text would break both."""
    f = float(v)
    return str(int(f)) if f == int(f) else f"{f:g}"


def _coerce_num_field(spec, value):
    """Shared by setData(): coerce a 'num'-kind field's incoming value. If it parses as a
    number, use that. If it doesn't AND the field has choices that include the raw text as a
    literal (e.g. NRA's 'Custom' / 'Custom NRA'), keep it as that string rather than silently
    discarding it to None — see the 2026-09-08 module docstring note."""
    n = as_num(value, as_int=(spec.numtype == "int"))
    if n is not None:
        return n
    if spec.choices is not None:
        sval = "" if value is None else str(value).strip()
        if sval in spec.choices:
            return sval
    return None


class BenefitTableModel(QAbstractTableModel):
    def __init__(self, product, state):
        super().__init__()
        self.product = product
        self.state = state
        self.rows = []
        self.row_of_key = {}
        self.cols = []
        self._invalid = {}
        self.rebuild()

    def _quote(self):
        return self.state.active_quote()

    def rebuild(self):
        self.beginResetModel()
        variant = self._quote().selection.variant(self.product.code)
        self.rows = list(self.product.fields_for(variant))
        self.row_of_key = {s.key: i for i, s in enumerate(self.rows)}
        self.cols = sorted(self._quote().allocation.get(self.product.code, set()))
        self._invalid = {}
        self.endResetModel()

    def rowCount(self, parent=QModelIndex()):
        return len(self.rows)

    def columnCount(self, parent=QModelIndex()):
        return len(self.cols)

    def _obj(self, col):
        return self._quote().benefit(self.product.code, self.cols[col])

    def _display(self, spec, obj):
        """DisplayRole value - what the grid actually PAINTS in the cell."""
        v = getattr(obj, spec.key, None)
        if spec.kind == "bool":
            return ""      # shown as a checkbox
        if spec.kind == "num":
            if isinstance(v, str):
                return v    # a literal non-numeric choice (e.g. "Custom") — show as typed
            return "" if v is None else _format_num_display(v)
        return "" if v is None else str(v)

    def _edit_display(self, spec, obj):
        """EditRole value - what the cell editor (QLineEdit/QComboBox) is seeded with.
        Numeric fields deliberately differ from _display(): plain digits, no comma
        grouping, so the editor's validator can parse it and typing/backspace behave
        normally. Every other kind is identical to the display value."""
        v = getattr(obj, spec.key, None)
        if spec.kind == "num" and not isinstance(v, str) and v is not None:
            return _edit_num_value(v)
        return self._display(spec, obj)

    def data(self, index, role=Qt.DisplayRole):
        if not index.isValid():
            return None
        spec = self.rows[index.row()]
        obj = self._obj(index.column())
        if obj is None:
            return None
        if role == Qt.DisplayRole:
            return self._display(spec, obj)
        if role == Qt.EditRole:
            return self._edit_display(spec, obj)
        if role == Qt.CheckStateRole and spec.kind == "bool":
            return Qt.Checked if getattr(obj, spec.key, False) else Qt.Unchecked
        if role == Qt.ToolTipRole:
            if spec.enabled_when is not None and not spec.is_enabled(obj):
                return "Locked — set the option this field depends on to enable it."
            v = self._invalid.get((index.row(), index.column()))
            if v:
                return v[0]                                   # the validation message
            return None
        dependent = spec.enabled_when is not None
        locked = dependent and not spec.is_enabled(obj)
        if role == Qt.BackgroundRole:
            # 2026-09-10 FIX: a LOCKED cell must always render white, even if a stale
            # validation issue is sitting on it. Previously the invalid-tint check ran
            # first, so a locked cell with a lingering warn/error (e.g. benefit_multiple
            # still holding its default value after Cover Type was switched away from
            # "Multiple", tripping check_benefit_multiple()'s "Only used when cover type is
            # Multiple." warn) painted amber/red instead of white - a user can't act on a
            # locked cell, so it should never show a validation tint at all. This was a
            # LATENT bug in every product (not something the recent default-filling work
            # introduced) - it only became visible once fields started getting real
            # defaults, since an unset/None benefit_multiple never tripped the warn.
            if locked:
                return LOCKED_TINT                              # plain white: not editable yet
            v = self._invalid.get((index.row(), index.column()))
            if v:
                return INVALID_TINT if v[1] == "error" else WARN_TINT
            return EDITABLE_TINT                                 # green: can be typed/selected now
        if role == Qt.ForegroundRole:
            if locked:
                return DISABLED_FG
            v = self._invalid.get((index.row(), index.column()))
            if v:
                return INVALID_FG if v[1] == "error" else WARN_FG_C   # readable on the tint
            return None
        return None

    def setData(self, index, value, role=Qt.EditRole):
        if not index.isValid():
            return False
        spec = self.rows[index.row()]
        obj = self._obj(index.column())
        if obj is None or not spec.is_enabled(obj):     # don't write to a greyed (dependency-unmet) cell
            return False
        if spec.kind == "bool" and role == Qt.CheckStateRole:
            setattr(obj, spec.key, Qt.CheckState(value) == Qt.Checked)
            self._emit_column(index.column())
            return True
        if role != Qt.EditRole:
            return False
        if spec.kind == "bool":
            setattr(obj, spec.key, str(value).strip().lower() in ("yes", "true", "1"))
        elif spec.kind == "num":
            # 2026-09-08 FIX: was as_num(value, ...) unconditionally — see module docstring.
            setattr(obj, spec.key, _coerce_num_field(spec, value))
        else:
            setattr(obj, spec.key, "" if value is None else str(value))
        self._emit_column(index.column())
        return True

    def _emit_column(self, col):
        """Repaint the whole column so fields that depend on the one just edited (enabled_when)
        re-evaluate their enabled state, tint and editability."""
        if self.rowCount():
            self.dataChanged.emit(self.index(0, col), self.index(self.rowCount() - 1, col),
                                  [Qt.DisplayRole, Qt.EditRole, Qt.CheckStateRole,
                                   Qt.BackgroundRole, Qt.ForegroundRole])

    def flags(self, index):
        spec = self.rows[index.row()]
        base = Qt.ItemIsEnabled | Qt.ItemIsSelectable
        obj = self._obj(index.column())
        if obj is not None and not spec.is_enabled(obj):
            return base                        # dependency unmet: shown (greyed) but not editable
        if spec.kind == "bool":
            return base | Qt.ItemIsUserCheckable
        return base | Qt.ItemIsEditable

    def headerData(self, section, orientation, role=Qt.DisplayRole):
        if orientation == Qt.Vertical:
            return self.rows[section].label if role == Qt.DisplayRole else None
        if role == Qt.DisplayRole:
            return self.state.categories.name_of(self.cols[section]) or f"Cat {self.cols[section]}"
        return None

    def set_invalid(self, mapping):
        self._invalid = mapping
        if self.rowCount() and self.columnCount():
            self.dataChanged.emit(self.index(0, 0),
                                  self.index(self.rowCount() - 1, self.columnCount() - 1),
                                  [Qt.BackgroundRole, Qt.ForegroundRole, Qt.ToolTipRole])
