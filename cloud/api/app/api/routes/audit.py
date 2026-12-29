import uuid
from typing import Annotated

from fastapi import APIRouter, Depends, Query
from sqlalchemy import func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.models.audit import AuditLog
from app.models.licensing import CustomerAccount, Device, License

router = APIRouter(prefix="/admin/audit", tags=["admin"], dependencies=[Depends(require_roles())])


async def _customer_names(session, rows: list[AuditLog]) -> dict[str, str]:
    """Licence and PC numbers say nothing to a reader: the name of the customer they belong to, by number."""
    ids = {r.target_id for r in rows if r.target_type in ("license", "device") and r.target_id}
    if not ids:
        return {}
    wanted = [uuid.UUID(i) for i in ids]
    licenses = select(License.license_id, CustomerAccount.business_name).join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
    devices = (select(Device.device_id, CustomerAccount.business_name).join(License, License.license_id == Device.license_id)
               .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id))
    found = [*(await session.execute(licenses.where(License.license_id.in_(wanted)))).all(), *(await session.execute(devices.where(Device.device_id.in_(wanted)))).all()]
    return {str(key): name for key, name in found}


@router.get("")
async def list_audit(session: SessionDep, actor: str | None = None, action: str | None = None, target_id: str | None = None,
                     limit: Annotated[int, Query(ge=1, le=500)] = 100, offset: Annotated[int, Query(ge=0)] = 0):
    q = select(AuditLog)
    if actor:
        q = q.where(AuditLog.actor == actor)
    if action:
        q = q.where(AuditLog.action.like(f"{action}%"))
    if target_id:
        q = q.where(AuditLog.target_id == target_id)
    total = (await session.execute(select(func.count()).select_from(q.subquery()))).scalar_one()
    rows = (await session.execute(q.order_by(AuditLog.at.desc()).limit(limit).offset(offset))).scalars().all()
    names = await _customer_names(session, rows)
    return {"total": total, "items": [{**r.model_dump(), "customer_name": names.get(r.target_id, "")} for r in rows]}
