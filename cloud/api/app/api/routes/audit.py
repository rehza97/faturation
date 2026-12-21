from typing import Annotated

from fastapi import APIRouter, Depends, Query
from sqlalchemy import func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.models.audit import AuditLog

router = APIRouter(prefix="/admin/audit", tags=["admin"], dependencies=[Depends(require_roles())])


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
    return {"total": total, "items": [r.model_dump() for r in rows]}
