"""All styling in one place — a My Old Mutual white / navy / green scheme.
ACCENT is the Old Mutual green; NAVY is the dark header/hero colour. The QColor constants
are used by the table models for cell tints so the app stays consistent."""
from PySide6.QtGui import QColor

# ---- palette (change these to re-theme) -------------------------------------
ACCENT        = "#009677"   # Old Mutual green
ACCENT_HOVER  = "#00795F"
ACCENT_TINT   = "#E1F3EF"
ACCENT_TEXT   = "#00664F"
NAVY          = "#232634"   # dark top bar / dashboard header
NAVY_2        = "#2B2F40"
NAVY_TEXT     = "#FFFFFF"
NAVY_SUB      = "#AEB4C2"
PAGE_BG       = "#F5F7F7"
SURFACE       = "#FFFFFF"
SURFACE_ALT   = "#F3F6F5"
BORDER        = "#E4E8E9"
BORDER_STRONG = "#D2D8D9"
TEXT          = "#15181A"
TEXT_SECOND   = "#55606A"
TEXT_MUTED    = "#97A0A6"
OK_BG, OK_FG  = "#E1F3EF", "#00664F"
WARN_BG, WARN_FG = "#FBEFD7", "#8A5A0B"
BAD_BG, BAD_FG   = "#FAE9EA", "#A4262C"

INVALID_TINT = QColor("#FAE9EA")
WARN_TINT    = QColor("#FBEFD7")

# Cell text/background states used by the grid models (single source, imported by the models).
INVALID_FG   = QColor("#8A1F24")   # dark red — readable on INVALID_TINT
WARN_FG_C    = QColor("#7A4E08")   # dark amber — readable on WARN_TINT
# 2026-09-10: locked cells are now plain white (previously grey) - editable cells are the
# ones that get a colour (green), so "blocked" reads as the neutral/default page colour and
# "you can act on this" is the one that stands out, rather than the other way around.
LOCKED_TINT  = QColor("#FFFFFF")   # a locked (dependency-unmet) cell: plain white
DISABLED_TINT = LOCKED_TINT        # kept as an alias - some product files may still import this name
DISABLED_FG  = QColor("#98A1A8")   # muted text for a locked cell
EDITABLE_TINT = QColor("#DAF2D0")  # a field that can currently be typed/selected into: green
# 2026-10-06: a cell with a MECHANICALLY CERTAIN fix available (ID-checksum-derived
# Gender/DOB -- see rules/member_data.py's suggest_fixes()), distinct from error (red) /
# warn (amber) / editable (green) -- a soft blue reads as "a fix is available", not
# "this is wrong", since nothing has actually failed validation here.
SUGGEST_TINT = QColor("#DCEAF7")
SUGGEST_FG   = QColor("#0B4F8A")   # dark blue — readable on SUGGEST_TINT
SECTION_TINTS = {
    "Identity":              QColor("#EEF4F2"),
    "Structure":             QColor("#F4F7F6"),
    "Benefit structure":     QColor("#FFFFFF"),
    "NRA":                   QColor("#F4F7F6"),
    "Cover amounts":         QColor("#F4F7F6"),
    "Paid-up":               QColor("#FFFFFF"),
    "Options":               QColor("#F4F7F6"),
    "Additional selections": QColor("#FFFFFF"),
}

