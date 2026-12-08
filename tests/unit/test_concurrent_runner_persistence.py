from __future__ import annotations

import sys
import types
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock

import polars as pl
import pytest

from BackendEngine.pricing_engine import concurrent_runner as runner


def _settings(enabled: bool):
    return SimpleNamespace(
        pricing_persistence_enabled=enabled,
        pricing_persistence_connection_string=(
            "persistence-connection"
        ),
        pricing_workers=1,
        staging_dir=Path("."),
        db_enabled=False,
        database_workers=1,
        report_workers=1,
    )


def _ctr():
    return SimpleNamespace(
        scheme=SimpleNamespace(
            scheme_name="Runner Test",
            quote_number=1,
        ),
    )


def _result_frame():
    return pl.DataFrame(
        {
            "member_no": [1],
        }
    )


def _install_pricing_stack(
    monkeypatch,
    *,
    persist_side_effect=None,
):
    ctr = _ctr()
    all_results = {
        "gla": _result_frame(),
    }

    loader = types.ModuleType(
        "ctr_loader.ctr_loader_v2"
    )
    loader.load_ctr = Mock(
        return_value=ctr
    )

    engine = types.ModuleType(
        "BackendEngine.pricing_engine.engine"
    )
    engine.price = Mock()
    engine.build_context = Mock(
        return_value=SimpleNamespace()
    )
    engine.price_all_products = Mock(
        return_value=all_results
    )

    # run_single_quote uses a relative import. Install both
    # possible names so this test remains independent of how
    # the repository is placed on sys.path.
    monkeypatch.setitem(
        sys.modules,
        "ctr_loader.ctr_loader_v2",
        loader,
    )
    monkeypatch.setitem(
        sys.modules,
        "BackendEngine.pricing_engine.engine",
        engine,
    )
    monkeypatch.setitem(
        sys.modules,
        "pricing_engine.engine",
        engine,
    )

    plan = SimpleNamespace(
        marker="plan"
    )

    resolver = Mock(
        return_value=plan
    )

    persisted = SimpleNamespace(
        execution=SimpleNamespace(
            run_id="run-1"
        ),
        parent_graph=SimpleNamespace(
            quote_id="quote-1"
        ),
    )

    persist = Mock(
        return_value=persisted
    )

    if persist_side_effect is not None:
        persist.side_effect = (
            persist_side_effect
        )

    runtime_manifest = (
        "BackendEngine.pricing_engine."
        "persistence.manifest"
    )
    runtime_integration = (
        "BackendEngine.pricing_engine."
        "persistence.integration"
    )

    fake_manifest = types.ModuleType(
        runtime_manifest
    )
    fake_manifest.resolve_persistence_plan = (
        resolver
    )

    fake_integration = types.ModuleType(
        runtime_integration
    )
    fake_integration.persist_priced_quote = (
        persist
    )

    monkeypatch.setitem(
        sys.modules,
        runtime_manifest,
        fake_manifest,
    )
    monkeypatch.setitem(
        sys.modules,
        runtime_integration,
        fake_integration,
    )
    monkeypatch.setitem(
        sys.modules,
        "pricing_engine.persistence.manifest",
        fake_manifest,
    )
    monkeypatch.setitem(
        sys.modules,
        "pricing_engine.persistence.integration",
        fake_integration,
    )

    return SimpleNamespace(
        ctr=ctr,
        all_results=all_results,
        engine=engine,
        resolver=resolver,
        persist=persist,
        plan=plan,
    )


def _patch_no_report(monkeypatch):
    report = Mock()
    monkeypatch.setattr(
        runner,
        "_write_report_worker",
        report,
    )
    return report


def test_single_quote_persistence_disabled_keeps_existing_flow(
    tmp_path,
    monkeypatch,
):
    stack = _install_pricing_stack(
        monkeypatch
    )

    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(False),
    )
    monkeypatch.setattr(
        runner,
        "local_file",
        lambda value: Path(value),
    )

    report = _patch_no_report(
        monkeypatch
    )

    source = tmp_path / "quote.ctr"
    source.write_bytes(b"fixture")

    result = runner.run_single_quote(
        source,
        object(),
        object(),
        tmp_path / "out",
        write_report=False,
        wait_for_reports=True,
    )

    assert result.status == "OK"
    stack.resolver.assert_not_called()
    stack.persist.assert_not_called()
    report.assert_called_once()


