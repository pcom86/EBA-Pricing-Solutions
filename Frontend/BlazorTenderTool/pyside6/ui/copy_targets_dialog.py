"""Asked by 'Copy master -> product sheets': which destination sheets to write, allowing
multiple selections — mirroring the Tender Summary tool's 'Copy data to destinations'
prompt (you tick the sheets you want repopulated rather than always writing all of them)."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (
    QDialog, QVBoxLayout, QHBoxLayout, QLabel, QPushButton, QCheckBox, QFrame,
)

from rules.member_data import FAMILIES

# Human labels for each destination family (the sheet is "Member Data - <family>").
_LABELS = {
    "GLA": "GLA  (Group Life)",
    "FC": "FC  (Family Cover)",
    "GIP": "GIP  (Group Income Protection)",
    "TIP": "TIP  (Temporary Income Protection)",
    "SP": "SP  (Spouse — married members only)",
}


class CopyTargetsDialog(QDialog):
    def __init__(self, parent=None, preselect=None):
        super().__init__(parent)
        self.setWindowTitle("Copy master to product sheets")
        self.setMinimumWidth(420)
        pre = set(preselect) if preselect is not None else set(FAMILIES)

        outer = QVBoxLayout(self); outer.setContentsMargins(22, 20, 22, 18); outer.setSpacing(12)
        intro = QLabel("Choose which product sheets to (re)populate from the master. Each is filled "
                       "with the split filters (disability claimants excluded; the spouse sheet is "
                       "married-only) and can then be edited on its own.")
        intro.setWordWrap(True); outer.addWidget(intro)

        row = QHBoxLayout()
        all_btn = QPushButton("Select all"); all_btn.clicked.connect(lambda: self._set_all(True))
        none_btn = QPushButton("Select none"); none_btn.clicked.connect(lambda: self._set_all(False))
        row.addWidget(all_btn); row.addWidget(none_btn); row.addStretch(1)
        outer.addLayout(row)

        self.boxes = {}
        for fam in FAMILIES:
            cb = QCheckBox(_LABELS.get(fam, fam)); cb.setChecked(fam in pre)
            self.boxes[fam] = cb; outer.addWidget(cb)

        line = QFrame(); line.setFrameShape(QFrame.HLine); line.setStyleSheet("color:#E5E8EC;")
        outer.addWidget(line)

        buttons = QHBoxLayout(); buttons.addStretch(1)
        cancel = QPushButton("Cancel"); cancel.clicked.connect(self.reject)
        ok = QPushButton("Copy"); ok.setObjectName("primary"); ok.clicked.connect(self.accept)
        buttons.addWidget(cancel); buttons.addWidget(ok)
        outer.addLayout(buttons)

    def _set_all(self, on):
        for cb in self.boxes.values():
            cb.setChecked(on)

    def selected_families(self):
        """The family codes the user ticked, in canonical FAMILIES order."""
        return [fam for fam in FAMILIES if self.boxes[fam].isChecked()]
