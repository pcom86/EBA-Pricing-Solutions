"""Age-related benefit calculation — pure Python, no Qt, fully unit-testable.

A faithful port of the Combined Tech Tool's "Age-Related Benefit Calculator" (the
frmAgeBenefit userform and its AB_* helpers). For one scheme category it computes a cover
amount per member from the member's age on a calculation date (taken at last or next
birthday) using one of two methods:

  * Age bands — a table of [min age, max age, kind, value, cap] rows, where kind is either a
                flat amount or a multiple of annual salary (optionally capped).
  * Formula  — an Excel-like expression in the variables ``age`` and ``salary``, with an
               optional overall cap. Evaluated by a small, SAFE expression evaluator (no
               eval/exec): only numbers, those two variables, arithmetic / comparison
               operators and a fixed whitelist of functions are permitted. Anything else
               (attribute access, unknown names, arbitrary calls) is rejected.

The result populates one of a member sheet's calculated cover columns (e.g. the GLA sheet's
GLA/LSDB/CI/... columns), matching the columns the workbook wrote to (I..Q).
"""
import ast
import operator
import re
from dataclasses import dataclass
from datetime import date
from typing import Callable, Dict, List, Optional

from core.coerce import parse_date
from rules import age_band_validation as BAND_RULES


# -- age -------------------------------------------------------------------------------
def _is_leap(year: int) -> bool:
    return year % 400 == 0 or (year % 4 == 0 and year % 100 != 0)


def _birthday_in(dob: date, year: int) -> date:
    """The member's birthday in ``year``, moving 29 Feb to 28 Feb in non-leap years
    (exactly as the workbook's AB_Birthday did)."""
    if dob.month == 2 and dob.day == 29 and not _is_leap(year):
        return date(year, 2, 28)
    return date(year, dob.month, dob.day)


def age_on(dob: date, calc_date: date, next_birthday: bool = False) -> int:
    """Age in whole years on ``calc_date``. With ``next_birthday=True`` the member is taken
    at their next birthday (age + 1), mirroring the tool's Last/Next birthday option."""
    age = calc_date.year - dob.year
    if _birthday_in(dob, calc_date.year) > calc_date:
        age -= 1
    return age + 1 if next_birthday else age


# -- age bands -------------------------------------------------------------------------
BAND_FLAT = "Flat Amount"
BAND_MULTIPLE = "Salary Multiple"
BAND_KINDS = [BAND_FLAT, BAND_MULTIPLE]


@dataclass
class AgeBand:
    min_age: int
    max_age: int
    kind: str = BAND_FLAT          # BAND_FLAT | BAND_MULTIPLE
    value: float = 0.0             # a flat amount, or a multiple of annual salary
    cap: Optional[float] = None    # max cover; None/0 = uncapped (applies to a multiple)


def validate_bands(bands: List[AgeBand]) -> Optional[str]:
    """Return the first problem with the band set, or None if usable.

    Public return type remains backward-compatible with the existing
    dialog and tests. Inclusive-range structure is delegated to the
    shared age-band validator.
    """
    structural = BAND_RULES.validate_inclusive_ranges(
        bands,
        start_attr="min_age",
        end_attr="max_age",
        require_at_least_one=True,
        require_whole_ages=True,
        allow_gaps=True,
    )

    if structural:
        first = structural[0]

        # Backward compatibility:
        # calculators.age_benefit.validate_bands() historically
        # returned this exact public message for any overlap.
        # Other consumers retain the shared validator's detailed
        # row-specific BandIssue messages.
        if "overlaps" in first.message:
            return "The age bands overlap."

        return first.message

    for row, band in enumerate(bands):

        if band.kind not in BAND_KINDS:
            return (
                f"Band {row + 1} type must be one of: "
                f"{', '.join(BAND_KINDS)}."
            )

        if band.value < 0 or (band.cap or 0) < 0:
            return "Ages and values cannot be negative."

    return None


