"""Admin alerts: email, Telegram, signed webhook; once-only de-duplication. `notify` never raises."""
import asyncio
import hashlib
import hmac
import json
import logging
from datetime import datetime, timezone
from typing import Awaitable, Callable

import httpx
from sqlalchemy import delete
from sqlalchemy.exc import IntegrityError
from sqlalchemy.ext.asyncio import AsyncSession

from app.core import mail
from app.core.config import settings
from app.models.system import NotificationSent

logger = logging.getLogger("facturation.notify")
LEVEL_ICON = {"info": "", "warning": "⚠️", "critical": "🔴"}
HTTP_TIMEOUT = 8.0
Transport = Callable[[str, str, str, str], Awaitable[None]]


def configured_channels() -> list[str]:
    channels = []
    if settings.ALERT_EMAILS and mail.can_send():
        channels.append("email")
    if settings.TELEGRAM_BOT_TOKEN and settings.TELEGRAM_CHAT_ID:
        channels.append("telegram")
    if settings.ALERT_WEBHOOK_URL:
        channels.append("webhook")
    return channels


async def _send_email(event: str, title: str, body: str, level: str) -> None:
    for to in [a.strip() for a in settings.ALERT_EMAILS.split(",") if a.strip()]:
        await mail.send_mail(to, f"[Facturation] {title}", body)


async def _send_telegram(event: str, title: str, body: str, level: str) -> None:
    text = f"{LEVEL_ICON.get(level, '')} {title}\n\n{body}".strip()[:4000]
    async with httpx.AsyncClient(timeout=HTTP_TIMEOUT) as client:
        r = await client.post(f"https://api.telegram.org/bot{settings.TELEGRAM_BOT_TOKEN}/sendMessage",
                              json={"chat_id": settings.TELEGRAM_CHAT_ID, "text": text})
        r.raise_for_status()


async def _send_webhook(event: str, title: str, body: str, level: str) -> None:
    payload = json.dumps({"app": "facturation", "event": event, "title": title, "body": body, "level": level,
                          "at": datetime.now(timezone.utc).isoformat()}, ensure_ascii=False).encode()
    headers = {"Content-Type": "application/json"}
    if settings.ALERT_WEBHOOK_SECRET:
        headers["X-Facturation-Signature"] = "sha256=" + hmac.new(settings.ALERT_WEBHOOK_SECRET.encode(), payload, hashlib.sha256).hexdigest()
    async with httpx.AsyncClient(timeout=HTTP_TIMEOUT) as client:
        r = await client.post(settings.ALERT_WEBHOOK_URL, content=payload, headers=headers)
        r.raise_for_status()


TRANSPORTS: dict[str, Transport] = {"email": _send_email, "telegram": _send_telegram, "webhook": _send_webhook}


async def claim(session: AsyncSession, key: str) -> bool:
    """True the first time `key` is seen (race-safe via the primary key)."""
    session.add(NotificationSent(key=key[:200]))
    try:
        await session.commit()
        return True
    except IntegrityError:
        await session.rollback()
        return False


async def release(session: AsyncSession, key: str) -> None:
    """Forgets a claim whose message reached nobody, so the next round tries again."""
    await session.execute(delete(NotificationSent).where(NotificationSent.key == key[:200]))
    await session.commit()


async def notify(session: AsyncSession, event: str, title: str, body: str = "", level: str = "info",
                 dedupe_key: str | None = None) -> list[str]:
    channels = configured_channels()
    if not channels:
        logger.info("alert (no channel configured): %s - %s", title, body)
        return []
    if dedupe_key is not None and not await claim(session, dedupe_key):
        return []
    delivered = []
    for name in channels:
        try:
            await TRANSPORTS[name](event, title, body, level)
            delivered.append(name)
        except Exception as error:  # noqa: BLE001 - a broken channel must never break the caller
            # Only the kind of error: the address of a Telegram call holds the secret of the bot.
            logger.error("alert channel %s failed: %s %s", name, type(error).__name__, getattr(getattr(error, "response", None), "status_code", ""))
    if not delivered and dedupe_key is not None:
        await release(session, dedupe_key)
    return delivered
