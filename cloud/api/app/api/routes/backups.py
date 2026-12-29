"""Backups of the shops. The program sends one a day; the helpdesk sees them and prepares a restore (ADR 0030)."""
import re
import uuid
from datetime import datetime
from typing import Annotated

from fastapi import APIRouter, Depends, Header, HTTPException, Request
from sqlalchemy import func, select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.paging import PageDep, read_page
from app.core.ratelimit import backup_limiter
from app.core.search import matches
from app.models.backup import RestoreLink, ShopBackup
from app.models.base import utcnow
from app.models.licensing import CustomerAccount, Device, License
from app.services import backups as svc
from app.services.backups import BackupRefused
from app.services.licensing import LicenseError, authenticate_device

router = APIRouter(prefix="/backups", tags=["backups"], dependencies=[Depends(backup_limiter)])
admin_router = APIRouter(prefix="/admin/backups", tags=["admin"], dependencies=[Depends(require_roles("support"))])
_SHA256 = re.compile(r"^[0-9a-f]{64}$")


def refuse(error: BackupRefused | LicenseError) -> HTTPException:
    """The form that the program and the panel read: {"detail": {"code": "..."}}."""
    return HTTPException(error.status, {"code": error.code})


@router.post("")
async def upload(request: Request, session: SessionDep, x_installation_id: Annotated[str, Header(max_length=64)], x_device_credential: Annotated[str, Header(max_length=200)],
                 x_backup_sha256: Annotated[str, Header(max_length=64)], content_length: Annotated[int, Header(ge=1)]) -> dict:
    """The body is the file itself. Sending the same file again is safe: it is kept once."""
    now, sha = utcnow(), x_backup_sha256.lower()
    if not _SHA256.match(sha):
        raise HTTPException(422, {"code": "backup_damaged"})
    try:
        device, _, lic = await authenticate_device(session, x_installation_id, x_device_credential)
        device_id, license_id = device.device_id, lic.license_id
        if known := await svc.known_backup(session, device_id, sha):
            if known.damaged_at is None:
                return {"backup_id": known.backup_id, "known": True}
            await svc.forget(session, known)  # the good file is here again
        await svc.check_room(session, device_id, content_length, now)
        await session.commit()  # an upload can last long: the database connection goes back meanwhile
        backup = await svc.receive(session, device_id, license_id, sha, request.stream(), now)
    except (BackupRefused, LicenseError) as error:
        raise refuse(error) from error
    return {"backup_id": backup.backup_id, "known": False}


@admin_router.get("")
async def list_backups(session: SessionDep, page: PageDep, customer_id: uuid.UUID | None = None) -> dict:
    """Newest first, with the space used by all of them."""
    query = (select(ShopBackup, CustomerAccount.customer_id, CustomerAccount.business_name, CustomerAccount.contact, Device.pc_name, Device.label)
             .join(License, License.license_id == ShopBackup.license_id).join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
             .join(Device, Device.device_id == ShopBackup.device_id).where(matches(page.q, CustomerAccount.search_text, Device.pc_name, Device.label))
             .order_by(ShopBackup.received_at.desc(), ShopBackup.backup_id))
    if customer_id:
        query = query.where(License.customer_id == customer_id)
    rows, total = await read_page(session, query, page)
    used = (await session.execute(select(func.coalesce(func.sum(ShopBackup.size), 0)))).scalar_one()
    return {"total": total, "used_bytes": int(used), "items": [{**b.model_dump(), "customer_id": customer_id, "customer_name": customer, "customer_contact": contact, "pc_name": label or pc_name}
                                                               for b, customer_id, customer, contact, pc_name, label in rows]}


@admin_router.post("/{backup_id}/restore-link", status_code=201)
async def prepare_restore(backup_id: uuid.UUID, request: Request, session: SessionDep, admin=Depends(require_roles("support"))) -> dict:
    """Makes the secret address where the shop downloads this backup. It is shown once."""
    backup = await session.get(ShopBackup, backup_id)
    if backup is None:
        raise HTTPException(404, {"code": "backup_not_found"})
    try:
        link, token = await svc.create_link(session, backup, admin.email, utcnow())
    except BackupRefused as error:
        raise refuse(error) from error
    audit(session, admin.email, "restore.prepare", "license", str(backup.license_id), made_at=backup.made_at)
    await session.commit()
    address = f"{request.url.scheme}://{request.headers.get('host', '')}{request.app.url_path_for('download_backup', token=token)}"
    message = (f"Votre sauvegarde du {_french(backup.made_at)} : {address}\nOuvrez cette adresse sur le nouveau PC avant le {link.expires_at:%d/%m/%Y}. "
               "Installez le programme et activez-le avec votre clé, cliquez sur « Restaurer une sauvegarde », puis choisissez le fichier téléchargé. "
               "Il faut votre code de récupération.")
    return {**_link_shown(link), "message": message, "address": address}


def _french(moment: str) -> str:
    """The shop's own date, day first; as it stands when the file holds something else."""
    try:
        return f"{datetime.fromisoformat(moment):%d/%m/%Y à %H:%M}"
    except ValueError:
        return moment


def _link_shown(link: RestoreLink) -> dict:
    return link.model_dump(exclude={"token_hash"})
