"""Sends one plain e-mail: through an SMTP account, or through the mail service of the server."""
import asyncio
import smtplib
import ssl
from email.message import EmailMessage

import httpx

from app.core.config import settings

TIMEOUT = 15.0
SSL_PORT = 465


def can_send() -> bool:
    """True when this server knows how to send e-mail."""
    return bool(settings.SMTP_HOST or settings.MAIL_SERVICE_URL)


def _send_smtp(to: str, subject: str, body: str) -> None:
    message = EmailMessage()
    message["From"], message["To"], message["Subject"] = settings.SMTP_FROM or settings.SMTP_USER, to, subject
    message.set_content(body)
    context = ssl.create_default_context()
    if settings.SMTP_PORT == SSL_PORT:
        connection = smtplib.SMTP_SSL(settings.SMTP_HOST, settings.SMTP_PORT, timeout=TIMEOUT, context=context)
    else:
        connection = smtplib.SMTP(settings.SMTP_HOST, settings.SMTP_PORT, timeout=TIMEOUT)
    with connection:
        if settings.SMTP_PORT != SSL_PORT:
            connection.starttls(context=context)
        if settings.SMTP_USER:
            connection.login(settings.SMTP_USER, settings.SMTP_PASSWORD)
        connection.send_message(message)


async def send_mail(to: str, subject: str, body: str) -> None:
    """Sends or raises. `to` and `subject` are one line each."""
    if settings.SMTP_HOST:
        await asyncio.to_thread(_send_smtp, to, subject, body)
        return
    headers = {"Authorization": f"Bearer {settings.MAIL_SERVICE_API_KEY}"} if settings.MAIL_SERVICE_API_KEY else {}
    async with httpx.AsyncClient(timeout=TIMEOUT) as client:
        answer = await client.post(settings.MAIL_SERVICE_URL, json={"to": to, "subject": subject, "body": body}, headers=headers)
        answer.raise_for_status()
