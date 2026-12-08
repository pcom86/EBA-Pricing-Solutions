"""Per-field cell editor + cell painting for the benefit grid.

Painting: `CellBorderDelegate` draws the *current* cell with a green border instead of a
solid selection fill (so a red/invalid value stays readable while selected) and removes the
focus outline. `FieldDelegate` adds a small ▾ chevron to choice cells so the user can see
they are dropdowns without having to click first.

Editing: the editor is chosen from the row's FieldSpec — bool fields have no editor (they
toggle via their checkbox), choice fields get a combo (editable when the spec allows a custom
value, e.g. NRA "Custom"), numbers a validated line edit, and plain text a line edit.
"""
from PySide6.QtGui import QIntValidator, QDoubleValidator, QColor, QPen, QPolygon
from PySide6.QtWidgets import QStyledItemDelegate, QComboBox, QLineEdit, QStyle, QStyleOptionViewItem
from PySide6.QtCore import Qt, QPoint, QTimer

import os
import time

from ui.style import ACCENT

_CHEVRON = QColor("#7A858C")

# 2026-09-10 TEMPORARY DIAGNOSTIC: set TENDER_TOOL_DEBUG_TIMING=1 in the environment to log
# combo editor creation / popup timing to console + a log file, to find the real source of
# a reported ~5s delay opening grid dropdowns (build_stylesheet() was already ruled out -
# it runs exactly once at startup, per main.py). Off by default; zero cost when disabled.
_DEBUG_TIMING = os.environ.get("TENDER_TOOL_DEBUG_TIMING") == "1"
_TIMING_LOG = os.path.join(os.environ.get("TEMP", "."), "tender_tool_dropdown_timing.log")


def _log_timing(msg):
    if not _DEBUG_TIMING:
        return
    line = f"[{time.strftime('%H:%M:%S')}] {msg}"
    print(line)
    try:
        with open(_TIMING_LOG, "a", encoding="utf-8") as f:
            f.write(line + "\n")
    except Exception:
        pass


class _PopupComboBox(QComboBox):
    """A combo whose popup list is always at least as wide as the box itself, and whose
    items all share one cached size (setUniformItemSizes) so Qt doesn't recompute each
    item's size hint from scratch on every open - a known slow path once QSS
    (border-radius/hover/selected states) is applied per-item. Qt's lightweight list
    popup (combobox-popup:0, see ui/style.py) otherwise sizes its view from the items'
    own size hints, which can end up narrower than the combo's actual on-screen width
    once it's stretched to fill a table cell/column."""
    def showPopup(self):
        # 2026-09-10 v3: REVERTED the shadow-disabling + manual repositioning added earlier
        # today (v1/v2) - both were chasing what turned out to be a totally different bug
        # (an editor-geometry gap between the combo and its cell, now fixed properly via
        # updateEditorGeometry() below). Once that real bug was fixed, these popup-window
        # hacks were left actively making this popup look WORSE than Scheme page's plain,
        # unmodified QComboBox: Scheme's combo never touches this class at all, so its popup
        # gets Windows' native rounded-corner + soft-shadow top-level window treatment by
        # default. Disabling the shadow / forcing setWindowFlag() on this popup's window was
        # altering that same native rendering path for GLA's grid combos only, making them
        # render square-cornered and flat instead of matching Scheme's native look. Keeping
        # only the two genuinely useful, unrelated improvements: uniform item sizing (so Qt
        # doesn't recompute per-item size hints on every open) and matching the popup's width
        # to the combo's actual on-screen width.
        t0 = time.perf_counter()
        self.view().setUniformItemSizes(True)
        self.view().setMinimumWidth(self.width())
        t1 = time.perf_counter()
        super().showPopup()
        t2 = time.perf_counter()
        _log_timing(f"showPopup prep={1000*(t1-t0):.1f}ms native_show={1000*(t2-t1):.1f}ms "
                    f"item_count={self.count()}")


class CellBorderDelegate(QStyledItemDelegate):
    """Paints the selected/current cell with a border instead of the default highlight fill."""

    def paint(self, painter, option, index):
        selected = bool(option.state & QStyle.State_Selected)
        opt = QStyleOptionViewItem(option)
        # drop the highlight fill + focus rect so we control the look (and keep cell text,
        # including red invalid text, fully visible while selected)
        opt.state &= ~QStyle.State_Selected
        opt.state &= ~QStyle.State_HasFocus
        super().paint(painter, opt, index)
        if selected:
            painter.save()
            pen = QPen(QColor(ACCENT)); pen.setWidth(2)
            painter.setPen(pen); painter.setBrush(Qt.NoBrush)
            painter.drawRect(option.rect.adjusted(1, 1, -2, -2))
            painter.restore()


