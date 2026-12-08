"""Terminal Illness Cover. Fields verbatim from QFieldMap('Terminal Illness Cover').

Rules applied: cover type (Set equal to GLA Cover / Multiple / Cover in member data); the
benefit multiple (0-10) is only enabled when cover type is Multiple; maximum cover capped at
45,000,000.

2026-09-10 (Terminal Illness Cover rows 131-141 pass): migrated Cover Type's dropdown off
hardcoded rules/validation_lists.py onto the parquet-backed rules/category_master_data.py,
same pattern as every other product this session. Confirmed via direct xlwings read that
Max_Multiple_TI=10.0 and Max_Cover_TI=45,000,000 match the pre-existing
CMD.benefit_multiple_max()/CMD.max_cover_cap() values exactly (no drift, hard error not soft/warn).

While migrating, found (and fixed) the SAME casing-drift bug already caught twice this
session (GLA's COVER_TYPES_STD, 2026-09-10): the master workbook's COVER_TYPES_TIC column
carried a stale 'Cover in Member Data' instead of the live TT's actual 'Cover in member
data' (confirmed via the Cover_TI named range). Prompted a full audit of all 39
option_groups in the master workbook against every VL.* constant, which also caught the
identical bug in COVER_TYPES_EAC and COVER_TYPES_SC (both still unmigrated products,
Education and S&C Income Cover) - all fixed in the master workbook and parquet regenerated
in the same pass, so those two products won't hit this bug when their turn comes. The
audit's other two "mismatches" (NRA_CHOICES / NRA_CHOICES_GIPTIP) were confirmed NOT bugs:
the parquet correctly includes the literal 'Custom'/'Custom NRA' sentinel (matching the live
TT's 'Input Lists'!$R$8:$R$19 read from an earlier session); the old validation_lists.NRA_CHOICES was the stale
one and should not be trusted for any not-yet-migrated product's NRA field.

Added the TT-confirmed blank-category defaults that were previously missing on this
product: Benefit Multiple=2, Maximum Cover=45,000,000. (Cover Type's own default of "Set
equal to GLA Cover" was already correct in the dataclass — this is the one product so far
where the master workbook's Fields sheet also already carried a matching default, though
the code did not yet source it from there.)
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from core.coerce import as_bool, as_num


@dataclass
class TerminalIllnessCategory:
    category_name: str = ""
    cover_type: str = "Set equal to GLA Cover"
    benefit_multiple: Optional[float] = None
    maximum_cover: Optional[float] = None
    first_year_of_cover: bool = False
    spread_initial_year_cost: bool = False
    initial_year_cost_spread_already: bool = False


FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_TIC")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, default=2.0),
    FieldSpec("maximum_cover", "Maximum cover", "Cover amounts", "num", numtype="float", default=45000000.0),
    FieldSpec("first_year_of_cover", "First year of cover", "Additional selections", "bool"),
    FieldSpec("spread_initial_year_cost", "Spread initial-year cost", "Additional selections", "bool"),
    FieldSpec("initial_year_cost_spread_already", "Initial-year cost already spread", "Additional selections", "bool"),
]


class TerminalIllness(Product):
    code = "Terminal Illness Cover"
    name = "Terminal Illness Cover"
    fields = FIELDS

    def new(self):
        return TerminalIllnessCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return TerminalIllnessCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=str(f.get("cover_type", "Set equal to GLA Cover") or "Set equal to GLA Cover"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover=as_num(f.get("maximum_cover"), as_int=False),
            first_year_of_cover=as_bool(f.get("first_year_of_cover")),
            spread_initial_year_cost=as_bool(f.get("spread_initial_year_cost")),
            initial_year_cost_spread_already=as_bool(f.get("initial_year_cost_spread_already")),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields, c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("Terminal Illness Cover"))
        cap, soft = CMD.max_cover_cap("Terminal Illness Cover")
        out += rules.check_amount(self.code, c, i, "maximum_cover", "Maximum cover", maximum=cap, soft=soft)
        return out


PRODUCT = TerminalIllness()
