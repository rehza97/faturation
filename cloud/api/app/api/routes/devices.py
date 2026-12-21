"""Admin view of activated PCs, and the helpdesk action that frees a seat."""
import uuid

from fastapi import APIRouter, Depends, HTTPException
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.models.base import utcnow
from app.models.licensing import Activation, Device
from app.services import licensing as svc

router = APIRouter(prefix="/admin/devices", tags=["admin"], dependencies=[Depends(require_roles("support"))])


@router.get("")
async def list_devices(session: SessionDep, license_id: uuid.UUID | None = None) -> dict:
    q = select(Device, Activation).join(Activation, Activation.device_id == Device.device_id)
    if license_id:
        q = q.where(Device.license_id == license_id)
    rows = (await session.execute(q.order_by(Device.last_seen.desc()))).all()
    # credential_digest is never returned.
    return {"items": [{**d.model_dump(exclude={"credential_digest"}), "installation_id": a.installation_id, "revoked_at": a.revoked_at} for d, a in rows]}


@router.post("/{device_id}/revoke")
async def revoke(device_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles("support"))) -> dict:
    device = await svc.revoke_device(session, device_id, utcnow())
    if device is None:
        raise HTTPException(404, "device not found")
    audit(session, admin.email, "device.revoke", "device", str(device_id))
    await session.commit()
    return {"revoked": True}
