from datetime import datetime, timedelta, timezone

from sqlalchemy.ext.asyncio import AsyncSession
from sqlmodel import select

from app.core.audit import audit
from app.core.config import settings
from app.core.health_stats import version_error_rates
from app.core.notify import notify
from app.core.scheduler import register
from app.models.release import AppRelease


def _utc(v: datetime) -> datetime:
    return v.replace(tzinfo=timezone.utc) if v.tzinfo is None else v.astimezone(timezone.utc)


async def halt_bad_releases(session: AsyncSession, now: datetime | None = None) -> list[str]:
    """Pauses (rollout -> 0) recent releases whose errors/device exceed the threshold. Installed devices keep it;
    nobody new receives it. Security releases are alerted, never auto-paused."""
    if not settings.AUTO_HALT_ENABLED:
        return []
    now = now or datetime.now(timezone.utc)
    window = timedelta(hours=settings.AUTO_HALT_WINDOW_HOURS)
    rates = {r.version: r for r in await version_error_rates(session, window, now)}
    halted = []
    releases = (await session.execute(select(AppRelease).where(AppRelease.status == "published", AppRelease.halted_at.is_(None)))).scalars().all()
    for rel in releases:
        if rel.released_at is None or now - _utc(rel.released_at) > window:
            continue
        rate = rates.get(rel.version)
        if rate is None or rate.devices < settings.AUTO_HALT_MIN_DEVICES or rate.per_device < settings.AUTO_HALT_THRESHOLD:
            continue
        detail = f"{rate.errors} erreurs sur {rate.devices} PC ({rate.per_device:.1f} par PC) en {settings.AUTO_HALT_WINDOW_HOURS} h"
        if rel.is_security:
            await notify(session, "release.security_errors", f"Beaucoup d'erreurs dans la correction de sécurité {rel.version}", detail,
                         level="critical", dedupe_key=f"secerr:{rel.version}")
            continue
        if rel.rollout_percent == 0:
            continue
        rel.rollout_percent, rel.halted_at, rel.halt_reason = 0, now, detail
        session.add(rel)
        audit(session, "system", "release.auto_halt", "release", rel.version, reason=detail)
        await session.commit()
        await notify(session, "release.auto_halt", f"Version {rel.version} arrêtée par le serveur",
                     detail + "\nAucun nouveau PC ne la recevra avant que vous la relanciez.", level="critical",
                     dedupe_key=f"autohalt:{rel.version}")
        halted.append(rel.version)
    return halted


@register("auto-halt", timedelta(minutes=15))
async def auto_halt_job(session: AsyncSession) -> None:
    await halt_bad_releases(session)
