"""The product framework. Every product subclasses `Product` and lives in its own file.
The UI and validation know only this interface, never a specific product — which is
why adding a product touches no shared code.

Two framework concepts make the tool match the workbook's Main Menu behaviour without
duplicating blocks:

  • Variant  — one backend product can present several *frontends*. LSDB (Standalone /
               Accelerator), CI (Standalone / Accelerator) and Education (Educate a
               Child / Education Guardian) are each ONE product whose variant changes
               the label, an optional benefit `basis`, and — if a field is tagged —
               which fields appear. This replaces the old "two physical blocks".

  • Benefit reveal — a field can declare `visible_when(category)` so option fields only
               appear once their controlling toggle is on (e.g. a deferred-retirement
               age only when "deferred retirals" is Yes). This mirrors the workbook's
               `_Input_Select` area revealing detail rows."""
from dataclasses import dataclass
from typing import Optional, List, Callable, Set, Any

# Sentinel so a field can distinguish "no default declared" (use the dataclass default)
# from an explicit default of None/0/"".
_UNSET = object()


@dataclass
class Variant:
    """One selectable frontend of a product (a Main-Menu choice other than 'Off')."""
    key: str                       # stable id, e.g. "standalone"
    label: str                     # what the user selects/sees, e.g. "Standalone"
    basis: Optional[str] = None    # benefit basis fed downstream (the workbook's
                                   # D189:W189 value, e.g. "Multiple" / "Guardian")


@dataclass
class FieldSpec:
    """One benefit field = one row on the product grid."""
    key: str                       # attribute name on the category object AND the JSON key
    label: str                     # what the user sees
    section: str                   # focus-tag grouping (visual banding)
    kind: str                      # 'name' | 'bool' | 'num' | 'text'
    choices: Optional[List] = None         # for dropdowns (text with a fixed set)
    numtype: Optional[str] = None          # 'int' | 'float' for numeric fields
    variants: Optional[Set[str]] = None    # if set, show ONLY for these variant keys
    visible_when: Optional[Callable[[Any], bool]] = None   # benefit reveal predicate (hides the row)
    enabled_when: Optional[Callable[[Any], bool]] = None   # dependency: shown but greyed/disabled until true
    editable: bool = False                 # for choice fields: allow a custom typed value (e.g. NRA "Custom")
    default: Any = _UNSET                  # optional pre-fill: shown on the product page for
                                           # a new cell AND written to unused CTR categories.
                                           # Leave unset to fall back to the dataclass default.

    @property
    def has_default(self) -> bool:
        return self.default is not _UNSET

    def applies_to_variant(self, variant_key: Optional[str]) -> bool:
        """A field with no `variants` shows for every variant; otherwise only its own."""
        return self.variants is None or variant_key in self.variants

    def is_revealed(self, category) -> bool:
        """True unless a `visible_when` predicate says to hide the row for this category."""
        return self.visible_when is None or bool(self.visible_when(category))

    def is_enabled(self, category) -> bool:
        """True unless an `enabled_when` dependency is unmet — then the row is shown but the
        grid greys it out and blocks editing (the workbook's 'grey until the controlling
        field is ticked' behaviour)."""
        return self.enabled_when is None or bool(self.enabled_when(category))


# Every category grid starts with the category-name row, then the product's fields.
NAME_SPEC = FieldSpec("category_name", "Category name", "Identity", "name")


class Product:
    """Base class. Subclass per product; set code/name/fields; implement the 3 methods."""
    code: str = ""                    # canonical code, e.g. "GLA" (the QAllCanon key)
    name: str = ""                    # display name, e.g. "Group Life Assurance"
    fields: List[FieldSpec] = []      # benefit fields (the name row is added automatically)
    variants: List[Variant] = []      # empty => a plain on/off product

    # --- variants ---
    def has_variants(self) -> bool:
        return bool(self.variants)

    def default_variant(self) -> Optional[str]:
        return self.variants[0].key if self.variants else None

    def variant(self, key) -> Optional[Variant]:
        return next((v for v in self.variants if v.key == key), None)

    def variant_label(self, key) -> str:
        v = self.variant(key)
        return v.label if v else self.name

    def basis_for(self, key) -> Optional[str]:
        v = self.variant(key)
        return v.basis if v else None

    # --- fields / grid rows ---
    def fields_for(self, variant_key=None) -> List[FieldSpec]:
        """This product's fields that apply to the given variant."""
        return [f for f in self.fields if f.applies_to_variant(variant_key)]

    def grid_rows(self, variant_key=None) -> List[FieldSpec]:
        """All rows for the grid: the name row plus the variant's fields.
        (No `visible_when` filtering — that is per-category; see `visible_rows`.)"""
        return [NAME_SPEC] + self.fields_for(variant_key)

    def visible_rows(self, category, variant_key=None) -> List[FieldSpec]:
        """Rows to actually show for one category: variant fields with revealed toggles."""
        return [NAME_SPEC] + [f for f in self.fields_for(variant_key) if f.is_revealed(category)]

    # --- the three things every product must provide ---
    def new(self):
        """Return a fresh, empty category object for this product."""
        raise NotImplementedError

    def new_for(self, variant_key=None):
        """`new()`, plus stamping the variant (for variant products) and applying any
        FieldSpec `default=` overrides. This is the single place a fresh benefit cell is
        built, so whatever defaults it produces are what the product page shows AND what the
        CTR writes into unused categories — the two can never drift."""
        c = self.new()
        if hasattr(c, "variant"):
            c.variant = variant_key if variant_key is not None else self.default_variant()
        for f in self.fields_for(variant_key):
            if f.has_default and hasattr(c, f.key):
                setattr(c, f.key, f.default)
        return c

    def from_tile(self, tile: dict):
        """Build a category object from one JSON category tile."""
        raise NotImplementedError

    def validate_fields(self, category, index: int) -> List:
        """Return a list of Issue for this product's own field rules
        (category-name rules are handled centrally in validation.py)."""
        return []
