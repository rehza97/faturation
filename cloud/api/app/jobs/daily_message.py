"""One message each morning to the owner: licences that end, money that is owed, shops without news, and the state of the server."""
from datetime import datetime, timedelta, timezone
from pathlib import Path

from sqlalchemy import func
from sqlalchemy.ext.asyncio import AsyncSession
from sqlmodel import select

from app.core.config import settings
from app.core.notify import configured_channels, notify
from app.core.runtime import read_backup_status
from app.core.scheduler import register
from app.core.updates import as_utc
from app.models.error_event import ErrorEvent, ErrorIssue
from app.models.licensing import CustomerAccount, License
from app.models.system import JobRun
from app.services.backups import latest_of_devices
from app.services.payments import ALGERIA, owed_centimes, paid

ENDING_DAYS, SILENT_DAYS, WITHOUT_BACKUP_DAYS = 30, 14, 7
LONGEST_LIST = 10


def dinars(centimes: int) -> str:
    """1 250 000 centimes = "12 500 DA"."""
    whole, rest = divmod(centimes, 100)
    return f"{whole:,}".replace(",", " ") + (f",{rest:02d}" if rest else "") + " DA"


def _section(title: str, lines: list[str]) -> list[str]:
    more = [f"... et {len(lines) - LONGEST_LIST} de plus"] if len(lines) > LONGEST_LIST else []
    return ["", f"{title} ({len(lines)})", *(f"- {line}" for line in lines[:LONGEST_LIST]), *more] if lines else []


async def _ending(session: AsyncSession, now: datetime) -> list[str]:
    rows = (await session.execute(select(CustomerAccount.business_name, License.expires_at).join(License, License.customer_id == CustomerAccount.customer_id)
                                  .where(License.status == "active", License.expires_at < now + timedelta(days=ENDING_DAYS)).order_by(License.expires_at))).all()
    return [f"{name} : {'finie' if as_utc(end) <= now else 'finit'} le {as_utc(end).astimezone(ALGERIA):%d/%m/%Y}" for name, end in rows]


async def _owing(session: AsyncSession) -> list[str]:
    rows = (await session.execute(select(CustomerAccount.business_name, func.sum(owed_centimes).label("owed")).join(License, License.customer_id == CustomerAccount.customer_id)
                                  .outerjoin(paid, paid.c.license_id == License.license_id).where(owed_centimes > 0, License.status != "revoked")
                                  .group_by(CustomerAccount.customer_id, CustomerAccount.business_name).order_by(func.sum(owed_centimes).desc()))).all()
    return [f"{name} : {dinars(int(owed))}" for name, owed in rows]


async def _quiet_pcs(session: AsyncSession, now: datetime) -> tuple[list[str], list[str]]:
    """The PCs without news, and those that are seen but send no backup."""
    names = dict((await session.execute(select(CustomerAccount.customer_id, CustomerAccount.business_name))).all())
    silent, unsaved = [], []
    for device, lic, last in (await session.execute(latest_of_devices())).all():
        name, seen = names[lic.customer_id], device.last_seen and as_utc(device.last_seen)
        if seen is None or seen < now - timedelta(days=SILENT_DAYS):
            silent.append(f"{name} : vu {seen.astimezone(ALGERIA).strftime('le %d/%m/%Y') if seen else 'jamais'}")
        elif not device.backup_is_off and (last is None or as_utc(last) < now - timedelta(days=WITHOUT_BACKUP_DAYS)):
            unsaved.append(name)
    return silent, unsaved


async def _server(session: AsyncSession, now: datetime) -> list[str]:
    problems = [f"travail en échec : {name}" for name in (await session.execute(select(JobRun.name).where(JobRun.last_status == "error"))).scalars()]
    status = read_backup_status(Path(settings.DUMPS_DIR), now)
    if status["configured"] and (status.get("age_hours", float("inf")) > settings.BACKUP_MAX_AGE_HOURS or not status["last_attempt_ok"]):
        problems.append("copie de la base trop ancienne ou en échec")
    return problems


async def _errors(session: AsyncSession, now: datetime) -> list[str]:
    since = now - timedelta(days=1)
    new = (await session.execute(select(func.count()).select_from(ErrorIssue).where(ErrorIssue.first_seen > since))).scalar_one()
    unproven = (await session.execute(select(func.count()).select_from(ErrorEvent).where(ErrorEvent.received_at > since, ErrorEvent.is_proven.is_(False)))).scalar_one()
    return ([f"{new} nouvelle(s) depuis hier"] if new else []) + ([f"{unproven} rapport(s) de PC non vérifiés"] if unproven else [])


async def write_message(session: AsyncSession, now: datetime) -> str:
    """The text of today. Without a problem it still says so: a morning without message means that the server is down."""
    silent, unsaved = await _quiet_pcs(session, now)
    lines = [*_section("Problèmes du serveur", await _server(session, now)), *_section("Licences à renouveler", await _ending(session, now)),
             *_section("Reste à payer", await _owing(session)), *_section(f"PC sans nouvelles depuis {SILENT_DAYS} jours", silent),
             *_section(f"PC sans sauvegarde en ligne depuis {WITHOUT_BACKUP_DAYS} jours", unsaved), *_section("Erreurs", await _errors(session, now))]
    return "\n".join(lines).strip() or "Rien à signaler. Tout va bien."


@register("daily-message", timedelta(minutes=15))
async def daily_message_job(session: AsyncSession) -> None:
    await send_if_due(session, datetime.now(timezone.utc))


async def send_if_due(session: AsyncSession, now: datetime) -> bool:
    """Sends once a day from the chosen hour on. When no channel answers, the next round tries again."""
    local = now.astimezone(ALGERIA)
    if local.hour < settings.DAILY_MESSAGE_HOUR or not configured_channels():
        return False
    return bool(await notify(session, "daily", f"Point du {local:%d/%m/%Y}", await write_message(session, now), dedupe_key=f"daily:{local.date()}"))
