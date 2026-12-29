"""Payments of the licences: the list, one more, one cancelled, and what a receipt needs (ADR 0030)."""
import uuid

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy import func, select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.paging import PageDep, read_page
from app.core.search import matches
from app.models.base import utcnow
from app.models.licensing import CustomerAccount, License, LicensePayment
from app.schemas.payment import PaymentCancel, PaymentIn
from app.services.payments import record_payment

seller = require_roles("finance")
router = APIRouter(prefix="/admin", tags=["admin"], dependencies=[Depends(seller)])


def _query():
    return (select(LicensePayment, License.plan_name, License.expires_at, CustomerAccount.customer_id, CustomerAccount.business_name, CustomerAccount.city)
            .join(License, License.license_id == LicensePayment.license_id).join(CustomerAccount, CustomerAccount.customer_id == License.customer_id))


def _shown(row) -> dict:
    payment, plan, ends, customer_id, customer, city = row
    return {**payment.model_dump(), "plan_name": plan, "license_expires_at": ends, "customer_id": customer_id, "customer_name": customer, "customer_city": city}


@router.get("/payments")
async def list_payments(session: SessionDep, page: PageDep, customer_id: uuid.UUID | None = None) -> dict:
    """Newest first, with the sum of everything found (cancelled ones left out)."""
    query = _query().where(matches(page.q, CustomerAccount.search_text, LicensePayment.receipt_number, LicensePayment.reference))
    if customer_id:
        query = query.where(License.customer_id == customer_id)
    rows, total = await read_page(session, query.order_by(LicensePayment.recorded_at.desc(), LicensePayment.payment_id), page)
    valid = query.where(LicensePayment.cancelled_at.is_(None)).with_only_columns(func.coalesce(func.sum(LicensePayment.amount_centimes), 0))
    return {"items": [_shown(r) for r in rows], "total": total, "sum_centimes": int((await session.execute(valid)).scalar_one())}


@router.get("/payments/{payment_id}")
async def get_payment(payment_id: uuid.UUID, session: SessionDep) -> dict:
    row = (await session.execute(_query().where(LicensePayment.payment_id == payment_id))).one_or_none()
    if row is None:
        raise HTTPException(404, {"code": "payment_not_found"})
    return _shown(row)


@router.post("/licenses/{license_id}/payments", status_code=201)
async def add_payment(license_id: uuid.UUID, body: PaymentIn, session: SessionDep, admin=Depends(seller)) -> dict:
    lic = await session.get(License, license_id)
    if lic is None:
        raise HTTPException(404, "license not found")
    payment = await record_payment(session, lic, body, admin.email, utcnow())
    audit(session, admin.email, "payment.record", "license", str(license_id), receipt=payment.receipt_number, amount=body.amount_centimes / 100, method=body.method)
    await session.commit()
    return payment.model_dump()


@router.post("/payments/{payment_id}/cancel")
async def cancel_payment(payment_id: uuid.UUID, body: PaymentCancel, session: SessionDep, admin=Depends(seller)) -> dict:
    """For a typing mistake or a cheque that came back. The line stays in the list with its reason."""
    payment = (await session.execute(select(LicensePayment).where(LicensePayment.payment_id == payment_id).with_for_update())).scalar_one_or_none()
    if payment is None:
        raise HTTPException(404, {"code": "payment_not_found"})
    if payment.cancelled_at is not None:
        raise HTTPException(409, {"code": "payment_already_cancelled"})
    payment.cancelled_at, payment.cancelled_by, payment.cancel_reason = utcnow(), admin.email, body.reason.strip()
    session.add(payment)
    audit(session, admin.email, "payment.cancel", "license", str(payment.license_id), receipt=payment.receipt_number, reason=payment.cancel_reason)
    await session.commit()
    return payment.model_dump()
