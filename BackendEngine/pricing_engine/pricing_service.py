from __future__ import annotations

import time
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import polars as pl
from ctr_loader.ctr_loader_v2 import load_ctr

from pricing_engine.engine import build_context, price_all_products


@dataclass
class PricedQuote:
    """Headless pricing result shared by API and (later) GUI callers."""

    ctr_path_label: str
    scheme_name: str
    quote_number: str
    calculation_date: str
    active_products: tuple
    per_product_results: dict[str, pl.DataFrame]
    aggregates: dict[str, float]
    warnings: list[str] = field(default_factory=list)
    timings: dict[str, float] = field(default_factory=dict)
    total_runtime_s: float | None = None
    ctr_bundle: Any = None
    assump_bundle: Any = None
    basis_version: str = ""
    assumption_version: str = ""


def price_loaded_ctr(ctr, basis, assump, t: dict[str, float],
                     compute_t0: float, log: Callable[[str], None],
                     ctr_path_label: str,
                     basis_version: str = "",
                     assumption_version: str = "") -> PricedQuote:
    """Single orchestration path: build_context -> price_all_products -> aggregates.

    Aggregate semantics mirror the historical GUI path, including the 1.075
    gross figure (hardcoded until actuarial approval changes it).
    """
    ctx = build_context(ctr, assump)

    def _on_priced(pkey: str, df: pl.DataFrame, elapsed_s: float) -> None:
        log(f"Priced {pkey}")
        t[pkey] = elapsed_s

    all_results = price_all_products(ctr, basis, assump, ctx,
                                     on_product_priced=_on_priced)

    total_annual_premium = 0.0
    total_cover = 0.0
    for df in all_results.values():
        active = (df.filter(pl.col("product_active"))
                  if "product_active" in df.columns else df)
        if "total_annual_premium" in active.columns:
            total_annual_premium += float(active["total_annual_premium"].sum())
        if "total_cover" in active.columns:
            total_cover += float(active["total_cover"].sum())

    aggregates = {
        "total_annual_premium":     total_annual_premium,
        "total_subtotal_premium":   total_annual_premium,
        "total_gross_risk_premium": total_annual_premium * 1.075,
        "total_cover":              total_cover,
    }

    result = PricedQuote(
        ctr_path_label      = ctr_path_label,
        scheme_name         = str(getattr(ctr.scheme, "scheme_name", "")
                                  or Path(ctr_path_label).stem),
        quote_number        = str(getattr(ctr.scheme, "quote_number", "") or ""),
        calculation_date    = str(getattr(ctr.scheme, "calculation_date", "") or ""),
        active_products     = tuple(ctr.active_products),
        per_product_results = all_results,
        aggregates          = aggregates,
        warnings            = list(getattr(ctr, "warnings", []) or []),
        timings             = t,
        ctr_bundle          = ctr,
        assump_bundle       = assump,
        basis_version       = basis_version,
        assumption_version  = assumption_version,
    )
    result.total_runtime_s = time.perf_counter() - compute_t0
    return result


def run_quote(ctr_path: str | Path, basis, assump, *,
              basis_version: str = "", assumption_version: str = "",
              progress: Callable[[str], None] | None = None) -> PricedQuote:
    """Load a CTR workbook and price it against loaded snapshot bundles."""
    compute_t0 = time.perf_counter()
    t: dict[str, float] = {}

    def _log(msg: str) -> None:
        if progress:
            progress(msg)

    ctr_path = str(ctr_path)
    _log(f"Parsing CTR: {Path(ctr_path).name}")
    t0 = time.time()
    ctr = load_ctr(ctr_path)
    t["ctr"] = time.time() - t0

    return price_loaded_ctr(ctr, basis, assump, t, compute_t0, _log,
                            ctr_path_label=ctr_path,
                            basis_version=basis_version,
                            assumption_version=assumption_version)
