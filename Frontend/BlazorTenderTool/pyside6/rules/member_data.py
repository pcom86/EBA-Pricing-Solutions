"""Member data (the census) and its validation — a faithful port of the Tender Summary
tool's CheckDataButton (MEMBER DATA VALIDATOR v10), with a few deliberate, documented
improvements over the original (all marked CONFIRM where a business rule is assumed).

The master 'Member Data' sheet has 12 input columns and 4 output columns:
  name, ID number, gender, DOB, salary, status, date of disability,
  GLA category, FC category, GIP category, TIP category, marital status,
  then DOB flag, salary flag, master flag, comment.

Checks: gender M/F; DOB a real date giving an age 15..75 and not in the future; salary
1,000..10,000,000; status A/DB/P/IH/S; each category blank or a whole 1000..1019 that (if
the scheme's category codes are supplied) actually exists in this scheme; disability-date
consistency for DB members; ID-aware duplicate detection; and optional South-African
ID-number sanity checks. DOB/salary flags support a sticky 'Allow' override that the UI now
exposes as an Investigate/Allow dropdown. Pure data + pure functions, no Qt."""
from collections import defaultdict
from dataclasses import dataclass, field
from datetime import date
from typing import Optional, List

from core.models import Issue
from core.coerce import as_num, parse_date
from rules import category_master_data as CMD

# Status codes, verbatim (A active, DB disability benefit, P pensioner, IH ill-health, S spouse)
MEMBER_STATUS = CMD.options("MEMBER_STATUS")

AGE_MIN, AGE_MAX = 15, 75
SAL_MIN, SAL_MAX = 1_000.0, 10_000_000.0
CAT_MIN, CAT_MAX = 1000, 1019

CATEGORY_FIELDS = [("gla_cat", "GLA"), ("fc_cat", "FC"), ("gip_cat", "GIP"), ("tip_cat", "TIP")]

# South-African 13-digit ID sanity checks (DOB / gender / Luhn). SA-specific and heuristic,
# so they only ever raise 'warn' issues and can be turned off in one place. CONFIRM.
ENABLE_SA_ID_CHECKS = True


@dataclass
class MemberRow:
    name: str = ""                    # A — member name
    member_id: str = ""               # B — ID number
    gender: str = ""                  # C — M/F
    dob: str = ""                     # D — date of birth (as entered)
    salary: Optional[float] = None    # E — annual salary
    status: str = ""                  # F — A/DB/P/IH/S
    date_of_disability: str = ""      # G — when status is DB
    gla_cat: Optional[int] = None     # H — GLA category (blank or 1000..1019)
    fc_cat: Optional[int] = None      # I — FC category
    gip_cat: Optional[int] = None     # J — GIP category
    tip_cat: Optional[int] = None     # K — TIP category
    marital_status: str = ""          # L — marital status
    dob_flag: str = ""                # M — Investigate / Allow / blank
    sal_flag: str = ""                # N — Investigate / Allow / blank
    master_flag: str = ""             # O — Investigate / DUPLICATE / POSSIBLE DUPLICATE
    comment: str = ""                 # P — all messages

    # Stable lineage identity. Blank UI padding rows keep these empty until
    # they become substantive member rows.
    member_row_id: str = ""
    source_row_number: Optional[int] = None
    row_origin: str = ""
    parent_member_row_id: str = ""

    # extra inputs shown on the per-product sheets (populated when copying from the master):
    category_flag: Optional[int] = None   # the product's category on a product sheet (1000..1019)
    nra: Optional[int] = None             # per-member NRA override (GLA/FC/GIP/TIP sheets)
    hcc_waiver: str = ""                  # HCC Waiver Yes/No (GIP/TIP sheets)
    waiver_pct: Optional[float] = None    # Waiver % (GIP/TIP sheets)
    computed: dict = field(default_factory=dict)

    def is_blank(self) -> bool:
        return not any([str(self.name).strip(), str(self.member_id).strip(), str(self.gender).strip(),
                        str(self.dob).strip(), self.salary not in (None, ""), str(self.status).strip(),
                        str(self.date_of_disability).strip(), self.gla_cat is not None, self.fc_cat is not None,
                        self.gip_cat is not None, self.tip_cat is not None, str(self.marital_status).strip()])


def _age_on(as_of: date, dob: date) -> int:
    a = as_of.year - dob.year
    if (dob.month, dob.day) > (as_of.month, as_of.day):
        a -= 1
    return a


def _valid_cat(v) -> bool:
    n = as_num(v, as_int=False)
    return n is not None and float(n).is_integer() and CAT_MIN <= n <= CAT_MAX


def _luhn_ok(s: str) -> bool:
    """Standard Luhn check over the whole digit string (SA IDs validate under Luhn)."""
    total = 0
    for i, ch in enumerate(reversed(s)):
        d = ord(ch) - 48
        if i % 2 == 1:
            d *= 2
            if d > 9:
                d -= 9
        total += d
    return total % 10 == 0


@dataclass
class IDDerivation:
    """What can be safely derived from a member's ID number, with full provenance so the
    caller/UI can show exactly why. Only ever populated from a Luhn-verified 13-digit ID --
    never a guess. `dob` is None when the ID's 2-digit year is genuinely ambiguous (see
    derive_from_id's docstring); `gender` never depends on century, so it is always returned
    alongside a verified ID even when dob is not."""
    corrected_id: str             # the 13-digit ID actually used (zero-restored if applicable)
    zero_restored: bool           # True if a leading "0" (dropped by Excel) was reinstated
    gender: str                   # 'M' or 'F', from digit 7 of the ID
    dob: Optional[date]           # None only if the century (YY) was genuinely ambiguous
    dob_ambiguous: bool           # True if dob is None because of a century tie (or no fit)


