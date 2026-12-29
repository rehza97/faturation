"""The shops seen from the helpdesk: one line per customer that runs the program, with what needs attention."""
from datetime import timedelta

from fastapi import APIRouter, Depends
from sqlalchemy import case, distinct, func, not_, or_, select

from app.api.deps import SessionDep, require_roles
from app.api.routes.system import SILENT_DAYS, WITHOUT_BACKUP_DAYS
from app.core.paging import PageDep, read_page
from app.core.search import matches
from app.models.backup import ShopBackup
from app.models.base import utcnow
from app.models.error_event import ErrorEvent
from app.models.licensing import Activation, CustomerAccount, Device, License

router = APIRouter(prefix="/admin/shops", tags=["admin"], dependencies=[Depends(require_roles("support", "finance"))])
ERROR_DAYS = 30


@router.get("")
async def list_shops(session: SessionDep, page: PageDep, attention: bool = False) -> dict:
    """`attention` keeps the shops with a PC without news, without a recent online backup, or with recent errors."""
    now = utcnow()
    silent_since, saved_since = now - timedelta(days=SILENT_DAYS), now - timedelta(days=WITHOUT_BACKUP_DAYS)
    saved = (select(ShopBackup.device_id, func.max(ShopBackup.received_at).label("at")).where(ShopBackup.damaged_at.is_(None)).group_by(ShopBackup.device_id).subquery())
    is_running = License.status == "active"  # a suspended shop stays in the list, but nobody has to call it
    # The oldest of its PCs decides: one that is forgotten must not hide behind a busy one.
    pcs = (select(License.customer_id, func.count().label("pcs"), func.min(Device.last_seen).label("seen"), func.min(case((is_running, Device.last_seen))).label("heard"), func.sum(case((is_running, 1), else_=0)).label("running_pcs"), func.min(case((Device.backup_is_off, None), else_=saved.c.at)).label("saved"),
                  func.sum(case((or_(Device.backup_is_off, not_(is_running)), 0), (func.coalesce(saved.c.at, Activation.created_at) < saved_since, 1), else_=0)).label("unsaved_pcs"), func.sum(case((Device.backup_is_off, 1), else_=0)).label("off_pcs"), func.min(Device.app_version).label("version"))
           .join(Device, Device.license_id == License.license_id).join(Activation, Activation.device_id == Device.device_id).outerjoin(saved, saved.c.device_id == Device.device_id)
           .where(Device.status == "active", License.status.in_(("active", "suspended"))).group_by(License.customer_id).subquery())
    errors = (select(License.customer_id, func.count(distinct(ErrorEvent.fingerprint)).label("problems"))
              .join(Activation, Activation.license_id == License.license_id).join(ErrorEvent, ErrorEvent.installation_id == Activation.installation_id)
              .where(ErrorEvent.is_proven, ErrorEvent.received_at > now - timedelta(days=ERROR_DAYS)).group_by(License.customer_id).subquery())
    problems = func.coalesce(errors.c.problems, 0)
    is_unsaved = pcs.c.unsaved_pcs > 0  # a new PC has as many days for its first backup as for the next ones
    query = (select(CustomerAccount, pcs.c.pcs, pcs.c.seen, pcs.c.saved, pcs.c.version, problems, pcs.c.heard < silent_since, is_unsaved, pcs.c.off_pcs, pcs.c.running_pcs)
             .join(pcs, pcs.c.customer_id == CustomerAccount.customer_id).outerjoin(errors, errors.c.customer_id == CustomerAccount.customer_id)
             .where(matches(page.q, CustomerAccount.search_text)).order_by(CustomerAccount.business_name, CustomerAccount.customer_id))
    if attention:
        query = query.where(or_(pcs.c.heard < silent_since, is_unsaved, problems > 0))
    rows, total = await read_page(session, query, page)
    return {"total": total, "items": [{**c.model_dump(exclude={"search_text"}), "pcs": count, "last_seen": seen, "last_backup_at": last, "app_version": version, "problems": found,
                                       "is_silent": bool(silent), "is_unsaved": bool(unsaved), "backup_is_off": off == count, "is_suspended": running == 0}
                                      for c, count, seen, last, version, found, silent, unsaved, off, running in rows]}
