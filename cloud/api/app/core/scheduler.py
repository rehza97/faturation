"""Small asyncio scheduler for light periodic jobs in app/jobs. Heavy work goes to Celery (app/workers)."""
import asyncio
import logging
from collections.abc import Awaitable, Callable
from datetime import datetime, timedelta, timezone

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.notify import notify
from app.models.system import JobRun

logger = logging.getLogger("facturation.scheduler")
_JOBS: dict[str, tuple[timedelta, Callable[[AsyncSession], Awaitable[None]]]] = {}


def register(name: str, every: timedelta):
    def deco(fn):
        _JOBS[name] = (every, fn)
        return fn
    return deco


def registered_jobs() -> dict:
    return dict(_JOBS)


async def run_job(session_factory, name: str) -> None:
    every, fn = _JOBS[name]
    async with session_factory() as session:
        row = await session.get(JobRun, name) or JobRun(name=name)
        row.last_started_at, row.last_status = datetime.now(timezone.utc), "running"
        session.add(row)
        await session.commit()
    try:
        async with session_factory() as session:
            await fn(session)
        status, error = "ok", ""
    except Exception as exc:  # a failing job must not kill the loop
        logger.exception("job %s failed", name)
        status, error = "error", repr(exc)[:300]
    async with session_factory() as session:
        row = await session.get(JobRun, name)
        row.last_finished_at, row.last_status, row.last_error, row.runs = datetime.now(timezone.utc), status, error, row.runs + 1
        session.add(row)
        await session.commit()
        if status == "error":
            await notify(session, "job.failed", f"Le travail « {name} » du serveur a échoué", error, level="critical", dedupe_key=f"job:{name}:{row.last_finished_at.date()}")


async def scheduler_loop(session_factory, tick_seconds: int = 30) -> None:
    while True:
        now = datetime.now(timezone.utc)
        for name, (every, _) in list(_JOBS.items()):
            async with session_factory() as session:
                row = await session.get(JobRun, name)
            due = row is None or row.last_started_at is None or now - _utc(row.last_started_at) >= every
            if due:
                await run_job(session_factory, name)
        await asyncio.sleep(tick_seconds)


def _utc(v: datetime) -> datetime:
    return v.replace(tzinfo=timezone.utc) if v.tzinfo is None else v
