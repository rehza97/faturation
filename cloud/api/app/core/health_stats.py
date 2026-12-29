"""Error rate per released version: drives the spike alert and auto-halt. Only reports of PCs that proved who they are count."""
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone

from sqlalchemy import distinct, func
from sqlalchemy.ext.asyncio import AsyncSession
from sqlmodel import select

from app.models.error_event import ErrorEvent


@dataclass(frozen=True)
class VersionRate:
    version: str
    errors: int
    devices: int

    @property
    def per_device(self) -> float:
        return self.errors / self.devices if self.devices else 0.0


async def version_error_rates(session: AsyncSession, window: timedelta, now: datetime | None = None) -> list[VersionRate]:
    now = now or datetime.now(timezone.utc)
    rows = await session.execute(
        select(ErrorEvent.app_version, func.count(ErrorEvent.id), func.count(distinct(ErrorEvent.installation_id)))
        .where(ErrorEvent.received_at >= now - window, ErrorEvent.app_version != "", ErrorEvent.kind != "user_report", ErrorEvent.is_proven)
        .group_by(ErrorEvent.app_version))
    return [VersionRate(v, e, d) for v, e, d in rows.all()]
