from datetime import datetime, timedelta, timezone
from pathlib import Path

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy import func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.config import settings
from app.core import mail
from app.core.audit import audit
from app.core.notify import configured_channels, notify
from app.core.runtime import read_backup_status
from app.core.scheduler import registered_jobs
from app.core.updates import as_utc
from app.models.base import utcnow
from app.models.error_event import ErrorIssue
from app.models.licensing import CustomerAccount, Device, License
from app.models.system import JobRun
from app.services.backups import free_disk_gb, latest_of_devices
from app.services.payments import owed_centimes, paid

router = APIRouter(prefix="/admin/system", tags=["admin"], dependencies=[Depends(require_roles("support", "finance"))])
ENDING_DAYS, SILENT_DAYS, WITHOUT_BACKUP_DAYS = 30, 14, 7


@router.get("/overview")
async def overview(session: SessionDep) -> dict:
    """The first page: what is going on and who to call today."""
    now = utcnow()

    async def count(model, *conditions) -> int:
        return (await session.execute(select(func.count()).select_from(model).where(*conditions))).scalar_one()

    running = License.status == "active"
    ending = (await session.execute(select(License.license_id, CustomerAccount.customer_id, CustomerAccount.business_name, CustomerAccount.contact, License.plan_name, License.expires_at)
                                    .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
                                    .where(running, License.expires_at < now + timedelta(days=ENDING_DAYS)).order_by(License.expires_at))).all()
    silent = (await session.execute(select(Device.device_id, CustomerAccount.business_name, CustomerAccount.contact, Device.last_seen)
                                    .join(License, License.license_id == Device.license_id)
                                    .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
                                    .where(running, Device.status == "active", Device.last_seen < now - timedelta(days=SILENT_DAYS)).order_by(Device.last_seen))).all()
    owed = (await session.execute(select(func.coalesce(func.sum(owed_centimes), 0)).select_from(License).outerjoin(paid, paid.c.license_id == License.license_id)
                                  .where(owed_centimes > 0, License.status != "revoked"))).scalar_one()
    since = now - timedelta(days=WITHOUT_BACKUP_DAYS)
    unsaved = sum(not pc.backup_is_off and (last is None or as_utc(last) < since) for pc, _, last in (await session.execute(latest_of_devices())).all())
    versions = (await session.execute(select(Device.app_version, func.count()).where(Device.status == "active").group_by(Device.app_version))).all()
    return {"customers": await count(CustomerAccount), "licenses": await count(License, running), "suspended": await count(License, License.status == "suspended"),
            "devices": await count(Device, Device.status == "active"), "open_errors": await count(ErrorIssue, ErrorIssue.status == "open"),
            "ending": [dict(row._mapping) for row in ending], "silent": [dict(row._mapping) for row in silent], "versions": dict(versions), "owed_centimes": int(owed), "without_backup": unsaved}


@router.get("/options")
async def options() -> dict:
    """What this server can do, so the panel offers nothing that would fail."""
    return {"can_email": mail.can_send(), "vendor_name": settings.VENDOR_NAME, "vendor_details": settings.VENDOR_DETAILS}


@router.post("/test-alert")
async def test_alert(session: SessionDep, admin=Depends(require_roles())) -> dict:
    """Sends one message by every channel, to know that a real alert would arrive."""
    channels = configured_channels()
    if not channels:
        raise HTTPException(409, {"code": "no_alert_channel"})
    delivered = await notify(session, "test", "Message d'essai", "Les alertes de ce serveur arrivent bien ici.")
    audit(session, admin.email, "system.test_alert", "system", "", delivered=delivered)
    await session.commit()
    return {"delivered": delivered, "failed": [c for c in channels if c not in delivered]}


@router.get("/health", dependencies=[Depends(require_roles("support"))])
async def health(session: SessionDep) -> dict:
    import app.jobs  # noqa: F401
    runs = {r.name: r for r in (await session.execute(select(JobRun))).scalars().all()}
    jobs = [{"name": n, "every_seconds": int(every.total_seconds()), "last_status": runs[n].last_status if n in runs else "never",
             "last_finished_at": runs[n].last_finished_at if n in runs else None, "last_error": runs[n].last_error if n in runs else ""}
            for n, (every, _) in registered_jobs().items()]
    return {"time": datetime.now(timezone.utc), "backups": read_backup_status(Path(settings.DUMPS_DIR)),
            "alert_channels": configured_channels(), "jobs": jobs, "environment": settings.ENVIRONMENT,
            "free_disk_gb": round(free_disk_gb(Path(settings.BACKUP_DIR)), 1) if Path(settings.BACKUP_DIR).is_dir() else None}