def derive_from_id(raw_id: str, calc_date: Optional[date]) -> Optional[IDDerivation]:
    """Derive Gender/DOB from a South-African-style ID number, ONLY  unambiguous -- this never guesses a value, it only accepts a value the checksum and the
    existing AGE_MIN..AGE_MAX bounds make certain.

    Accepts:
      - a 13-digit numeric ID as-is, or
      - a 12-digit numeric ID, on the assumption Excel dropped a leading zero (a very common
        spreadsheet import issue -- a 13-digit ID starting with '0' is stored as a 12-digit
        number). The leading zero is restored ONLY if doing so produces a checksum-valid ID;
        a bare 12-digit value is never accepted on its own.

    Requires, in order -- any failure returns None (never a partial/guessed result):
      1. The resulting string is 13 digits with a plausible day-of-month in positions 4-6
         and plausible month in positions 2-4 (i.e. it *looks* like an SA ID at all).
      2. It passes the Luhn checksum (reuses the same _luhn_ok() the existing SA ID warning
         check already relies on).

    Century (YY) resolution for DOB: an SA ID's 2-digit year is 100 years ambiguous (19xx vs
    20xx). This is resolved using the SAME AGE_MIN/AGE_MAX bounds (15..75) the validator
    already enforces elsewhere -- since that window is 60 years wide, at most one century can
    ever produce a plausible age as of `calc_date`. If exactly one of the two centuries falls
    inside AGE_MIN..AGE_MAX, that is the DOB (e.g. YY=00 resolves to 2000, since a 1900 birth
    year would make the member ~126 -- implausible, not a judgement call). If zero or BOTH
    centuries are plausible, `dob` is returned as None with `dob_ambiguous=True` rather than
    guessing -- `gender` is still returned in that case, since it never depends on century.
    """
    mid = (raw_id or "").strip()
    zero_restored = False
    if len(mid) == 12 and mid.isdigit():
        mid = "0" + mid
        zero_restored = True
    if not (len(mid) == 13 and mid.isdigit()):
        return None

    mm, dd = int(mid[2:4]), int(mid[4:6])
    if not (1 <= mm <= 12 and 1 <= dd <= 31):
        return None
    if not _luhn_ok(mid):
        return None

    gender = "F" if mid[6] < "5" else "M"

    yy = int(mid[0:2])
    as_of = calc_date or date.today()
    candidates = []
    for century in (1900, 2000):
        year = century + yy
        try:
            cand_dob = date(year, mm, dd)
        except ValueError:
            continue   # e.g. 29 Feb in a non-leap candidate year
        age = _age_on(as_of, cand_dob)
        if AGE_MIN <= age <= AGE_MAX:
            candidates.append(cand_dob)

    if len(candidates) == 1:
        return IDDerivation(corrected_id=mid, zero_restored=zero_restored, gender=gender,
                            dob=candidates[0], dob_ambiguous=False)
    return IDDerivation(corrected_id=mid, zero_restored=zero_restored, gender=gender,
                        dob=None, dob_ambiguous=True)



@dataclass
class Suggestion:
    """A single proposed correction, with provenance so the UI can show exactly why --
    never applied automatically, only ever offered. `proposed` is already in the same
    string form _set_raw()/setData() expects for that field's kind."""
    field: str        # attribute name, e.g. 'gender' or 'dob'
    current: str      # the value currently in the cell (for a before/after preview)
    proposed: str      # the value that would be written if accepted
    reason: str        # human-readable provenance, e.g. "Derived from ID number (checksum verified)"
    rule: str = ""    # non-empty for mechanical tidy-ups; groups them in the cleanup dialog


# 2026-10-07 BULK TIDY-UPS: mechanically certain Gender / Status normalisations ONLY.
# Never DOB, salary or category values. `rule` groups them in the cleanup dialog.
_GENDER_WORDS = {"MALE": "M", "FEMALE": "F"}
RULE_GENDER_CASE = "Gender: upper-case / trim spaces"
RULE_GENDER_WORD = "Gender: 'Male' / 'Female' \u2192 M / F"
RULE_STATUS_CASE = "Status: upper-case / trim spaces"
RULE_STATUS_WORD = "Status: words (Active, Pensioner, Disabled, Ill Health) \u2192 code"
# Only the words Mohamed confirmed. Matching ignores case, extra spaces and '-' / '_'.
_STATUS_WORDS = {"ACTIVE": "A", "PENSIONER": "P", "DISABLED": "DB", "DISABILITY": "DB", "ILL HEALTH": "IH"}


def _status_key(raw) -> str:
    return " ".join(str(raw or "").replace("-", " ").replace("_", " ").upper().split())


