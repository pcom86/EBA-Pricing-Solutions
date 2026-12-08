"""Tiny, dependency-free value coercers. Shared by the importer and the table model
so 'read a Yes/No', 'read a number', 'read a date' behave identically everywhere
(the equivalent of the VBA DGet/type-coercion helpers).

These are intentionally tolerant of how values arrive when a census is pasted or imported
from Excel: numbers may carry a currency symbol, thousands separators (comma, space or a
non-breaking space) or accounting parentheses; dates may be in several formats, may include
a time component, or may arrive as an Excel date serial. Anything that still cannot be read
returns None so the validator can flag it, rather than being silently dropped."""
from datetime import date, datetime, timedelta
from typing import Optional

# characters stripped from a number before parsing: currency symbols, ordinary spaces,
# non-breaking + narrow-non-breaking spaces (Excel uses these as thousands separators),
# and the thousands comma. Decimal point is kept. CONFIRM: assumes point-decimal (SA/UK),
# not comma-decimal (European) notation.
_NUM_STRIP = str.maketrans("", "", "R$\u00a3\u20ac \u00a0\u202f,")
_CURRENCY_WORDS = ("ZAR", "USD", "GBP", "EUR", "RANDS", "RAND")

# Excel serials: 1899-12-30 epoch. Guard to a plausible window (~1927..2064) so a stray
# small number isn't turned into a 1900s date.
_EXCEL_EPOCH = date(1899, 12, 30)
_SERIAL_MIN, _SERIAL_MAX = 10000, 60000

_DATE_FORMATS = (
    "%Y-%m-%d", "%Y/%m/%d",
    "%d/%m/%Y", "%d-%m-%Y", "%d.%m.%Y",
    "%d/%m/%y", "%d-%m-%y",
    "%d %b %Y", "%d %B %Y", "%d-%b-%Y", "%d-%b-%y",
    "%b %d %Y", "%B %d %Y", "%b %d, %Y", "%B %d, %Y",
)


def as_bool(v) -> bool:
    if isinstance(v, bool):
        return v
    if isinstance(v, (int, float)):
        return v != 0
    return str(v).strip().lower() in ("yes", "true", "y", "1")


def as_num(v, as_int: bool):
    """Parse a number, tolerating currency symbols, thousands separators and accounting
    negatives. Returns None if the value is blank or not actually numeric."""
    if isinstance(v, bool):
        return int(v) if as_int else float(v)
    if v is None:
        return None
    if isinstance(v, (int, float)):
        f = float(v)
    else:
        s = str(v).strip()
        if not s:
            return None
        up = s.upper()
        for w in _CURRENCY_WORDS:
            up = up.replace(w, "")
        neg = False
        if up.startswith("(") and up.endswith(")"):   # accounting negative, e.g. (1,000)
            neg, up = True, up[1:-1]
        up = up.translate(_NUM_STRIP)
        if up.endswith("-"):                           # trailing minus -> leading
            up = "-" + up[:-1]
        try:
            f = float(up)
        except (TypeError, ValueError):
            return None
        if neg:
            f = -f
    return int(round(f)) if as_int else f


def _from_excel_serial(v) -> Optional[date]:
    try:
        f = float(v)
    except (TypeError, ValueError):
        return None
    if not (_SERIAL_MIN <= f <= _SERIAL_MAX):
        return None
    return _EXCEL_EPOCH + timedelta(days=int(round(f)))


def parse_date(v) -> Optional[date]:
    """Parse a date from many shapes: the app's formats, ISO with a time component, or an
    Excel date serial (number or numeric string). Returns None if nothing matches."""
    if v is None or v == "":
        return None
    if isinstance(v, datetime):
        return v.date()
    if isinstance(v, date):
        return v
    if isinstance(v, (int, float)) and not isinstance(v, bool):
        return _from_excel_serial(v)

    s = str(v).strip()
    if not s:
        return None
    for fmt in _DATE_FORMATS:
        try:
            return datetime.strptime(s, fmt).date()
        except ValueError:
            continue
    # ISO with a time part, e.g. "2026-03-01T00:00:00" or "2026-03-01 00:00:00"
    try:
        return datetime.fromisoformat(s.replace("Z", "")).date()
    except ValueError:
        pass
    # a bare number in string form -> Excel serial
    return _from_excel_serial(s.translate(_NUM_STRIP))