def test_single_quote_enabled_without_manifest_is_error(
    tmp_path,
    monkeypatch,
):
    stack = _install_pricing_stack(
        monkeypatch
    )

    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(True),
    )
    monkeypatch.setattr(
        runner,
        "local_file",
        lambda value: Path(value),
    )

    report = _patch_no_report(
        monkeypatch
    )

    source = tmp_path / "quote.ctr"
    source.write_bytes(b"fixture")

    result = runner.run_single_quote(
        source,
        object(),
        object(),
        tmp_path / "out",
        write_report=False,
        wait_for_reports=True,
    )

    assert result.status == "ERROR"
    assert (
        "no manifest quote was supplied"
        in result.error
    )
    stack.resolver.assert_not_called()
    stack.persist.assert_not_called()
    report.assert_not_called()


def test_single_quote_resolves_persists_then_reports(
    tmp_path,
    monkeypatch,
):
    stack = _install_pricing_stack(
        monkeypatch
    )

    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(True),
    )
    monkeypatch.setattr(
        runner,
        "local_file",
        lambda value: Path(value),
    )

    report = _patch_no_report(
        monkeypatch
    )

    source = tmp_path / "quote.ctr"
    source.write_bytes(b"fixture")
    quote = SimpleNamespace(
        marker="manifest-quote"
    )

    result = runner.run_single_quote(
        source,
        object(),
        object(),
        tmp_path / "out",
        write_report=False,
        wait_for_reports=True,
        persistence_quote=quote,
    )

    assert result.status == "OK"

    stack.resolver.assert_called_once_with(
        "persistence-connection",
        quote=quote,
        ctr=stack.ctr,
        all_results=stack.all_results,
    )

    stack.persist.assert_called_once_with(
        "persistence-connection",
        ctr=stack.ctr,
        all_results=stack.all_results,
        plan=stack.plan,
    )

    report.assert_called_once()


def test_single_quote_resolver_failure_prevents_report(
    tmp_path,
    monkeypatch,
):
    stack = _install_pricing_stack(
        monkeypatch
    )
    stack.resolver.side_effect = KeyError(
        "Engine version is not registered"
    )

    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(True),
    )
    monkeypatch.setattr(
        runner,
        "local_file",
        lambda value: Path(value),
    )

    report = _patch_no_report(
        monkeypatch
    )

    source = tmp_path / "quote.ctr"
    source.write_bytes(b"fixture")

    result = runner.run_single_quote(
        source,
        object(),
        object(),
        tmp_path / "out",
        write_report=False,
        wait_for_reports=True,
        persistence_quote=SimpleNamespace(),
    )

    assert result.status == "ERROR"
    assert (
        "Engine version is not registered"
        in result.error
    )
    stack.persist.assert_not_called()
    report.assert_not_called()


def test_single_quote_persistence_failure_prevents_report(
    tmp_path,
    monkeypatch,
):
    stack = _install_pricing_stack(
        monkeypatch,
        persist_side_effect=RuntimeError(
            "forced persistence failure"
        ),
    )

    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(True),
    )
    monkeypatch.setattr(
        runner,
        "local_file",
        lambda value: Path(value),
    )

    report = _patch_no_report(
        monkeypatch
    )

    source = tmp_path / "quote.ctr"
    source.write_bytes(b"fixture")

    result = runner.run_single_quote(
        source,
        object(),
        object(),
        tmp_path / "out",
        write_report=False,
        wait_for_reports=True,
        persistence_quote=SimpleNamespace(),
    )

    assert result.status == "ERROR"
    assert (
        "forced persistence failure"
        in result.error
    )
    report.assert_not_called()


def test_batch_manifest_is_validated_before_worker_pool(
    tmp_path,
    monkeypatch,
):
    monkeypatch.setattr(
        runner,
        "get_settings",
        lambda: _settings(True),
    )

    manifest_module = types.ModuleType(
        "pricing_engine.persistence.manifest"
    )

    typed = SimpleNamespace(
        quotes={
            "different.ctr": SimpleNamespace()
        }
    )

    loader = Mock(
        return_value=typed
    )
    manifest_module.load_persistence_manifest = (
        loader
    )

    monkeypatch.setitem(
        sys.modules,
        "pricing_engine.persistence.manifest",
        manifest_module,
    )
    monkeypatch.setitem(
        sys.modules,
        "BackendEngine.pricing_engine.persistence.manifest",
        manifest_module,
    )

    class ForbiddenPool:
        def __init__(self, *args, **kwargs):
            raise AssertionError(
                "worker pool started before "
                "manifest validation"
            )

    monkeypatch.setattr(
        runner,
        "ThreadPoolExecutor",
        ForbiddenPool,
    )

    with pytest.raises(
        ValueError,
        match=(
            "Persistence manifest has no "
            "entries for: quote.ctr"
        ),
    ):
        runner.run_quotes_concurrent(
            [tmp_path / "quote.ctr"],
            object(),
            object(),
            tmp_path / "out",
            persistence_manifest=(
                tmp_path / "manifest.json"
            ),
        )

    loader.assert_called_once()
