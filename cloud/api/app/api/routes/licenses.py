"""Licence endpoints. Admin: create/list/renew/suspend/rotate. Desktop: activate, validate, deactivate.

Desktop calls are unauthenticated by admin token; they prove themselves with the activation key (activate) or the
device credential (validate, deactivate) and are rate-limited so a guessed key stays impractical.
"""
import logging
import uuid
from datetime import timedelta
from typing import Annotated, Literal

from fastapi import APIRouter, Depends, Header, HTTPException, Request
from sqlalchemy import func, select as columns
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core import mail
from app.core.audit import audit
from app.core.entitlement import public_key_b64
from app.core.paging import PageDep, read_page
from app.core.ratelimit import license_limiter
from app.core.search import matches
from app.core.updates import as_utc
from app.models.base import utcnow
from app.models.licensing import Activation, CustomerAccount, License, LicensePlan
from app.schemas.licensing import (ActivateRequest, CustomerCreate, CustomerEmail, CustomerUpdate, LicenseCreate, LicenseRenew, LicenseUpdate,
                                   ValidateRequest)
from app.services import licensing as svc
from app.services.customers import email_in, refresh_search_text
from app.services.licensing import LicenseError
from app.services.payments import owed_centimes, paid, paid_centimes, record_payment

logger = logging.getLogger("facturation.licenses")
router = APIRouter(prefix="/licenses", tags=["licenses"], dependencies=[Depends(license_limiter)])
admin_router = APIRouter(prefix="/admin", tags=["admin"], dependencies=[Depends(require_roles("support", "finance"))])
seller = require_roles("finance")  # sells: customers, licences, keys

InstallationId = Annotated[str, Header(alias="X-Installation-Id", min_length=8, max_length=64)]
DeviceCredential = Annotated[str, Header(alias="X-Device-Credential", min_length=10, max_length=200)]


def _refuse(err: LicenseError) -> HTTPException:
    """Turns a LicenseError into the JSON the desktop app reads: {"detail": {"code": "..."}}."""
    return HTTPException(err.status, {"code": err.code})


# ------------------------------------------------------------------ desktop

@router.post("/activate")
async def activate(body: ActivateRequest, session: SessionDep) -> dict:
    try:
        result = await svc.activate(session, body.activation_key, body.installation_id, body.public_identity, utcnow(), body.pc_name.strip())
    except LicenseError as err:
        await session.rollback()
        raise _refuse(err) from err
    await session.commit()
    return {**result, "public_key": public_key_b64()}


@router.post("/validate")
async def validate(session: SessionDep, installation_id: InstallationId, credential: DeviceCredential, body: ValidateRequest | None = None) -> dict:
    told = body or ValidateRequest()
    try:
        result = await svc.validate(session, installation_id, credential, utcnow(), told.pc_name.strip(), told.backup_is_off)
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
async def list_customers(session: SessionDep, page: PageDep) -> dict:
    sold = columns(License.customer_id, func.count().label("licenses")).group_by(License.customer_id).subquery()
    query = (columns(CustomerAccount, func.coalesce(sold.c.licenses, 0)).outerjoin(sold, sold.c.customer_id == CustomerAccount.customer_id)
             .where(matches(page.q, CustomerAccount.search_text)).order_by(CustomerAccount.business_name, CustomerAccount.customer_id))
    rows, total = await read_page(session, query, page)
    return {"items": [{**_shown(c), "licenses": licenses} for c, licenses in rows], "total": total}


def _shown(customer: CustomerAccount) -> dict:
    return customer.model_dump(exclude={"search_text"})


async def _refuse_known_name(session, name: str, but: uuid.UUID | None = None) -> None:
    """Two customers with one name would be sold and renewed by mistake for each other."""
    known = (await session.execute(select(CustomerAccount.customer_id).where(func.lower(CustomerAccount.business_name) == name.strip().lower()))).scalars().all()
    if any(found != but for found in known):
        raise HTTPException(409, {"code": "customer_exists"})


async def _get_customer(session, customer_id: uuid.UUID) -> CustomerAccount:
    customer = await session.get(CustomerAccount, customer_id)
    if customer is None:
        raise HTTPException(404, {"code": "customer_not_found"})
    return customer


@admin_router.get("/customers/{customer_id}")
async def get_customer(customer_id: uuid.UUID, session: SessionDep) -> dict:
    return _shown(await _get_customer(session, customer_id))


