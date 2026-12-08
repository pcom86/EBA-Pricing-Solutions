from __future__ import annotations

import pytest

from BackendEngine.pricing_engine.persistence.runs import create_run_quote


class NoExecuteCursor:
    def execute(self, *_args, **_kwargs):
        raise AssertionError("SQL must not execute for invalid local input")


@pytest.mark.parametrize("slot", [0, 7, -1, 255])
def test_run_quote_rejects_invalid_batch_slot_before_sql(slot):
    with pytest.raises(ValueError):
        create_run_quote(
            NoExecuteCursor(),
            run_id="00000000-0000-0000-0000-000000000001",
            quote_version_id="00000000-0000-0000-0000-000000000002",
            batch_slot=slot,
        )


@pytest.mark.parametrize("attempt", [0, -1])
def test_run_quote_rejects_invalid_attempt_before_sql(attempt):
    with pytest.raises(ValueError):
        create_run_quote(
            NoExecuteCursor(),
            run_id="00000000-0000-0000-0000-000000000001",
            quote_version_id="00000000-0000-0000-0000-000000000002",
            batch_slot=1,
            attempt_number=attempt,
        )