def suggest_normalisations(rows: List[MemberRow]) -> dict:
    """{(row_index, field): Suggestion} for Gender / Status values that differ from the
    canonical code only by case, surrounding spaces, or the words Male / Female. Pure: does
    not mutate `rows`, no Qt, no validate_census. Blank rows contribute nothing."""
    out: dict = {}
    for r, m in enumerate(rows):
        if m.is_blank():
            continue
        g_raw = str(m.gender or "")
        g = g_raw.strip().upper()
        if g in ("M", "F"):
            if g_raw != g:
                out[(r, "gender")] = Suggestion(field="gender", current=g_raw, proposed=g,
                                                reason=RULE_GENDER_CASE, rule=RULE_GENDER_CASE)
        elif g in _GENDER_WORDS:
            out[(r, "gender")] = Suggestion(field="gender", current=g_raw, proposed=_GENDER_WORDS[g],
                                            reason=RULE_GENDER_WORD, rule=RULE_GENDER_WORD)
        s_raw = str(m.status or "")
        s = s_raw.strip().upper()
        if s not in CMD.options("MEMBER_STATUS"):
            _word = _STATUS_WORDS.get(_status_key(s_raw))
            if _word:
                out[(r, "status")] = Suggestion(field="status", current=s_raw, proposed=_word,
                                                reason=RULE_STATUS_WORD, rule=RULE_STATUS_WORD)
        if s in CMD.options("MEMBER_STATUS") and s_raw != s:
            out[(r, "status")] = Suggestion(field="status", current=s_raw, proposed=s,
                                            reason=RULE_STATUS_CASE, rule=RULE_STATUS_CASE)
    return out


def suggest_fixes(rows: List[MemberRow], calc_date: Optional[date]) -> dict:
    """Returns {(row_index, field): Suggestion}: ID-derived Gender/DOB fixes (checksum
    verified, see _suggest_id_fixes) plus mechanical Gender/Status tidy-ups (see
    suggest_normalisations). When both exist for the same cell the ID-derived one wins.
    Pure function: does not mutate `rows`."""
    out = suggest_normalisations(rows)
    out.update(_suggest_id_fixes(rows, calc_date))
    return out


def _suggest_id_fixes(rows: List[MemberRow], calc_date: Optional[date]) -> dict:
    """Returns {(row_index, field): Suggestion} for fields where a confident, mechanically
    certain correction exists -- currently Gender and DOB derived from a Luhn-verified ID
    number (see derive_from_id). Only proposes a change when the current value is missing
    OR actively conflicts with the ID-derived value -- never overwrites a value that already
    matches. A blank row, or a row whose ID doesn't resolve unambiguously (see
    derive_from_id's docstring), contributes nothing. Pure function: does not mutate `rows`,
    does not touch Issue/validate_census, no Qt."""
    out: dict = {}
    for r, m in enumerate(rows):
        if m.is_blank():
            continue
        deriv = derive_from_id(m.member_id, calc_date)
        if deriv is None:
            continue
        provenance = "Derived from ID number" + (" (leading 0 restored)" if deriv.zero_restored else "") + ", checksum verified"

        cur_gender = (m.gender or "").strip().upper()
        if cur_gender not in ("M", "F") or cur_gender != deriv.gender:
            out[(r, "gender")] = Suggestion(field="gender", current=m.gender or "",
                                            proposed=deriv.gender, reason=provenance)

        if deriv.dob is not None and not deriv.dob_ambiguous:
            cur_dob = parse_date(m.dob)
            if cur_dob is None or cur_dob != deriv.dob:
                out[(r, "dob")] = Suggestion(field="dob", current=m.dob or "",
                                             proposed=deriv.dob.strftime("%d/%m/%Y"), reason=provenance)
    return out



@dataclass
class DuplicateGroup:
    """A set of rows the validator considers the same member. `kind` is 'DUPLICATE' (same
    non-blank ID on 2+ rows -- high confidence) or 'POSSIBLE' (matching name+gender+DOB+
    salary fingerprint but an ID missing on at least one side -- lower confidence, always
    needs a human look). `rows` are 0-based row indices into the sheet, in original order."""
    kind: str
    rows: List[int]


def find_duplicate_groups(rows: List[MemberRow]) -> List[DuplicateGroup]:
    """Pure extraction of validate_census()'s existing duplicate-),
    exposed on its own so a caller (e.g. the UI) can show/act on the actual GROUPS of rows
    involved, not just the per-row DUPLICATE/POSSIBLE DUPLICATE flag validate_census already
    sets. Identical grouping rules, identical precedence (an exact ID match always wins over
    a fingerprint-only match) -- this does not change validate_census's own behaviour or
    its Issues in any way; it is a read-only, side-effect-free view for the UI layer.
    Blank rows are skipped, matching validate_census."""
    id_of: dict = {}
    fp_of: dict = {}
    for r, m in enumerate(rows):
        if m.is_blank():
            continue
        mid = (m.member_id or "").strip()
        if mid:
            id_of[r] = mid
        gender = (m.gender or "").strip().upper()
        dob = parse_date(m.dob)
        if m.name.strip() and gender in ("M", "F") and dob is not None and m.salary is not None:
            fp_of[r] = f"{m.name.strip().upper()}|{gender}|{dob.toordinal()}|{m.salary}"

    id_groups = defaultdict(list)
    for r, mid in id_of.items():
        id_groups[mid].append(r)
    fp_groups = defaultdict(list)
    for r, fp in fp_of.items():
        fp_groups[fp].append(r)

    out: List[DuplicateGroup] = []
    grouped_rows: set = set()
    for mid, rs in id_groups.items():
        if len(rs) > 1:
            out.append(DuplicateGroup(kind="DUPLICATE", rows=sorted(rs)))
            grouped_rows.update(rs)
    for fp, rs in fp_groups.items():
        if len(rs) < 2:
            continue
        if any(r in grouped_rows for r in rs):
            continue   # already covered by a stronger exact-ID match -- same precedence as validate_census
        if any(not id_of.get(r) for r in rs):
            out.append(DuplicateGroup(kind="POSSIBLE", rows=sorted(rs)))
    return out



