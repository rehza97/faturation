from datetime import datetime, timedelta, timezone

from sqlmodel import select

from app.jobs.autohalt import halt_bad_releases
from app.jobs.retention import apply_retention
from app.models.error_event import ErrorEvent, ErrorIssue
from app.models.release import AppRelease
from app.workers.retention_plan import plan_retention


async def test_retention_removes_old_events(session_factory):
    old = datetime.now(timezone.utc) - timedelta(days=200)
    async with session_factory() as s:
        s.add(ErrorIssue(fingerprint="f" * 32, kind="crash", title="t"))
        s.add(ErrorEvent(fingerprint="f" * 32, kind="crash", message="m", received_at=old))
        await s.commit()
        removed = await apply_retention(s)
    assert removed["error_events"] == 1 and removed["error_issues"] == 1


async def test_auto_halt_pauses_exploding_release(session_factory):
    now = datetime.now(timezone.utc)
    async with session_factory() as s:
        s.add(AppRelease(version="2.0.0", status="published", released_at=now - timedelta(hours=2)))
        s.add(ErrorIssue(fingerprint="e" * 32, kind="crash", title="t"))
        for i in range(12):  # 4 devices x 3 errors = 3/device
            s.add(ErrorEvent(fingerprint="e" * 32, kind="crash", message="m", app_version="2.0.0", installation_id=f"d{i % 4}", received_at=now, is_proven=True))
        await s.commit()
        assert await halt_bad_releases(s, now) == ["2.0.0"]
        rel = (await s.execute(select(AppRelease))).scalars().one()
        assert rel.rollout_percent == 0 and rel.halted_at is not None


def test_backup_retention_plan_keeps_pinned_and_recent():  # E84
    now = datetime(2026, 12, 20, tzinfo=timezone.utc)
    files = [(f"b{i}", now - timedelta(days=i)) for i in range(60)]
    doomed = plan_retention(files, keep_daily=30, keep_monthly=12, pinned={"b45"})
    assert "b0" not in doomed and "b29" not in doomed and "b45" not in doomed and "b59" in doomed
