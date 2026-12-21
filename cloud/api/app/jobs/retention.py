from datetime import datetime, timedelta, timezone

from sqlalchemy import delete
from sqlalchemy.ext.asyncio import AsyncSession
from sqlmodel import select

from app.core.audit import audit
from app.core.config import settings
from app.core.scheduler import register
from app.models.audit import AdminLogin, AuditLog
from app.models.error_event import ErrorEvent, ErrorIssue
from app.models.system import NotificationSent

NOTIFICATION_DAYS = 90


async def apply_retention(session: AsyncSession, now: datetime | None = None) -> dict[str, int]:
    """Deletes diagnostic data past its window. Financial/ledger data is never touched here."""
    now = now or datetime.now(timezone.utc)
    removed: dict[str, int] = {}
    r = await session.execute(delete(ErrorEvent).where(ErrorEvent.received_at < now - timedelta(days=settings.RETENTION_ERROR_DAYS)))
    removed["error_events"] = r.rowcount or 0
    still_has_events = select(ErrorEvent.fingerprint).distinct()
    r = await session.execute(delete(ErrorIssue).where(ErrorIssue.fingerprint.not_in(still_has_events)))
    removed["error_issues"] = r.rowcount or 0
    r = await session.execute(delete(AuditLog).where(AuditLog.at < now - timedelta(days=settings.RETENTION_AUDIT_DAYS)))
    removed["audit_log"] = r.rowcount or 0
    r = await session.execute(delete(AdminLogin).where(AdminLogin.at < now - timedelta(days=settings.RETENTION_AUDIT_DAYS)))
    removed["admin_logins"] = r.rowcount or 0
    r = await session.execute(delete(NotificationSent).where(NotificationSent.sent_at < now - timedelta(days=NOTIFICATION_DAYS)))
    removed["notifications_sent"] = r.rowcount or 0
    if any(removed.values()):
        audit(session, "system", "system.retention", "system", "", **removed)
    await session.commit()
    return removed


@register("retention", timedelta(hours=24))
async def retention_job(session: AsyncSession) -> None:
    await apply_retention(session)