def _sa_id_warnings(m: "MemberRow", gender: str, dob: Optional[date]) -> List[str]:
    """Soft, SA-specific sanity checks on a 13-digit numeric ID: Luhn checksum, plus the
    embedded date-of-birth and gender digit against the DOB/Gender columns. Returns plain
    strings; the caller records them as 'warn'. Skipped unless the ID *looks* South-African
    (13 digits with a plausible MMDD), so other ID formats are never flagged. CONFIRM."""
    if not ENABLE_SA_ID_CHECKS:
        return []
    mid = (m.member_id or "").strip()
    if not (mid.isdigit() and len(mid) == 13):
        return []
    mm, dd = int(mid[2:4]), int(mid[4:6])
    if not (1 <= mm <= 12 and 1 <= dd <= 31):
        return []   # not an SA-style ID — leave it alone

    out: List[str] = []
    if not _luhn_ok(mid):
        out.append("ID number fails its checksum")
    if dob is not None:
        if (f"{dob.year % 100:02d}", f"{dob.month:02d}", f"{dob.day:02d}") != (mid[0:2], mid[2:4], mid[4:6]):
            out.append("ID date of birth does not match the DOB column")
    if gender in ("M", "F"):
        id_gender = "F" if mid[6] < "5" else "M"   # digits 7-10: 0000-4999 F, 5000-9999 M
        if id_gender != gender:
            out.append("ID gender digit does not match the Gender column")
    return out


def validate_census(rows: List[MemberRow], calc_date: Optional[date], valid_codes=None) -> List[Issue]:
    """Validate the whole census. Mutates each row's flag/comment fields (columns M:P) and
    returns Issues (area 'members', index = row) so the grid can tint the offending cells.
    Blank rows are skipped. A DOB/salary flag already set to 'Allow' stays allowed.

    `valid_codes` (optional): the scheme's actual category codes. When supplied, a member
    category that is in range but not one of the scheme's categories is flagged (a typo/stale
    code). When omitted, only the 1000..1019 range is enforced (backward compatible).

    Structure (2026-10-29 audit S6, behaviour unchanged): pass 1 runs the ordered rule table
    _ROW_RULES against every non-blank row; pass 2 groups rows by ID / identity fingerprint
    and sets the master flag plus duplicate messages. Rule order fixes the order of Issues and
    of the comment parts, so new rules must be appended where their output should appear."""
    if calc_date is None:
        calc_date = date.today()
    valid_set = set(valid_codes) if valid_codes is not None else None
    issues: List[Issue] = []
    identity = _CensusIdentity()

    # ---- pass 1: per-row field validation ------------------------------------------------
    for r, m in enumerate(rows):
        _reset_row_flags(m)
        if m.is_blank():
            continue
        check = _RowCheck(index=r, row=m, calc_date=calc_date, valid_set=valid_set, issues=issues,
                          gender=(m.gender or "").strip().upper(),
                          status=(m.status or "").strip().upper())
        for rule in _ROW_RULES:
            rule(check)
        identity.record(check)
        m.comment = " | ".join(check.parts)   # duplicate note (if any) is appended in pass 2

    # ---- pass 2: duplicate detection + master flag ---------------------------------------
    verdict, dup_count = _duplicate_verdicts(identity)
    _apply_master_flags(rows, verdict, dup_count, identity, issues)
    return issues


@dataclass
class _RowCheck:
    """Working state for one non-blank census row while the rules in _ROW_RULES run."""

    index: int
    row: "MemberRow"
    calc_date: date
    valid_set: Optional[set]
    issues: List[Issue]
    gender: str
    status: str
    dob: Optional[date] = None
    salary: Optional[float] = None
    parts: List[str] = field(default_factory=list)
    needs_investigation: bool = False

    def report(self, field_name: str, comment: str, message: str, severity: str = "error",
               investigate: bool = True) -> None:
        """Record one finding: `comment` goes into the row's comment column, `message` into
        the returned Issue. `investigate` drives the row's master flag."""
        self.parts.append(comment)
        self.issues.append(Issue("members", field_name, self.index, message, severity))
        if investigate:
            self.needs_investigation = True


def _reset_row_flags(m: "MemberRow") -> None:
    """Keep 'Allow' sticky on the two judgement flags; clear everything else (blank rows too)."""
    m.dob_flag = m.dob_flag if (m.dob_flag or "").strip().upper() == "ALLOW" else ""
    m.sal_flag = m.sal_flag if (m.sal_flag or "").strip().upper() == "ALLOW" else ""
    m.master_flag = ""
    m.comment = ""


def _apply_judgement(check: _RowCheck, flag_attr: str, field_name: str, reason: str) -> None:
    """DOB / salary are Investigate-or-Allow judgement columns: a reason sets 'Investigate'
    (error) unless the user already chose 'Allow' (kept, reported as a warning)."""
    m = check.row
    if not reason:
        setattr(m, flag_attr, "")
        return
    allowed = (getattr(m, flag_attr) or "").strip().upper() == "ALLOW"
    setattr(m, flag_attr, "Allow" if allowed else "Investigate")
    check.report(field_name, ("[Allowed] " if allowed else "") + reason, reason,
                 "warn" if allowed else "error", investigate=not allowed)


