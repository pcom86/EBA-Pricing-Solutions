"""The Members page — a book of member-data sheets, all editable.

'Member Data' is the master you paste the census into; 'Member Data - GLA/FC/GIP/TIP/SP'
are per-product sheets. Every sheet is editable (paste from Excel, import CSV, type).
'Copy master → product sheets' populates the product sheets from the master with the
Tender Summary split filters (DB excluded; SP married-only); you can then edit each one.
'Check data' runs the validator on the current sheet and flags cells inline."""
import csv
import os
from datetime import date

from PySide6.QtCore import Qt, QObject, QEvent, QItemSelectionModel
from PySide6.QtWidgets import QToolTip
from PySide6.QtGui import QKeySequence, QShortcut, QGuiApplication, QFontMetrics
from PySide6.QtWidgets import (
    QWidget, QVBoxLayout, QHBoxLayout, QLabel, QPushButton, QFrame, QComboBox, QCheckBox,
    QTableView, QHeaderView, QAbstractItemView, QFileDialog, QMessageBox, QInputDialog,
)

from rules.member_data import (
    MemberRow, validate_census, copy_master_to_sheets, ALL_SHEETS, MASTER_SHEET,
    suggest_fixes, find_duplicate_groups,
)
from rules import category_master_data as CMD
from ui.data_cleanup_dialog import DataCleanupDialog
from ui.member_model import MemberModel, _set_raw
from core.member_lineage import (
    DECISION_ACCEPTED,
    DECISION_REJECTED,
    OPERATION_DUPLICATE_ROW_REMOVED,
    OPERATION_MEMBER_BOOK_COPIED,
    OPERATION_ROW_REMOVED,
    OPERATION_SHEET_CLEARED,
    OPERATION_SHEET_DERIVED,
    OPERATION_SHEET_IMPORTED,
    ROW_ORIGIN_CSV_IMPORT,
    ROW_ORIGIN_LEGACY_BASELINE,
    append_structural_event,
    append_suggestion_decision_event,
    capture_initial_snapshot,
    ensure_member_identity,
    ensure_quote_lineage,
)
from ui.member_delegates import ChoiceDelegate, OpenChoiceDelegate, StrictChoiceDelegate
from ui.delegates import MemberCellDelegate
from ui.style import WARN_BG, WARN_FG
import logging
from pathlib import Path
from dataio import census_csv
from ui import file_dialogs

_log = logging.getLogger(__name__)


def _needs_attention(m) -> bool:
    """A row 'needs attention' if the validator left an unresolved flag on it: any master
    flag, or a DOB/salary flag still on Investigate. Rows the analyst set to Allow (and
    clean rows) are considered resolved and are hidden by the filter."""
    return ((m.master_flag or "").strip() != ""
            or (m.dob_flag or "").strip().upper() == "INVESTIGATE"
            or (m.sal_flag or "").strip().upper() == "INVESTIGATE")

BLANK_PAD = 30
# 2026-10-06 UI FIX: Excel-like grid -- fixed row height so no cell (e.g. a long
# Comment) can grow its own row taller than its neighbours.
_ROW_HEIGHT_MIN = 26
# MUST stay in sync with ui/style.py's "QHeaderView::section { padding: 8px 10px }" --
# that rule paints BOTH column headers and the vertical row-number header. Column
# headers never clipped because their height follows Qt's natural sizeHint (which
# already includes this padding); the row-number header was explicitly forced to a
# fixed height below, so it must independently clear the same padding or the digits
# get clipped top/bottom -- this is the 2026-10-06 "row numbers cut off" fix.
_HEADER_VPAD = 8
# 2026-10-06 UI FIX: a single long outlier value (stray paste, long Comment) must not
# be able to balloon a column past a sane width when Autofit runs -- same ceiling
#already used for each sheet's initial column sizing.
_AUTOFIT_MAX_WIDTH = 220


class _ClickFilter(QObject):
    """Turns a left-click on a label into callback(shift_held). An event filter, so the label's
    own look (e.g. the status pill's stylesheet) is untouched."""

    def __init__(self, widget, callback):
        super().__init__(widget)
        self._callback = callback
        widget.installEventFilter(self)

    def eventFilter(self, obj, ev):
        if (ev.type() == QEvent.MouseButtonRelease and ev.button() == Qt.LeftButton
                and obj.rect().contains(ev.position().toPoint())):
            self._callback(bool(ev.modifiers() & Qt.ShiftModifier))
        return False