@admin_router.post("/customers/{customer_id}/email", status_code=202)
async def write_to_customer(customer_id: uuid.UUID, body: CustomerEmail, session: SessionDep, admin=Depends(require_roles("support", "finance"))) -> dict:
    """Sends a message to the address in the customer's record. The text may hold a key, so the journal only keeps its subject."""
    customer = await _get_customer(session, customer_id)
    address = email_in(customer.contact)
    if address is None:
        raise HTTPException(409, {"code": "customer_has_no_email"})
    if not mail.can_send():
        raise HTTPException(409, {"code": "mail_not_configured"})
    name = customer.business_name
    try:
        await mail.send_mail(address, body.subject, body.body)
    except Exception as error:  # noqa: BLE001 - whatever the mail server says, the person sends it another way
        logger.error("an e-mail to a customer failed: %s", type(error).__name__)
        raise HTTPException(502, {"code": "mail_failed"}) from error
    audit(session, admin.email, "customer.email", "customer", name, subject=body.subject)
    await session.commit()
    return {"sent_to": address}


@admin_router.patch("/customers/{customer_id}")
async def update_customer(customer_id: uuid.UUID, body: CustomerUpdate, session: SessionDep, admin=Depends(seller)) -> dict:
    customer = await _get_customer(session, customer_id)
    changes = body.model_dump(exclude_none=True)
    if "business_name" in changes:
        await _refuse_known_name(session, changes["business_name"], but=customer_id)
    for field, value in changes.items():
        setattr(customer, field, value.strip())
    refresh_search_text(customer)
    session.add(customer)
    audit(session, admin.email, "customer.update", "customer", customer.business_name, fields=sorted(changes))
    await session.commit()
    return _shown(customer)


@admin_router.delete("/customers/{customer_id}", status_code=204)
async def delete_customer(customer_id: uuid.UUID, session: SessionDep, admin=Depends(seller)) -> None:
    """Only for a customer entered by mistake: one who ever had a licence stays."""
    customer = await _get_customer(session, customer_id)
    if (await session.execute(select(License.license_id).where(License.customer_id == customer_id).limit(1))).first():
        raise HTTPException(409, {"code": "customer_has_licenses"})
    await session.delete(customer)
    audit(session, admin.email, "customer.delete", "customer", customer.business_name)
    await session.commit()


@admin_router.post("/customers", status_code=201)
async def create_customer(body: CustomerCreate, session: SessionDep, admin=Depends(seller)) -> dict:
    await _refuse_known_name(session, body.business_name)
    customer = CustomerAccount(**{field: value.strip() for field, value in body.model_dump().items()})
    refresh_search_text(customer)
    session.add(customer)
    audit(session, admin.email, "customer.create", "customer", body.business_name)
    await session.commit()
    return _shown(customer)


# ------------------------------------------------------------------ admin: licences

@admin_router.get("/licenses")
async def list_licenses(session: SessionDep, page: PageDep, state: Literal["", "ending", "unpaid", "stopped"] = "", customer_id: uuid.UUID | None = None) -> dict:
    seats = (columns(Activation.license_id, func.count().label("used")).where(Activation.revoked_at.is_(None)).group_by(Activation.license_id).subquery())
    query = (columns(License, CustomerAccount.business_name, CustomerAccount.contact, func.coalesce(seats.c.used, 0), paid_centimes)
             .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
             .outerjoin(seats, seats.c.license_id == License.license_id).outerjoin(paid, paid.c.license_id == License.license_id)
             .where(matches(page.q, CustomerAccount.search_text, License.plan_name, License.note)).order_by(License.issued_at.desc(), License.license_id))
    if customer_id:
        query = query.where(License.customer_id == customer_id)
    if state == "ending":
        query = query.where(License.status == "active", License.expires_at < utcnow() + timedelta(days=30))
    elif state == "unpaid":
        query = query.where(owed_centimes > 0, License.status != "revoked")
    elif state == "stopped":
        query = query.where(License.status != "active")
    rows, total = await read_page(session, query, page)
    return {"items": [{**_sold(lic), "customer_name": name, "customer_contact": contact, "seats_used": used, "paid_centimes": int(received)}
                      for lic, name, contact, used, received in rows], "total": total}


def _sold(lic: License) -> dict:
    """A licence for the panel, without the hash of its key."""
    return lic.model_dump(exclude={"activation_secret_hash"})