def _dob_reason(dob: Optional[date], calc_date: date) -> str:
    if dob is None:
        return "DOB invalid or missing"
    if dob >= calc_date:
        return "DOB is today or in the future"
    age = _age_on(calc_date, dob)
    if age < AGE_MIN:
        return f"Age below minimum ({age} < {AGE_MIN})"
    if age > AGE_MAX:
        return f"Age above maximum ({age} > {AGE_MAX})"
    return ""


def _salary_reason(sal) -> str:
    if sal is None:
        return "Salary is not numeric"
    if sal <= 0:
        return "Salary must be > 0"
    if sal < SAL_MIN:
        return f"Salary below minimum ({sal:,.0f} < {SAL_MIN:,.0f})"
    if sal > SAL_MAX:
        return f"Salary above maximum ({sal:,.0f} > {SAL_MAX:,.0f})"
    return ""


def _db_disability_problem(dis_raw: str, dis_date: Optional[date], dob: Optional[date],
                           calc_date: date):
    """(comment, message) for a DB member's disability date, or None if it is acceptable."""
    if not dis_raw:
        return "Disability date required for DB member", "Disability date is required when status is DB"
    if dis_date is None:
        return "Disability date invalid", "Disability date is not a valid date"
    if dis_date > calc_date:
        return "Disability date is in the future", "Disability date is in the future"
    if dob is not None and dis_date < dob:
        return "Disability date before date of birth", "Disability date is before date of birth"
    return None


def _rule_gender(check: _RowCheck) -> None:
    if not check.gender:
        check.report("gender", "Gender is missing", "Gender is missing")
    elif check.gender not in CMD.options("MEMBER_GENDER"):
        check.report("gender", f"Gender must be M or F (got '{check.gender}')", "Gender must be M or F")


def _rule_dob(check: _RowCheck) -> None:
    check.dob = parse_date(check.row.dob)
    _apply_judgement(check, "dob_flag", "dob", _dob_reason(check.dob, check.calc_date))


def _rule_salary(check: _RowCheck) -> None:
    check.salary = check.row.salary
    _apply_judgement(check, "sal_flag", "salary", _salary_reason(check.salary))


def _rule_status(check: _RowCheck) -> None:
    if not check.status:
        check.report("status", "Status is missing", "Status is missing")
    elif check.status not in CMD.options("MEMBER_STATUS"):
        check.report("status", f"Invalid status ({check.status})", "Invalid status — use A, DB, P, IH or S")


def _rule_disability(check: _RowCheck) -> None:
    """DB members need a sane disability date; a disability date on a non-DB member is
    contradictory (it changes how the member is split onto the product sheets) -> warning."""
    dis_raw = (check.row.date_of_disability or "").strip()
    dis_date = parse_date(dis_raw) if dis_raw else None
    if check.status == "DB":
        problem = _db_disability_problem(dis_raw, dis_date, check.dob, check.calc_date)
        if problem is not None:
            check.report("date_of_disability", *problem)
    elif dis_raw and dis_date is not None:
        msg = "Disability date present but status is not DB"
        check.report("date_of_disability", msg, msg, "warn", investigate=False)


def _rule_categories(check: _RowCheck) -> None:
    """In range, and (if the scheme's codes were supplied) actually defined."""
    for key, lbl in CATEGORY_FIELDS:
        v = getattr(check.row, key)
        if v is None or str(v).strip() == "":
            continue
        if not _valid_cat(v):
            check.report(key, f"{lbl} category invalid ({v}) - must be {CAT_MIN}-{CAT_MAX}",
                         f"{lbl} category must be {CAT_MIN}-{CAT_MAX}")
        elif check.valid_set is not None and as_num(v, as_int=True) not in check.valid_set:
            msg = f"{lbl} category {v} is not one of this scheme's categories"
            check.report(key, msg, msg)


def _rule_sa_id(check: _RowCheck) -> None:
    """Optional South-African ID sanity (warn only)."""
    for msg in _sa_id_warnings(check.row, check.gender, check.dob):
        check.report("member_id", "[ID] " + msg, msg, "warn", investigate=False)


# Ordered: fixes the order of Issues and of the comment parts for each row.
_ROW_RULES = (_rule_gender, _rule_dob, _rule_salary, _rule_status, _rule_disability,
              _rule_categories, _rule_sa_id)


class _CensusIdentity:
    """Per-row identity gathered in pass 1 for duplicate detection in pass 2."""

    def __init__(self) -> None:
        self.id_of: dict = {}      # row -> non-blank ID token
        self.fp_of: dict = {}      # row -> identity fingerprint (name|gender|dob|salary)
        self.name_of: dict = {}    # row -> display name (for duplicate messages)
        self.inv_of: dict = {}     # row -> True if the row has anything to investigate

    def record(self, check: _RowCheck) -> None:
        m, r = check.row, check.index
        mid = (m.member_id or "").strip()
        if mid:
            self.id_of[r] = mid
        if m.name.strip() and check.gender in ("M", "F") and check.dob is not None and check.salary is not None:
            self.fp_of[r] = f"{m.name.strip().upper()}|{check.gender}|{check.dob.toordinal()}|{check.salary}"
        self.name_of[r] = m.name.strip()
        self.inv_of[r] = check.needs_investigation


