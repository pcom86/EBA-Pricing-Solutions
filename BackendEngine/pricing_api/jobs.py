from __future__ import annotations

import logging
import threading
import uuid
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass
from typing import Any, Literal

from pricing_api.errors import ApiError, not_found

logger = logging.getLogger(__name__)


@dataclass
class Job:
    id: str
    status: Literal["queued", "running", "succeeded", "failed"] = "queued"
    phase: str | None = None
    result_id: str | None = None
    error_code: str | None = None
    error_message: str | None = None


class JobStore:
    """In-process job queue and result store.

    Development-grade only: state is lost on restart and the store is not
    shared across processes. Replace with durable storage in Phase 3/4.
    """

    def __init__(self, max_workers: int) -> None:
        self._executor = ThreadPoolExecutor(max_workers=max(1, max_workers),
                                            thread_name_prefix="gap-api-job")
        self._lock = threading.Lock()
        self._jobs: dict[str, Job] = {}
        self._results: dict[str, Any] = {}
        self._idempotency: dict[str, str] = {}

    def submit(self, work: Callable[[Job], Any],
               idempotency_key: str | None = None) -> Job:
        with self._lock:
            if idempotency_key and idempotency_key in self._idempotency:
                return self._jobs[self._idempotency[idempotency_key]]
            job = Job(id=uuid.uuid4().hex)
            self._jobs[job.id] = job
            if idempotency_key:
                self._idempotency[idempotency_key] = job.id
        self._executor.submit(self._run, job, work)
        return job

    def _run(self, job: Job, work: Callable[[Job], Any]) -> None:
        job.status = "running"
        try:
            result = work(job)
        except ApiError as exc:
            job.status = "failed"
            job.error_code = exc.code
            job.error_message = exc.message
            logger.warning("job %s failed: %s", job.id, exc.message)
        except Exception:
            job.status = "failed"
            job.error_code = "PRICING_FAILED"
            job.error_message = "Pricing job failed"
            logger.exception("job %s failed", job.id)
        else:
            result_id = uuid.uuid4().hex
            with self._lock:
                self._results[result_id] = result
            job.result_id = result_id
            job.status = "succeeded"
            job.phase = "complete"

    def get(self, job_id: str) -> Job:
        job = self._jobs.get(job_id)
        if job is None:
            raise not_found(f"No job with id {job_id}")
        return job

    def get_result(self, result_id: str) -> Any:
        result = self._results.get(result_id)
        if result is None:
            raise not_found(f"No result with id {result_id}")
        return result

    def shutdown(self) -> None:
        self._executor.shutdown(wait=False, cancel_futures=True)
