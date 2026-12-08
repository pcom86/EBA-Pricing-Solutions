"""A Quote — one full configuration priced against the scheme's categories.

A scheme has up to 6 quotes. Each quote owns its product scheme codes, its chosen
variant per product, the product x category allocation (the tick matrix), the benefit
fields for each allocated (product, category) cell, and its own census. A product is
"in scope" exactly when it has at least one category ticked — there is no separate
selection step. A new quote can start blank or be duplicated from any earlier quote."""
from dataclasses import dataclass, field
from copy import deepcopy
from typing import Dict, Set, List

import products
from core.selection import Selection
from rules.member_data import MemberRow, new_member_book
from core.models import SchemeInputs
from benefits.premium_refund import PremiumRefund


@dataclass
class Quote:
    name: str = "Quote 1"
    scheme: SchemeInputs = field(default_factory=SchemeInputs)      # this quote's own scheme sheet
    scheme_codes: Dict[str, str] = field(default_factory=dict)        # product -> scheme code
    pref_variant: Dict[str, str] = field(default_factory=dict)        # product -> chosen variant key
    selection: Selection = field(default_factory=Selection.all_off)   # derived: on iff allocated
    allocation: Dict[str, Set[int]] = field(default_factory=dict)     # product -> {category codes}
    benefits: Dict[str, Dict[int, object]] = field(default_factory=dict)  # product -> {cat code -> obj}
    benefit_details: Dict[str, Dict[int, object]] = field(default_factory=dict)  # rich GIP/TIP/Ext-FC editor data
    locked: Dict[str, Set[int]] = field(default_factory=dict)   # product -> cat codes allocated from the tender (not un-tickable on Setup)
    members: Dict[str, list] = field(default_factory=new_member_book)     # sheet name -> row list
    member_lineage: dict = field(default_factory=dict)                    # member-data lineage branch metadata
    premium_refund: PremiumRefund = field(default_factory=PremiumRefund)  # PRO block (Quote sheet C42:F49)

    # -- duplication (copy-from-any-previous-quote) --
    def duplicate(self, new_name: str) -> "Quote":
        from core.member_lineage import (
            branch_quote_lineage,
            ensure_quote_lineage,
        )

        source_lineage = ensure_quote_lineage(self)
        q = deepcopy(self)
        q.name = new_name
        q.member_lineage = branch_quote_lineage(source_lineage)
        return q

    # -- variant --
    def variant_of(self, product_code: str):
        prod = products.get(product_code)
        default = prod.default_variant() if prod else None
        if self.selection.is_on(product_code):
            return self.selection.variant(product_code) or self.pref_variant.get(product_code) or default
        return self.pref_variant.get(product_code) or default

    def set_variant(self, product_code: str, key) -> None:
        self.pref_variant[product_code] = key
        if self.selection.is_on(product_code):
            self.selection.turn_on(product_code, key)
        for obj in self.benefits.get(product_code, {}).values():
            if hasattr(obj, "variant"):
                obj.variant = key

    # -- allocation + benefits stay in step; selection follows allocation --
    def is_allocated(self, product_code: str, cat_code: int) -> bool:
        return cat_code in self.allocation.get(product_code, set())

    def is_locked(self, product_code: str, cat_code: int) -> bool:
        """True if this cell was allocated from the tender (managed via Re-allocate, not the
        Setup ticks)."""
        return cat_code in self.locked.get(product_code, set())

    def set_allocated(self, product_code: str, cat_code: int, on: bool) -> None:
        cats = self.allocation.setdefault(product_code, set())
        if (cat_code in cats) == bool(on):
            return                         # no real change — avoid needless churn/signals
        if on:
            cats.add(cat_code)
        else:
            cats.discard(cat_code)
        self._reconcile_selection(product_code)
        self.sync(product_code)

    def _reconcile_selection(self, product_code: str) -> None:
        has = bool(self.allocation.get(product_code))
        if has and not self.selection.is_on(product_code):
            self.selection.turn_on(product_code, self.variant_of(product_code))
        elif not has and self.selection.is_on(product_code):
            self.selection.turn_off(product_code)

    def sync(self, product_code: str = None) -> None:
        """Ensure every allocated category has a benefit cell. This is deliberately
        NON-DESTRUCTIVE: unticking a category no longer deletes its benefit data, so
        re-ticking it restores the values the doer already entered (and it removes the
        delete/recreate churn that made toggling fragile). Stale cells for unticked
        categories are ignored everywhere (export, validation and the grids all read the
        allocation, not the raw benefits map); `prune` removes them if ever needed."""
        codes = [product_code] if product_code else list(self.allocation.keys())
        for code in codes:
            prod = products.get(code)
            if prod is None:
                continue
            cell = self.benefits.setdefault(code, {})
            if not self.selection.is_on(code):
                continue                   # product is off: keep whatever cells exist
            variant = self.variant_of(code)
            for cat_code in self.allocation.get(code, set()):
                if cat_code not in cell:
                    cell[cat_code] = prod.new_for(variant)

    def prune(self, product_code: str = None) -> None:
        """Drop benefit cells whose category is no longer allocated. Not called on a tick
        (so data survives a toggle); used when a category is removed from the scheme."""
        codes = [product_code] if product_code else list(self.benefits.keys())
        for code in codes:
            allocated = self.allocation.get(code, set())
            cell = self.benefits.get(code, {})
            for cat_code in list(cell.keys()):
                if cat_code not in allocated:
                    del cell[cat_code]

    def drop_category(self, cat_code: int) -> None:
        """Forget a category everywhere in this quote (allocation ticks + benefit cells +
        tender lock + rich benefit details). Used when the scheme removes a category so no
        stale code is left behind."""
        for cats in self.allocation.values():
            cats.discard(cat_code)
        for cats in self.locked.values():
            cats.discard(cat_code)
        for cell in self.benefits.values():
            cell.pop(cat_code, None)
        for cell in self.benefit_details.values():
            cell.pop(cat_code, None)

    def benefit(self, product_code: str, cat_code: int):
        return self.benefits.get(product_code, {}).get(cat_code)
