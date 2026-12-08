"""The scheme-wide category spine.

In the workbook, categories are defined once (`Number_of_Categories`, codes 1000..1019)
and every product and every member references them. This is that single list — the
'5 categories' a scheme has, which products then opt into and members are tagged with.
Pure data, no Qt."""
from dataclasses import dataclass, field
from typing import List, Optional

from core.constants import FIRST_CATEGORY_CODE, MAX_CATEGORIES


@dataclass
class Category:
    """One scheme category. `code` is the workbook's internal code (1000+)."""
    code: int
    name: str = ""


@dataclass
class CategorySet:
    """The scheme's categories, in order. Codes are assigned from FIRST_CATEGORY_CODE."""
    items: List[Category] = field(default_factory=list)

    # -- queries --
    @property
    def count(self) -> int:
        return len(self.items)

    def codes(self) -> List[int]:
        return [c.code for c in self.items]

    def get(self, code: int) -> Optional[Category]:
        return next((c for c in self.items if c.code == code), None)

    def name_of(self, code: int) -> str:
        c = self.get(code)
        return c.name if c else ""

    # -- edits --
    def add(self, name: str = "") -> Optional[Category]:
        """Give the new category the lowest free code in the fixed workbook window
        [FIRST_CATEGORY_CODE .. FIRST_CATEGORY_CODE+MAX_CATEGORIES-1] (1000..1019). Reusing
        a freed slot keeps every category flag inside 1000..1019 — the member-data sheets
        tag members with these flags, so they must never drift above the window (the old
        max()+1 scheme could, once slots had been added and removed)."""
        if len(self.items) >= MAX_CATEGORIES:
            return None
        used = set(self.codes())
        code = next((c for c in range(FIRST_CATEGORY_CODE, FIRST_CATEGORY_CODE + MAX_CATEGORIES)
                     if c not in used), None)
        if code is None:
            return None
        cat = Category(code, name or f"Category {len(self.items) + 1}")
        self.items.append(cat)
        return cat

    def remove(self, code: int) -> None:
        self.items = [c for c in self.items if c.code != code]

    def rename(self, code: int, name: str) -> None:
        c = self.get(code)
        if c:
            c.name = name

    @classmethod
    def of(cls, *names: str) -> "CategorySet":
        """Convenience builder: CategorySet.of('All staff', 'Executives')."""
        cs = cls()
        for n in names:
            cs.add(n)
        return cs
