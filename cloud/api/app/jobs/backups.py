from datetime import datetime, timedelta, timezone
from pathlib import Path

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.config import settings
from app.core.notify import notify
from app.core.runtime import read_backup_status
from app.core.scheduler import register


async def check_backups(session: AsyncSession, now: datetime | None = None) -> str | None:
    """Alerts (once a day) when the database dump sidecar is configured but the newest dump is missing, too old, or failed."""
    now = now or datetime.now(timezone.utc)
    status = read_backup_status(Path(settings.DUMPS_DIR), now)
    if not status["configured"]:
        return None
    problem = None
    if "age_hours" not in status:
        problem = "No database backup exists yet."
    elif status["age_hours"] > settings.BACKUP_MAX_AGE_HOURS:
        problem = f"Newest backup is {status['age_hours']:.0f}h old (limit {settings.BACKUP_MAX_AGE_HOURS}h)."
    elif not status["last_attempt_ok"]:
        problem = "The last backup attempt failed."
    if problem is None:
        return None
    await notify(session, "backup.stale", "Database backup problem", problem + "\nCheck the backup service.", level="critical",
                 dedupe_key=f"backup:{now.date().isoformat()}")
    return problem


@register("backup-watch", timedelta(hours=6))
async def backup_watch_job(session: AsyncSession) -> None:
    await check_backups(session)

