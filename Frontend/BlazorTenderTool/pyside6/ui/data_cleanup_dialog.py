"""Data cleanup dialog -- the single entry point for 'Apply suggested fixes...' on the
Members page. Two independent sections, matching the two pure functions in
rules/member_data.py that feed them:

  1. Suggested fixes (from suggest_fixes()) -- ID-checksum-derived Gender/DOB corrections.
     Each is a checkbox, all checked by default (these are mechanically certain, not
     guesses -- see suggest_fixes()'s docstring), with a current -> proposed preview and
     the reason. Unchecking one excludes just that single cell from being applied.

  2. Duplicates found (from find_duplicate_groups()) -- each group shown side-by-side so
     the rows can be told apart. NOTHING is pre-selected for deletion -- the user must
     explicitly tick 'Delete this row' per row they want removed. A group with zero rows
     ticked results in no deletion for that group at all. This mirrors the existing
     CopyTargetsDialog convention: nothing destructive happens without an explicit,
     visible choice, and Cancel discards everything.

Results are read by the caller after exec() via accepted_suggestions() and rows_to_delete(),
exactly like CopyTargetsDialog.selected_families(). Nothing in rules/member_data.py or the
grid is touched from inside this dialog -- it only reports a plan; the caller applies it."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (
    QDialog, QVBoxLayout, QHBoxLayout, QLabel, QPushButton, QCheckBox, QFrame,
    QScrollArea, QWidget, QGridLayout, QGroupBox,
)

_FIELD_LABELS = {"gender": "Gender", "dob": "Date of Birth"}


def _hline():
    line = QFrame(); line.setFrameShape(QFrame.HLine); line.setStyleSheet("color:#E5E8EC;")
    return line


class DataCleanupDialog(QDialog):
    def __init__(self, suggestions: dict, duplicate_groups: list, row_summary, parent=None):
        """suggestions: {(row, field): Suggestion} from rules.member_data.suggest_fixes().
        duplicate_groups: list[DuplicateGroup] from rules.member_data.find_duplicate_groups().
        row_summary: callable(row_index) -> str, a short human-readable description of that
        row (e.g. "Jane Doe  |  ID 820314... |  14/03/1995") so duplicate rows can be told
        apart without this dialog needing to know MemberRow's full shape itself."""
        super().__init__(parent)
        self.setWindowTitle("Clean up member data")
        self.setMinimumWidth(640)
        self.resize(640, 560)
        self._suggestions = dict(suggestions)
        self._groups = list(duplicate_groups)
        self._sugg_boxes: dict = {}      # (row, field) -> QCheckBox
        self._del_boxes: dict = {}       # row_index -> QCheckBox ("delete this row")

        outer = QVBoxLayout(self); outer.setContentsMargins(22, 20, 22, 18); outer.setSpacing(12)
        title = QLabel("Clean up member data"); title.setObjectName("pageTitle")
        outer.addWidget(title)
        n_sugg, n_dup = len(self._per_row_suggestions()), sum(len(g.rows) for g in self._groups)
        n_bulk = len(self._bulk_suggestions())
        sub = QLabel(f"{n_sugg} suggested fix(es) from verified ID numbers, {n_bulk} tidy-up cell(s), and "
                     f"{len(self._groups)} duplicate group(s) covering {n_dup} row(s). "
                     "Nothing is changed until you click Apply. Suggested fixes are all "
                     "ticked by default; duplicate rows are NOT pre-selected for deletion.")
        sub.setObjectName("pageSub"); sub.setWordWrap(True); outer.addWidget(sub)

        scroll = QScrollArea(); scroll.setWidgetResizable(True)
        body = QWidget(); bv = QVBoxLayout(body); bv.setSpacing(16)

        # -- Section 1: suggested fixes --
        if n_sugg:
            sugg_box = QGroupBox(f"Suggested fixes ({n_sugg})")
            sv = QVBoxLayout(sugg_box)
            row_hdr = QHBoxLayout()
            all_btn = QPushButton("Select all"); all_btn.clicked.connect(lambda: self._set_all_suggestions(True))
            none_btn = QPushButton("Select none"); none_btn.clicked.connect(lambda: self._set_all_suggestions(False))
            row_hdr.addWidget(all_btn); row_hdr.addWidget(none_btn); row_hdr.addStretch(1)
            sv.addLayout(row_hdr)
            for (r, field), sugg in sorted(self._per_row_suggestions().items(), key=lambda kv: (kv[0][0], kv[0][1])):
                cb = QCheckBox(f"Row {r + 1} — {row_summary(r)}:  {_FIELD_LABELS.get(field, field)}  "
                              f"'{sugg.current or '(blank)'}' → '{sugg.proposed}'   ({sugg.reason})")
                cb.setChecked(True)
                self._sugg_boxes[(r, field)] = cb
                sv.addWidget(cb)
            bv.addWidget(sugg_box)
        else:
            if not n_bulk:
                bv.addWidget(QLabel("No suggested fixes found."))

        self._bulk_groups = {}     # rule -> [(row, field), ...] in row order
        self._bulk_boxes = {}      # rule -> QCheckBox (one tick per rule)
        bulk = self._bulk_suggestions()
        if bulk:
            for key in sorted(bulk):
                self._bulk_groups.setdefault(bulk[key].rule, []).append(key)
            bulk_box = QGroupBox(f"Tidy-ups ({len(bulk)} cells)")
            kv = QVBoxLayout(bulk_box)
            for rule, keys in self._bulk_groups.items():
                gcb = QCheckBox(f"{rule}  \u2014  {len(keys)} cell(s)")
                gcb.setChecked(True)
                self._bulk_boxes[rule] = gcb
                kv.addWidget(gcb)
                lines = []
                for (br, bfld) in keys[:5]:
                    bs = self._suggestions[(br, bfld)]
                    cur = bs.current if bs.current else "(blank)"
                    lines.append(f"Row {br + 1}: '{cur}' \u2192 '{bs.proposed}'")
                if len(keys) > 5:
                    lines.append(f"\u2026 and {len(keys) - 5} more")
                pv = QLabel("\n".join(lines))
                pv.setContentsMargins(24, 0, 0, 8)
                kv.addWidget(pv)
            bv.addWidget(bulk_box)

        bv.addWidget(_hline())

        # -- Section 2: duplicates found --
        if self._groups:
            dup_box = QGroupBox(f"Duplicates found ({len(self._groups)} group(s))")
            dv = QVBoxLayout(dup_box)
            for gi, grp in enumerate(self._groups):
                kind_label = "Duplicate (same ID)" if grp.kind == "DUPLICATE" else "Possible duplicate (ID missing on one side)"
                gl = QLabel(f"Group {gi + 1} — {kind_label}"); gl.setObjectName("fieldLabel")
                dv.addWidget(gl)
                for r in grp.rows:
                    row_line = QHBoxLayout()
                    lbl = QLabel(f"Row {r + 1} — {row_summary(r)}")
                    del_cb = QCheckBox("Delete this row")
                    del_cb.setChecked(False)   # SAFE DEFAULT: nothing deleted unless explicitly ticked
                    self._del_boxes[r] = del_cb
                    row_line.addWidget(lbl, 1); row_line.addWidget(del_cb)
                    dv.addLayout(row_line)
                if gi < len(self._groups) - 1:
                    dv.addWidget(_hline())
            bv.addWidget(dup_box)
        else:
            bv.addWidget(QLabel("No duplicates found."))

        bv.addStretch(1)
        body.setLayout(bv)
        scroll.setWidget(body)
        outer.addWidget(scroll, 1)

        outer.addWidget(_hline())
        buttons = QHBoxLayout(); buttons.addStretch(1)
        cancel = QPushButton("Cancel"); cancel.clicked.connect(self.reject)
        apply_btn = QPushButton("Apply"); apply_btn.setObjectName("primary"); apply_btn.clicked.connect(self.accept)
        buttons.addWidget(cancel); buttons.addWidget(apply_btn)
        outer.addLayout(buttons)

    def _per_row_suggestions(self) -> dict:
        """ID-derived suggestions (no rule) -- one tick per cell."""
        return {k: s for k, s in self._suggestions.items() if not getattr(s, "rule", "")}

    def _bulk_suggestions(self) -> dict:
        """Mechanical tidy-ups (rule set) -- one tick per rule."""
        return {k: s for k, s in self._suggestions.items() if getattr(s, "rule", "")}

    def _set_all_suggestions(self, on):
        for cb in self._sugg_boxes.values():
            cb.setChecked(on)
        for cb in self._bulk_boxes.values():
            cb.setChecked(on)

    def accepted_suggestions(self) -> dict:
        """{(row, field): Suggestion} for every suggestion still ticked. Call AFTER exec()
        returns accept (QDialog.Accepted)."""
        out = {k: self._suggestions[k] for k, cb in self._sugg_boxes.items() if cb.isChecked()}
        for rule, keys in self._bulk_groups.items():
            if self._bulk_boxes[rule].isChecked():
                for k in keys:
                    out[k] = self._suggestions[k]
        return out

    def rejected_suggestions(self) -> dict:
        """
        Suggestions explicitly left unticked when the user clicks Apply.

        Call only after exec() returns QDialog.Accepted. Closing or cancelling
        the dialog is not a rejection decision.
        """
        accepted = self.accepted_suggestions()

        return {
            key: suggestion
            for key, suggestion in self._suggestions.items()
            if key not in accepted
        }

    def rows_to_delete(self) -> list:
        """Sorted, descending row indices explicitly ticked for deletion -- descending so a
        caller can `del rows[r]` in a loop without index shifting invalidating later indices
        (same convention already used by members_page.py's _delete_rows())."""
        return sorted((r for r, cb in self._del_boxes.items() if cb.isChecked()), reverse=True)
# built-by: bulkfix32