def _duplicate_verdicts(identity: _CensusIdentity):
    """An identical, non-blank ID is a hard DUPLICATE even if the name/salary were mistyped.
    A matching identity fingerprint with a blank ID on either side is a POSSIBLE duplicate.
    Returns (verdict by row, group size by row)."""
    id_groups = defaultdict(list)
    for r, mid in identity.id_of.items():
        id_groups[mid].append(r)
    fp_groups = defaultdict(list)
    for r, fp in identity.fp_of.items():
        fp_groups[fp].append(r)

    verdict: dict = {}
    dup_count: dict = {}
    for _mid, rs in id_groups.items():
        if len(rs) > 1:
            for r in rs:
                verdict[r] = "DUPLICATE"
                dup_count[r] = len(rs)
    for _fp, rs in fp_groups.items():
        if len(rs) < 2:
            continue
        if any(not identity.id_of.get(r) for r in rs):   # ID missing on at least one matching row
            for r in rs:
                if verdict.get(r) != "DUPLICATE":
                    verdict[r] = "POSSIBLE"
                    dup_count.setdefault(r, len(rs))
    return verdict, dup_count


def _apply_master_flags(rows, verdict: dict, dup_count: dict, identity: _CensusIdentity,
                        issues: List[Issue]) -> None:
    for r, m in enumerate(rows):
        if m.is_blank():
            continue
        v = verdict.get(r, "")
        any_inv = identity.inv_of.get(r, False)
        if v == "DUPLICATE":
            m.master_flag = "DUPLICATE"
        elif v == "POSSIBLE":
            m.master_flag = "Investigate" if any_inv else "POSSIBLE DUPLICATE"
        else:
            m.master_flag = "Investigate" if any_inv else ""

        if v == "DUPLICATE":
            nm = identity.name_of.get(r) or (m.member_id or "").strip() or "Member"
            msg = f"{nm} appears {dup_count.get(r, 2)} times"
            issues.append(Issue("members", "master_flag", r, msg, "error"))
            m.comment = (m.comment + " | " + msg) if m.comment else msg
        elif v == "POSSIBLE":
            msg = "Possible duplicate — ID missing on one side"
            issues.append(Issue("members", "master_flag", r, msg, "warn"))
            m.comment = (m.comment + " | " + msg) if m.comment else msg


# --- per-product split (Member Data -> Member Data - GLA/FC/GIP/TIP/SP) ---
# Ports CopyDataToDestinations v4 filters. Cover-to-Continue re-inclusion of DB claimants
# depends on the benefit sheet layout and is simplified here to "DB excluded" (CONFIRM):
#   GLA / FC : DB claimants excluded (by default).
#   GIP / TIP: DB claimants always excluded.
#   SP       : married members only, DB excluded; inherits the member's GLA category.
FAMILIES = ["GLA", "FC", "GIP", "TIP", "SP"]
_FAMILY_CAT = {"GLA": "gla_cat", "FC": "fc_cat", "GIP": "gip_cat", "TIP": "tip_cat", "SP": "gla_cat"}
_MARRIED = {"MARRD", "CUS MD", "MARRIED", "M", "YES", "Y", "1", "TRUE", "MARITAL STATUS = MARRIED"}


def is_db(m: MemberRow) -> bool:
    return (m.status or "").strip().upper() == "DB" or bool((m.date_of_disability or "").strip())


def is_married(m: MemberRow) -> bool:
    return (m.marital_status or "").strip().upper() in _MARRIED


def family_category(m: MemberRow, family: str):
    return getattr(m, _FAMILY_CAT.get(family, "gla_cat"), None)


def derive_members(rows, family: str):
    """Return the members that belong on the `family` product sheet, applying the v4
    filters. Read-only view onto the master rows (same MemberRow objects)."""
    out = []
    for m in rows:
        if m.is_blank():
            continue
        if family == "SP":
            if not is_married(m) or is_db(m):
                continue
        elif is_db(m):          # GLA / FC / GIP / TIP: DB excluded (CTC simplified)
            continue
        out.append(m)
    return out


# --- the member-data "book": a master sheet + editable per-product sheets ---
from copy import deepcopy as _deepcopy

MASTER_SHEET = "Member Data"
PRODUCT_SHEETS = [f"Member Data - {f}" for f in FAMILIES]   # GLA/FC/GIP/TIP/SP
ALL_SHEETS = [MASTER_SHEET] + PRODUCT_SHEETS

