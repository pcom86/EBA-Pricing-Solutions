from __future__ import annotations

import polars as pl

from .pricing_service import PricedQuote


def single_product_summary(result: PricedQuote) -> pl.DataFrame:
    """Per-product summary rows for a priced quote.

    Denominator/filtering semantics mirror the single-quote view: rows are
    restricted to active members per product.
    """
    rows: list[dict] = []
    for pkey in result.active_products:
        df = result.per_product_results.get(pkey)
        if df is None:
            continue
        active = (df.filter(pl.col("product_active"))
                  if "product_active" in df.columns else df)
        members = active.height
        covered = (active.filter(pl.col("total_annual_premium") > 0).height
                   if "total_annual_premium" in active.columns else 0)
        premium = (float(active["total_annual_premium"].sum())
                   if "total_annual_premium" in active.columns else 0.0)
        cover = (float(active["total_cover"].sum())
                 if "total_cover" in active.columns else 0.0)
        rows.append({
            "product":               pkey,
            "members":               members,
            "covered_members":       covered,
            "total_annual_premium":  premium,
            "total_cover":           cover,
            "average_premium":       premium / members if members else 0.0,
        })
    return pl.DataFrame(rows) if rows else pl.DataFrame(
        schema={"product": pl.Utf8, "members": pl.Int64,
                "covered_members": pl.Int64, "total_annual_premium": pl.Float64,
                "total_cover": pl.Float64, "average_premium": pl.Float64})
