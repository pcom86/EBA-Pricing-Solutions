from __future__ import annotations

import json
import os
from pathlib import Path
from typing import Any

import pytest

TESTS_DIR = Path(__file__).resolve().parent
GOLDEN_DIR = TESTS_DIR / "golden" / "golden_test"


@pytest.fixture(scope="session")
def golden_totals() -> dict[str, Any]:
    path = GOLDEN_DIR / "product_totals.json"
    assert path.is_file(), f"Missing golden totals: {path}"
    return json.loads(path.read_text(encoding="utf-8"))


@pytest.fixture(scope="session")
def golden_ctr():
    ctr_value = os.environ.get("GAP_GOLDEN_CTR", "").strip()
    if not ctr_value:
        pytest.skip("Certified golden CTR unavailable; set GAP_GOLDEN_CTR to run this test.")

    ctr_path = Path(ctr_value).expanduser().resolve()
    if not ctr_path.is_file():
        pytest.fail(f"GAP_GOLDEN_CTR does not exist: {ctr_path}")

    from ctr_loader.ctr_loader_v2 import load_ctr

    return load_ctr(str(ctr_path))


@pytest.fixture(scope="session")
def golden_priced_result(golden_ctr):
    from gap_pricing_gui.quote_runner import price_quote

    return price_quote(str(golden_ctr.ctr_path))


@pytest.fixture(scope="session")
def pricing_bundles():
    from ctr_loader.assumption_loader import get_assumptions
    from ctr_loader.basis_loader import get_basis
    from gap_pricing_gui.config import snapshot_folders

    basis_path, assumption_path = snapshot_folders()
    return get_basis(basis_path), get_assumptions(assumption_path)