class MemberCellDelegate(CellBorderDelegate):
    """2026-10-06 UI FIX: the Members grid's default (QStyledItemDelegate) editor was a
    plain, rounded QLineEdit from the global input stylesheet, which didn't flush-fit the
    cell against the grid's square gridlines -- unlike every other input grid in the app
    (FieldDelegate, InputTableCellDelegate), whose editors are flagged 'gridEditor' so
    ui/style.py squares off their corners (border-radius: 0). Only the editor's shape
    changes here; CellBorderDelegate's existing selection-border painting is untouched,
    and this is a NEW class -- FieldDelegate/InputTableCellDelegate are unaffected."""

    def paint(self, painter, option, index):
        # 2026-10-06: a small blue corner triangle (like Excel's comment marker) on any cell
        # with a verified suggested fix. Drawn ON TOP of the cell's own tint, so a red
        # error cell still reads as an error but also shows a fix is available.
        super().paint(painter, option, index)
        finder = getattr(index.model(), "suggestion_at", None)
        if finder is None or finder(index.row(), index.column()) is None:
            return
        from ui.style import SUGGEST_FG
        r, s = option.rect, 9
        painter.save()
        painter.setPen(Qt.NoPen); painter.setBrush(SUGGEST_FG)
        painter.drawPolygon(QPolygon([QPoint(r.right() - s, r.top()), QPoint(r.right(), r.top()),
                                      QPoint(r.right(), r.top() + s)]))
        painter.restore()

    def createEditor(self, parent, option, index):
        from PySide6.QtWidgets import QLineEdit
        editor = QLineEdit(parent)
        editor.setProperty("gridEditor", True)
        return editor

    def updateEditorGeometry(self, editor, option, index):
        editor.setGeometry(option.rect)


