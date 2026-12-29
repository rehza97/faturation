"""Money for the licences: what is asked, what is paid, and the receipt numbers (ADR 0030). Amounts are whole centimes."""
from datetime import datetime, timedelta, timezone

from sqlalchemy import func, text
from sqlmodel import select

from app.models.licensing import License, LicensePayment
from app.schemas.payment import PaymentIn

ALGERIA = timezone(timedelta(hours=1))  # no summer time

# What each licence has received, cancelled payments left out. Join it on `license_id`.
paid = (select(LicensePayment.license_id, func.sum(LicensePayment.amount_centimes).label("paid_centimes"))
        .where(LicensePayment.cancelled_at.is_(None)).group_by(LicensePayment.license_id).subquery())
paid_centimes = func.coalesce(paid.c.paid_centimes, 0)
owed_centimes = License.billed_centimes - paid_centimes


async def next_receipt_number(session, now: datetime) -> str:
    """2026-0001, 2026-0002... One statement in the caller's transaction, so two payments never get the same number and a refused one leaves no hole."""
    year = now.astimezone(ALGERIA).year
    value = (await session.execute(text("INSERT INTO counters (name, value) VALUES (:name, 1) ON CONFLICT (name) DO UPDATE SET value = counters.value + 1 RETURNING value"),
                                   {"name": f"receipt:{year}"})).scalar_one()
    return f"{year}-{value:04d}"


async def record_payment(session, lic: License, body: PaymentIn, by: str, now: datetime) -> LicensePayment:
    """Adds a payment to the caller's transaction."""
    payment = LicensePayment(license_id=lic.license_id, receipt_number=await next_receipt_number(session, now), amount_centimes=body.amount_centimes,
                             method=body.method, reference=body.reference.strip(), paid_on=body.paid_on or now.astimezone(ALGERIA).date(), recorded_by=by, recorded_at=now)
    session.add(payment)
    return payment