def band_for(age: int, bands: List[AgeBand]) -> Optional[AgeBand]:
    """The first band covering ``age``, or None."""
    for b in bands:
        if b.min_age <= age <= b.max_age:
            return b
    return None


def cover_from_band(band: AgeBand, salary: Optional[float]) -> Optional[float]:
    """The cover for a matched band. Flat = the amount; Multiple = salary * value, capped.
    Returns None when a multiple is needed but salary is missing/negative."""
    if band.kind == BAND_FLAT:
        return float(band.value)
    if salary is None or salary < 0:
        return None
    return apply_cap(salary * band.value, band.cap)


def apply_cap(value: float, cap: Optional[float]) -> float:
    """Cap ``value`` at ``cap`` when a positive cap is given; a None/0 cap means uncapped."""
    return float(cap) if (cap and value > cap) else float(value)


# -- formula (safe, Excel-like expression evaluator) -----------------------------------
class FormulaError(ValueError):
    """Raised when a formula is empty, malformed, unsafe, or non-numeric."""


_ALLOWED_BINOPS = {
    ast.Add: operator.add, ast.Sub: operator.sub, ast.Mult: operator.mul,
    ast.Div: operator.truediv, ast.Mod: operator.mod, ast.Pow: operator.pow,
}
_ALLOWED_UNARY = {ast.UAdd: operator.pos, ast.USub: operator.neg, ast.Not: operator.not_}
_ALLOWED_CMP = {
    ast.Lt: operator.lt, ast.LtE: operator.le, ast.Gt: operator.gt,
    ast.GtE: operator.ge, ast.Eq: operator.eq, ast.NotEq: operator.ne,
}
# The ONLY callables a formula may use (looked up case-insensitively).
_FUNCTIONS: Dict[str, Callable] = {
    "if": lambda cond, a, b: a if cond else b,
    "min": min, "max": max, "round": round, "abs": abs,
    "and": lambda *a: all(a), "or": lambda *a: any(a), "not": lambda x: not x,
}


def formula_uses_salary(expr: str) -> bool:
    return re.search(r"\bsalary\b", expr or "", re.IGNORECASE) is not None


def _normalise(expr: str) -> str:
    """Turn Excel operator spellings into Python ones: strip a leading '=', '^'->'**',
    '<>'->'!=', and a lone '=' (not part of <=, >=, ==, !=) -> '=='."""
    s = (expr or "").strip()
    if s.startswith("="):
        s = s[1:]
    s = s.replace("^", "**").replace("<>", "!=")
    s = re.sub(r"(?<![<>=!])=(?!=)", "==", s)
    return s


def _eval_node(node, variables):
    if isinstance(node, ast.Expression):
        return _eval_node(node.body, variables)
    if isinstance(node, ast.Constant):
        if isinstance(node.value, bool) or not isinstance(node.value, (int, float)):
            raise FormulaError("Only numbers are allowed in a formula.")
        return node.value
    if isinstance(node, ast.Name):
        key = node.id.lower()
        if key in variables:
            return variables[key]
        raise FormulaError(f"Unknown name '{node.id}'. Use age and salary.")
    if isinstance(node, ast.BinOp) and type(node.op) in _ALLOWED_BINOPS:
        return _ALLOWED_BINOPS[type(node.op)](_eval_node(node.left, variables),
                                              _eval_node(node.right, variables))
    if isinstance(node, ast.UnaryOp) and type(node.op) in _ALLOWED_UNARY:
        return _ALLOWED_UNARY[type(node.op)](_eval_node(node.operand, variables))
    if isinstance(node, ast.BoolOp):
        vals = [_eval_node(v, variables) for v in node.values]
        return all(vals) if isinstance(node.op, ast.And) else any(vals)
    if isinstance(node, ast.Compare):
        left = _eval_node(node.left, variables)
        for op, right_node in zip(node.ops, node.comparators):
            if type(op) not in _ALLOWED_CMP:
                raise FormulaError("Unsupported comparison in formula.")
            right = _eval_node(right_node, variables)
            if not _ALLOWED_CMP[type(op)](left, right):
                return False
            left = right
        return True
    if isinstance(node, ast.IfExp):          # a Python ternary, if someone writes one
        return (_eval_node(node.body, variables) if _eval_node(node.test, variables)
                else _eval_node(node.orelse, variables))
    if isinstance(node, ast.Call):
        if not isinstance(node.func, ast.Name):
            raise FormulaError("Only simple function calls are allowed.")
        fname = node.func.id.lower()
        if fname not in _FUNCTIONS or node.keywords:
            raise FormulaError(f"Unknown or unsupported function '{node.func.id}'.")
        return _FUNCTIONS[fname](*[_eval_node(a, variables) for a in node.args])
    raise FormulaError("Unsupported expression.")