_TEMPLATE = """
* { font-family: "Segoe UI", "Inter", "SF Pro Text", "Helvetica Neue", Arial, sans-serif; }
QMainWindow, QWidget { background: $PAGE_BG$; color: $TEXT$; font-size: 10pt; }
QLabel { background: transparent; }

QFrame#topbar { background: $NAVY$; border: none; }
QFrame#topbar QLabel#appName { font-size: 13pt; font-weight: 600; color: $NAVY_TEXT$; }
QFrame#topbar QLabel#schemeName { color: $NAVY_SUB$; font-size: 10pt; }
QFrame#quotebar { background: $SURFACE$; border-bottom: 1px solid $BORDER$; }

QLabel#pageTitle { font-size: 16pt; font-weight: 600; color: $TEXT$; }
QLabel#pageSub   { color: $TEXT_SECOND$; font-size: 9pt; }
QLabel#fieldError { color: $BAD_FG$; font-size: 9pt; }
QLabel#fieldLabel { color: $TEXT_SECOND$; font-size: 8pt; font-weight: 600; }

/* dashboard */
QFrame#dashHeader { background: $NAVY$; border: none; border-radius: 12px; }
QFrame#dashHeader QLabel#dashK { color: $NAVY_SUB$; font-size: 8pt; font-weight: 600; }
QFrame#dashHeader QLabel#dashV { color: $NAVY_TEXT$; font-size: 11pt; font-weight: 600; }
QLabel#dashH2 { color: $ACCENT_TEXT$; font-size: 10pt; font-weight: 700; border-bottom: 2px solid $ACCENT$; padding-bottom: 4px; }
QTabWidget::pane { border: 1px solid $BORDER$; border-radius: 8px; top: -1px; background: $PAGE_BG$; }
QTabBar::tab { background: transparent; color: $TEXT_SECOND$; padding: 8px 16px; margin-right: 2px; border: none; border-bottom: 2px solid transparent; }
QTabBar::tab:selected { color: $ACCENT_TEXT$; border-bottom: 2px solid $ACCENT$; font-weight: 600; }
QTabBar::tab:hover { color: $TEXT$; }

QLabel#pill { padding: 4px 12px; border-radius: 11px; font-size: 9pt; font-weight: 500; }
QLabel#pill[state="idle"] { background: #EDEFF0; color: $TEXT_SECOND$; }
QLabel#pill[state="ok"]   { background: $OK_BG$; color: $OK_FG$; }
QLabel#pill[state="warn"] { background: $WARN_BG$; color: $WARN_FG$; }
QLabel#pill[state="bad"]  { background: $BAD_BG$; color: $BAD_FG$; }

QFrame#card { background: $SURFACE$; border: 1px solid $BORDER$; border-radius: 12px; }

QListWidget#nav { background: $SURFACE$; border: none; border-right: 1px solid $BORDER$; padding: 8px; outline: 0; }
QListWidget#nav::item { padding: 8px 12px; border-radius: 8px; margin: 1px 2px; color: $TEXT$; }
QListWidget#nav::item:hover { background: $SURFACE_ALT$; }
QListWidget#nav::item:selected { background: $ACCENT_TINT$; color: $ACCENT_TEXT$; }

QPushButton#qtab { background: $SURFACE$; border: 1px solid $BORDER$; border-radius: 14px; padding: 5px 14px; color: $TEXT_SECOND$; font-weight: 500; }
QPushButton#qtab:hover { background: $SURFACE_ALT$; }
QPushButton#qtab:checked { background: $ACCENT$; color: #FFFFFF; border-color: $ACCENT$; }

QPushButton { background: $SURFACE$; border: 1px solid $BORDER_STRONG$; border-radius: 8px; padding: 6px 13px; font-weight: 500; color: $TEXT$; }
QPushButton:hover { background: $SURFACE_ALT$; }
QPushButton:disabled { color: $TEXT_MUTED$; background: $SURFACE$; border-color: $BORDER$; }
QPushButton#primary { background: $ACCENT$; color: #FFFFFF; border: none; }
QPushButton#primary:hover { background: $ACCENT_HOVER$; }
QPushButton#primary:disabled { background: #A9D6CB; color: #EAF6F2; }

QLineEdit, QComboBox, QDateEdit, QSpinBox, QDoubleSpinBox {
    background: $SURFACE$; border: 1px solid $BORDER_STRONG$; border-radius: 8px;
    padding: 6px 10px; min-height: 18px; selection-background-color: $ACCENT_TINT$;
    selection-color: $ACCENT_TEXT$; color: $TEXT$;
}
/* combo/date carry a drop-down button, so reserve room on the right for the arrow (stops
   the value text being clipped by the button). */
QComboBox, QDateEdit { padding-right: 30px; }
QLineEdit:focus, QComboBox:focus, QDateEdit:focus, QSpinBox:focus, QDoubleSpinBox:focus { border: 1px solid $ACCENT$; }
QLineEdit[invalid="true"], QComboBox[invalid="true"], QDateEdit[invalid="true"], QSpinBox[invalid="true"] {
    border: 1px solid #DC2626; background: #FEF6F6;
}

/* 2026-10-02 UI FIX: DetailBenefitPage's flat fields (GLA/LSDB/CI/etc.) previously had NO
   background tinting at all -- only the red "invalid" border above. The BenefitTableModel
   grid has always used green/white/amber/red tinting (EDITABLE_TINT/LOCKED_TINT/WARN_TINT/
   INVALID_TINT in this same file) to show "ready to edit" vs "locked" vs "needs attention"
   at a glance; this brings the same visual language to the form-based detail page. Reuses
   the EXACT SAME hex values as the grid's QColor constants (not new colours) -- see
   EDITABLE_TINT="#DAF2D0", LOCKED_TINT="#FFFFFF" (DISABLED_TINT alias),
   WARN_TINT="#FBEFD7", INVALID_TINT="#FAE9EA" near the top of this file. cellState is set
   by ui/detail_page.py's _flat_field()/_mark(). Deliberately does NOT touch
   QLineEdit:read-only (handled separately above) or the :disabled rule below (ORB's
   Rand/Multiple-conditional combos) -- those are distinct states from a normal flat field. */
QLineEdit[cellState="editable"], QComboBox[cellState="editable"] {
    background: #DAF2D0;
}
QLineEdit[cellState="locked"], QComboBox[cellState="locked"] {
    background: #FFFFFF; color: $TEXT_MUTED$;
}
QLineEdit[cellState="warn"], QComboBox[cellState="warn"] {
    background: #FBEFD7;
}
QLineEdit[cellState="error"], QComboBox[cellState="error"] {
    background: #FAE9EA;
}

/* 2026-09-30 UI FIX: read-only fields (e.g. FC-derived proportion_males/average_annual_salary
   on Extended Family Cover - see the 2026-09-29 fix in ui/detail_page.py's _num()) previously
   had zero visual difference from a normal editable box, relying only on a hover tooltip
   nobody would find unprompted. This makes "computed, not editable" visually obvious at a
   glance, distinct from both a normal input and the red "invalid" state above. */
QLineEdit:read-only {
    background: $SURFACE_ALT$; color: $TEXT_MUTED$; border: 1px dashed $BORDER$;
}

/* 2026-10-02 UI FIX: QComboBox/QDateEdit/QSpinBox/QDoubleSpinBox had no
   :disabled rule at all, so a disabled combo (e.g. ORB's Rand/Multiple-
   conditional fields before Rand/Multiple is chosen) fell back to native
   OS rendering -- flat white box, generic arrow, visually inconsistent
   with every other control in the app. Mirrors the existing
   QPushButton:disabled / QLineEdit:read-only convention (muted colours,
   same palette tokens) rather than introducing new colours. */
QComboBox:disabled, QDateEdit:disabled, QSpinBox:disabled, QDoubleSpinBox:disabled {
    background: $SURFACE_ALT$; color: $TEXT_MUTED$; border: 1px solid $BORDER$;
}

/* 2026-09-30 UI FIX: collapsible section header (see ui/detail_page.py's _collapsible())
   - a flat, borderless toggle so a category's benefit-structure cards (Initial period,
   Extended period, Premium waiver, HCC waiver) can be shown/hidden individually instead
   of all appearing stacked at once. */
QToolButton#collapseToggle {
    border: none; background: transparent; font-weight: 600; font-size: 10pt;
    color: $TEXT$; padding: 4px 2px; text-align: left;
}
QToolButton#collapseToggle:hover { color: $ACCENT_TEXT$; }

/* 2026-09-10: grid cell editors (product-page choice/text/num fields) are flagged with the
   "gridEditor" dynamic property in ui/delegates.py's FieldDelegate.createEditor(). Table
   cells (QTableView::item) are - and must stay - perfectly square; there's no sane way to
   round an individual cell's corners without it clashing against its square neighbours
   across the gridlines. So instead of rounding the cell, the EDITOR is squared off to match
   the flat cell it's filling - otherwise the editor's normal 8px rounded corners don't fully
   cover the square cell underneath, and the cell's own background peeks through in each of
   the 4 corners. Scheme page's plain, standalone combos never set this property, so they
   keep their normal rounded look untouched - this only affects editors created inside a
   product grid. */
QComboBox[gridEditor="true"], QLineEdit[gridEditor="true"] {
    border-radius: 0;
}

/* --- dropdown button + arrow. A bordered combo suppresses Qt's native arrow, and the
   CSS-triangle trick does not render for these sub-controls — so we use small PNG arrows
   generated at start-up (see build_stylesheet). The button is transparent so it reads as part
   of the field rather than a separate grey box. --- */
QComboBox::drop-down, QDateEdit::drop-down {
    subcontrol-origin: padding; subcontrol-position: center right;
    width: 22px; border: none; background: transparent; margin-right: 4px;
}
QComboBox::down-arrow, QDateEdit::down-arrow { image: url($ARROW_DOWN$); width: 12px; height: 12px; }
QComboBox::down-arrow:on, QDateEdit::down-arrow:on { image: url($ARROW_UP_A$); }  /* points up while open */

/* combobox-popup:0 uses the lightweight list popup instead of the slow native/animated one,
   which is the main reason the dropdowns felt sluggish. */
QComboBox { combobox-popup: 0; }
/* the popup window itself is rectangular; giving the inner list rounded corners reveals the
   square shell behind them. Keep the list square so it fills the container flush. */
QComboBox QAbstractItemView {
    background: $SURFACE$; border: 1px solid $BORDER_STRONG$; border-radius: 0; padding: 4px; margin: 0;
    outline: 0; selection-background-color: $ACCENT_TINT$; selection-color: $ACCENT_TEXT$;
}
/* 2026-09-10: explicit hover/selected states + a divider under each row, so the popup
   clearly distinguishes (a) the mouse-hover row, (b) the currently-chosen value, and
   (c) plain unselected options — previously all three looked almost identical. */
QComboBox QAbstractItemView::item {
    min-height: 28px; max-height: 28px; padding: 4px 10px 4px 8px; border-radius: 0;
    border-bottom: 1px solid $BORDER$; border-left: 3px solid transparent; color: $TEXT$;
}
QComboBox QAbstractItemView::item:hover {
    background: $SURFACE_ALT$;
}
/* 2026-09-10 v2: a left accent bar instead of a full boxed border - the earlier full-border
   treatment made the current value look like a separate floating pill/button rather than a
   row within the same list. A left stripe (matching the nav sidebar's own selected-item
   convention) reads as "this is the current row" while staying visually part of the list. */
QComboBox QAbstractItemView::item:selected {
    background: $ACCENT_TINT$; color: $ACCENT_TEXT$; font-weight: 600; border-left: 3px solid $ACCENT$;
}

/* spin buttons: integrated (no grey box), real PNG up/down arrows. */
QSpinBox::up-button, QDoubleSpinBox::up-button {
    subcontrol-origin: border; subcontrol-position: top right; width: 18px; border: none; background: transparent;
}
QSpinBox::down-button, QDoubleSpinBox::down-button {
    subcontrol-origin: border; subcontrol-position: bottom right; width: 18px; border: none; background: transparent;
}
QSpinBox::up-arrow, QDoubleSpinBox::up-arrow { image: url($ARROW_UP$); width: 10px; height: 10px; }
QSpinBox::down-arrow, QDoubleSpinBox::down-arrow { image: url($ARROW_DOWN$); width: 10px; height: 10px; }
/* 2026-10-05 UI FIX (v2): the first attempt only boxed the small ::indicator, leaving the
   outer QCheckBox WIDGET itself unbordered -- since cellState tinting paints the WIDGET's
   background, that produced an unbounded, edge-to-edge green smear with the bordered
   indicator stuck flush in the corner (no padding, no box edge) -- visually inconsistent
   next to QLineEdit/QComboBox, which are each a defined bordered/rounded box that happens
   to tint green. The real fix is to give the QCheckBox WIDGET the identical bordered-box
   treatment (same border/radius/padding/min-height tokens as the QLineEdit/QComboBox rule
   above), so a checkbox row reads as "a green rounded box with a checkmark inside it",
   exactly matching "a green rounded box with text/a value inside it" for every other field
   -- not a special case, the same visual language. */
QCheckBox {
    spacing: 6px; background: $SURFACE$; border: 1px solid $BORDER_STRONG$;
    border-radius: 8px; padding: 6px 10px; min-height: 18px;
}
QCheckBox[cellState="editable"] { background: #DAF2D0; border: 1px solid $BORDER_STRONG$; }
QCheckBox[cellState="locked"]   { background: #FFFFFF; border: 1px solid $BORDER_STRONG$; color: $TEXT_MUTED$; }
QCheckBox[cellState="warn"]     { background: #FBEFD7; border: 1px solid $BORDER_STRONG$; }
QCheckBox[cellState="error"]    { background: #FAE9EA; border: 1px solid $BORDER_STRONG$; }

QTableView, QTableWidget {
    background: $SURFACE$; border: 1px solid $BORDER$; border-radius: 8px;
    gridline-color: #EDF1F0; selection-background-color: $ACCENT_TINT$; selection-color: $TEXT$;
    outline: 0;   /* removes the dotted/blue focus line around the current cell */
}
/* selecting a cell shows a green border rather than a solid blue fill; text stays dark. */
QTableView::item, QTableWidget::item { padding: 1px 4px; }
QTableView::item:selected, QTableWidget::item:selected {
    background: $ACCENT_TINT$; color: $TEXT$; border: 1px solid $ACCENT$;
}
QHeaderView::section {
    background: $SURFACE_ALT$; color: $TEXT_SECOND$; border: none;
    border-right: 1px solid #EDF1F0; border-bottom: 1px solid $BORDER$; padding: 8px 10px; font-weight: 500;
}
QTableView QTableCornerButton::section, QTableWidget QTableCornerButton::section { background: $SURFACE_ALT$; border: none; }
QScrollBar:vertical { background: transparent; width: 11px; margin: 3px 2px; }
QScrollBar::handle:vertical { background: #C6CED4; border-radius: 5px; min-height: 32px; }
QScrollBar::handle:vertical:hover { background: $ACCENT$; }
QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical { height: 0; }
QScrollBar::add-page:vertical, QScrollBar::sub-page:vertical { background: transparent; }
QScrollBar:horizontal { background: transparent; height: 11px; margin: 2px 3px; }
QScrollBar::handle:horizontal { background: #C6CED4; border-radius: 5px; min-width: 32px; }
QScrollBar::handle:horizontal:hover { background: $ACCENT$; }
QScrollBar::add-line:horizontal, QScrollBar::sub-line:horizontal { width: 0; }
QScrollBar::add-page:horizontal, QScrollBar::sub-page:horizontal { background: transparent; }
QToolTip { background: #15181A; color: #FFFFFF; border: none; padding: 6px 8px; }
"""

