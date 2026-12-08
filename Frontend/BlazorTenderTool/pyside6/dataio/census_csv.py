"""
dataio/census_csv.py
--------------------
Pure (no Qt) reader for member-census CSV files. The Members page maps the cells onto
MemberRow objects; this module only turns bytes into validated rows of strings.

Hardening over the previous inline reader in ui/members_page.py
    * Encoding: UTF-8 (with or without BOM) first, then Windows-1252 - the default for CSVs
      saved from Excel on a South African/English Windows install - then Latin-1, which
      cannot fail. Previously a cp1252 file (e.g. a name with an accented letter) raised
      UnicodeDecodeError straight out of the import slot.
    * csv.Error (NUL bytes, broken quoting) becomes a typed CensusCsvError with the line.
    * Fully blank lines are skipped instead of becoming empty members.
    * Source row numbers are preserved exactly (1-based CSV record number, header included),
      because member lineage records them.
"""
from __future__ import annotations

import csv
import io
from dataclasses import dataclass
from pathlib import Path
from typing import Sequence, Tuple

HEADER_TOKENS = frozenset({"gender", "dob", "date of birth", "salary", "member name", "annual salary"})
FALLBACK_ENCODINGS: Tuple[str, ...] = ("utf-8-sig", "cp1252", "latin-1")
MAX_FILE_BYTES = 250 * 1024 * 1024


class CensusCsvError(ValueError):
    """The census file cannot be read or parsed; the message is shown to the user."""


@dataclass(frozen=True)
class CensusCsv:
    """Parsed census file.

    rows: (source_row_number, cells) per data record; source_row_number is 1-based and counts
        the header line, matching what lineage recorded before this module existed.
    """

    rows: Tuple[Tuple[int, Tuple[str, ...]], ...]
    encoding: str
    header_skipped: bool
    blank_rows_skipped: int


def is_header_row(cells: Sequence[str]) -> bool:
    """Same rule as before: any cell naming a known census column marks a header line."""
    return any(c.strip().lower() in HEADER_TOKENS for c in cells)


def decode_csv_bytes(raw: bytes) -> Tuple[str, str]:
    """Decode with the first encoding that succeeds. Returns (text, encoding)."""
    for enc in FALLBACK_ENCODINGS:
        try:
            return raw.decode(enc), enc
        except UnicodeDecodeError:
            continue
    raise CensusCsvError("The file is not readable text.")  # unreachable: latin-1 never fails


def parse_census_text(text: str, encoding: str = "utf-8") -> CensusCsv:
    """Parse decoded CSV text. Raises CensusCsvError on malformed CSV."""
    rows = []
    header_skipped = False
    blanks = 0
    reader = csv.reader(io.StringIO(text, newline=""))
    try:
        for n, cells in enumerate(reader):
            if n == 0 and is_header_row(cells):
                header_skipped = True
                continue
            if not any(c.strip() for c in cells):
                blanks += 1
                continue
            rows.append((n + 1, tuple(cells)))
    except csv.Error as exc:
        raise CensusCsvError(f"Malformed CSV near line {reader.line_num}: {exc}") from exc
    return CensusCsv(rows=tuple(rows), encoding=encoding,
                     header_skipped=header_skipped, blank_rows_skipped=blanks)


def read_census_csv(path: Path) -> CensusCsv:
    """Read and parse a census CSV file.

    Raises:
        CensusCsvError: unreadable, too large, or malformed. The original error is chained.
    """
    path = Path(path)
    try:
        size = path.stat().st_size
        if size > MAX_FILE_BYTES:
            raise CensusCsvError(f"{path.name} is {size / 1024 ** 2:,.0f} MB; the limit is "
                                 f"{MAX_FILE_BYTES // 1024 ** 2} MB.")
        raw = path.read_bytes()
    except OSError as exc:
        raise CensusCsvError(f"Could not read {path.name}: {exc.strerror or exc}") from exc
    text, encoding = decode_csv_bytes(raw)
    try:
        return parse_census_text(text, encoding)
    except CensusCsvError as exc:
        raise CensusCsvError(f"{path.name}: {exc}") from exc
