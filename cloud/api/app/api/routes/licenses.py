"""Licence endpoints. Admin: create/list/renew/suspend/rotate. Desktop: activate, validate, deactivate.

Desktop calls are unauthenticated by admin token; they prove themselves with the activation key (activate) or the
device credential (validate, deactivate) and are rate-limited so a guessed key stays impractical.
"""
import uuid
from typing import Annotated

from fastapi import APIRouter, Depends, Header, HTTPException
from sqlalchemy import func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.entitlement import public_key_b64
from app.core.ratelimit import license_limiter
from app.models.base import utcnow
from app.models.licensing import Activation, CustomerAccount, License, LicensePlan
from app.schemas.licensing import ActivateRequest, CustomerCreate, LicenseCreate, LicenseStatusUpdate
from app.services import licensing as svc
from app.services.licensing import LicenseError

router = APIRouter(prefix="/licenses", tags=["licenses"], dependencies=[Depends(license_limiter)])
admin_router = APIRouter(prefix="/admin", tags=["admin"], dependencies=[Depends(require_roles("support"))])

InstallationId = Annotated[str, Header(alias="X-Installation-Id", min_length=8, max_length=64)]
DeviceCredential = Annotated[str, Header(alias="X-Device-Credential", min_length=10, max_length=200)]


def _refuse(err: LicenseError) -> HTTPException:
    """Turns a LicenseError into the JSON the desktop app reads: {"detail": {"code": "..."}}."""
    return HTTPException(err.status, {"code": err.code})


# ------------------------------------------------------------------ desktop

@router.post("/activate")
async def activate(body: ActivateRequest, session: SessionDep) -> dict:
    try:
        result = await svc.activate(session, body.activation_key, body.installation_id, body.public_identity, utcnow())
    except LicenseError as err:
        await session.rollback()
        raise _refuse(err) from err
    await session.commit()
    return {**result, "public_key": public_key_b64()}


@router.post("/validate")
async def validate(session: SessionDep, installation_id: InstallationId, credential: DeviceCredential) -> dict:
    try:
        result = await svc.validate(session, installation_id, credential, utcnow())
    except LicenseError as err:
        await session.rollback()
        raise _refuse(err) from err
    await session.commit()
    return result


@router.post("/deactivate", status_code=204)
async def deactivate(session: SessionDep, installation_id: InstallationId, credential: DeviceCredential) -> None:
    try:
        await svc.deactivate(session, installation_id, credential, utcnow())
    except LicenseError as err:
        await session.rollback()
        raise _refuse(err) from err
    await session.commit()


# ------------------------------------------------------------------ admin: customers

@admin_router.get("/customers")
async def list_customers(session: SessionDep) -> dict:
    rows = (await session.execute(select(CustomerAccount).order_by(CustomerAccount.business_name))).scalars().all()
    return {"items": [c.model_dump() for c in rows]}


@admin_router.post("/customers", status_code=201)
async def create_customer(body: CustomerCreate, session: SessionDep, admin=Depends(require_roles())) -> dict:
    customer = CustomerAccount(**body.model_dump())
    session.add(customer)
    audit(session, admin.email, "customer.create", "customer", body.business_name)
    await session.commit()
    return customer.model_dump()


# ------------------------------------------------------------------ admin: licences

@admin_router.get("/licenses")
async def list_licenses(session: SessionDep) -> dict:
    seats = dict((await session.execute(select(Activation.license_id, func.count()).where(Activation.revoked_at.is_(None))
                                        .group_by(Activation.license_id))).all())
    rows = (await session.execute(select(License).order_by(License.issued_at.desc()))).scalars().all()
    # activation_secret_hash is never returned.
    return {"items": [{**lic.model_dump(exclude={"activation_secret_hash"}), "seats_used": seats.get(lic.license_id, 0)} for lic in rows]}


@admin_router.post("/licenses", status_code=201)
async def create_license(body: LicenseCreate, session: SessionDep, admin=Depends(require_roles())) -> dict:
    customer = await session.get(CustomerAccount, body.customer_id)
    plan = await session.get(LicensePlan, body.plan_id)
    if customer is None or plan is None:
        raise HTTPException(404, "customer or plan not found")
    try:
        lic, activation_key = svc.create_license(customer.customer_id, plan, utcnow())
    except LicenseError as err:
        raise _refuse(err) from err
    session.add(lic)
    audit(session, admin.email, "license.create", "license", str(lic.license_id), plan=plan.name, customer=customer.business_name)
    await session.commit()
    # The key is shown exactly once. Only its hash is stored.
    return {**lic.model_dump(exclude={"activation_secret_hash"}), "activation_key": activation_key}


async def _get_license(session, license_id: uuid.UUID) -> License:
    lic = await session.get(License, license_id)
    if lic is None:
        raise HTTPException(404, "license not found")
    return lic


@admin_router.patch("/licenses/{license_id}")
async def set_status(license_id: uuid.UUID, body: LicenseStatusUpdate, session: SessionDep, admin=Depends(require_roles())) -> dict:
    lic = await _get_license(session, license_id)
    lic.status = body.status
    session.add(lic)
    audit(session, admin.email, "license.status", "license", str(license_id), status=body.status)
    await session.commit()
    return lic.model_dump(exclude={"activation_secret_hash"})


@admin_router.post("/licenses/{license_id}/renew")
async def renew(license_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles())) -> dict:
    lic = await _get_license(session, license_id)
    try:
        svc.renew_license(lic, utcnow())
    except LicenseError as err:
        raise _refuse(err) from err
    session.add(lic)
    audit(session, admin.email, "license.renew", "license", str(license_id), expires_at=str(lic.expires_at))
    await session.commit()
    return lic.model_dump(exclude={"activation_secret_hash"})


@admin_router.post("/licenses/{license_id}/apply-plan-terms")
async def apply_plan_terms(license_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles())) -> dict:
    """Deliberate, owner-only: bring this licence to its plan's CURRENT terms (ADR 0009 #5). Plain plan edits never do this."""
    lic = await _get_license(session, license_id)
    plan = await session.get(LicensePlan, lic.plan_id) if lic.plan_id else None
    if plan is None:
        raise HTTPException(409, {"code": "license_has_no_plan"})
    changes = svc.apply_plan_terms(lic, plan)
    session.add(lic)
    audit(session, admin.email, "license.apply_plan_terms", "license", str(license_id), plan=plan.name, changes=changes)
    await session.commit()
    return {**lic.model_dump(exclude={"activation_secret_hash"}), "changes": changes}


@admin_router.post("/licenses/{license_id}/rotate-secret")
async def rotate(license_id: uuid.UUID, session: SessionDep, admin=Depends(require_roles())) -> dict:
    lic = await _get_license(session, license_id)
    key = svc.rotate_secret(lic)
    session.add(lic)
    audit(session, admin.email, "license.rotate_secret", "license", str(license_id))
    await session.commit()
    return {"activation_key": key}
