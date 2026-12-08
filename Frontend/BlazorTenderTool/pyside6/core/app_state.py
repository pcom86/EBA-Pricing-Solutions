"""The application state — pure, no Qt, so it is unit-testable.

Holds the shared category spine and the list of quotes (up to 6); each quote now owns its
own scheme sheet. `state.scheme` proxies to the active quote's scheme so existing callers
keep working. The UI reads and mutates this; all rules live in validation.py and the product
files. Adding or removing a category here keeps every quote's allocation and benefits in step."""
from copy import deepcopy
from dataclasses import dataclass, field
from typing import List

from core.models import SchemeInputs
from core.categories import CategorySet
from core.quote import Quote
from core.constants import MAX_QUOTES


@dataclass
class SchemeState:
    categories: CategorySet = field(default_factory=CategorySet)
    quotes: List[Quote] = field(default_factory=lambda: [Quote(name="Quote 1")])
    active: int = 0
    summary: dict = field(default_factory=dict)   # last JSON import payload (for the dashboard)

    # -- scheme sheet is per-quote; expose the active quote's as state.scheme --
    @property
    def scheme(self) -> SchemeInputs:
        return self.active_quote().scheme

    @scheme.setter
    def scheme(self, value: SchemeInputs) -> None:
        self.active_quote().scheme = value

    # -- quotes --
    def active_quote(self) -> Quote:
        self.active = max(0, min(self.active, len(self.quotes) - 1))
        return self.quotes[self.active]

    def can_add_quote(self) -> bool:
        return len(self.quotes) < MAX_QUOTES

    def add_quote(self) -> Quote:
        if not self.can_add_quote():
            return self.active_quote()
        q = Quote(name=f"Quote {len(self.quotes) + 1}")
        q.scheme = deepcopy(self.active_quote().scheme)   # inherit the current scheme as a start
        self.quotes.append(q)
        self.active = len(self.quotes) - 1
        return q

    def duplicate_active(self) -> Quote:
        if not self.can_add_quote():
            return self.active_quote()
        q = self.active_quote().duplicate(f"Quote {len(self.quotes) + 1}")
        self.quotes.append(q)
        self.active = len(self.quotes) - 1
        return q

    def remove_quote(self, i: int) -> None:
        if len(self.quotes) > 1 and 0 <= i < len(self.quotes):
            del self.quotes[i]
            self.active = min(self.active, len(self.quotes) - 1)

    def set_active(self, i: int) -> None:
        if 0 <= i < len(self.quotes):
            self.active = i

    # -- categories (shared spine) --
    def add_category(self, name: str = ""):
        cat = self.categories.add(name)
        if cat is not None:
            for q in self.quotes:
                q.sync()
        return cat

    def remove_category(self, code: int) -> None:
        self.categories.remove(code)
        for q in self.quotes:
            q.drop_category(code)          # clears ticks AND benefit cells for that category
            q.sync()

    def rename_category(self, code: int, name: str) -> None:
        self.categories.rename(code, name)

    def set_category_count(self, n: int) -> None:
        from core.constants import MAX_CATEGORIES
        n = max(0, min(MAX_CATEGORIES, n))
        while self.categories.count < n:
            self.add_category()
        while self.categories.count > n:
            self.remove_category(self.categories.items[-1].code)

    def add_quote_ported(self, ben_from, mem_from):
        """Create a quote copying the benefit structure from `ben_from` (Quote or None)
        and the census from `mem_from` (Quote or None). None = start blank/empty."""
        from copy import deepcopy
        if not self.can_add_quote():
            return self.active_quote()
        q = Quote(name=f"Quote {len(self.quotes) + 1}")
        q.scheme = deepcopy(self.active_quote().scheme)   # start from the current scheme sheet
        if ben_from is not None:
            q.selection = deepcopy(ben_from.selection)
            q.allocation = deepcopy(ben_from.allocation)
            q.scheme_codes = deepcopy(ben_from.scheme_codes)
            q.pref_variant = deepcopy(ben_from.pref_variant)
            q.benefits = deepcopy(ben_from.benefits)
            q.benefit_details = deepcopy(ben_from.benefit_details)
            q.locked = deepcopy(ben_from.locked)
            q.premium_refund = deepcopy(ben_from.premium_refund)
        if mem_from is not None:
            from core.member_lineage import (
                branch_quote_lineage,
                ensure_quote_lineage,
            )

            q.members = deepcopy(mem_from.members)
            q.member_lineage = branch_quote_lineage(
                ensure_quote_lineage(mem_from)
            )
        self.quotes.append(q)
        self.active = len(self.quotes) - 1
        return q
