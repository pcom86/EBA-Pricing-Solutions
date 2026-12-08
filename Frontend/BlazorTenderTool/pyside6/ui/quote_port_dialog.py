"""Asked when setting up a new quote: copy the benefit structure and/or the member data
from an existing quote, or start fresh/empty — mirroring the Tender Summary tool's
SetUpNextQuote prompts."""
from PySide6.QtWidgets import (
    QDialog, QVBoxLayout, QHBoxLayout, QFormLayout, QLabel, QComboBox, QPushButton, QFrame,
)


class QuotePortDialog(QDialog):
    def __init__(self, quotes, parent=None):
        super().__init__(parent)
        self.setWindowTitle("New quote")
        self.setMinimumWidth(420)
        self._quotes = quotes

        outer = QVBoxLayout(self); outer.setContentsMargins(22, 20, 22, 18); outer.setSpacing(14)
        intro = QLabel("Choose what to bring into the new quote. Each can come from any existing "
                       "quote, or start clean.")
        intro.setWordWrap(True); outer.addWidget(intro)

        form = QFormLayout(); form.setSpacing(12)
        self.ben = QComboBox(); self.ben.addItem("Start fresh", None)
        self.mem = QComboBox(); self.mem.addItem("Start empty", None)
        for i, q in enumerate(quotes):
            self.ben.addItem(f"Copy from {q.name}", i)
            self.mem.addItem(f"Copy from {q.name}", i)
        # default to the most recent quote for both
        self.ben.setCurrentIndex(self.ben.count() - 1)
        self.mem.setCurrentIndex(self.mem.count() - 1)
        form.addRow("Benefit structure:", self.ben)
        form.addRow("Member data:", self.mem)
        outer.addLayout(form)

        line = QFrame(); line.setFrameShape(QFrame.HLine); line.setStyleSheet("color:#E5E8EC;")
        outer.addWidget(line)

        buttons = QHBoxLayout(); buttons.addStretch(1)
        cancel = QPushButton("Cancel"); cancel.clicked.connect(self.reject)
        ok = QPushButton("Create quote"); ok.setObjectName("primary"); ok.clicked.connect(self.accept)
        buttons.addWidget(cancel); buttons.addWidget(ok)
        outer.addLayout(buttons)

    def result_sources(self):
        """Return (benefit_source_quote_or_None, member_source_quote_or_None)."""
        bi = self.ben.currentData()
        mi = self.mem.currentData()
        return (self._quotes[bi] if bi is not None else None,
                self._quotes[mi] if mi is not None else None)
