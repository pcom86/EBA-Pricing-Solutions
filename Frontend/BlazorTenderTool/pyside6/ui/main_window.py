"""The application shell: navy top bar, quote switcher with JSON import, a sidebar
(Summary, Scheme, Setup, Members, then in-scope products), and the page stack. Summary is
the in-app dashboard generated from a tender JSON; its allocation matrix and the Setup
grid edit the same data and are kept in sync. Live validation stays off the census
keystroke path."""
import logging
import os
import re
from datetime import date

from PySide6.QtCore import Qt, QTimer
from PySide6.QtGui import QColor, QFont, QCloseEvent
from PySide6.QtWidgets import (
    QMainWindow, QWidget, QVBoxLayout, QHBoxLayout, QLabel, QPushButton, QFrame,
    QListWidget, QListWidgetItem, QStackedWidget, QButtonGroup, QMessageBox, QFileDialog, QInputDialog,
)

import products
from core.app_state import SchemeState
from rules.validation import validate_quote
from dataio.importer import import_tender_json, apply_to_state, SAMPLE_JSON, apply_scheme_and_quotes, suggested_quote_matrix, apply_quote_assignments, import_from_tiles
from dataio.ctr_export import export_ctr
from dataio.state_persistence import save_state_json, load_state_json, save_state_bytes, load_state_file
from dataio import autosave
from ui.style import TEXT_MUTED
from ui.dashboard_page import DashboardPage
from ui.scheme_page import SchemePage
from ui.setup_page import SetupPage
from ui.members_page import MembersPage
from ui.benefit_page import BenefitPage
from ui.quote_port_dialog import QuotePortDialog
from ui.allocate_dialog import AllocateDialog
from pathlib import Path
from ui import file_dialogs

_log = logging.getLogger(__name__)