class FieldDelegate(CellBorderDelegate):
    def paint(self, painter, option, index):
        super().paint(painter, option, index)
        # a ▾ chevron on choice cells that are currently editable, so they read as dropdowns
        model = index.model()
        rows = getattr(model, "rows", None)
        if not rows or index.row() >= len(rows):
            return
        spec = rows[index.row()]
        if getattr(spec, "choices", None) is None:
            return
        if not (index.flags() & Qt.ItemIsEditable):   # locked (dependency unmet) -> no chevron
            return
        r = option.rect
        cx = r.right() - 12
        cy = r.center().y()
        painter.save()
        painter.setPen(Qt.NoPen); painter.setBrush(_CHEVRON)
        painter.setRenderHint(painter.renderHints())
        painter.drawPolygon(QPolygon([QPoint(cx - 4, cy - 2), QPoint(cx + 4, cy - 2), QPoint(cx, cy + 3)]))
        painter.restore()

    def createEditor(self, parent, option, index):
        t0 = time.perf_counter()
        spec = index.model().rows[index.row()]
        if spec.kind == "bool":
            return None      # toggled via the checkbox, no editor
        if spec.choices is not None:
            cb = _PopupComboBox(parent)
            cb.addItems([str(x) for x in spec.choices])
            cb.setMaxVisibleItems(14)                 # keep the popup compact + quick
            if getattr(spec, "editable", False):
                cb.setEditable(True)                  # allow a custom typed value (e.g. NRA "Custom")
            # 2026-09-10: flag as a grid editor so ui/style.py squares off its corners to match
            # the flat, square table cell it's filling - see that file's comment for why.
            cb.setProperty("gridEditor", True)
            # 2026-09-10 v2: an EDITABLE combo (e.g. NRA, which allows a typed "Custom") builds
            # its own INTERNAL QLineEdit for the typed portion - a separate widget that also
            # matches the general "QLineEdit { border-radius: 8px }" rule and does NOT inherit
            # a property set on the outer QComboBox. Without flagging it too, an editable
            # combo's text portion kept showing rounded corners even after the outer combo was
            # squared off - the one dropdown (NRA) that looked visually different from every
            # other, non-editable grid dropdown.
            if getattr(spec, "editable", False) and cb.lineEdit() is not None:
                cb.lineEdit().setProperty("gridEditor", True)
            # 2026-09-10 v3: a dynamic property set via setProperty() is not automatically
            # picked up by the QSS engine's [property="value"] selectors on a widget that has
            # never been polished yet - Qt needs an explicit unpolish()/polish() cycle to
            # re-evaluate which stylesheet rules apply. Without this, NRA's editable combo
            # kept showing a faint rounded-corner remnant (the style's default radius, applied
            # before the gridEditor property was noticed) even though the property itself was
            # being set correctly. Forcing the refresh here, on both the combo and its internal
            # line edit, is the standard fix for this exact class of "property looks set but
            # style doesn't reflect it yet" Qt behaviour.
            for w in (cb, cb.lineEdit()):
                if w is not None:
                    w.style().unpolish(w)
                    w.style().polish(w)
            # 2026-09-10: auto-open the popup the instant the editor exists, so a grid combo
            # matches the Scheme page's plain (always-live) QComboBox "one click and the list
            # is open" feel. Without this, a table-cell combo editor needs an extra click after
            # it's created (select cell -> create editor showing the closed box -> click again
            # to open the list) - three clicks total, versus Scheme's one. QTimer.singleShot(0,
            # ...) defers the open until Qt has finished positioning/showing the editor itself
            # (calling showPopup() synchronously here, before the editor is actually placed and
            # shown by the view, doesn't reliably work).
            QTimer.singleShot(0, cb.showPopup)
            _log_timing(f"createEditor field={spec.key} total={1000*(time.perf_counter()-t0):.1f}ms")
            return cb
        le = QLineEdit(parent)
        le.setProperty("gridEditor", True)   # see the QComboBox branch above for why
        if spec.kind == "num":
            if spec.numtype == "int":
                le.setValidator(QIntValidator(0, 200, le))
            else:
                v = QDoubleValidator(0.0, 1e9, 3, le)
                v.setNotation(QDoubleValidator.StandardNotation)
                le.setValidator(v)
        return le

    def setEditorData(self, editor, index):
        val = index.model().data(index, Qt.EditRole)
        if isinstance(editor, QComboBox):
            i = editor.findText(str(val))
            if i >= 0:
                editor.setCurrentIndex(i)
            elif editor.isEditable():
                editor.setCurrentText("" if val is None else str(val))
            else:
                editor.setCurrentIndex(0)
        elif isinstance(editor, QLineEdit):
            editor.setText("" if val is None else str(val))

    def setModelData(self, editor, model, index):
        if isinstance(editor, QComboBox):
            model.setData(index, editor.currentText(), Qt.EditRole)
        elif isinstance(editor, QLineEdit):
            model.setData(index, editor.text(), Qt.EditRole)

    def updateEditorGeometry(self, editor, option, index):
        """2026-09-10: force the editor to occupy the FULL cell rect. Qt's default
        QStyledItemDelegate.updateEditorGeometry() sizes the editor from the style's
        SE_ItemViewItemFocusRect sub-element rather than option.rect directly - on this
        app's style that sub-element is inset a few pixels from the true cell boundary,
        which was showing as a visible gap of the cell's own background/border between the
        editor (combo/line edit) and the surrounding cell - on every product grid, not just
        one field or one product, since every choice/text/num editor goes through this same
        default path today."""
        editor.setGeometry(option.rect)


class InputTableCellDelegate(CellBorderDelegate):
    """2026-09-30 UI FIX: cell delegate for plain QTableWidget benefit-layer / age-band
    grids (see ui/detail_page.py's _period_card/_band_table). These tables hold real,
    editable QTableWidgetItems, but with no delegate at all every cell paints as a bare
    borderless label - visually indistinguishable from a static value (this is why the
    default 0.75 Benefit % cell looked read-only/broken even though double-clicking it
    always worked). This delegate gives every cell a permanent light input-box outline
    (so it reads as editable even before it's clicked) and a gridEditor-flagged QLineEdit
    editor, matching the same visual convention FieldDelegate already uses for the
    product grids. Paired with a cellClicked -> edit() handler in detail_page.py for
    single-click-to-edit, mirroring the 2026-09-28 benefit_page.py/members_page.py fix."""

    _BOX_BORDER = QColor("#C9D2D7")

    def paint(self, painter, option, index):
        painter.save()
        pen = QPen(self._BOX_BORDER); pen.setWidth(1)
        painter.setPen(pen); painter.setBrush(Qt.NoBrush)
        painter.drawRect(option.rect.adjusted(2, 2, -3, -3))
        painter.restore()
        super().paint(painter, option, index)

    def createEditor(self, parent, option, index):
        le = QLineEdit(parent)
        le.setProperty("gridEditor", True)
        v = QDoubleValidator(0.0, 1e9, 4, le)
        v.setNotation(QDoubleValidator.StandardNotation)
        le.setValidator(v)
        return le

    def updateEditorGeometry(self, editor, option, index):
        editor.setGeometry(option.rect)
