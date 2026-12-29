"""Admin view of activated PCs, and the helpdesk action that frees a seat."""
import uuid

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy import func, select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.paging import PageDep, read_page
from app.core.search import matches
from app.models.backup import ShopBackup
from app.models.base import utcnow
from app.models.licensing import Activation, CustomerAccount, Device, License
from app.schemas.licensing import DeviceUpdate
from app.services import licensing as svc

router = APIRouter(prefix="/admin/devices", tags=["admin"], dependencies=[Depends(require_roles("support", "finance"))])


@router.get("")
async def list_devices(session: SessionDep, page: PageDep, license_id: uuid.UUID | None = None, customer_id: uuid.UUID | None = None) -> dict:
    last = (select(ShopBackup.device_id, func.max(ShopBackup.received_at).label("at")).where(ShopBackup.damaged_at.is_(None)).group_by(ShopBackup.device_id).subquery())
    q = (select(Device, Activation, License.plan_name, License.status, CustomerAccount.customer_id, CustomerAccount.business_name, last.c.at).join(Activation, Activation.device_id == Device.device_id)
         .join(License, License.license_id == Device.license_id).join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
         .outerjoin(last, last.c.device_id == Device.device_id)
         .where(matches(page.q, CustomerAccount.search_text, Device.pc_name, Device.label, Activation.installation_id)))
    if license_id:
        q = q.where(Device.license_id == license_id)
    if customer_id:
        q = q.where(License.customer_id == customer_id)
    rows, total = await read_page(session, q.order_by(Device.last_seen.desc(), Device.device_id), page)
    # credential_digest is never returned.
    return {"items": [{**d.model_dump(exclude={"credential_digest"}), "installation_id": a.installation_id, "activated_at": a.created_at, "revoked_at": a.revoked_at,
                       "plan_name": plan, "license_status": status, "customer_id": buyer, "customer_name": customer, "last_backup_at": last_backup} for d, a, plan, status, buyer, customer, last_backup in rows], "total": total}


@router.patch("/{device_id}")
async def rename(device_id: uuid.UUID, body: DeviceUpdate, session: SessionDep, admin=Depends(require_roles("support"))) -> dict:
    """A name a person understands, like "Caisse 1". It only shows in this panel."""
    device = await session.get(Device, device_id)
    if device is None:
        raise HTTPException(404, "device not found")
    device.label = body.label.strip()
    session.add(device)
    audit(session, admin.email, "device.rename", "device", str(device_id), name=device.label)
    await session.commit()
    return {"label": device.label}


@router.post("/{device_id}/revoke")
async def revoke(device_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles("support"))) -> dict:
    device = await svc.revoke_device(session, device_id, utcnow())
    if device is None:
        raise HTTPException(404, "device not found")
    audit(session, admin.email, "device.revoke", "device", str(device_id))
    await session.commit()
    return {"revoked": True}
