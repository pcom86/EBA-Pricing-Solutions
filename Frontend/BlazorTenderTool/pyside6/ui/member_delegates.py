"""Cell editors for the member-data grid.

The two judgement columns — DOB flag and Salary flag — become an Investigate/Allow
dropdown so an analyst can accept a flagged row by picking from a list instead of typing.
'Allow' is sticky (the validator keeps it and downgrades the finding to a warning on the
next check); 'Investigate' leaves the row for follow-up; blank clears the override."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QComboBox
from PySide6.QtGui import QColor

from ui.delegates import CellBorderDelegate


class ChoiceDelegate(CellBorderDelegate):
    """A fixed-choice dropdown editor for specific columns."""

    def __init__(self, choices, parent=None):
        super().__init__(parent)
        self._choices = list(choices)

    def createEditor(self, parent, option, index):
        # 2026-10-06 UI FIX: the editor used the global rounded/bordered input style and sat
        # inset inside the cell (and truncated 'Allow'). It now fills the cell edge to edge,
        # square, borderless, and takes the CELL's own background (white / warn / error tint)
        # so opening the dropdown doesn't change how the cell looks.
        cb = QComboBox(parent)
        cb.addItems(self._choices)
        cb.setProperty("gridEditor", True)
        bg = index.data(Qt.BackgroundRole)
        bg = bg if isinstance(bg, QColor) else QColor("#FFFFFF")
        cb.setStyleSheet(f"QComboBox {{ background: {bg.name()}; border: none; border-radius: 0; "
                         f"padding: 0 4px; margin: 0; }}")
        return cb

    def updateEditorGeometry(self, editor, option, index):
        editor.setGeometry(option.rect)

    def setEditorData(self, editor, index):
        val = index.model().data(index, Qt.EditRole)
        i = editor.findText("" if val is None else str(val))
        editor.setCurrentIndex(i if i >= 0 else 0)

    def setModelData(self, editor, model, index):
        model.setData(index, editor.currentText(), Qt.EditRole)


class OpenChoiceDelegate(ChoiceDelegate):
    """ChoiceDelegate for free-text-tolerant columns (Gender / Status).

    The base class falls back to the blank item when the cell holds a value that is not in
    `choices`, so merely opening and leaving such a cell would silently erase it (e.g. 'male').
    Here an unrecognised current value is added to THIS editor only, so it is preserved until
    the user actually picks something. The validator still flags it."""

    def setEditorData(self, editor, index):
        val = index.model().data(index, Qt.EditRole)
        txt = "" if val is None else str(val)
        if txt and editor.findText(txt) < 0:
            editor.addItem(txt)
        i = editor.findText(txt)
        editor.setCurrentIndex(i if i >= 0 else 0)


class StrictChoiceDelegate(ChoiceDelegate):
    """Dropdown limited to `choices` (no blank item). A cell whose value is not one of the
    choices opens with nothing selected, and closing the editor without picking leaves the
    cell exactly as it was (nothing is silently rewritten). Clearing stays on the Delete key."""

    def setEditorData(self, editor, index):
        val = index.model().data(index, Qt.EditRole)
        editor.setCurrentIndex(editor.findText("" if val is None else str(val)))

    def setModelData(self, editor, model, index):
        if editor.currentIndex() < 0:
            return
        model.setData(index, editor.currentText(), Qt.EditRole)

# built-by: genderstrict
