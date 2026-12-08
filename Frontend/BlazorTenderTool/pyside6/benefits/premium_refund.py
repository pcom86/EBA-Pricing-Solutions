"""Premium Refund Option (PRO) — the block on the workbook's Quote sheet at C42:F49.

One per quote. Holds the PRO settings (period, premium definition, share, margin, losses
carried forward, loading) and the per-product 'PRO applicable to?' toggles (GLA/LSDB/CI/GIP/
FC/TIP). Defaults mirror the Blank Quote template so a fresh quote matches the tool's start.

Only a subset is written to CatInput-Save row 1 (see ctr_export): the on/off toggle, the
loading, and the six applicability toggles. The rest is kept for completeness / pricing.
Pure data — no Qt."""
from dataclasses import dataclass, field
from typing import Optional, Dict

# products the PRO can apply to, in the workbook's F43:F48 order (drives CatInput cols 22-27)
PRO_PRODUCTS = ["GLA", "LSDB", "CI", "GIP", "FC", "TIP"]

PREMIUM_DEFINITIONS = ["Gross Premium", "Gross Premium Less CO and Cost of PRO"]
YES_NO = ["Yes", "No"]


@dataclass
class PremiumRefund:
    enabled: bool = False                      # D42 "Premium Refund Option"
    period: Optional[int] = 3                  # D43 "Period"
    premium_definition: str = "Gross Premium"  # D44 "Premium Definition"
    share_pct: Optional[float] = 0.5           # D45 "Share %"
    pct_of_premium: Optional[float] = 0.85     # D46 "% of Premium"
    losses_carried_forward: str = "Yes"        # D47 "Losses Carried Forward"
    pro_loading: Optional[float] = 0.03        # D48 "PRO Loading"
    # per-product "PRO applicable to?" (F43:F48) — keyed by product code
    applies: Dict[str, bool] = field(default_factory=lambda: {p: False for p in PRO_PRODUCTS})

    def applies_to(self, code: str) -> bool:
        return bool(self.applies.get(code, False))
