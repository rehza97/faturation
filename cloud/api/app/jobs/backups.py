from datetime import datetime, timedelta, timezone
from pathlib import Path

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.config import settings
from app.core.notify import notify
from app.core.runtime import read_backup_status
from app.core.scheduler import register
from app.services.backups import free_disk_gb


async def check_backups(session: AsyncSession, now: datetime | None = None) -> str | None:
    """Alerts (once a day) when the database dump sidecar is configured but the newest dump is missing, too old, or failed."""
    now = now or datetime.now(timezone.utc)
    status = read_backup_status(Path(settings.DUMPS_DIR), now)
    if not status["configured"]:
        return None
    problem = None
    if "age_hours" not in status:
        problem = "Aucune copie de la base n'existe encore."
    elif status["age_hours"] > settings.BACKUP_MAX_AGE_HOURS:
        problem = f"La dernière copie a {status['age_hours']:.0f} h (limite {settings.BACKUP_MAX_AGE_HOURS} h)."
    elif not status["last_attempt_ok"]:
        problem = "La dernière copie a échoué."
    if problem is None:
        return None
    await notify(session, "backup.stale", "Problème de copie de la base du serveur", problem + "\nVérifiez le service « backup » du serveur.", level="critical",
                 dedupe_key=f"backup:{now.date().isoformat()}")
    return problem


async def check_disk(session: AsyncSession, now: datetime | None = None) -> bool:
    """Alerts (once a day) before the disk is full: the shops' backups would be refused."""
    folder = Path(settings.BACKUP_DIR)
    if not folder.is_dir() or free_disk_gb(folder) >= settings.MIN_FREE_DISK_GB * 2:
        return False
    day = (now or datetime.now(timezone.utc)).date()
    await notify(session, "server.disk", "Le disque du serveur est presque plein", f"Il reste {free_disk_gb(folder):.1f} Go. Sous {settings.MIN_FREE_DISK_GB:.0f} Go, les sauvegardes des magasins sont refusées.",
                 level="critical", dedupe_key=f"disk:{day}")
    return True


@register("backup-watch", timedelta(hours=6))
async def backup_watch_job(session: AsyncSession) -> None:
    await check_backups(session)
    await check_disk(session)