_SUBS = {
    "$ACCENT_HOVER$": ACCENT_HOVER, "$ACCENT_TINT$": ACCENT_TINT, "$ACCENT_TEXT$": ACCENT_TEXT,
    "$ACCENT$": ACCENT, "$NAVY_TEXT$": NAVY_TEXT, "$NAVY_SUB$": NAVY_SUB, "$NAVY_2$": NAVY_2, "$NAVY$": NAVY,
    "$PAGE_BG$": PAGE_BG, "$SURFACE_ALT$": SURFACE_ALT, "$SURFACE$": SURFACE,
    "$BORDER_STRONG$": BORDER_STRONG, "$BORDER$": BORDER, "$TEXT_SECOND$": TEXT_SECOND,
    "$TEXT_MUTED$": TEXT_MUTED, "$TEXT$": TEXT, "$OK_BG$": OK_BG, "$OK_FG$": OK_FG,
    "$WARN_BG$": WARN_BG, "$WARN_FG$": WARN_FG, "$BAD_BG$": BAD_BG, "$BAD_FG$": BAD_FG,
}
STYLESHEET = _TEMPLATE
for _k, _v in _SUBS.items():
    STYLESHEET = STYLESHEET.replace(_k, _v)


# --- runtime-generated arrow assets ------------------------------------------------------
# Qt will not draw a CSS-triangle for ::down-arrow / spin arrows; it needs an image. Rather
# than ship PNG files, we paint tiny triangles once at start-up and point the stylesheet at
# them. build_stylesheet() must be called after a QApplication exists (main.py does this).
def _draw_triangle(path, direction, color, size=14):
    from PySide6.QtCore import Qt, QPointF
    from PySide6.QtGui import QPixmap, QPainter, QColor, QPolygonF
    pm = QPixmap(size, size)
    pm.fill(Qt.transparent)
    p = QPainter(pm)
    p.setRenderHint(QPainter.Antialiasing, True)
    p.setPen(Qt.NoPen)
    p.setBrush(QColor(color))
    c = size / 2.0
    hw, h = 3.7, 3.2                      # half base width, half height
    if direction == "down":
        pts = [QPointF(c - hw, c - h), QPointF(c + hw, c - h), QPointF(c, c + h)]
    else:                                 # up
        pts = [QPointF(c - hw, c + h), QPointF(c + hw, c + h), QPointF(c, c - h)]
    p.drawPolygon(QPolygonF(pts))
    p.end()
    pm.save(path, "PNG")
    return path.replace("\\", "/")        # forward slashes for the QSS url()


def build_stylesheet(asset_dir=None):
    """Generate the arrow images and return the stylesheet with their paths filled in."""
    import os
    import tempfile
    asset_dir = asset_dir or os.path.join(tempfile.gettempdir(), "tender_tool_assets")
    try:
        os.makedirs(asset_dir, exist_ok=True)
        arrows = {
            "$ARROW_DOWN$": _draw_triangle(os.path.join(asset_dir, "down.png"), "down", TEXT_SECOND),
            "$ARROW_UP$":   _draw_triangle(os.path.join(asset_dir, "up.png"), "up", TEXT_SECOND),
            "$ARROW_UP_A$": _draw_triangle(os.path.join(asset_dir, "up_accent.png"), "up", ACCENT),
        }
    except Exception:
        # if asset generation fails for any reason, fall back to no arrow image (blank, not a crash)
        arrows = {"$ARROW_DOWN$": "", "$ARROW_UP$": "", "$ARROW_UP_A$": ""}
    qss = STYLESHEET
    for k, v in arrows.items():
        qss = qss.replace(k, v)
    return qss
