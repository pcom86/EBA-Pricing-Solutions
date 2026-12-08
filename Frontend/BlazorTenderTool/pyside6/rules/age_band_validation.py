"""
Shared validation for age-band inputs.

There are two deliberately separate structures:

1. Explicit inclusive ranges
       start_age <= age <= end_age

   Used by:
       - Age Related Benefit Calculator
       - Extended Family Cover parent bands
       - Extended Family Cover family bands

2. Ordered inclusive upper thresholds
       first row: age <= threshold[0]
       later row: previous threshold < age <= current threshold

   Used by:
       - ORB age-banded rates

No Qt, Excel, parquet or application-state dependencies.
"""

from __future__ import annotations

from dataclasses import dataclass
from math import isfinite
from numbers import Real
from typing import Any, Callable, Iterable, Optional, Sequence, Tuple


@dataclass(frozen=True)
class BandIssue:
    """One structured band-validation finding."""

    row: int
    fields: Tuple[str, ...]
    message: str
    other_row: Optional[int] = None


def _value(obj: Any, attr: str):
    """Read an attribute, with dict support for simple test/import shapes."""

    if isinstance(obj, dict):
        return obj.get(attr)

    return getattr(obj, attr, None)


def _blank(value: Any) -> bool:
    return value is None or (
        isinstance(value, str)
        and not value.strip()
    )


def _number(value: Any) -> Optional[float]:
    """Return a finite float, or None if value is blank/non-numeric."""

    if _blank(value):
        return None

    if isinstance(value, bool):
        return None

    if isinstance(value, Real):
        result = float(value)
    else:
        try:
            result = float(str(value).strip())
        except (TypeError, ValueError):
            return None

    return result if isfinite(result) else None


def _is_whole_number(value: float) -> bool:
    return float(value).is_integer()


def _populated_indices(raw_rows: Sequence[Sequence[Any]]) -> list:
    """Indices of rows where at least one of the given raw values is non-blank."""
    return [i for i, values in enumerate(raw_rows) if any(not _blank(v) for v in values)]


def _interrupted_rows(populated: set, last_populated: int, fields: Tuple[str, ...],
                      what: str) -> list:
    """A blank row before the last populated row interrupts the table."""
    return [
        BandIssue(row=row, fields=fields,
                  message=f"Band {row + 1} is blank between populated {what}. Remove it or complete it.")
        for row in range(last_populated + 1)
        if row not in populated
    ]


def _required_number(row: int, attr: str, raw: Any, number: Optional[float], label: str,
                     article: str, issues: list) -> bool:
    """Blank -> 'requires', non-numeric -> 'must be numeric'. Returns True if an issue was added."""
    if _blank(raw):
        issues.append(BandIssue(row=row, fields=(attr,), message=f"Band {row + 1} requires {article}{label}."))
        return True
    if number is None:
        issues.append(BandIssue(row=row, fields=(attr,), message=f"Band {row + 1} {label} must be numeric."))
        return True
    return False


def _age_bounds(row: int, attr: str, value: Optional[float], label: str, require_whole_ages: bool,
                issues: list) -> bool:
    """Negative / non-whole checks for a parsed start or end age. Returns True if any issue."""
    if value is None:
        return False
    bad = False
    if value < 0:
        issues.append(BandIssue(row=row, fields=(attr,), message=f"Band {row + 1} {label} cannot be negative."))
        bad = True
    if require_whole_ages and not _is_whole_number(value):
        issues.append(BandIssue(row=row, fields=(attr,), message=f"Band {row + 1} {label} must be a whole number."))
        bad = True
    return bad


def _value_columns(row: int, band: Any, value_attrs: Sequence[str], issues: list) -> bool:
    """Each value column (e.g. 'cover') must be present, numeric and non-negative."""
    bad = False
    for attr in value_attrs:
        raw = _value(band, attr)
        number = _number(raw)
        label = attr.replace("_", " ")
        if _required_number(row, attr, raw, number, label, "", issues):
            bad = True
        elif number < 0:
            issues.append(BandIssue(row=row, fields=(attr,), message=f"Band {row + 1} {label} cannot be negative."))
            bad = True
    return bad


def _check_range_row(row: int, band: Any, *, start_attr: str, end_attr: str, value_attrs: Sequence[str],
                     require_whole_ages: bool, issues: list):
    """Validate one populated range row. Returns (row, start, end) if it is a clean range,
    else None. Issue order per row: start, end, value columns, start bounds, end bounds, order."""
    start_raw, end_raw = _value(band, start_attr), _value(band, end_attr)
    start, end = _number(start_raw), _number(end_raw)
    bad = _required_number(row, start_attr, start_raw, start, "start age", "a ", issues)
    bad = _required_number(row, end_attr, end_raw, end, "end age", "an ", issues) or bad
    bad = _value_columns(row, band, value_attrs, issues) or bad
    bad = _age_bounds(row, start_attr, start, "start age", require_whole_ages, issues) or bad
    bad = _age_bounds(row, end_attr, end, "end age", require_whole_ages, issues) or bad
    if start is not None and end is not None and start > end:
        issues.append(BandIssue(row=row, fields=(start_attr, end_attr),
                                message=f"Band {row + 1} start age must not exceed its end age."))
        bad = True
    if bad or start is None or end is None:
        return None
    return (row, start, end)