class MainWindow(QMainWindow):
    def __init__(self):
        super().__init__()
        self.setWindowTitle("Tender Summary Tool")
        self.resize(1200, 800)
        self.state = SchemeState()
        self._validating = False
        self._syncing = False
        self._suspend = False   # true while importing, to keep change-handlers quiet

        root = QWidget(); rl = QVBoxLayout(root); rl.setContentsMargins(0, 0, 0, 0); rl.setSpacing(0)
        rl.addWidget(self._build_topbar())
        rl.addWidget(self._build_quotebar())

        body = QWidget(); bl = QHBoxLayout(body); bl.setContentsMargins(0, 0, 0, 0); bl.setSpacing(0)
        self.nav = QListWidget(); self.nav.setObjectName("nav"); self.nav.setFixedWidth(200)
        self.nav.currentRowChanged.connect(self._nav_changed)

        self.stack = QStackedWidget()
        self.dashboard = DashboardPage(self.state)
        self.scheme_page = SchemePage()
        self.setup_page = SetupPage(self.state)
        self.members_page = MembersPage(self.state)
        self.stack_index = {}
        for key, page in [("summary", self.dashboard), ("scheme", self.scheme_page),
                          ("setup", self.setup_page), ("members", self.members_page)]:
            self.stack_index[key] = self.stack.addWidget(page)

        self.benefit_pages = {}
        self.benefit_index = {}
        for p in products.PRODUCTS:
            page = BenefitPage(p, self.state)
            self.benefit_pages[p.code] = page
            self.benefit_index[p.code] = self.stack.addWidget(page)
            page.changed.connect(lambda *a: self.validate())   # grid edits or detail-page edits
        # stack index -> product code, so navigating to a product page can refresh just it
        self._stack_to_benefit = {idx: code for code, idx in self.benefit_index.items()}

        bl.addWidget(self.nav); bl.addWidget(self.stack, 1)
        rl.addWidget(body, 1)
        self.setCentralWidget(root)

        self.scheme_page.changed.connect(self._scheme_changed)
        self.setup_page.changed.connect(self._on_setup_changed)
        self.dashboard.reallocate.connect(self._go_reallocate)

        self._init_scheme()
        self._rebind_quote()
        self._rebuild_quote_tabs()
        self._rebuild_nav()
        self.nav.setCurrentRow(0)
        self.validate()

        # 2026-10-01 FIX: crash-safe autosave. Every page's `changed` signal already bubbles
        # up to this window (wired above, one per product page, plus scheme/setup/members
        # below) - reuse that same plumbing to also (re)start a short debounce timer rather
        # than writing to disk on every keystroke. AUTOSAVE_DEBOUNCE_MS of no further edits
        # elapsing is what actually triggers a write; a burst of rapid edits coalesces into
        # one autosave once things go quiet, not one per edit.
        self._autosave_timer = QTimer(self)
        self._autosave_timer.setSingleShot(True)
        self._autosave_timer.timeout.connect(self._write_autosave_now)
        self.scheme_page.changed.connect(self._queue_autosave)
        self.setup_page.changed.connect(self._queue_autosave)
        # 2026-10-01 FIX: MembersPage has no `changed` Signal of its own (unlike every
        # other page) - it only exposes its internal table model. Hook the model's own
        # dataChanged/modelReset directly instead (modelReset also catches bulk pastes,
        # which per _on_data_changed()'s own docstring do NOT emit dataChanged).
        self.members_page.model.dataChanged.connect(self._queue_autosave)
        self.members_page.model.modelReset.connect(self._queue_autosave)
        for page in self.benefit_pages.values():
            page.changed.connect(self._queue_autosave)

        self._offer_crash_recovery_if_any()

    # -- chrome --
    def _build_topbar(self):
        bar = QFrame(); bar.setObjectName("topbar")
        h = QHBoxLayout(bar); h.setContentsMargins(18, 12, 18, 12); h.setSpacing(10)
        name = QLabel("Tender tool"); name.setObjectName("appName")
        self.scheme_label = QLabel(""); self.scheme_label.setObjectName("schemeName")
        self.top_status = QLabel(""); self.top_status.setObjectName("pill"); self.top_status.setProperty("state", "idle")
        # 2026-10-01 FIX: explicit JSON save/open, independent of CTR export and separate
        # from the automatic debounced autosave - lets a doer deliberately checkpoint or
        # hand off a work-in-progress scheme without needing it to validate cleanly first
        # (unlike .ctr export, which assumes a finished, pricing-ready quote).
        save_progress = QPushButton("Save Progress"); save_progress.clicked.connect(self._save_progress)
        open_progress = QPushButton("Open Progress"); open_progress.clicked.connect(self._open_progress)
        btn = QPushButton("Validate"); btn.setObjectName("primary"); btn.clicked.connect(self.validate)
        h.addWidget(name); h.addWidget(self.scheme_label); h.addStretch(1)
        h.addWidget(self.top_status); h.addWidget(save_progress); h.addWidget(open_progress); h.addWidget(btn)
        return bar

    def _build_quotebar(self):
        bar = QFrame(); bar.setObjectName("quotebar")
        self.qbar = QHBoxLayout(bar); self.qbar.setContentsMargins(14, 8, 14, 8); self.qbar.setSpacing(8)
        imp = QPushButton("Import JSON"); imp.setObjectName("primary"); imp.clicked.connect(self._import_json)
        sample = QPushButton("Load sample"); sample.clicked.connect(self._load_sample)
        save_ctr = QPushButton("Save CTR"); save_ctr.clicked.connect(self._save_ctr)
        self.qbar.addWidget(imp); self.qbar.addWidget(sample); self.qbar.addWidget(save_ctr)
        sep = QFrame(); sep.setFrameShape(QFrame.VLine); sep.setStyleSheet("color:#E4E8E9;"); self.qbar.addWidget(sep)
        self._tabs_holder = QHBoxLayout(); self._tabs_holder.setSpacing(8)
        self.qgroup = QButtonGroup(self); self.qgroup.setExclusive(True)
        self.qbar.addLayout(self._tabs_holder); self.qbar.addStretch(1)
        rename = QPushButton("Rename"); rename.clicked.connect(self._rename_quote)
        delete = QPushButton("Delete"); delete.clicked.connect(self._delete_quote)
        add = QPushButton("New quote"); add.clicked.connect(self._new_quote)
        self.qbar.addWidget(rename); self.qbar.addWidget(delete); self.qbar.addWidget(add)
        return bar

    def _rebuild_quote_tabs(self):
        for b in list(self.qgroup.buttons()):
            self.qgroup.removeButton(b); b.setParent(None); b.deleteLater()
        while self._tabs_holder.count():
            it = self._tabs_holder.takeAt(0)
            if it.widget():
                it.widget().setParent(None)
        for i, q in enumerate(self.state.quotes):
            b = QPushButton(q.name); b.setObjectName("qtab"); b.setCheckable(True)
            b.setChecked(i == self.state.active)
            b.clicked.connect(lambda _=False, idx=i: self._switch_quote(idx))
            self.qgroup.addButton(b, i); self._tabs_holder.addWidget(b)

    # -- sidebar --
    def _rebuild_nav(self):
        keep = self.nav.currentItem().data(Qt.UserRole) if self.nav.currentItem() else self.stack_index["summary"]
        self.nav.blockSignals(True)
        self.nav.clear()
        self._add_header("SCHEME")
        self._add_item("Summary", self.stack_index["summary"])
        self._add_item("Scheme", self.stack_index["scheme"])
        self._add_item("Setup", self.stack_index["setup"])
        self._add_item("Members", self.stack_index["members"])
        self._add_header("PRODUCTS")
        selected = self.state.active_quote().selection.selected()
        if not selected:
            it = QListWidgetItem("  (tick products on Setup)")
            it.setFlags(Qt.NoItemFlags); it.setForeground(QColor(TEXT_MUTED)); it.setData(Qt.UserRole, -1)
            f = QFont(); f.setItalic(True); f.setPointSize(9); it.setFont(f)
            self.nav.addItem(it)
        for p in selected:
            self._add_item(p.name, self.benefit_index[p.code])
        self.nav.blockSignals(False)
        self._select_stack(keep)

    def _add_header(self, text):
        it = QListWidgetItem(text); it.setFlags(Qt.NoItemFlags)
        it.setForeground(QColor(TEXT_MUTED)); it.setData(Qt.UserRole, -1)
        f = QFont(); f.setPointSize(8); f.setBold(True); f.setLetterSpacing(QFont.PercentageSpacing, 108); it.setFont(f)
        self.nav.addItem(it)

    def _add_item(self, text, stack_idx):
        it = QListWidgetItem(text); it.setData(Qt.UserRole, stack_idx); self.nav.addItem(it)

    def _select_stack(self, stack_idx):
        for r in range(self.nav.count()):
            if self.nav.item(r).data(Qt.UserRole) == stack_idx:
                self.nav.setCurrentRow(r); return
        for r in range(self.nav.count()):
            if self.nav.item(r).data(Qt.UserRole) == self.stack_index["summary"]:
                self.nav.setCurrentRow(r); return

    def _nav_changed(self, row):
        if row < 0:
            return
        idx = self.nav.item(row).data(Qt.UserRole)
        if idx is None or idx < 0:
            return
        self.stack.setCurrentIndex(idx)      # always switch the visible page (no widget deletion)
        # During a quote switch _rebind_quote() has already refreshed EVERY page. Refreshing the
        # landed-on page again here — from inside the nav's own selection signal — was deleting
        # that page's widgets mid-signal and hard-crashing (access violation). So only do the
        # refresh-on-show for real, manual navigation.
        if self._suspend or self._syncing:
            return
        if idx == self.stack_index["summary"]:
            self.dashboard.refresh()
        elif idx == self.stack_index["members"]:
            self.members_page.refresh_legend()
        elif idx in self._stack_to_benefit:
            self.benefit_pages[self._stack_to_benefit[idx]].refresh()
        # NOTE: the Setup page is intentionally NOT refreshed here. It is already refreshed on
        # every quote switch / re-allocate / import (via _rebind_quote). Refreshing it from this
        # nav signal caused its variant cell-widgets to be deleted while Qt was still inside the
        # nav's selection-change signal — a hard crash on "switch quote while on Setup".

    # -- quote lifecycle --
    def _rebind_quote(self):
        self.scheme_page.load(self.state.active_quote().scheme)   # this quote's own scheme sheet
        self.scheme_label.setText(self.state.active_quote().scheme.scheme_name or "")
        self.dashboard.refresh()
        self.setup_page.refresh()
        self.members_page.reload()
        for page in self.benefit_pages.values():
            page.refresh()

    def _switch_quote(self, i):
        # Switching quotes rebuilds several models at once; suspend change-handlers for the
        # whole rebind so none of them re-enter (scheme load -> validate -> page rebuilds was
        # the crash), then validate once at the end.
        self.state.set_active(i)
        self._suspend = True
        try:
            self._rebind_quote()
            self._rebuild_nav()
        finally:
            self._suspend = False
        self.validate()

    def _new_quote(self):
        if not self.state.can_add_quote():
            QMessageBox.information(self, "New quote",
                                   f"You already have the maximum of {len(self.state.quotes)} quotes.")
            return
        dlg = QuotePortDialog(self.state.quotes, self)
        if dlg.exec():
            ben_from, mem_from = dlg.result_sources()
            self.state.add_quote_ported(ben_from, mem_from)
            self._suspend = True
            try:
                self._rebind_quote(); self._rebuild_quote_tabs(); self._rebuild_nav()
            finally:
                self._suspend = False
            self.validate()

    def _rename_quote(self):
        q = self.state.active_quote()
        name, ok = QInputDialog.getText(self, "Rename quote", "Quote name:", text=q.name)
        if ok and name.strip():
            q.name = name.strip()
            self._rebuild_quote_tabs()

    def _delete_quote(self):
        if len(self.state.quotes) <= 1:
            QMessageBox.information(self, "Delete quote", "You can't delete the only quote.")
            return
        q = self.state.active_quote()
        if QMessageBox.question(self, "Delete quote", f"Delete '{q.name}'? This can't be undone.") \
                != QMessageBox.Yes:
            return
        self.state.remove_quote(self.state.active)
        self._suspend = True
        try:
            self._rebind_quote(); self._rebuild_quote_tabs(); self._rebuild_nav()
        finally:
            self._suspend = False
        self.validate()

    # -- JSON import --
    @staticmethod
    def _slug(text):
        """File-name-safe version of a scheme/quote name."""
        return re.sub(r"[^A-Za-z0-9]+", "_", (text or "scheme")).strip("_") or "scheme"

    @staticmethod
    def _describe_save_error(exc):
        """User-facing explanation of a failed save/export."""
        if isinstance(exc, PermissionError):
            return ("The file is open in another program (for example Excel) or the folder is "
                    f"read-only. Close it and try again.\n\n({exc})")
        return f"{type(exc).__name__}: {exc}"

    def _export_ctr_atomic(self, quote, target):
        """Publish a complete CTR without replacing an existing file."""
        target = Path(target)
        temp_suffix = 1
        while True:
            temp_number = "" if temp_suffix == 1 else f"_{temp_suffix}"
            tmp = target.with_name(f".{target.stem}.{os.getpid()}{temp_number}.partial.ctr")
            try:
                with tmp.open("xb"):
                    pass
                break
            except FileExistsError:
                temp_suffix += 1
        try:
            export_ctr(self.state, quote, str(tmp))
            suffix = 1
            while True:
                candidate = target if suffix == 1 else target.with_name(
                    f"{target.stem}_{suffix}{target.suffix}")
                try:
                    try:
                        os.link(tmp, candidate)
                    except (NotImplementedError, OSError) as exc:
                        if isinstance(exc, FileExistsError) or os.name != "nt":
                            raise
                        # Windows rename atomically fails if the destination already exists.
                        os.rename(tmp, candidate)
                        tmp = None
                except FileExistsError:
                    suffix += 1
                    continue
                return candidate
        finally:
            if tmp is not None and tmp.exists():
                try:
                    tmp.unlink()
                except OSError as exc:
                    _log.warning("Could not remove partial CTR %s: %s", tmp, exc)

    def _save_ctr(self):
        try:
            import openpyxl  # noqa: F401
        except ImportError:
            QMessageBox.warning(self, "Save CTR",
                                "Writing .ctr files needs the openpyxl package.\n\n"
                                "Install it with:\n    python -m pip install openpyxl")
            return

        base = self._slug(self.state.scheme.scheme_name)
        if len(self.state.quotes) > 1:
            resp = QMessageBox.question(
                self, "Save CTR",
                f"Save all {len(self.state.quotes)} quotes as separate .ctr files?\n\n"
                "Yes — choose a folder and write one per quote.\nNo — save only the current quote.",
                QMessageBox.Yes | QMessageBox.No | QMessageBox.Cancel)
            if resp == QMessageBox.Cancel:
                return
            if resp == QMessageBox.Yes:
                folder = QFileDialog.getExistingDirectory(
                    self, "Choose a folder for the .ctr files", str(file_dialogs.start_dir()))
                if not folder or not file_dialogs.confirm_safe_location(self, Path(folder)):
                    return
                file_dialogs.remember(Path(folder))
                written = []
                for q in self.state.quotes:
                    target = Path(folder) / f"{base}_{self._slug(q.name)}.ctr"
                    try:
                        target = self._export_ctr_atomic(q, target)
                    except Exception as e:  # exporter boundary: report per quote, keep the app alive
                        _log.exception("CTR export failed for quote %r -> %s", q.name, target)
                        done = ("\n\nAlready written:\n  " + "\n  ".join(written)) if written else ""
                        QMessageBox.critical(self, "Save CTR failed",
                                             f"{q.name}: {self._describe_save_error(e)}{done}")
                        return
                    written.append(target.name)
                _log.info("Wrote %d CTR file(s) to %s", len(written), folder)
                QMessageBox.information(self, "Saved", "Wrote:\n  " + "\n  ".join(written))
                return

        q = self.state.active_quote()
        path, _ = QFileDialog.getSaveFileName(
            self, "Save CTR", str(file_dialogs.start_dir() / f"{base}_{self._slug(q.name)}.ctr"),
            "CTR file (*.ctr)")
        if not path:
            return
        target = Path(path)
        if target.suffix.lower() != ".ctr":
            target = target.with_name(target.name + ".ctr")
        if not file_dialogs.confirm_safe_location(self, target.parent):
            return
        file_dialogs.remember(target.parent)
        try:
            target = self._export_ctr_atomic(q, target)
        except Exception as e:  # exporter boundary
            _log.exception("CTR export failed -> %s", target)
            QMessageBox.critical(self, "Save CTR failed", self._describe_save_error(e))
            return
        _log.info("Wrote CTR %s", target)
        QMessageBox.information(self, "Saved", f"Saved {target.name}.")

    def _save_progress(self):
        base = self._slug(self.state.scheme.scheme_name)
        path, _ = QFileDialog.getSaveFileName(
            self, "Save Progress", str(file_dialogs.start_dir() / f"{base}_progress.ttsave"),
            "Tender Tool save (*.ttsave)")
        if not path:
            return
        target = Path(path)
        if target.suffix.lower() == ".json":
            target = target.with_suffix("")
        if target.suffix.lower() != ".ttsave":
            target = target.with_name(target.name + ".ttsave")
        if not file_dialogs.confirm_safe_location(self, target.parent):
            return
        file_dialogs.remember(target.parent)
        try:
            data = save_state_bytes(self.state)
            autosave.atomic_write_bytes(target, data)
        except Exception as e:  # serialiser + file system boundary
            _log.exception("Save Progress failed -> %s", target)
            QMessageBox.critical(self, "Save Progress failed", self._describe_save_error(e))
            return
        _log.info("Saved progress to %s (%d bytes)", target, len(data))
        QMessageBox.information(self, "Saved", f"Saved {target.name}.")

    def _open_progress(self):
        path, _ = QFileDialog.getOpenFileName(
            self, "Open Progress", str(file_dialogs.start_dir()),
            "Tender Tool save (*.ttsave *.json);;All files (*)")
        if not path:
            return
        source = Path(path)
        file_dialogs.remember(source.parent)
        try:
            loaded = load_state_file(source)
            self._adopt_loaded_state(loaded)
        except (OSError, ValueError) as e:
            _log.warning("Open Progress failed for %s: %s", source, e)
            QMessageBox.critical(self, "Open Progress failed", str(e))
            return
        except Exception as e:  # loader boundary: unexpected errors are logged with traceback
            _log.exception("Open Progress failed for %s", source)
            QMessageBox.critical(self, "Open Progress failed", f"{type(e).__name__}: {e}")
            return
        _log.info("Opened progress file %s", source)
        self._rebind_quote()
        self._rebuild_quote_tabs()
        self._rebuild_nav()
        self.validate()

    def _import_json(self):
        path, _ = QFileDialog.getOpenFileName(
            self, "Import tender JSON", str(file_dialogs.start_dir()), "JSON (*.json *.txt)")
        if not path:
            return
        source = Path(path)
        file_dialogs.remember(source.parent)
        try:
            text = source.read_bytes().decode("utf-8-sig")     # tolerate a UTF-8 BOM
        except OSError as e:
            QMessageBox.critical(self, "Import failed", f"Could not read {source.name}: {e}")
            return
        except UnicodeDecodeError as e:
            QMessageBox.critical(
                self, "Import failed",
                f"{source.name} is not UTF-8 text ({e.reason} at byte {e.start}).\n\n"
                "Re-save it as UTF-8 and try again.")
            return
        try:
            self._apply_json(text)
        except ValueError as e:
            _log.warning("Tender JSON import failed for %s: %s", source, e)
            QMessageBox.critical(self, "Import failed", str(e))

    def _offer_crash_recovery_if_any(self):
        """On startup, offer to recover the most recent autosave left behind by a session that
        did not exit cleanly. Leftover files are ARCHIVED (autosave\\archive), never deleted:
        only the newest is offered, so deleting the others used to lose any older, different
        piece of work. A recovered state is autosaved under this session before its source
        file is archived."""
        from datetime import datetime as _dt
        candidates = autosave.list_recoverable_autosaves()
        if not candidates:
            return
        latest = candidates[0]
        try:
            when = _dt.fromtimestamp(latest.stat().st_mtime).strftime("%Y-%m-%d %H:%M")
        except OSError:
            when = "an earlier session"
        older = len(candidates) - 1
        extra = (f"\n\n{older} older unsaved session(s) will be kept in:\n{autosave.archive_dir()}"
                 if older else "")
        resp = QMessageBox.question(
            self, "Recover unsaved work?",
            "It looks like the app did not close normally last time.\n\n"
            f"An autosave from {when} was found.\n"
            f"Would you like to recover it?{extra}",
            QMessageBox.Yes | QMessageBox.No)
        if resp == QMessageBox.Yes:
            try:
                loaded = autosave.load_autosave(latest)
                self._adopt_loaded_state(loaded)
                self._rebind_quote()
                self._rebuild_quote_tabs()
                self._rebuild_nav()
                self.validate()
            except Exception as e:  # recovery boundary: keep the file, report, carry on
                _log.exception("Recovery from %s failed", latest)
                QMessageBox.critical(self, "Recovery failed",
                                     f"Could not load the autosave: {type(e).__name__}: {e}\n\n"
                                     "The recovery file was kept unchanged.")
                return
            _log.info("Recovered session state from %s", latest)
            self._write_autosave_now()   # protect the recovered work under THIS session first
        for c in candidates:
            autosave.archive_autosave(c)

    def _load_sample(self):
        self._apply_json(SAMPLE_JSON)


    # ---- crash-safe autosave (dataio/autosave.py) ----
    def _queue_autosave(self, *args):
        """Called from every page's `changed` signal. (Re)starts a short debounce timer
        rather than writing to disk on every keystroke - a burst of rapid edits coalesces
        into one autosave once editing pauses, not one write per edit."""
        if self._suspend:
            return   # quiet during JSON import, same guard _scheme_changed etc. already use
        AUTOSAVE_DEBOUNCE_MS = 8000
        self._autosave_timer.start(AUTOSAVE_DEBOUNCE_MS)

    def _write_autosave_now(self):
        """Debounced autosave tick. Never raises into the Qt timer: a failure is logged and
        stays visible in the status bar until an autosave succeeds again; the next debounce
        cycle retries automatically."""
        try:
            autosave.write_autosave(self.state)
        except autosave.AutosaveError as exc:
            failures = getattr(self, "_autosave_failures", 0) + 1
            self._autosave_failures = failures
            _log.error("Autosave failed (consecutive failures: %d)", failures, exc_info=exc)
            self.statusBar().showMessage(
                f"Autosave FAILED - recent changes are not protected; use Save Progress. ({exc})", 0)
            return
        failures = getattr(self, "_autosave_failures", 0)
        if failures:
            _log.info("Autosave recovered after %d failed attempt(s)", failures)
            self._autosave_failures = 0
            self.statusBar().showMessage("Autosave restored.", 5000)


    # ---- explicit JSON save/open ("Save Progress" / "Open Progress") ----


    def _adopt_loaded_state(self, loaded) -> None:
        """2026-10-01 FIX: copy a freshly-loaded SchemeState's contents ONTO the existing
        self.state object, in place - never rebind self.state to the new object directly.
        Every child page (SetupPage, BenefitTableModel, DetailBenefitPage, MembersPage,
        etc.) was constructed once at startup holding its OWN `self.state = state`
        reference; replacing MainWindow.state with a different object leaves every page
        still pointing at the OLD (now-orphaned) state, so ticks/values/census all kept
        showing stale/empty data despite _rebind_quote()/refresh() being called - calling
        refresh() refreshes the page's VIEW, but a page reading its own stale `self.state`
        reference has nothing new to show. dataio/importer.py's apply_to_state() already
        established this exact in-place-mutation convention (state.scheme = imp.scheme,
        never state = imp.scheme) for the same reason - this mirrors it for the
        whole-state JSON load case."""
        self.state.categories = loaded.categories
        self.state.quotes = loaded.quotes
        self.state.active = loaded.active
        self.state.summary = loaded.summary

    # ---- clean exit ----
    def closeEvent(self, event: QCloseEvent) -> None:
        # Always autosave before closing. If that final save fails, the previous recovery
        # file is KEPT and the user decides whether to close anyway (it is then offered for
        # recovery on next launch) or cancel and use Save Progress.
        if not self._persist_on_close():
            resp = QMessageBox.warning(
                self, "Autosave failed",
                "The final autosave could not be written, so the latest changes would be lost "
                "if you close now.\n\nCancel to go back and use Save Progress, or Close to exit "
                "anyway (the previous autosave stays available for recovery).",
                QMessageBox.StandardButton.Cancel | QMessageBox.StandardButton.Close,
                QMessageBox.StandardButton.Cancel)
            if resp != QMessageBox.StandardButton.Close:
                event.ignore()
                return
        super().closeEvent(event)

    def _persist_on_close(self) -> bool:
        """Final local autosave + bounded LAN audit push; clears the local recovery file only
        after a successful local write. Returns False if the local write failed."""
        try:
            lan_ok = autosave.write_final_autosave(self.state, lan_timeout=5.0)
        except autosave.AutosaveError:
            _log.exception("Final autosave on close failed; keeping the previous recovery file")
            return False
        if not lan_ok:
            _log.warning("LAN audit copy not confirmed on close (share slow or unreachable)")
        autosave.clear_autosave()  # local copy only - the LAN audit copy is permanent
        return True

    def _apply_json(self, text):
        try:
            imp = import_tender_json(text)
        except ValueError as e:
            QMessageBox.critical(self, "Import failed", str(e))
            return
        self._suspend = True
        try:
            self.state.scheme = imp.scheme
            apply_scheme_and_quotes(self.state, imp)   # scheme + quotes + summary; NO allocation yet
            self.state.scheme = imp.scheme
            self.scheme_page.load(self.state.scheme)
            self.scheme_label.setText(self.state.scheme.scheme_name or "")
            self._imp = imp                            # kept so Re-allocate can reopen the form
            self._rebind_quote()
            self._rebuild_quote_tabs()
            self._rebuild_nav()
        except Exception as e:
            self._suspend = False
            QMessageBox.critical(self, "Import error", f"{type(e).__name__}: {e}")
            return
        self._suspend = False
        skipped = f"\n\n({len(imp.skipped)} unrecognised product tile(s) skipped)" if imp.skipped else ""
        # Now hand the user the allocation form — they decide where each extracted category goes.
        self._open_allocation(imp, mode="import", post_message=(
            f"Loaded {len(self.state.quotes)} quote(s).{skipped}"))

    def _open_allocation(self, imp, mode, post_message=""):
        """Show 'Assign Categories to Slots' (a per-quote matrix). On Load it rebuilds the
        category spine and sets every quote's allocation from the matrix. Cancelling leaves
        things unchanged. Used for both the post-import assignment and Re-allocate."""
        if not imp or not imp.allocations:
            QMessageBox.information(self, "Allocate categories",
                                   "There are no extracted categories to assign. Import a tender (JSON) first.")
            return
        n_ext, slot_by_quote, variant_by_quote = suggested_quote_matrix(imp, len(self.state.quotes))
        quote_names = [q.name for q in self.state.quotes]
        target = f"{len(self.state.quotes)} quote(s)" if mode == "import" else "this scheme's quotes"

        dlg = AllocateDialog(imp.allocations, imp.category_names, quote_names, n_ext,
                             slot_by_quote, variant_by_quote, target, self)
        if not dlg.exec():
            if post_message:
                QMessageBox.information(self, "Import complete",
                                       post_message + "\n\nNo allocation was applied — use "
                                       "Re-allocate categories on the Summary when you're ready.")
            return
        n_slots, sbq, var = dlg.result_matrix()

        self._suspend = True
        try:
            apply_quote_assignments(self.state, imp, n_slots, sbq, var)
            self._rebind_quote()
            self._rebuild_quote_tabs()
            self._rebuild_nav()
        finally:
            self._suspend = False
        self._select_stack(self.stack_index["summary"])
        self.validate()
        done = post_message + "\n\n" if post_message else ""
        QMessageBox.information(self, "Categories assigned",
                               f"{done}Built {self.state.categories.count} categor"
                               f"{'y' if self.state.categories.count == 1 else 'ies'} and allocated each "
                               "quote from your choices. Add more categories or product coverage on the "
                               "Setup page, or re-map the tender again from the Summary.")

    # -- change handlers (Setup and Summary edit the same allocation) --
    def _scheme_changed(self):
        if self._suspend:
            return
        self.state.scheme = self.scheme_page.collect()
        self.scheme_label.setText(self.state.scheme.scheme_name or "")
        self.validate()

    def _on_setup_changed(self):
        if self._syncing or self._suspend:
            return
        self._syncing = True
        try:
            # Only touch the sidebar here. The Summary and the product pages are NOT rebuilt
            # from inside this signal (that re-entrant widget teardown was the crash); they
            # refresh when you navigate to them. The visible page during a Setup edit is the
            # Setup grid, which keeps itself in step.
            self._rebuild_nav()
        finally:
            self._syncing = False
        self.validate()

    def _go_reallocate(self):
        """From the Summary: re-open 'Assign Categories to Slots' to re-map the tender's
        extracted categories into the existing slots (this quote). Not on the Setup page —
        Setup is for adding categories / product coverage."""
        imp = getattr(self, "_imp", None)
        if imp is None:
            tiles = (self.state.summary or {}).get("tiles")
            if tiles:
                imp = import_from_tiles(tiles)   # rebuild from the stored extraction
        if imp is None or not imp.allocations:
            QMessageBox.information(self, "Re-allocate categories",
                                   "No extracted tender categories to re-allocate. Import a tender (JSON) "
                                   "first. To add categories or product coverage, use the Setup page.")
            return
        self._open_allocation(imp, mode="reallocate")

    # -- live validation (scheme + categories + benefits; census on its own page) --
    def validate(self):
        if self._validating or self._suspend:
            return
        self._validating = True
        try:
            scheme = self.scheme_page.collect()
            self.state.scheme = scheme
            issues = list(validate_quote(scheme, self.state.categories, self.state.active_quote(),
                                         include_members=False))
            self.scheme_page.show_errors({i.field: i.message for i in issues if i.area == "inputs"})
            for code, page in self.benefit_pages.items():
                page.apply_issues([i for i in issues if i.area == code])
            errs = sum(1 for i in issues if i.severity == "error")
            self._set_pill(self.top_status, errs)
            self._set_pill(self.scheme_page.status,
                           sum(1 for i in issues if i.area == "inputs" and i.severity == "error"))
            return issues
        finally:
            self._validating = False

    def _set_pill(self, pill, errs):
        pill.setText("Verified" if errs == 0 else f"{errs} to fix")
        pill.setProperty("state", "ok" if errs == 0 else "bad")
        pill.style().unpolish(pill); pill.style().polish(pill)

    # -- a clean starting scheme --
    def _init_scheme(self):
        self.state.scheme.commencement = date.today()
        self.state.scheme.calc_date = date.today()
        for _ in range(3):
            self.state.add_category()
        self.scheme_page.load(self.state.scheme)
# built-by: savecontainer
