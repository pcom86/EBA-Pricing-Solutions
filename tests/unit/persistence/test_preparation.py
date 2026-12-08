from __future__ import annotations

from types import SimpleNamespace

import polars as pl
import pytest

from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
)
from BackendEngine.pricing_engine.persistence.preparation import (
    prepare_pricing_execution,
)
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"
UUID_3 = "00000000-0000-0000-0000-000000000003"
UUID_4 = "00000000-0000-0000-0000-000000000004"
UUID_5 = "00000000-0000-0000-0000-000000000005"
UUID_6 = "00000000-0000-0000-0000-000000000006"


class Scheme:
    spouse_use_sp_sheet = True


class CTR:
    scheme = Scheme()

    members = {
        "gla_sheet": pl.DataFrame(
            {
                "member_name": [
                    "A",
                    "B",
                ],
                "category_flag": [
                    1.0,
                    2.0,
                ],
            }
        ),
    }


def _versions():
    return RunVersions(
        engine_version_id=UUID_1,
        basis_version_id=UUID_2,
        assumption_version_id=UUID_3,
    )


def _source():
    return StoredObject(
        bucket="test",
        object_key="gla.json",
        version_id="v1",
        zone="INPUT",
        object_type_code="MEMBER_SOURCE",
        size_bytes=100,
        sha256="a" * 64,
    )


def _gla_results():
    return pl.DataFrame(
        {
            "member_no": [
                1,
                2,
            ],
            "category_number": [
                1,
                2,
            ],
            "total_cover": [
                100000.0,
                200000.0,
            ],
            "basic_technical_premium": [
                100.0,
                200.0,
            ],
            "total_annual_premium": [
                110.0,
                220.0,
            ],
            "product_active": [
                True,
                True,
            ],
        }
    )


def test_prepare_builds_member_execution_without_sql(
    monkeypatch,
):
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    monkeypatch.setattr(
        preparation,
        "resolve_member_source_role",
        lambda product_key, ctr: (
            "gla_sheet"
        ),
    )

    request = prepare_pricing_execution(
        ctr=CTR(),
        all_results={
            "gla": _gla_results(),
        },
        versions=_versions(),
        quote_version_id=UUID_4,
        quote_product_ids={
            "gla": UUID_5,
        },
        category_config_ids={
            "gla": {
                1: UUID_5,
                2: UUID_6,
            },
        },
        source_objects={
            "gla_sheet": _source(),
        },
    )

    assert len(
        request.pending_input_objects
    ) == 1

    assert len(
        request.run_members
    ) == 2

    assert len(
        request.member_results
    ) == 2

    assert (
        request.member_results[
            0
        ].local_member_key
        == "gla_sheet:1"
    )

    assert (
        request.member_results[
            1
        ].local_member_key
        == "gla_sheet:2"
    )


def test_prepare_reuses_source_population_across_products(
    monkeypatch,
):
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    monkeypatch.setattr(
        preparation,
        "resolve_member_source_role",
        lambda product_key, ctr: (
            "gla_sheet"
        ),
    )

    request = prepare_pricing_execution(
        ctr=CTR(),
        all_results={
            "gla": _gla_results(),
            "lsdb": _gla_results(),
        },
        versions=_versions(),
        quote_version_id=UUID_4,
        quote_product_ids={
            "gla": UUID_5,
            "lsdb": UUID_6,
        },
        category_config_ids={
            "gla": {
                1: UUID_5,
                2: UUID_6,
            },
            "lsdb": {
                1: UUID_5,
                2: UUID_6,
            },
        },
        source_objects={
            "gla_sheet": _source(),
        },
    )

    # Two source members, not four product/member combinations.
    assert len(request.run_members) == 2

    # Each product still generates its own pricing facts.
    assert len(request.member_results) == 4


def test_prepare_requires_all_product_ids(
    monkeypatch,
):
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    monkeypatch.setattr(
        preparation,
        "resolve_member_source_role",
        lambda product_key, ctr: (
            "gla_sheet"
        ),
    )

    with pytest.raises(
        KeyError,
        match="quote_product_id",
    ):
        prepare_pricing_execution(
            ctr=CTR(),
            all_results={
                "gla": _gla_results(),
            },
            versions=_versions(),
            quote_version_id=UUID_4,
            quote_product_ids={},
            category_config_ids={
                "gla": {
                    1: UUID_5,
                    2: UUID_6,
                },
            },
            source_objects={
                "gla_sheet": _source(),
            },
        )


def test_prepare_requires_all_source_objects(
    monkeypatch,
):
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    monkeypatch.setattr(
        preparation,
        "resolve_member_source_role",
        lambda product_key, ctr: (
            "gla_sheet"
        ),
    )

    with pytest.raises(
        KeyError,
        match="source objects",
    ):
        prepare_pricing_execution(
            ctr=CTR(),
            all_results={
                "gla": _gla_results(),
            },
            versions=_versions(),
            quote_version_id=UUID_4,
            quote_product_ids={
                "gla": UUID_5,
            },
            category_config_ids={
                "gla": {
                    1: UUID_5,
                    2: UUID_6,
                },
            },
            source_objects={},
        )


def test_prepare_rejects_missing_category_mapping(
    monkeypatch,
):
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    monkeypatch.setattr(
        preparation,
        "resolve_member_source_role",
        lambda product_key, ctr: (
            "gla_sheet"
        ),
    )

    with pytest.raises(
        KeyError,
        match="category",
    ):
        prepare_pricing_execution(
            ctr=CTR(),
            all_results={
                "gla": _gla_results(),
            },
            versions=_versions(),
            quote_version_id=UUID_4,
            quote_product_ids={
                "gla": UUID_5,
            },
            category_config_ids={
                "gla": {
                    1: UUID_5,
                },
            },
            source_objects={
                "gla_sheet": _source(),
            },
        )



def test_prepare_preserves_role_when_roles_share_physical_object():
    import BackendEngine.pricing_engine.persistence.preparation as preparation

    class CTR:
        members = {
            "gla_sheet": pl.DataFrame(
                {
                    "member_no": [1],
                    "category_number": [1],
                }
            ),
            "sp_sheet": pl.DataFrame(
                {
                    "member_no": [1],
                    "category_number": [1],
                }
            ),
        }

        scheme = SimpleNamespace(
            spouse_use_sp_sheet=True
        )

    shared_source = _source()

    request = preparation.prepare_pricing_execution(
        ctr=CTR(),
        all_results={
            "gla": pl.DataFrame(
                {
                    "member_no": [1],
                    "category_number": [1],
                }
            ),
            "spouse_gla": pl.DataFrame(
                {
                    "member_no": [1],
                    "category_number": [1],
                }
            ),
        },
        versions=_versions(),
        quote_version_id=UUID_1,
        quote_product_ids={
            "gla": UUID_2,
            "spouse_gla": UUID_3,
        },
        category_config_ids={
            "gla": {
                1: UUID_2,
            },
            "spouse_gla": {
                1: UUID_3,
            },
        },
        source_objects={
            "gla_sheet": shared_source,
            "sp_sheet": shared_source,
        },
    )

    roles_by_key = {
        pending.local_member_key:
            pending.record.source_role_code
        for pending in request.run_members
    }

    assert roles_by_key == {
        "gla_sheet:1": "gla_sheet",
        "sp_sheet:1": "sp_sheet",
    }

    assert {
        pending.record.source_row_index
        for pending in request.run_members
    } == {0}