def _key_message(key: str, request: Request) -> str:
    """What the customer needs to activate the program, ready to send. The key is shown exactly once; only its hash is stored."""
    address = f"{request.url.scheme}://{request.headers.get('host', '')}"
    return (f"Votre clé d'activation : {key}\n"
            "Le programme la demande à sa première ouverture. S'il est déjà en service : menu Aide, Licence.\n"
            f"Adresse du serveur, si elle est demandée : {address}\n"
            "Tapez la clé, puis cliquez sur « Activer ce PC ». Il faut internet.")


@admin_router.post("/licenses", status_code=201)
async def create_license(body: LicenseCreate, request: Request, session: SessionDep, admin=Depends(seller)) -> dict:
    customer = await session.get(CustomerAccount, body.customer_id)
    plan = await session.get(LicensePlan, body.plan_id)
    if customer is None or plan is None:
        raise HTTPException(404, "customer or plan not found")
    try:
        lic, activation_key = svc.create_license(customer.customer_id, plan, utcnow())
    except LicenseError as err:
        raise _refuse(err) from err
    lic.billed_centimes = body.price_centimes if body.price_centimes is not None else plan.price_centimes or 0
    session.add(lic)
    await session.flush()
    payment = await record_payment(session, lic, body.payment, admin.email, utcnow()) if body.payment else None
    audit(session, admin.email, "license.create", "license", str(lic.license_id), plan=plan.name, customer=customer.business_name, price=lic.billed_centimes // 100,
          **({"receipt": payment.receipt_number} if payment else {}))
    await session.commit()
    return {**_sold(lic), "activation_key": activation_key, "message": _key_message(activation_key, request), "payment_id": payment and payment.payment_id}


async def _get_license(session, license_id: uuid.UUID) -> License:
    lic = await session.get(License, license_id)
    if lic is None:
        raise HTTPException(404, "license not found")
    return lic


@admin_router.patch("/licenses/{license_id}")
async def update_license(license_id: uuid.UUID, body: LicenseUpdate, session: SessionDep, admin=Depends(seller)) -> dict:
    lic = await _get_license(session, license_id)
    if body.expires_at is not None:
        before = lic.expires_at
        try:
            svc.set_end_date(lic, as_utc(body.expires_at))
        except LicenseError as err:
            raise _refuse(err) from err
        audit(session, admin.email, "license.end_date", "license", str(license_id), before=str(before), after=str(lic.expires_at))
    if body.status is not None:
        lic.status = body.status
        audit(session, admin.email, "license.status", "license", str(license_id), status=body.status)
    if body.note is not None and body.note != lic.note:
        lic.note = body.note.strip()
        audit(session, admin.email, "license.note", "license", str(license_id))
    if body.billed_centimes is not None and body.billed_centimes != lic.billed_centimes:
        audit(session, admin.email, "license.billed", "license", str(license_id), before=lic.billed_centimes // 100, after=body.billed_centimes // 100)
        lic.billed_centimes = body.billed_centimes
    session.add(lic)
    await session.commit()
    return _sold(lic)


@admin_router.post("/licenses/{license_id}/renew")
async def renew(license_id: uuid.UUID, session: SessionDep, body: LicenseRenew | None = None, admin=Depends(seller)) -> dict:
    lic, body = await _get_license(session, license_id), body or LicenseRenew()
    try:
        svc.renew_license(lic, utcnow(), body.months)
    except LicenseError as err:
        raise _refuse(err) from err
    plan = await session.get(LicensePlan, lic.plan_id) if lic.plan_id else None
    price = body.price_centimes if body.price_centimes is not None else (plan.price_centimes if plan else None) or 0
    lic.billed_centimes += price
    session.add(lic)
    payment = await record_payment(session, lic, body.payment, admin.email, utcnow()) if body.payment else None
    audit(session, admin.email, "license.renew", "license", str(license_id), expires_at=str(lic.expires_at), price=price // 100,
          **({"receipt": payment.receipt_number} if payment else {}))
    await session.commit()
    return {**_sold(lic), "payment_id": payment and payment.payment_id}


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
    return {**_sold(lic), "changes": changes}


@admin_router.post("/licenses/{license_id}/rotate-secret")
async def rotate(license_id: uuid.UUID, request: Request, session: SessionDep, admin=Depends(seller)) -> dict:
    lic = await _get_license(session, license_id)
    key = svc.rotate_secret(lic)
    session.add(lic)
    audit(session, admin.email, "license.rotate_secret", "license", str(license_id))
    await session.commit()
    return {"activation_key": key, "message": _key_message(key, request)}
