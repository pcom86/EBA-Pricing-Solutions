"""Which products are in scope for this quote, and in which variant.

This is the data behind the workbook's **Main Menu**: every product is either
*Off*, or *On* in a chosen variant. A plain on/off product is "on" via the implicit
single variant `ON`; a variant product (LSDB, CI, Education) is on via one of its
variant keys (e.g. "standalone", "accelerator", "guardian").

Pure data — no Qt, no Excel — so the whole selection model is unit-testable and the
Category Inputs / product pages simply render whatever is selected here, exactly like
Main Menu drove Category Inputs in the workbook."""
from dataclasses import dataclass, field
from typing import Dict, Optional, List

import products

ON = "on"   # the implicit single "variant" of a plain on/off product


@dataclass
class Selection:
    """code -> variant key (on) or None (off)."""
    state: Dict[str, Optional[str]] = field(default_factory=dict)

    @classmethod
    def all_off(cls) -> "Selection":
        return cls({p.code: None for p in products.PRODUCTS})

    # -- queries --
    def is_on(self, code: str) -> bool:
        return self.state.get(code) is not None

    def variant(self, code: str) -> Optional[str]:
        """The chosen variant key for a product, or None if it is off.
        For a plain on/off product this is `ON` when on."""
        return self.state.get(code)

    def selected(self) -> List:
        """Products in scope, in registry order (so the UI order is stable)."""
        return [p for p in products.PRODUCTS if self.is_on(p.code)]

    def selected_codes(self) -> List[str]:
        return [p.code for p in self.selected()]

    # -- mutations --
    def set(self, code: str, variant_key: Optional[str]) -> None:
        """Set a product's state directly. `variant_key=None` turns it off."""
        self.state[code] = variant_key

    def turn_on(self, code: str, variant_key: Optional[str] = None) -> None:
        p = products.get(code)
        if p is None:
            return
        if p.has_variants():
            self.state[code] = variant_key or p.default_variant()
        else:
            self.state[code] = ON

    def turn_off(self, code: str) -> None:
        self.state[code] = None
