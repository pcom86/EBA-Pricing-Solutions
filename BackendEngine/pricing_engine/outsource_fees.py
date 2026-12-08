"""Outsource (TSA / eFund / JIGSAW) admin-fee gross-up for Online Rate Output.

TT logic (Outsource Fees!J8, Online Rate Output!C11:C14):
    basic  = INDEX(Outsource Fees Default, benefit, Quote_Group)   (0 if no match)
    total  = (premium + commission_incl_vat) / (1 - basic * (1 + VAT))
    fee    = total - (premium + commission_incl_vat)
Pricing outputs (Category Breakdown / Pricing Outputs) are fee-free and unaffected.
"""
from __future__ import annotations
from pathlib import Path
import polars as pl

VAT = 0.15
# TT quirk: Online Rate Output!I22 (Ext FC) is unlinked -> no outsource fee applied.
TT_EXCLUDED_PRODUCTS = frozenset({"ext_fc"})


def load_outsource_fees(path: str | Path) -> dict[tuple[str, str], float]:
    df = pl.read_parquet(path)
    return {(r["quote_group"].upper(), r["product_key"]): float(r["basic_fee_pct"])
            for r in df.iter_rows(named=True)}


def outsource_basic_fee(fees: dict, quote_group: str | None, product_key: str,
                        honour_tt_exclusions: bool = True) -> float:
    if not quote_group:
        return 0.0
    if honour_tt_exclusions and product_key in TT_EXCLUDED_PRODUCTS:
        return 0.0
    return fees.get((quote_group.strip().upper(), product_key), 0.0)


def gross_up(premium: float, commission: float, basic_fee: float, vat: float = VAT) -> tuple[float, float]:
    base = (premium or 0.0) + (commission or 0.0)
    total_fee = basic_fee * (1.0 + vat)
    if total_fee >= 1.0:
        raise ValueError(f"outsource fee {total_fee:.4f} >= 100%")
    total = base / (1.0 - total_fee)
    return total, total - base


def gross_up_frame(df: pl.DataFrame, fees: dict, quote_group: str | None,
                   prem_col: str, comm_col: str, product_col: str = "product",
                   vat: float = VAT) -> pl.DataFrame:
    basic = {p: outsource_basic_fee(fees, quote_group, p) for p in df[product_col].unique().to_list()}
    out = df.with_columns(
        pl.col(product_col).replace_strict(basic, default=0.0, return_dtype=pl.Float64).alias("outsource_basic_fee"),
    ).with_columns(
        (pl.col("outsource_basic_fee") * (1 + vat)).alias("outsource_total_fee"),
        (pl.col(prem_col).fill_null(0) + pl.col(comm_col).fill_null(0)).alias("_base"),
    ).with_columns(
        (pl.col("_base") / (1 - pl.col("outsource_total_fee"))).alias("online_total_premium"),
    ).with_columns(
        (pl.col("online_total_premium") - pl.col("_base")).alias("outsource_fee_amount"),
    ).drop("_base")
    return out
