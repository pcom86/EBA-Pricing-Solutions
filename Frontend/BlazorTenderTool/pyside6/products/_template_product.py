"""TEMPLATE — copy this file to add a new product (LSDB, CI, FC, GIP, TIP, ...).

Steps to add a product:
  1. Copy this file to e.g. products/lsdb.py
  2. Rename the dataclass + class, set `code`/`name`, and list the product's FIELDS
     (take the field keys + kinds from the workbook's QFieldMap for that product).
  3. Fill in from_tile() and validate_fields().
  4. In products/__init__.py, import its PRODUCT and add it to the PRODUCTS list.
That is the whole job — no UI or engine changes. The grid, the JSON import, the
validation panel and the .ctr export (when added) all pick it up automatically.

This example is intentionally NOT registered. It exists so the generic machinery is
exercised by a second product in the tests, and as a ready-made starting point.
"""
from dataclasses import dataclass
from typing import Optional, List

from products.base import Product, FieldSpec
from core.models import Issue
from core.coerce import as_bool, as_num

AMOUNT_MAX = 1_000_000   # CONFIRM


@dataclass
class ExampleCategory:
    category_name: str = ""
    active: bool = True
    tier: str = "Standard"
    amount: Optional[float] = None
    note: str = ""


FIELDS: List[FieldSpec] = [
    FieldSpec("active", "Active", "Structure", "bool"),
    FieldSpec("tier", "Tier", "Structure", "text", choices=["Standard", "Enhanced"]),
    FieldSpec("amount", "Amount", "Structure", "num", numtype="float"),
    FieldSpec("note", "Note", "Additional selections", "text"),
]


class ExampleProduct(Product):
    code = "EXAMPLE"
    name = "Example product (template)"
    fields = FIELDS

    def new(self):
        return ExampleCategory()

    def from_tile(self, tile: dict) -> ExampleCategory:
        f = tile.get("fields", {}) or {}
        return ExampleCategory(
            category_name=str(tile.get("category_name", "")),
            active=as_bool(f.get("active")),
            tier=str(f.get("tier", "Standard") or "Standard"),
            amount=as_num(f.get("amount"), as_int=False),
            note=str(f.get("note", "") or ""),
        )

    def validate_fields(self, c: ExampleCategory, i: int) -> List[Issue]:
        out: List[Issue] = []
        if c.amount is None:
            out.append(Issue(self.code, "amount", i, "Amount is required."))
        elif not (0 < c.amount <= AMOUNT_MAX):
            out.append(Issue(self.code, "amount", i, f"Must be between 0 and {AMOUNT_MAX:g}."))
        return out


PRODUCT = ExampleProduct()