def _overlap_issues(valid_ranges: list, start_attr: str, end_attr: str) -> list:
    """Pairwise inclusive overlap, so out-of-order entry is still caught."""
    out = []
    for position, (row_a, start_a, end_a) in enumerate(valid_ranges):
        for row_b, start_b, end_b in valid_ranges[position + 1:]:
            if start_a <= end_b and start_b <= end_a:
                out.append(BandIssue(row=row_b, other_row=row_a, fields=(start_attr, end_attr),
                                     message=f"Band {row_b + 1} overlaps Band {row_a + 1}. Age ranges are inclusive."))
    return out


def _sequence_issues(valid_ranges: list, start_attr: str, allow_gaps: bool, issues: list) -> None:
    """Entered order must ascend even when disjoint ranges do not overlap; optionally no gaps.
    An 'out of order' finding is suppressed for a row already reported as overlapping."""
    for (row_a, start_a, end_a), (row_b, start_b, end_b) in zip(valid_ranges, valid_ranges[1:]):
        if start_b <= start_a:
            if not any(issue.row == row_b and "overlaps" in issue.message for issue in issues):
                issues.append(BandIssue(row=row_b, other_row=row_a, fields=(start_attr,),
                                        message=f"Band {row_b + 1} must start after Band {row_a + 1}."))
        elif not allow_gaps and start_b != end_a + 1:
            nxt = end_a + 1
            shown = int(nxt) if _is_whole_number(nxt) else nxt
            issues.append(BandIssue(row=row_b, other_row=row_a, fields=(start_attr,),
                                    message=f"Band {row_b + 1} must start at age {shown} "
                                            f"to follow Band {row_a + 1} without a gap."))


def validate_inclusive_ranges(
    bands: Sequence[Any],
    *,
    start_attr: str = "start_age",
    end_attr: str = "end_age",
    value_attrs: Sequence[str] = (),
    require_at_least_one: bool = False,
    require_whole_ages: bool = True,
    allow_gaps: bool = True,
) -> list[BandIssue]:
    """Validate explicit inclusive age ranges.

    Blank trailing rows are ignored.

    A blank row followed by a later populated row is invalid because it
    creates an interrupted table.

    Overlap is inclusive:
        0-15 followed by 15-20 overlaps at age 15.

    Gaps are allowed by default:
        0-15 followed by 17-20 is accepted unless allow_gaps=False.

    Issue order (relied on by callers that show the first issue): interrupted rows, then each
    populated row's own issues in row order, then overlaps, then ordering/gap findings.
    """
    rows = list(bands or [])
    raw_rows = [[_value(b, start_attr), _value(b, end_attr), *[_value(b, a) for a in value_attrs]] for b in rows]
    populated_list = _populated_indices(raw_rows)
    if not populated_list:
        return [BandIssue(row=-1, fields=(), message="Add at least one age band.")] if require_at_least_one else []
    populated = set(populated_list)

    issues = _interrupted_rows(populated, populated_list[-1], (start_attr, end_attr), "bands")
    valid_ranges = []
    for row, band in enumerate(rows):
        if row not in populated:
            continue
        clean = _check_range_row(row, band, start_attr=start_attr, end_attr=end_attr, value_attrs=value_attrs,
                                 require_whole_ages=require_whole_ages, issues=issues)
        if clean is not None:
            valid_ranges.append(clean)
    issues += _overlap_issues(valid_ranges, start_attr, end_attr)
    _sequence_issues(valid_ranges, start_attr, allow_gaps, issues)
    return issues


def _threshold_problem(row: int, value: Optional[float], require_whole_ages: bool) -> Optional[str]:
    """First problem with one populated threshold, or None if it is usable."""
    if value is None:
        return f"Band {row + 1} threshold must be numeric."
    if value < 0:
        return f"Band {row + 1} threshold cannot be negative."
    if require_whole_ages and not _is_whole_number(value):
        return f"Band {row + 1} threshold must be a whole number."
    return None


def validate_increasing_thresholds(
    thresholds: Sequence[Any],
    *,
    value_attr: str = "start_age",
    require_at_least_one: bool = False,
    require_whole_ages: bool = False,
) -> list[BandIssue]:
    """Validate ORB-style inclusive upper thresholds.

    The populated values must be strictly increasing.

    Blank trailing rows are accepted. A blank followed by a later
    populated row is rejected as an interrupted table.

    Rows may be objects/dicts (read via `value_attr`) or bare int/float/str values.
    """
    rows = list(thresholds or [])
    raw_values = [_value(row, value_attr) if not isinstance(row, (int, float, str)) else row for row in rows]
    populated_list = _populated_indices([[v] for v in raw_values])
    if not populated_list:
        return ([BandIssue(row=-1, fields=(), message="Add at least one age-band threshold.")]
                if require_at_least_one else [])

    issues = _interrupted_rows(set(populated_list), populated_list[-1], (value_attr,), "thresholds")
    valid_values = []
    for row, raw in enumerate(raw_values):
        if _blank(raw):
            continue
        value = _number(raw)
        problem = _threshold_problem(row, value, require_whole_ages)
        if problem is not None:
            issues.append(BandIssue(row=row, fields=(value_attr,), message=problem))
        else:
            valid_values.append((row, value))

    for (previous_row, previous_value), (row, value) in zip(valid_values, valid_values[1:]):
        if value <= previous_value:
            issues.append(BandIssue(row=row, other_row=previous_row, fields=(value_attr,),
                                    message=f"Band {row + 1} threshold must be greater than "
                                            f"Band {previous_row + 1} threshold ({previous_value:g})."))
    return issues
