"""Restores: the secret addresses given to shops, and the download behind them (ADR 0030)."""
import re
import uuid

from fastapi import APIRouter, Depends, HTTPException
from fastapi.responses import FileResponse
from sqlalchemy import select

from app.api.deps import SessionDep, require_roles
from app.api.routes.backups import refuse
from app.core.audit import audit
from app.core.paging import PageDep, read_page
from app.core.ratelimit import backup_limiter
from app.core.search import matches
from app.core.updates import as_utc
from app.models.backup import RestoreLink
from app.models.base import utcnow
from app.models.licensing import CustomerAccount, License
from app.services import backups as svc

router = APIRouter(prefix="/restores", tags=["restores"], dependencies=[Depends(backup_limiter)])
admin_router = APIRouter(prefix="/admin/restores", tags=["admin"], dependencies=[Depends(require_roles("support"))])


@router.get("/{token}")
async def download_backup(token: str, session: SessionDep) -> FileResponse:
    """The locked backup, for whoever holds the address. Without the shop's recovery code the file is worth nothing."""
    try:
        link, backup = await svc.open_link(session, token, utcnow())
    except svc.BackupRefused as error:
        raise refuse(error) from error
    link.downloads, link.last_download_at = link.downloads + 1, utcnow()
    session.add(link)
    await session.commit()
    name = re.sub(r"[^\w .-]", "-", f"{backup.shop_name} {backup.made_at.replace(':', '-').replace('T', ' ')}").strip() or "sauvegarde"
    return FileResponse(svc.file_of(backup), media_type="application/octet-stream", filename=name + svc.EXTENSION, headers={"Cache-Control": "no-store"})


@admin_router.get("")
async def list_restores(session: SessionDep, page: PageDep) -> dict:
    query = (select(RestoreLink, CustomerAccount.customer_id, CustomerAccount.business_name).join(License, License.license_id == RestoreLink.license_id)
             .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id).where(matches(page.q, CustomerAccount.search_text))
             .order_by(RestoreLink.created_at.desc(), RestoreLink.link_id))
    rows, total = await read_page(session, query, page)
    now = utcnow()
    return {"total": total, "items": [{**link.model_dump(exclude={"token_hash"}), "customer_id": customer_id, "customer_name": customer,
                                       "is_open": link.cancelled_at is None and link.backup_id is not None and as_utc(link.expires_at) > now} for link, customer_id, customer in rows]}


@admin_router.post("/{link_id}/cancel")
async def cancel_restore(link_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles("support"))) -> dict:
    """The address stops to work at once."""
    link = await session.get(RestoreLink, link_id)
    if link is None:
        raise HTTPException(404, {"code": "restore_not_found"})
    link.cancelled_at = link.cancelled_at or utcnow()
    session.add(link)
    audit(session, admin.email, "restore.cancel", "license", str(link.license_id))
    await session.commit()
    return {"cancelled": True}
