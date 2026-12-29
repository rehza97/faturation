"""Admin CRUD for licence plans (ADR 0006). Plans are deactivated, never deleted, because licences reference them."""
import uuid

from fastapi import APIRouter, Depends, HTTPException
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.models.licensing import LicensePlan
from app.schemas.license_plan import PlanCreate, PlanUpdate

router = APIRouter(prefix="/admin/plans", tags=["admin"], dependencies=[Depends(require_roles("support", "finance"))])


@router.get("")
async def list_plans(session: SessionDep):
    plans = (await session.execute(select(LicensePlan).order_by(LicensePlan.name))).scalars().all()
    return {"items": [p.model_dump() for p in plans]}


@router.post("", status_code=201)
async def create_plan(body: PlanCreate, session: SessionDep, admin=Depends(require_roles())):
    if (await session.execute(select(LicensePlan).where(LicensePlan.name == body.name))).scalar_one_or_none():
        raise HTTPException(409, "a plan with this name already exists")
    plan = LicensePlan(**body.model_dump())
    session.add(plan)
    audit(session, admin.email, "plan.create", "license_plan", body.name, expiry_mode=body.expiry_mode)
    await session.commit()
    return plan.model_dump()


@router.patch("/{plan_id}")
async def update_plan(plan_id: str, body: PlanUpdate, session: SessionDep, admin=Depends(require_roles())):
    try:
        plan = await session.get(LicensePlan, uuid.UUID(plan_id))
    except ValueError:
        plan = None
    if plan is None:
        raise HTTPException(404, "plan not found")
    changes = body.model_dump(exclude_unset=True)
    for field, value in changes.items():
        setattr(plan, field, value)
    session.add(plan)
    audit(session, admin.email, "plan.update", "license_plan", plan.name, **{k: str(v) for k, v in changes.items()})
    await session.commit()
    return plan.model_dump()