# Per-sheet columns, transcribed from the Tender Summary tool's actual sheets (row-2 headers).
# Each column is (attr, header, kind); attr=None marks a CALCULATED cover column that the
# pricing engine fills downstream (shown read-only/blank in the app). kinds: text|int|num|
# date|flag|ro|calc. The per-product sheets differ from the master and from each other — that
# is the whole point (they were all showing the master's columns before).
_MASTER_COLS = [
    ("name", "Member Name", "text"), ("member_id", "ID number", "text"), ("gender", "Gender", "text"),
    ("dob", "Date of Birth", "date"), ("salary", "Annual salary", "num"), ("status", "Status", "text"),
    ("date_of_disability", "Date of Disability", "date"), ("gla_cat", "GLA Category", "int"),
    ("fc_cat", "FC Category", "int"), ("gip_cat", "GIP Category", "int"), ("tip_cat", "TIP Category", "int"),
    ("marital_status", "Marital Status", "text"), ("dob_flag", "DOB Flag", "flag"),
    ("sal_flag", "Salary Flag", "flag"), ("master_flag", "Flag", "ro"), ("comment", "Comment", "ro"),
]
_GLA_COLS = [
    ("name", "Member Name", "text"), ("member_id", "ID number", "text"), ("gender", "Gender", "text"),
    ("dob", "Date of Birth", "date"), ("salary", "Annual salary", "num"),
    ("category_flag", "Category Flag", "int"), ("status", "Status", "text"),
    ("date_of_disability", "Date of Disability", "date"),
    (None, "GLA", "calc"), (None, "LSDB", "calc"), (None, "CI", "calc"), (None, "Spouse's Life Cover", "calc"),
    (None, "Spouse's DB", "calc"), (None, "Dismemberment", "calc"), (None, "Accident Death", "calc"),
    (None, "Accident DB", "calc"), (None, "Terminal Illness", "calc"), (None, "Non Reduced", "calc"),
    (None, "Reduced", "calc"), (None, "Spouse's & Children's Or Educ Guardian", "calc"),
    ("nra", "NRA", "int"), ("dob_flag", "DOB Flag", "flag"), ("sal_flag", "Salary Flag", "flag"),
    ("master_flag", "Flag", "ro"), ("comment", "Comment", "ro"),
]
_FC_COLS = [
    ("name", "Member Name", "text"), ("member_id", "ID number", "text"), ("gender", "Gender", "text"),
    ("dob", "Date of Birth", "date"), ("salary", "Annual salary", "num"),
    ("category_flag", "Category Flag", "int"), ("status", "Status", "text"),
    ("date_of_disability", "Date of Disability", "date"), ("nra", "NRA", "int"),
    ("dob_flag", "DOB Flag", "flag"), ("sal_flag", "Salary Flag", "flag"),
    ("master_flag", "Flag", "ro"), ("comment", "Comment", "ro"),
]
_GIP_COLS = [
    ("name", "Member Name", "text"), ("member_id", "ID number", "text"), ("gender", "Gender", "text"),
    ("dob", "Date of Birth", "date"), ("salary", "Annual salary", "num"),
    ("hcc_waiver", "HCC Waiver", "text"), ("category_flag", "Category Flag", "int"),
    ("nra", "NRA", "int"), ("waiver_pct", "Waiver %", "num"),
    ("dob_flag", "DOB Flag", "flag"), ("sal_flag", "Salary Flag", "flag"),
    ("master_flag", "Flag", "ro"), ("comment", "Comment", "ro"),
]
_TIP_COLS = list(_GIP_COLS)   # TIP sheet is identical to GIP
_SP_COLS = [
    ("name", "Member Name", "text"), ("member_id", "ID number", "text"), ("gender", "Gender", "text"),
    ("dob", "Date of Birth", "date"), ("salary", "Annual salary", "num"),
    ("category_flag", "Category Flag", "int"), ("status", "Status", "text"),
    ("date_of_disability", "Date of Disability", "date"),
    (None, "Spouse's Life Cover", "calc"), (None, "Spouse's DB", "calc"),
    ("dob_flag", "DOB Flag", "flag"), ("sal_flag", "Salary Flag", "flag"),
    ("master_flag", "Flag", "ro"), ("comment", "Comment", "ro"),
]

MEMBER_SHEET_COLUMNS = {
    MASTER_SHEET: _MASTER_COLS,
    "Member Data - GLA": _GLA_COLS,
    "Member Data - FC": _FC_COLS,
    "Member Data - GIP": _GIP_COLS,
    "Member Data - TIP": _TIP_COLS,
    "Member Data - SP": _SP_COLS,
}


def columns_for(sheet):
    """The (attr, header, kind) column list for a member sheet (defaults to the master)."""
    return MEMBER_SHEET_COLUMNS.get(sheet, _MASTER_COLS)


def new_member_book():
    """A fresh set of member-data sheets, each an independent (editable) row list."""
    return {name: [] for name in ALL_SHEETS}


def copy_master_to_sheets(book, families=None):
    """Populate the chosen per-product sheets from the master, applying the split filters
    (DB excluded; SP married-only) and stamping each copy's Category Flag from the member's
    category for that product. `families` is an iterable of family codes (subset of FAMILIES);
    None means all. Mirrors the Tender Summary 'Copy data to destinations'. The copies are
    independent rows you can then edit per sheet."""
    master = book.get(MASTER_SHEET, [])
    chosen = list(FAMILIES) if families is None else [f for f in FAMILIES if f in set(families)]
    for fam in chosen:
        sheet = f"Member Data - {fam}"
        cat_attr = _FAMILY_CAT.get(fam, "gla_cat")
        rows = []
        for m in derive_members(master, fam):
            from core.member_lineage import (
                ROW_ORIGIN_LEGACY_BASELINE,
                ROW_ORIGIN_MASTER_DERIVED,
                ensure_member_identity,
            )

            ensure_member_identity(
                m,
                row_origin=ROW_ORIGIN_LEGACY_BASELINE,
            )

            c = _deepcopy(m)
            c.parent_member_row_id = m.member_row_id
            c.row_origin = ROW_ORIGIN_MASTER_DERIVED
            c.category_flag = getattr(m, cat_attr, None)   # the product's category becomes Category Flag
            rows.append(c)
        book[sheet] = rows
    return chosen

# Families with their own per-member NRA column on their "Member Data - <family>" sheet,
# mapped to the product code used for quote.benefit()/quote.allocation lookups. Member
# Data - SP deliberately has no entry: Spouse-GLA/-LSDB's Custom NRA reuses the member's own
# GLA-sheet NRA value instead (OpenItems #15, already resolved) - there is nothing to check
# on the SP sheet itself.
NRA_MEMBER_FAMILIES = {"GLA": "GLA", "FC": "FC", "GIP": "GIP", "TIP": "TIP"}


