from __future__ import annotations

import base64
import uuid

import pytest
from fastapi.testclient import TestClient
from pricing_api import create_app

pytestmark = pytest.mark.unit


@pytest.fixture
def client(tmp_path):
    with TestClient(
        create_app(autosave_database_path=tmp_path / "autosaves.sqlite3"),
        client=("127.0.0.1", 12345),
    ) as test_client:
        yield test_client


def _encoded(value: bytes) -> str:
    return base64.b64encode(value).decode("ascii")


def test_autosave_save_release_recover_and_clear(client: TestClient):
    workspace_id = uuid.uuid4()
    saved = client.post(
        "/api/v1/autosaves",
        json={
            "workspace_id": str(workspace_id),
            "expected_version": None,
            "snapshot_base64": _encoded(b"snapshot-one"),
        },
    )

    assert saved.status_code == 200
    metadata = saved.json()
    assert metadata["workspace_id"] == str(workspace_id)
    assert metadata["version"] == 1
    assert client.get("/api/v1/autosaves/recoverable").json() == {"autosaves": []}

    released = client.post(
        f"/api/v1/autosaves/{workspace_id}/release",
        json={"version": 1},
    )
    assert released.status_code == 204
    listed = client.get("/api/v1/autosaves/recoverable")
    assert listed.status_code == 200
    assert listed.json()["autosaves"][0]["workspace_id"] == str(workspace_id)

    loaded = client.get(f"/api/v1/autosaves/{workspace_id}?version=1")
    assert loaded.status_code == 200
    assert base64.b64decode(loaded.json()["snapshot_base64"]) == b"snapshot-one"

    cleared = client.delete(f"/api/v1/autosaves/{workspace_id}?version=1")
    assert cleared.status_code == 204
    assert client.get("/api/v1/autosaves/recoverable").json() == {"autosaves": []}


def test_autosave_rejects_stale_version_without_replacing_snapshot(client: TestClient):
    workspace_id = uuid.uuid4()
    first = client.post(
        "/api/v1/autosaves",
        json={
            "workspace_id": str(workspace_id),
            "expected_version": None,
            "snapshot_base64": _encoded(b"original"),
        },
    )
    assert first.status_code == 200

    stale = client.post(
        "/api/v1/autosaves",
        json={
            "workspace_id": str(workspace_id),
            "expected_version": 9,
            "snapshot_base64": _encoded(b"stale"),
        },
    )
    assert stale.status_code == 409

    released = client.post(
        f"/api/v1/autosaves/{workspace_id}/release",
        json={"version": 1},
    )
    assert released.status_code == 204
    loaded = client.get(f"/api/v1/autosaves/{workspace_id}?version=1")
    assert base64.b64decode(loaded.json()["snapshot_base64"]) == b"original"


def test_legacy_import_is_idempotent_and_migration_is_recorded(client: TestClient):
    workspace_id = uuid.uuid4()
    source_fingerprint = "a" * 64
    record = {
        "workspace_id": str(workspace_id),
        "version": 4,
        "saved_at_ticks": 638900000000000000,
        "lease_until_ticks": 638900000000000000,
        "snapshot_base64": _encoded(b"legacy-snapshot"),
    }

    imported = client.post("/api/v1/autosaves/legacy/import", json=record)
    repeated = client.post("/api/v1/autosaves/legacy/import", json=record)
    assert imported.status_code == 200
    assert imported.json() == {"imported": True}
    assert repeated.json() == {"imported": False}
    assert not client.get(
        f"/api/v1/autosaves/legacy-migrations/{source_fingerprint}"
    ).json()["completed"]

    completed = client.post(
        f"/api/v1/autosaves/legacy-migrations/{source_fingerprint}/complete"
    )
    assert completed.status_code == 204
    assert client.get(
        f"/api/v1/autosaves/legacy-migrations/{source_fingerprint}"
    ).json() == {"completed": True}


def test_autosave_endpoints_reject_non_loopback_clients(tmp_path):
    app = create_app(autosave_database_path=tmp_path / "autosaves.sqlite3")
    with TestClient(app, client=("192.0.2.1", 12345)) as remote_client:
        response = remote_client.get("/api/v1/autosaves/recoverable")
    assert response.status_code == 403
    assert response.json()["error"]["code"] == "LOCAL_ONLY"
