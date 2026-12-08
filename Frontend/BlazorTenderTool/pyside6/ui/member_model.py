"""Virtualised model for a member-data sheet. The column set is per-sheet — the master and
each per-product sheet (GLA/FC/GIP/TIP/SP) have their OWN columns (from the Tender Summary
tool), so the model is told which columns to show via set_columns(). Backed by a plain list
so a QTableView renders only what's visible; paste rebuilds once (no per-cell signals)."""
from PySide6.QtCore import Qt, QAbstractTableModel, QModelIndex

from core.coerce import as_num, parse_date
from rules.member_data import MemberRow, columns_for, MASTER_SHEET
from rules import category_master_data as CMD
from ui.style import INVALID_TINT, WARN_TINT, INVALID_FG, WARN_FG_C, SUGGEST_TINT, SUGGEST_FG

# The two "judgement" columns rendered as a dropdown; the validator sets Investigate, the
# analyst may override to Allow (sticky across re-checks).
FLAG_KINDS = {"flag"}
FLAG_CHOICES = ["", *CMD.options("MEMBER_JUDGEMENT")]
_READONLY_KINDS = {"ro", "calc"}
_DATE_KINDS = {"date"}


from core.member_lineage import (
    CHANGE_SOURCE_CLIPBOARD_PASTE,
    CHANGE_SOURCE_MANUAL_EDIT,
    CHANGE_SOURCE_SUGGESTED_FIX,
    DECISION_ACCEPTED,
    DECISION_CELL_CLEARED,
    DECISION_MANUAL_CHANGE,
    ROW_ORIGIN_CLIPBOARD_PASTE,
    ROW_ORIGIN_MANUAL_ENTRY,
    OPERATION_ROW_ADDED,
    append_change_event,
    append_structural_event,
    append_suggestion_decision_event,
    ensure_member_identity,
)


def _set_raw(m, attr, kind, text):
    if attr is None:
        return
    if kind == "num":
        setattr(m, attr, as_num(text, as_int=False))
    elif kind == "int":
        setattr(m, attr, as_num(text, as_int=True))
    elif kind in _DATE_KINDS:
        d = parse_date(text)
        setattr(m, attr, d.strftime("%d/%m/%Y") if d else (text or ""))
    else:
        setattr(m, attr, text)


