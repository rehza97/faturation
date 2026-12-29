from fastapi import APIRouter, Depends
from sqlalchemy import select

from app.api.deps import SessionDep, require_roles
from app.core.config import settings
from app.core.paging import PageDep, read_page
from app.core.search import matches
from app.models.audit import AdminLogin

router = APIRouter(prefix="/admin/security", tags=["admin"], dependencies=[Depends(require_roles())])


@router.get("/logins")
async def list_logins(session: SessionDep, page: PageDep, failed_only: bool = False) -> dict:
    q = select(AdminLogin).where(matches(page.q, AdminLogin.email, AdminLogin.ip)).order_by(AdminLogin.at.desc(), AdminLogin.id)
    if failed_only:
        q = q.where(AdminLogin.success == False)  # noqa: E712
    rows, total = await read_page(session, q, page)
    return {"total": total, "items": [{"id": r.id, "at": r.at, "email": r.email, "ip": r.ip, "user_agent": r.user_agent, "success": r.success, "reason": r.reason}
            for (r,) in rows]}


@router.get("/policy")
async def policy() -> dict:
    return {"require_2fa": settings.REQUIRE_ADMIN_2FA,
            "ip_allowlist": [p.strip() for p in settings.ADMIN_ALLOWED_IPS.split(",") if p.strip()]}
