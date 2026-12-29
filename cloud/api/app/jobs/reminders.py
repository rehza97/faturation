"""Tells a shop by e-mail that its licence ends soon. The program itself also tells the shop owner on the screen."""
import logging
from datetime import datetime, timedelta, timezone

from sqlalchemy.ext.asyncio import AsyncSession
from sqlmodel import select

from app.core import mail
from app.core.config import settings
from app.core.notify import claim, release
from app.core.scheduler import register
from app.core.updates import as_utc
from app.models.licensing import CustomerAccount, License
from app.services.customers import email_in
from app.services.payments import ALGERIA

logger = logging.getLogger("facturation.reminders")
STAGES = (1, 7, 30)  # days before the end; each is told once


def message_for(shop: str, end: datetime) -> tuple[str, str]:
    """Subject and text."""
    day = f"{end.astimezone(ALGERIA):%d/%m/%Y}"
    return f"Votre licence se termine le {day}", (f"Bonjour,\n\nLa licence du programme de {shop} se termine le {day}.\n"
                                                  f"Contactez-moi pour la renouveler. Vos données restent sur votre PC dans tous les cas.\n\n{settings.VENDOR_NAME}\n{settings.VENDOR_DETAILS}".strip())


async def remind_customers(session: AsyncSession, now: datetime) -> int:
    """Sends the reminders that are due. One address that fails is tried again later and does not stop the others."""
    if not settings.REMIND_CUSTOMERS or not mail.can_send():
        return 0
    rows = (await session.execute(select(License.license_id, License.expires_at, CustomerAccount.business_name, CustomerAccount.contact).join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
                                  .where(License.status == "active", License.expires_at > now, License.expires_at <= now + timedelta(days=STAGES[-1])))).all()
    sent = 0
    for license_id, expires_at, shop, contact in rows:
        end, address = as_utc(expires_at), email_in(contact)
        stage = next(days for days in STAGES if end <= now + timedelta(days=days))
        key = f"remind:{license_id}:{end.date()}:{stage}"
        if address is None or not await claim(session, key):
            continue
        try:
            await mail.send_mail(address, *message_for(shop, end))
            sent += 1
        except Exception as error:  # noqa: BLE001 - any failure of the mail server means: later
            logger.error("a licence reminder failed: %s", type(error).__name__)
            await release(session, key)
    return sent


@register("licence-reminders", timedelta(hours=3))
async def reminder_job(session: AsyncSession) -> None:
    await remind_customers(session, datetime.now(timezone.utc))