class MembersPage(QWidget):
    def __init__(self, state):
        super().__init__()
        self.state = state
        self.sheet = MASTER_SHEET
        self.model = MemberModel()
        self._checking = False   # guards the auto re-check triggered by a flag edit

        outer = QVBoxLayout(self); outer.setContentsMargins(28, 24, 28, 24); outer.setSpacing(16)
        header = QHBoxLayout()
        title = QLabel("Member data"); title.setObjectName("pageTitle")
        header.addWidget(title); header.addSpacing(12)
        self.sheet_combo = QComboBox()
        for s in ALL_SHEETS:
            self.sheet_combo.addItem(s, s)
        self.sheet_combo.currentIndexChanged.connect(self._sheet_changed)
        header.addWidget(self.sheet_combo); header.addStretch(1)
        self.attention = QCheckBox("Only rows needing attention")
        self.attention.toggled.connect(self._toggle_attention)
        header.addWidget(self.attention); header.addSpacing(12)
        check = QPushButton("Check data"); check.setObjectName("primary"); check.clicked.connect(self.check)
        self.status = QLabel(""); self.status.setObjectName("pill"); self.status.setProperty("state", "idle")
        header.addWidget(check); header.addSpacing(8); header.addWidget(self.status)
        outer.addLayout(header)

        tools = QHBoxLayout()
        imp = QPushButton("Import CSV"); imp.clicked.connect(self._import_csv)
        port = QPushButton("Import from quote…"); port.clicked.connect(self._import_from_quote)
        del_btn = QPushButton("Delete rows"); del_btn.clicked.connect(self._delete_rows)
        clr = QPushButton("Clear sheet"); clr.clicked.connect(self._clear)
        self.copy_btn = QPushButton("Copy master → product sheets"); self.copy_btn.clicked.connect(self._copy_master)
        self.calc_btn = QPushButton("Calculate benefit…"); self.calc_btn.clicked.connect(self._calculate_benefit)
        self.cleanup_btn = QPushButton("Apply suggested fixes…"); self.cleanup_btn.clicked.connect(self._open_cleanup)
        # 2026-10-06 UI FIX: one-click "fit all columns to their content" -- the native
        # Qt double-click-the-column-border gesture already works (header stays
        # Interactive), this just exposes the same resizeColumnsToContents() as a
        # discoverable button instead of relying on finding that gesture.
        autofit_btn = QPushButton("Autofit columns"); autofit_btn.clicked.connect(self._autofit_columns)
        hint = QLabel("Paste from Excel with Ctrl+V · copy Ctrl+C · Delete clears cells · 'Delete rows' "
                      "removes whole rows · set a flag column to Allow to accept a flagged row")
        hint.setObjectName("pageSub"); hint.setWordWrap(True)
        self.count = QLabel(""); self.count.setObjectName("pageSub")
        tools.addWidget(imp); tools.addWidget(port); tools.addWidget(del_btn)
        tools.addWidget(clr); tools.addWidget(self.copy_btn); tools.addWidget(self.calc_btn)
        tools.addWidget(autofit_btn); tools.addWidget(self.cleanup_btn)
        # 2026-10-06 UI FIX: the hint label was removed from this row -- with 8 buttons it was
        # squeezed to a sliver and wrapped one word per line, pushing the grid down.
        tools.addStretch(1); tools.addWidget(self.count)
        outer.addLayout(tools)

        self.note = QLabel(""); self.note.setObjectName("pageSub"); self.note.setVisible(False); outer.addWidget(self.note)
        self.flag_legend = QLabel(""); self.flag_legend.setObjectName("pageSub"); self.flag_legend.setWordWrap(True)
        outer.addWidget(self.flag_legend)
        self.summary = QLabel(""); self.summary.setVisible(False); self.summary.setWordWrap(True)
        self.summary.setContentsMargins(12, 8, 12, 8); outer.addWidget(self.summary)

        card = QFrame(); card.setObjectName("card")
        cl = QVBoxLayout(card); cl.setContentsMargins(12, 12, 12, 12)
        self.table = QTableView(); self.table.setModel(self.model)
        self.table.horizontalHeader().setSectionResizeMode(QHeaderView.Interactive)
        self.table.horizontalHeader().setDefaultSectionSize(112)
        self.table.horizontalHeader().setStretchLastSection(True)
        self.table.setSelectionBehavior(QAbstractItemView.SelectItems)
        # 2026-10-06 UI FIX: ContiguousSelection only allowed a single click-drag
        # rectangle -- no Ctrl+click to add/remove cells, no Ctrl+Shift to add a second
        # range. ExtendedSelection is a superset: plain click-drag still works exactly as
        # before, and Shift/Ctrl/Ctrl+Shift now behave like Excel.
        self.table.setSelectionMode(QAbstractItemView.ExtendedSelection)
        self.table.setEditTriggers(QAbstractItemView.DoubleClicked
                                   | QAbstractItemView.EditKeyPressed | QAbstractItemView.AnyKeyPressed)
        # 2026-10-06 UI FIX: every other grid in the app (Benefit, age-band tables) paints
        # the current/selected cell with CellBorderDelegate's green border instead of Qt's
        # native focus rectangle. The Members grid never got this delegate, so its current
        # cell rendered with the platform's default focus paint instead of matching the rest
        # of the app. Set as the DEFAULT delegate -- _show_sheet() still overrides specific
        # flag columns with ChoiceDelegate, exactly as before.
        self.table.setItemDelegate(MemberCellDelegate(self.table))
        self.table.verticalHeader().setSectionResizeMode(QHeaderView.Fixed)
        # 2026-10-06 UI FIX: derive the row height from the header's actual font metrics
        # plus the stylesheet's padding (see _HEADER_VPAD above), instead of a flat guess --
        # this is what was clipping the row numbers.
        _row_fm = QFontMetrics(self.table.verticalHeader().font())
        _row_h = max(_ROW_HEIGHT_MIN, _row_fm.height() + 2 * _HEADER_VPAD + 2)
        self.table.verticalHeader().setDefaultSectionSize(_row_h)
        self.table.setWordWrap(False)   # a long value must never grow its row
        # 2026-09-28 FIX: SelectedClicked only fires if the cell was ALREADY the current
        # selection before this click (Qt semantics), so clicking a DIFFERENT cell than the
        # one last selected needed a first click to select + a second click to edit - the
        # inconsistent "some cells need 2 clicks" behaviour. Connecting .clicked directly
        # below opens the editor unconditionally on the very first click, regardless of
        # prior selection state, matching the FieldDelegate auto-popup fix's original intent
        # ("one click and the list is open").
        self.table.clicked.connect(self._edit_on_first_click)
        cl.addWidget(self.table)
        outer.addWidget(card, 1)

        # DOB flag / Salary flag edit via an Investigate/Allow dropdown (columns vary per
        # sheet, so the delegate is (re)assigned in _show_sheet)
        self._flag_delegate = ChoiceDelegate(["", *CMD.options("MEMBER_JUDGEMENT")], self.table)
        # 2026-10-06: Gender / Status dropdowns (columns vary per sheet; assigned in _show_sheet)
        self._gender_delegate = StrictChoiceDelegate(CMD.options("MEMBER_GENDER"), self.table)
        self._status_delegate = StrictChoiceDelegate(CMD.options("MEMBER_STATUS"), self.table)

        QShortcut(QKeySequence.Paste, self.table, activated=self._paste)
        QShortcut(QKeySequence.Copy, self.table, activated=self._copy)
        QShortcut(QKeySequence.Delete, self.table, activated=self._delete)
        self.model.dataChanged.connect(self._on_data_changed)
        self._install_issue_nav()
        self.model.modelReset.connect(self._update_count)


    def _autofit_columns(self):
        """Resize every column to fit its header + current content, capped at
        _AUTOFIT_MAX_WIDTH so one stray long value (e.g. a long Comment or a bad
        paste) can't balloon a single column and push the rest off-screen.
        stretchLastSection stays on, so the last column still fills any remaining
        width regardless of its computed content size."""
        self.table.resizeColumnsToContents()
        for c in range(self.model.columnCount()):
            if self.table.columnWidth(c) > _AUTOFIT_MAX_WIDTH:
                self.table.setColumnWidth(c, _AUTOFIT_MAX_WIDTH)
        self._touch_noop()

    def _touch_noop(self):
        pass

    def _edit_on_first_click(self, index):
        """Open the editor immediately on the very first click on an editable cell,
        regardless of whether it was already the current selection (see 2026-09-28 fix
        note on setEditTriggers above)."""
        if index.flags() & Qt.ItemIsEditable:
            self.table.edit(index)

    def _rows(self):
        return self.state.active_quote().members.setdefault(self.sheet, [])

    def reload(self):
        self._show_sheet(self.sheet)

    def _show_sheet(self, name):
        from rules.member_data import columns_for
        self.sheet = name
        rows = self._rows()
        if len(rows) < BLANK_PAD:
            rows.extend(MemberRow() for _ in range(BLANK_PAD - len(rows)))
        self.model.set_columns(columns_for(name))     # this sheet's own columns
        self.model.set_lineage_context(
            self.state.active_quote(),
            name,
        )
        self.model.set_source(rows, read_only=False)
        # 2026-10-06 UI FIX: initial width sized to each column's own header text instead
        # of one flat 112px for every column (which crowded long headers like "Date of
        # Disability" and wasted space on short ones like "Status"). Columns stay
        # Interactive -- the user can still resize any column by hand.
        for c, (_, label, _k) in enumerate(self.model.columns):
            w = max(70, min(220, 14 + 8 * len(label)))
            if _k == "flag":
                w = max(w, 110)   # 2026-10-06: room for 'Investigate' + the dropdown arrow
            self.table.setColumnWidth(c, w)
        # (re)assign the Investigate/Allow dropdown to this sheet's flag columns
        for c in range(60):
            self.table.setItemDelegateForColumn(c, None)
        for c in self.model.flag_columns():
            self.table.setItemDelegateForColumn(c, self._flag_delegate)
        # Gender / Status dropdowns, only on sheets that actually show those columns
        for _attr, _deleg in (("gender", self._gender_delegate), ("status", self._status_delegate)):
            try:
                _c = self.model.col_of(_attr)
            except StopIteration:
                continue
            self.table.setItemDelegateForColumn(_c, _deleg)
            if self.table.columnWidth(_c) < 70:
                self.table.setColumnWidth(_c, 70)
        is_master = (name == MASTER_SHEET)
        self.copy_btn.setEnabled(is_master)
        self.calc_btn.setEnabled(any(k == "calc" for _, _, k in self.model.columns))
        if not is_master:
            self.note.setText("Editable. Use 'Copy master → product sheets' on the Member Data sheet to "
                              "(re)populate this from the master with the split filters, or edit directly.")
        self.summary.setVisible(False)
        self._update_count()
        self.refresh_legend()
        self._apply_attention_filter()

    def refresh_legend(self):
        """Show the category → flag map so the doer knows which flag (1000-1019) to type in
        the GLA/FC/GIP/TIP category columns. The member-data sheets key off these flags."""
        cats = self.state.categories.items
        if cats:
            parts = " · ".join(f"{c.code}: {c.name or f'Category {c.code}'}" for c in cats)
            self.flag_legend.setText("Category flags (use these in the GLA/FC/GIP/TIP category "
                                     "columns) —  " + parts)
        else:
            self.flag_legend.setText("")

    def _sheet_changed(self, *_):
        self._show_sheet(self.sheet_combo.currentData())

    # -- "only rows needing attention" filter (hides resolved/blank rows in the view) --
    def _toggle_attention(self, _=None):
        if self.attention.isChecked():
            self.check()                    # make sure flags are current before filtering
        self._apply_attention_filter()

    def _apply_attention_filter(self):
        on = self.attention.isChecked() if hasattr(self, "attention") else False
        rows = self.model.rows
        for r in range(len(rows)):
            self.table.setRowHidden(r, on and not _needs_attention(rows[r]))

    def _update_count(self):
        n = sum(1 for m in self.model.rows if not m.is_blank())
        self.count.setText(f"{n:,} member{'' if n == 1 else 's'}")

    def _on_data_changed(self, top_left, bottom_right, roles=None):
        """Keep the member count current on any edit. When a DOB/Salary flag is changed via
        the dropdown, re-run the check so the row's tint and the summary update immediately
        (guarded so the re-check's own repaint doesn't loop). Bulk pastes reset the model
        rather than emitting dataChanged, so they never trigger a re-check here."""
        self._update_count()
        if self._checking:
            return
        edited = range(top_left.column(), bottom_right.column() + 1)
        flag_cols = set(self.model.flag_columns())     # this sheet's DOB/Salary-flag columns
        if any(c in flag_cols for c in edited):
            self.check()

    # -- jump to next / previous issue (status pill, summary line, F8 / Shift+F8) --
    def _install_issue_nav(self):
        """Pill click / F8 walk the cells marked ERROR (what the pill counts as 'to fix'); a click
        on the summary line walks errors AND warnings. Order: row, then column. Read-only."""
        self._nav_pill = _ClickFilter(
            self.status, lambda shift: self.jump_to_issue(-1 if shift else 1, ("error",)))
        self._nav_summary = _ClickFilter(
            self.summary, lambda shift: self.jump_to_issue(-1 if shift else 1, ("error", "warn")))
        for w in (self.status, self.summary):
            w.setCursor(Qt.PointingHandCursor)
        self.status.setToolTip("Click: next issue to fix (F8)  |  Shift+click: previous (Shift+F8)")
        self.summary.setToolTip("Click: next issue, including warnings  |  Shift+click: previous")
        for key, step in (("F8", 1), ("Shift+F8", -1)):
            sc = QShortcut(QKeySequence(key), self)
            sc.setContext(Qt.WidgetWithChildrenShortcut)
            sc.activated.connect(lambda step=step: self.jump_to_issue(step, ("error",)))

    def _issue_cells(self, severities):
        """Sorted [(row, col)] of cells the last check() flagged with one of `severities`,
        skipping rows currently hidden (e.g. by 'Only rows needing attention') and anything
        out of range."""
        inv = getattr(self.model, "_invalid", None) or {}
        nr, nc = self.model.rowCount(), self.model.columnCount()
        out = []
        for (r, c), v in inv.items():
            sev = v[1] if isinstance(v, tuple) and len(v) > 1 else "error"
            if sev in severities and 0 <= r < nr and 0 <= c < nc and not self.table.isRowHidden(r):
                out.append((r, c))
        out.sort()
        return out

    def _nav_note(self, text, widget, pos):
        try:
            QToolTip.showText(widget.mapToGlobal(pos), text, widget)
        except Exception:
            pass

    def jump_to_issue(self, direction=1, severities=("error",)):
        """Select the next (direction >= 0) or previous cell flagged by the last check(), in
        row-then-column order, wrapping around. Returns (row, col) or None."""
        warn_too = "warn" in severities
        what = "issue" if warn_too else "error"
        anchor = self.summary if (warn_too and not self.summary.isHidden()) else self.status
        cells = self._issue_cells(severities)
        if not cells:
            msg = "Run Check data first" if not self.status.text() else f"No {what}s to jump to"
            self._nav_note(msg, anchor, anchor.rect().bottomLeft())
            return None
        cur = self.table.currentIndex()
        pos = (cur.row(), cur.column()) if cur.isValid() else None
        if direction >= 0:
            ahead = [x for x in cells if pos is None or x > pos]
            target = ahead[0] if ahead else cells[0]
            wrapped = bool(pos is not None and not ahead)
        else:
            behind = [x for x in cells if pos is None or x < pos]
            target = behind[-1] if behind else cells[-1]
            wrapped = bool(pos is not None and not behind)
        idx = self.model.index(*target)
        self.table.selectionModel().setCurrentIndex(idx, QItemSelectionModel.ClearAndSelect)
        self.table.scrollTo(idx)
        self.table.setFocus()
        v = (getattr(self.model, "_invalid", None) or {}).get(target)
        tail = " (wrapped)" if wrapped else ""
        self._nav_note(f"{what.capitalize()} {cells.index(target) + 1} of {len(cells)}{tail}: {v[0] if v else ''}",
                       self.table.viewport(), self.table.visualRect(idx).bottomLeft())
        return target

    # -- clipboard / edits --
    def _paste(self):
        idx = self.table.currentIndex()
        top = idx.row() if idx.isValid() else 0
        left = idx.column() if idx.isValid() else 0
        text = QGuiApplication.clipboard().text()
        if text:
            self.model.paste(top, left, text); self._update_count()

    def _copy(self):
        sel = self.table.selectionModel().selectedIndexes()
        if not sel:
            return
        rs = [i.row() for i in sel]; cs = [i.column() for i in sel]
        QGuiApplication.clipboard().setText(self.model.block_text(min(rs), min(cs), max(rs), max(cs)))

    def _delete(self):
        for i in self.table.selectionModel().selectedIndexes():
            self.model.setData(i, "")     # the model ignores read-only / calculated columns
        self._update_count()

    def _row_summary(self, r):
        """Short, human-readable description of a row for the cleanup dialog -- name + ID
        (or DOB if no ID yet), so duplicate rows can be told apart without the dialog
        needing to know MemberRow's full shape."""
        rows = self._rows()
        if r < 0 or r >= len(rows):
            return f"(row {r + 1})"
        m = rows[r]
        bits = [m.name.strip() or "(no name)"]
        if (m.member_id or "").strip():
            bits.append(f"ID {m.member_id.strip()}")
        elif (m.dob or "").strip():
            bits.append(f"DOB {m.dob.strip()}")
        return "  |  ".join(bits)

    def _open_cleanup(self):
        rows = self._rows()
        suggestions = suggest_fixes(rows, self.state.scheme.calc_date)
        groups = find_duplicate_groups(rows)
        if not suggestions and not groups:
            QMessageBox.information(self, "Apply suggested fixes",
                                    "No suggested fixes or duplicates found on this sheet.")
            return
        dlg = DataCleanupDialog(suggestions, groups, self._row_summary, self)
        if not dlg.exec():
            return
        accepted = dlg.accepted_suggestions()
        rejected = dlg.rejected_suggestions()

        # Accepted suggestions mutate the working value and create exactly one
        # accepted suggestion-decision event through the model's one-shot
        # mutation context.
        for (r, attr), sugg in accepted.items():
            try:
                c = self.model.col_of(attr)
            except StopIteration:
                continue   # this sheet does not show that column -- nothing to write

            if not (0 <= r < len(rows)):
                continue

            row = rows[r]

            ensure_member_identity(
                row,
                row_origin=ROW_ORIGIN_LEGACY_BASELINE,
            )

            source = (
                "rule"
                if getattr(sugg, "rule", "")
                else "derived_id"
            )

            self.model.set_next_change_context(
                decision=DECISION_ACCEPTED,
                suggested_value=sugg.proposed,
                suggestion_source=source,
                rule_version=(
                    getattr(sugg, "rule", "") or None
                ),
                reason=getattr(sugg, "reason", ""),
            )

            try:
                self.model.setData(
                    self.model.index(r, c),
                    sugg.proposed,
                )
            finally:
                self.model.clear_next_change_context()

        # Unticked suggestions followed by Apply are explicit rejections.
        # The working value remains unchanged, but the decision is retained.
        quote = self.state.active_quote()

        for (r, attr), sugg in rejected.items():
            if not (0 <= r < len(rows)):
                continue

            row = rows[r]

            ensure_member_identity(
                row,
                row_origin=ROW_ORIGIN_LEGACY_BASELINE,
            )

            current = getattr(row, attr, None)

            source = (
                "rule"
                if getattr(sugg, "rule", "")
                else "derived_id"
            )

            append_suggestion_decision_event(
                quote,
                sheet_name=self.sheet,
                member_row_id=row.member_row_id,
                field_name=attr,
                current_value=current,
                suggested_value=sugg.proposed,
                final_value=current,
                decision=DECISION_REJECTED,
                suggestion_source=source,
                rule_version=(
                    getattr(sugg, "rule", "") or None
                ),
                reason=getattr(sugg, "reason", ""),
            )

        to_delete = dlg.rows_to_delete()   # already sorted descending
        data = self._rows()

        for r in to_delete:
            if 0 <= r < len(data):
                row = data[r]

                if not row.is_blank():
                    ensure_member_identity(
                        row,
                        row_origin=ROW_ORIGIN_LEGACY_BASELINE,
                    )

                    append_structural_event(
                        quote,
                        operation=OPERATION_DUPLICATE_ROW_REMOVED,
                        sheet_name=self.sheet,
                        member_row_id=row.member_row_id,
                        row_origin=row.row_origin,
                        metadata={
                            "reason": "cleanup_duplicate_removal",
                        },
                    )

                del data[r]

        if to_delete:
            self._show_sheet(self.sheet)        # rebuild + repad blanks (mirrors _delete_rows())
        else:
            self._update_count()
        self.check()                            # re-validate immediately; clears applied tints
        QMessageBox.information(
            self, "Applied",
            f"{len(accepted)} fix(es) applied, {len(rejected)} suggestion(s) rejected, "
            f"{len(to_delete)} duplicate row(s) removed.")

    def _calculate_benefit(self):
        from ui.age_benefit_dialog import AgeBenefitDialog
        cols = self.model.columns
        if not any(kind == "calc" for _, _, kind in cols):
            QMessageBox.information(self, "Calculate benefit",
                                    "This sheet has no calculated cover columns. Switch to the "
                                    "GLA or SP sheet, which hold the cover columns.")
            return
        dlg = AgeBenefitDialog(self.sheet, cols, self._rows(), self.state.categories.items,
                               self.state.scheme.calc_date or date.today(), self)
        if not dlg.exec():
            return
        self.model.refresh_all()
        self._update_count()
        QMessageBox.information(
            self, "Benefit calculated",
            f"{dlg.calculated} value(s) written to \u201c{dlg.output_header}\u201d. "
            f"{dlg.skipped} matching row(s) skipped (missing DOB, salary, or no age band).")

    def _delete_rows(self):
        """Remove whole rows (not just their cell contents) for the current selection."""
        sel = self.table.selectionModel().selectedIndexes()
        idxs = sorted({i.row() for i in sel}, reverse=True)
        if not idxs:
            QMessageBox.information(self, "Delete rows", "Select one or more rows first "
                                    "(click the row, or drag to select several).")
            return
        real = [r for r in idxs if not self.model.rows[r].is_blank()]
        if real and QMessageBox.question(
                self, "Delete rows",
                f"Delete {len(real)} row(s) with data? This can't be undone.") != QMessageBox.Yes:
            return
        data = self._rows()
        quote = self.state.active_quote()

        for r in idxs:
            if 0 <= r < len(data):
                row = data[r]

                if not row.is_blank():
                    ensure_member_identity(
                        row,
                        row_origin=ROW_ORIGIN_LEGACY_BASELINE,
                    )

                    append_structural_event(
                        quote,
                        operation=OPERATION_ROW_REMOVED,
                        sheet_name=self.sheet,
                        member_row_id=row.member_row_id,
                        row_origin=row.row_origin,
                        metadata={
                            "reason": "explicit_row_delete",
                        },
                    )

                del data[r]

        self._show_sheet(self.sheet)        # rebuild + repad blanks + reset flags/tints

    def _import_from_quote(self):
        """Copy the whole member-data book (master + per-product sheets) from another quote
        into this one, so a census entered on one quote can be reused on another."""
        others = [q for i, q in enumerate(self.state.quotes) if i != self.state.active]
        if not others:
            QMessageBox.information(self, "Import from quote", "There are no other quotes to import from.")
            return
        names = [q.name for q in others]
        name, ok = QInputDialog.getItem(self, "Import member data from quote",
                                        "Copy the member data from:", names, 0, False)
        if not ok:
            return
        src = others[names.index(name)]
        if QMessageBox.question(
                self, "Import from quote",
                f"Replace this quote's member data with a copy from '{src.name}'?\n"
                "All member sheets (master and per-product) will be overwritten.") != QMessageBox.Yes:
            return
        from copy import deepcopy

        destination = self.state.active_quote()
        source_lineage = ensure_quote_lineage(src)
        destination_lineage = ensure_quote_lineage(destination)

        destination.members = deepcopy(src.members)

        append_structural_event(
            destination,
            operation=OPERATION_MEMBER_BOOK_COPIED,
            source_quote_dataset_id=source_lineage["quote_dataset_id"],
            metadata={
                "source_quote_name": src.name,
                "destination_quote_dataset_id": destination_lineage["quote_dataset_id"],
            },
        )

        self._show_sheet(self.sheet)
        QMessageBox.information(self, "Imported", f"Member data copied from '{src.name}'.")

    def _clear(self):
        quote = self.state.active_quote()
        data = quote.members.get(self.sheet, [])

        affected = []

        for row in data:
            if row.is_blank():
                continue

            ensure_member_identity(
                row,
                row_origin=ROW_ORIGIN_LEGACY_BASELINE,
            )

            affected.append(row.member_row_id)

        if affected:
            append_structural_event(
                quote,
                operation=OPERATION_SHEET_CLEARED,
                sheet_name=self.sheet,
                affected_member_row_ids=affected,
                metadata={
                    "removed_row_count": len(affected),
                },
            )

        quote.members[self.sheet] = []
        self._show_sheet(self.sheet)

    def _copy_master(self):
        from ui.copy_targets_dialog import CopyTargetsDialog
        dlg = CopyTargetsDialog(self)
        if not dlg.exec():
            return
        families = dlg.selected_families()
        if not families:
            QMessageBox.information(self, "Copy master", "No destination sheets were selected.")
            return
        quote = self.state.active_quote()

        written = copy_master_to_sheets(
            quote.members,
            families,
        )

        for family in written:
            target_sheet = f"Member Data - {family}"

            affected = [
                row.member_row_id
                for row in quote.members.get(target_sheet, [])
                if row.member_row_id
            ]

            append_structural_event(
                quote,
                operation=OPERATION_SHEET_DERIVED,
                sheet_name=target_sheet,
                source_sheet=MASTER_SHEET,
                affected_member_row_ids=affected,
                metadata={
                    "family": family,
                    "derived_row_count": len(affected),
                },
            )

        pretty = ", ".join(written)
        QMessageBox.information(self, "Copied",
                               f"Populated from the master (disability claimants excluded; spouse "
                               f"sheet married-only): {pretty}. Switch sheets to review or edit.")
        if self.sheet != MASTER_SHEET:
            self._show_sheet(self.sheet)

    def _import_csv(self):
        path, _ = QFileDialog.getOpenFileName(
            self, "Import census CSV", str(file_dialogs.start_dir()), "CSV (*.csv *.txt)")
        if not path:
            return
        source = Path(path)
        file_dialogs.remember(source.parent)
        try:
            parsed = census_csv.read_census_csv(source)
        except census_csv.CensusCsvError as e:
            _log.warning("Census CSV import rejected: %s", e)
            QMessageBox.critical(self, "Import failed", str(e))
            return
        if not parsed.rows:
            QMessageBox.warning(self, "Import CSV",
                                f"{source.name} contains no data rows - {self.sheet} was left unchanged.")
            return

        quote = self.state.active_quote()
        existing = sum(1 for r in ((quote.members or {}).get(self.sheet) or []) if not r.is_blank())
        if existing:
            resp = QMessageBox.question(
                self, "Replace member data?",
                f"{self.sheet} already has {existing:,} row(s) with data.\n\n"
                f"Replace them with the {len(parsed.rows):,} row(s) from {source.name}?",
                QMessageBox.Yes | QMessageBox.No, QMessageBox.No)
            if resp != QMessageBox.Yes:
                return

        cols = self.model.columns          # this sheet's columns
        rows = []
        for source_row_number, cells in parsed.rows:
            m = MemberRow()
            for c, val in enumerate(cells):
                if c >= len(cols):
                    break
                attr, _, kind = cols[c]
                if attr is None or kind in ("ro", "calc"):
                    continue
                _set_raw(m, attr, kind, (val or "").strip())
            ensure_member_identity(
                m,
                row_origin=ROW_ORIGIN_CSV_IMPORT,
                source_row_number=source_row_number,
            )
            rows.append(m)
        ensure_quote_lineage(quote)

        # Initial Member Data is the first typed Tender Tool representation of
        # the imported MASTER population. Product-sheet CSV imports must not
        # redefine the authoritative source population.
        if self.sheet == MASTER_SHEET:
            capture_initial_snapshot(
                quote,
                rows,
                source_name=source.name,
                source_type="csv",
            )

        quote.members[self.sheet] = rows

        imported_ids = [
            row.member_row_id
            for row in rows
            if row.member_row_id
        ]

        append_structural_event(
            quote,
            operation=OPERATION_SHEET_IMPORTED,
            sheet_name=self.sheet,
            affected_member_row_ids=imported_ids,
            metadata={
                "source_name": source.name,
                "source_type": "csv",
                "imported_row_count": len(imported_ids),
            },
        )

        _log.info("Imported %d census row(s) into %s from %s (encoding=%s, header=%s, blank=%d)",
                  len(rows), self.sheet, source, parsed.encoding, parsed.header_skipped,
                  parsed.blank_rows_skipped)
        imported_count = len(rows)        # _show_sheet() pads this list in place
        self._show_sheet(self.sheet)
        notes = []
        if parsed.encoding != "utf-8-sig":
            notes.append(f"read as {parsed.encoding}")
        if parsed.blank_rows_skipped:
            notes.append(f"{parsed.blank_rows_skipped} blank line(s) skipped")
        suffix = f"\n\n({'; '.join(notes)})" if notes else ""
        QMessageBox.information(self, "Import complete",
                                f"Loaded {imported_count:,} rows into {self.sheet}.{suffix}")

    def check(self):
        self._checking = True
        try:
            rows = self._rows()
            issues = validate_census(rows, self.state.scheme.calc_date,
                                     valid_codes=set(self.state.categories.codes()))
            mapping = {}
            for i in issues:
                if i.index < 0:
                    continue
                try:
                    c = self.model.col_of(i.field)
                except StopIteration:
                    continue
                mapping[(i.index, c)] = (i.message, i.severity)
            self.model.set_invalid(mapping)
            self.model.set_suggestions(suggest_fixes(rows, self.state.scheme.calc_date))
            self.model.refresh_all()

            errs = sum(1 for i in issues if i.severity == "error")
            warns = sum(1 for i in issues if i.severity == "warn")
            members = sum(1 for m in rows if not m.is_blank())
            self.summary.setText(f"{self.sheet}: checked {members:,} members — {errs} to investigate, "
                                 f"{warns} to review. See the Comment column for details.")
            self.summary.setStyleSheet(f"background:{WARN_BG}; color:{WARN_FG}; border-radius:8px;"
                                       if (errs or warns) else "")
            self.summary.setVisible(True)
            self.status.setText("Verified" if errs == 0 else f"{errs} to fix")
            self.status.setProperty("state", "ok" if errs == 0 else "bad")
            self.status.style().unpolish(self.status); self.status.style().polish(self.status)
        finally:
            self._checking = False
        self._apply_attention_filter()   # hide rows that are now resolved (e.g. set to Allow)
# built-by: genderstrict
# built-by: statusstrict
# built-by: issuenav