def validate_custom_nra(quote, categories) -> List[Issue]:
    """Business-confirmed (2026-09-09, OpenItems #14): a member's per-member NRA is
    consumed downstream whenever their allocated category has Custom/Custom NRA selected
    at the category level - so it must be populated in that case. Resolves the open
    question left by rules/category_master_data.nra_is_custom()'s own docstring, which
    flagged this as an unconfirmed NEW cross-sheet requirement (OpenItems #1b).

    Deliberately NOT a numeric range/list check on the per-member NRA value itself - that
    remains unbuilt (OpenItems #14's other sub-item), since TT-confirmed via xlwings + the
    TT's own Data_Validation_GLA/FC VBA macros that no such validation exists anywhere in
    the live tool. Only "must be populated when the category is Custom" is checked here -
    a real, business-confirmed requirement distinct from "must be in some range"."""
    out: List[Issue] = []
    for family, product_code in NRA_MEMBER_FAMILIES.items():
        sheet = f"Member Data - {family}"
        rows = quote.members.get(sheet, [])
        for r, m in enumerate(rows):
            if m.is_blank() or m.category_flag is None:
                continue
            cat_code = m.category_flag
            if categories.get(cat_code) is None:
                continue   # a stale/invalid category code is member_data's own concern, not this check's
            obj = quote.benefit(product_code, cat_code)
            if obj is None:
                continue   # product not actually allocated to this category - nothing to check
            cat_nra = getattr(obj, "nra", None)
            if cat_nra is None or not CMD.nra_is_custom(cat_nra):
                continue   # category NRA is a normal numeric value - no per-member requirement
            if m.nra is None or (isinstance(m.nra, str) and not m.nra.strip()):
                out.append(Issue("members", "nra", r,
                                 f"{family} category {cat_code} has Custom NRA selected - "
                                 f"this member's own NRA is required.", "error"))
    return out


def fc_covered_population_stats(quote):
    """2026-09-29 (Extended Family Cover audit): TT-confirmed the live tool's 'Extended
    Family - Benefits' sheet shows two scheme-wide, non-category-specific figures -
    '% Males' and 'Average Annual Salary' - identical across every category block,
    always computed (never a user-editable/DV cell), sourced from 'FC - Pricing Outputs'!
    C11/C14 <- 'FC'!E1/D1 and D4 = FC's own 'covered population' formulas over
    Member Data - FC:
        Covered  = Product Active (member's own FC category is allocated) AND
                   NOT above ceasing age, where
        ceasing_age = deferred_retirement_age  if (deferred_retirals=="Yes" and status!="DB")
                      else NRA
        NRA         = the member's own per-member NRA override if the category's NRA is
                      the Custom sentinel (CMD.nra_is_custom), else the category's flat NRA
        age         = age at quote.scheme.calc_date (a whole-year age, matching TT's
                      (Comm_Date-DOB)/365.25 truncated via TT's own downstream INT/FLOOR
                      usage elsewhere - re-using _age_on() for consistency with the rest
                      of this module's age handling)
    % Males       = count(covered, gender=="M") / count(covered)
    Average Salary = sum(covered.salary or 0) / count(covered)   (blank salary treated as
                      0 in the numerator only, matching TT's SUMIFS/COUNTIFS pair, which
                      does not exclude blank-salary members from the denominator)

    Returns (pct_male, avg_salary) as Optional[float] - both None if there is no covered
    population (mirrors TT's IFERROR(...,"")/IFERROR(...,0) fallbacks). Deliberately
    read-only/display-only: TT never lets a user override these two cells directly (no
    Data Validation, no VBA write-back found on 'Extended Family - Benefits'!D8/D9 or
    their per-category equivalents), so this is the sole source of these values - the UI
    should not offer them as editable fields (see ui/detail_page.py's _build_extfc())."""
    calc_date = quote.scheme.calc_date
    if calc_date is None:
        return None, None

    rows = quote.members.get("Member Data - FC", [])
    male_count = 0
    total_count = 0
    salary_sum = 0.0

    for m in rows:
        if m.is_blank() or m.fc_cat is None:
            continue
        cat_code = m.fc_cat
        if not quote.is_allocated("FC", cat_code):
            continue
        obj = quote.benefit("FC", cat_code)
        if obj is None:
            continue

        cat_nra = getattr(obj, "nra", None)
        if cat_nra is not None and CMD.nra_is_custom(cat_nra):
            nra = m.nra
        else:
            nra = cat_nra
        if nra is None or (isinstance(nra, str) and not nra.strip()):
            continue   # no resolvable NRA - can't determine ceasing age, skip (defensive)
        try:
            nra = float(nra)
        except (TypeError, ValueError):
            continue

        status = (m.status or "").strip().upper()
        deferred = str(getattr(obj, "deferred_retirals", False)).strip().lower() in ("true", "yes", "1")
        if deferred and status != "DB":
            ceasing_age = getattr(obj, "deferred_retirement_age", None)
            if ceasing_age is None:
                ceasing_age = nra
        else:
            ceasing_age = nra

        dob = parse_date(m.dob)
        if dob is None:
            continue
        age = _age_on(calc_date, dob)
        if age > ceasing_age:
            continue   # above ceasing age - not part of the covered population

        total_count += 1
        if (m.gender or "").strip().upper() == "M":
            male_count += 1
        sal = m.salary
        salary_sum += float(sal) if isinstance(sal, (int, float)) and not isinstance(sal, bool) else 0.0

    if total_count == 0:
        return None, None
    return (male_count / total_count, salary_sum / total_count)
# built-by: bulkfix32
# built-by: bulkfix32b