def eval_formula(expr: str, age: float, salary: float) -> float:
    """Evaluate a formula in ``age`` and ``salary``, returning a float. Raises FormulaError
    for an empty, malformed, unsafe or non-numeric formula (and division by zero)."""
    if not (expr or "").strip():
        raise FormulaError("Enter a formula.")
    try:
        tree = ast.parse(_normalise(expr), mode="eval")
    except SyntaxError as e:
        raise FormulaError("The formula could not be understood.") from e
    try:
        result = _eval_node(tree, {"age": age, "salary": salary})
    except ZeroDivisionError as e:
        raise FormulaError("The formula divides by zero.") from e
    if isinstance(result, bool) or not isinstance(result, (int, float)):
        raise FormulaError("The formula did not produce a number.")
    return float(result)


# -- calculators + the row-by-row run --------------------------------------------------
def make_band_calculator(bands: List[AgeBand]):
    """A calculator closure for age bands: (age, salary) -> cover or None. Also returns
    whether salary is needed (True if any band is a salary multiple)."""
    needs_salary = any(b.kind == BAND_MULTIPLE for b in bands)

    def calc(age, salary):
        band = band_for(age, bands)
        return None if band is None else cover_from_band(band, salary)

    return calc, needs_salary


def make_formula_calculator(expr: str, cap: Optional[float]):
    """A calculator closure for a formula: (age, salary) -> capped cover, or None if the
    formula fails to produce a number for that member. Also returns whether salary is used."""
    needs_salary = formula_uses_salary(expr)

    def calc(age, salary):
        try:
            value = eval_formula(expr, age, 0.0 if salary is None else salary)
        except FormulaError:
            return None
        return apply_cap(value, cap)

    return calc, needs_salary


@dataclass
class ComputeResult:
    matched: List[int]              # row indices whose category matched (cover recomputed)
    values: Dict[int, float]        # of those, the indices that produced a cover amount

    @property
    def calculated(self) -> int:
        return len(self.values)

    @property
    def skipped(self) -> int:
        return len(self.matched) - len(self.values)


def compute(rows, category_flag, calc_date, next_birthday, calc, needs_salary) -> ComputeResult:
    """Run ``calc`` over the rows of one category. A row is *matched* when its category flag
    equals ``category_flag``; a matched row is *skipped* (no value) when its date of birth is
    missing/unparseable or after the calc date, when salary is required but missing/negative,
    or when the calculator returns None. Rows of other categories are left untouched.
    ``rows`` items need ``.dob``, ``.salary`` and ``.category_flag`` attributes."""
    matched: List[int] = []
    values: Dict[int, float] = {}
    for i, m in enumerate(rows):
        if getattr(m, "category_flag", None) != category_flag:
            continue
        matched.append(i)
        dob = parse_date(getattr(m, "dob", None))
        if dob is None or dob > calc_date:
            continue
        salary = getattr(m, "salary", None)
        if needs_salary and (salary is None or salary < 0):
            continue
        value = calc(age_on(dob, calc_date, next_birthday), salary)
        if value is not None:
            values[i] = value
    return ComputeResult(matched, values)
