from __future__ import annotations

import pytest
from fastapi.testclient import TestClient
from pricing_api import create_app
from pricing_api.errors import envelope

pytestmark = pytest.mark.unit


@pytest.fixture(scope="module")
def client(tmp_path_factory):
    database_path = tmp_path_factory.mktemp("pricing-api") / "autosaves.sqlite3"
    with TestClient(create_app(autosave_database_path=database_path)) as test_client:
        yield test_client


def test_live(client: TestClient):
    response = client.get("/health/live")
    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_root_redirects_to_api_docs(client: TestClient):
    response = client.get("/", follow_redirects=False)
    assert response.status_code == 307
    assert response.headers["location"] == "/docs"


def test_ready(client: TestClient):
    response = client.get("/health/ready")
    assert response.status_code == 200
    body = response.json()
    assert body["ready"] is True
    assert body["basis"] and body["assumption"]


def test_products(client: TestClient):
    response = client.get("/api/v1/products")
    assert response.status_code == 200
    keys = {p["key"] for p in response.json()["products"]}
    assert {"gla", "fc", "ext_fc", "gip", "tip"} <= keys


def test_snapshots(client: TestClient):
    response = client.get("/api/v1/snapshots")
    assert response.status_code == 200
    body = response.json()
    assert body["basis"]["versions"]
    assert body["assumptions"]["versions"]


def test_validate_rejects_path_traversal(client: TestClient):
    response = client.post("/api/v1/quotes/validate",
                           json={"input_name": "../config.json"})
    assert response.status_code in (400, 404)
    assert response.json()["error"]["code"] == "INVALID_INPUT"


def test_validate_missing_input(client: TestClient):
    response = client.post("/api/v1/quotes/validate",
                           json={"input_name": "no-such-file.ctr"})
    assert response.status_code in (400, 404)


def test_validate_requires_exactly_one_input(client: TestClient):
    response = client.post("/api/v1/quotes/validate", json={})
    assert response.status_code == 400
    assert response.json()["error"]["code"] == "INVALID_INPUT"


def test_unknown_job_is_404(client: TestClient):
    response = client.get("/api/v1/jobs/does-not-exist")
    assert response.status_code == 404
    assert response.json() == {
        "error": {
            "code": "ARTIFACT_NOT_FOUND",
            "message": "No job with id does-not-exist",
        }
    }


def test_error_envelope_includes_nonempty_details():
    assert envelope("INVALID_INPUT", "Bad value", {"field": "name"}) == {
        "error": {
            "code": "INVALID_INPUT",
            "message": "Bad value",
            "details": {"field": "name"},
        }
    }


def test_reference_datasets_lists_groups(client: TestClient):
    response = client.get("/api/v1/reference/datasets")
    assert response.status_code == 200
    body = response.json()
    assert "category_fields.parquet" in body["category"]
    assert "orb_master_data.parquet" in body["orb"]
    assert "doer_checker.parquet" in body["scheme"]


def test_reference_file_downloads_parquet(client: TestClient):
    response = client.get("/api/v1/reference/category/category_fields.parquet")
    assert response.status_code == 200
    assert response.content[:4] == b"PAR1"


def test_reference_rejects_unknown_group(client: TestClient):
    response = client.get("/api/v1/reference/secrets/anything.parquet")
    assert response.status_code == 404
    assert response.json()["error"]["code"] == "INVALID_INPUT"


def test_reference_rejects_traversal(client: TestClient):
    response = client.get("/api/v1/reference/category/..%2F..%2Fconfig.json")
    assert response.status_code in (400, 404)