class MemberModel(QAbstractTableModel):
    def __init__(self):
        super().__init__()
        self.rows = []
        self.read_only = False
        self.columns = columns_for(MASTER_SHEET)   # (attr, header, kind) per column
        self._invalid = {}
        self._suggestions = {}   # {(row, attr): Suggestion} from rules.member_data.suggest_fixes()

        # Stage 4 lineage context. MembersPage binds these to the active quote
        # and currently displayed member sheet.
        self._lineage_quote = None
        self._lineage_sheet = ""

        # One-shot context consumed by the next successful setData() call.
        # Used so accepted suggestions are not misclassified as manual edits.
        self._next_change_context = None

    # -- columns --
    def set_columns(self, columns):
        self.beginResetModel()
        self.columns = list(columns)
        self._invalid = {}
        self.endResetModel()

    def col_of(self, attr):
        return next(i for i, (a, _, _) in enumerate(self.columns) if a == attr)

    def kind(self, col):
        return self.columns[col][2]

    def flag_columns(self):
        return [i for i, (_, _, k) in enumerate(self.columns) if k in FLAG_KINDS]

    def _is_readonly(self, col):
        return self.columns[col][2] in _READONLY_KINDS

    # -- data --
    def set_lineage_context(self, quote, sheet_name):
        """
        Bind sparse event capture to one quote and member sheet.

        The model remains usable without lineage context for isolated tests and
        non-application uses.
        """
        self._lineage_quote = quote
        self._lineage_sheet = str(sheet_name or "")

    def set_next_change_context(self, **context):
        """
        Supply one-shot lineage context for the next setData() mutation.

        The context is consumed once and then cleared, preventing later manual
        edits from inheriting suggestion provenance.
        """
        self._next_change_context = dict(context)

    def clear_next_change_context(self):
        self._next_change_context = None

    def set_source(self, rows, read_only=False):
        self.beginResetModel()
        self.rows = rows
        self.read_only = read_only
        self._invalid = {}
        self._suggestions = {}
        self.endResetModel()

    def rowCount(self, parent=QModelIndex()):
        return len(self.rows)

    def columnCount(self, parent=QModelIndex()):
        return len(self.columns)

    def _display(self, m, col):
        attr, header, kind = self.columns[col]
        if kind == "calc":                     # calculated cover: render from row.computed
            v = m.computed.get(header)
            return "" if v is None else f"{v:,.2f}"
        if attr is None:
            return ""
        v = getattr(m, attr, None)
        if kind == "num":
            return "" if v is None else f"{v:g}"
        if kind == "int":
            return "" if v is None else str(v)
        return "" if v in (None, "") else str(v)

    def data(self, index, role=Qt.DisplayRole):
        if not index.isValid():
            return None
        m = self.rows[index.row()]
        if role in (Qt.DisplayRole, Qt.EditRole):
            return self._display(m, index.column())
        if role == Qt.BackgroundRole:
            v = self._invalid.get((index.row(), index.column()))
            if v:
                return INVALID_TINT if v[1] == "error" else WARN_TINT
            attr = self._attr_of(index.column())
            if attr is not None and (index.row(), attr) in self._suggestions:
                return SUGGEST_TINT
        if role == Qt.ForegroundRole:
            v = self._invalid.get((index.row(), index.column()))
            if v:
                return INVALID_FG if v[1] == "error" else WARN_FG_C   # readable on the tint
            attr = self._attr_of(index.column())
            if attr is not None and (index.row(), attr) in self._suggestions:
                return SUGGEST_FG
        if role == Qt.ToolTipRole:
            v = self._invalid.get((index.row(), index.column()))
            attr = self._attr_of(index.column())
            s = self._suggestions.get((index.row(), attr)) if attr is not None else None
            if v and s:   # an error cell that ALSO has a verified fix: show both
                return f"{v[0]}\nSuggested fix: '{s.proposed}' ({s.reason}). Use 'Apply suggested fixes…' to accept."
            if v:
                return v[0]
            if s:
                return f"Suggested: '{s.proposed}' ({s.reason}). Use 'Apply suggested fixes…' to accept."
            return None
        return None

    def setData(self, index, value, role=Qt.EditRole):
        if role != Qt.EditRole or not index.isValid() or self.read_only:
            return False
        if self._is_readonly(index.column()):
            return False

        attr, _, kind = self.columns[index.column()]
        row = self.rows[index.row()]

        previous = getattr(row, attr, None) if attr is not None else None
        had_identity = bool(
            str(getattr(row, "member_row_id", "") or "").strip()
        )

        _set_raw(
            row,
            attr,
            kind,
            "" if value is None else str(value),
        )

        ensure_member_identity(
            row,
            row_origin=ROW_ORIGIN_MANUAL_ENTRY,
        )

        final = getattr(row, attr, None) if attr is not None else None

        if (
            not had_identity
            and row.member_row_id
            and self._lineage_quote is not None
            and self._lineage_sheet
        ):
            append_structural_event(
                self._lineage_quote,
                operation=OPERATION_ROW_ADDED,
                sheet_name=self._lineage_sheet,
                member_row_id=row.member_row_id,
                row_origin=row.row_origin,
            )

        context = self._next_change_context
        self._next_change_context = None

        if (
            self._lineage_quote is not None
            and self._lineage_sheet
            and row.member_row_id
            and attr is not None
        ):
            if (
                isinstance(context, dict)
                and context.get("decision") == DECISION_ACCEPTED
            ):
                append_suggestion_decision_event(
                    self._lineage_quote,
                    sheet_name=self._lineage_sheet,
                    member_row_id=row.member_row_id,
                    field_name=attr,
                    current_value=previous,
                    suggested_value=context.get(
                        "suggested_value"
                    ),
                    final_value=final,
                    decision=DECISION_ACCEPTED,
                    suggestion_source=context.get(
                        "suggestion_source"
                    ),
                    rule_version=context.get(
                        "rule_version"
                    ),
                    reason=context.get("reason"),
                    model_version=context.get(
                        "model_version"
                    ),
                    confidence=context.get(
                        "confidence"
                    ),
                )
            else:
                decision = (
                    DECISION_CELL_CLEARED
                    if final in ("", None)
                    and previous not in ("", None)
                    else DECISION_MANUAL_CHANGE
                )

                append_change_event(
                    self._lineage_quote,
                    sheet_name=self._lineage_sheet,
                    member_row_id=row.member_row_id,
                    field_name=attr,
                    previous_value=previous,
                    final_value=final,
                    decision=decision,
                    change_source=CHANGE_SOURCE_MANUAL_EDIT,
                )

        self.dataChanged.emit(
            index,
            index,
            [Qt.DisplayRole],
        )

        return True

    def flags(self, index):
        base = Qt.ItemIsEnabled | Qt.ItemIsSelectable
        if self.read_only or self._is_readonly(index.column()):
            return base
        return base | Qt.ItemIsEditable

    def headerData(self, section, orientation, role=Qt.DisplayRole):
        if role != Qt.DisplayRole:
            return None
        if orientation == Qt.Horizontal:
            return self.columns[section][1]
        return str(section + 1)

    def paste(self, top, left, text):
        """Fill from a clipboard block. Rebuilds the model ONCE (no per-cell signals)."""
        if self.read_only:
            return
        lines = text.replace("\r\n", "\n").replace("\r", "\n").split("\n")
        if lines and lines[-1] == "":
            lines = lines[:-1]
        if not lines:
            return
        need = top + len(lines)
        self.beginResetModel()
        if need > len(self.rows):
            self.rows.extend(MemberRow() for _ in range(need - len(self.rows)))
        for dr, line in enumerate(lines):
            m = self.rows[top + dr]

            had_identity = bool(
                str(getattr(m, "member_row_id", "") or "").strip()
            )

            cell_changes = []

            for dc, val in enumerate(line.split("\t")):
                c = left + dc

                if c >= len(self.columns):
                    break

                if not self._is_readonly(c):
                    attr, _, kind = self.columns[c]

                    if attr is None:
                        continue

                    previous = getattr(m, attr, None)

                    _set_raw(m, attr, kind, val)

                    final = getattr(m, attr, None)

                    if previous != final:
                        cell_changes.append(
                            (attr, previous, final)
                        )

            ensure_member_identity(
                m,
                row_origin=ROW_ORIGIN_CLIPBOARD_PASTE,
            )

            if (
                not had_identity
                and m.member_row_id
                and self._lineage_quote is not None
                and self._lineage_sheet
            ):
                append_structural_event(
                    self._lineage_quote,
                    operation=OPERATION_ROW_ADDED,
                    sheet_name=self._lineage_sheet,
                    member_row_id=m.member_row_id,
                    row_origin=m.row_origin,
                )

            if (
                self._lineage_quote is not None
                and self._lineage_sheet
                and m.member_row_id
            ):
                for attr, previous, final in cell_changes:
                    decision = (
                        DECISION_CELL_CLEARED
                        if final in ("", None)
                        and previous not in ("", None)
                        else DECISION_MANUAL_CHANGE
                    )

                    append_change_event(
                        self._lineage_quote,
                        sheet_name=self._lineage_sheet,
                        member_row_id=m.member_row_id,
                        field_name=attr,
                        previous_value=previous,
                        final_value=final,
                        decision=decision,
                        change_source=CHANGE_SOURCE_CLIPBOARD_PASTE,
                    )

        self.endResetModel()

    def block_text(self, top, left, bottom, right):
        return "\n".join("\t".join(self._display(self.rows[r], c)
                                   for c in range(left, right + 1)) for r in range(top, bottom + 1))

    def refresh_all(self):
        if self.rowCount() and self.columnCount():
            self.dataChanged.emit(self.index(0, 0), self.index(self.rowCount() - 1, self.columnCount() - 1),
                                  [Qt.DisplayRole, Qt.BackgroundRole, Qt.ForegroundRole, Qt.ToolTipRole])

    def set_invalid(self, mapping):
        self._invalid = mapping
        self.refresh_all()

    def set_suggestions(self, mapping):
        self._suggestions = dict(mapping)
        self.refresh_all()

    def _attr_of(self, col):
        return self.columns[col][0]

    def suggestion_at(self, row, col):
        """The Suggestion for this cell, or None -- used by MemberCellDelegate to draw the
        blue corner marker regardless of the cell's error/warn tint."""
        attr = self._attr_of(col)
        return self._suggestions.get((row, attr)) if attr is not None else None
