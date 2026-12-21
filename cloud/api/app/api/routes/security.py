from typing import Annotated

from fastapi import APIRouter, Depends, Query
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.config import settings
from app.models.audit import AdminLogin

router = APIRouter(prefix="/admin/security", tags=["admin"], dependencies=[Depends(require_roles())])


@router.get("/logins")
async def list_logins(session: SessionDep, failed_only: bool = False, limit: Annotated[int, Query(ge=1, le=500)] = 100):
    q = select(AdminLogin).order_by(AdminLogin.at.desc()).limit(limit)
    if failed_only:
        q = q.where(AdminLogin.success == False)  # noqa: E712
    return [{"at": r.at, "email": r.email, "ip": r.ip, "user_agent": r.user_agent, "success": r.success, "reason": r.reason}
            for r in (await session.execute(q)).scalars().all()]


@router.get("/policy")
async def policy() -> dict:
    return {"require_2fa": settings.REQUIRE_ADMIN_2FA,
            "ip_allowlist": [p.strip() for p in settings.ADMIN_ALLOWED_IPS.split(",") if p.strip()]}
