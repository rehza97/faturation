"""The heavy work on the backups of the shops, away from the web server: removing old ones and reading each file again."""
import asyncio
from collections.abc import Awaitable, Callable
from typing import Any

from sqlalchemy.ext.asyncio import AsyncSession, create_async_engine
from sqlalchemy.pool import NullPool

import app.models  # noqa: F401  the tables must know each other
from app.core.celery_app import celery_app
from app.core.config import settings
from app.core.notify import notify
from app.models.base import utcnow
from app.services import backups


def _run(work: Callable[[AsyncSession], Awaitable[Any]]) -> Any:
    """Each task has its own event loop, so it needs its own connection too."""
    async def alone() -> Any:
        engine = create_async_engine(settings.DATABASE_URL, poolclass=NullPool)
        try:
            async with AsyncSession(engine, expire_on_commit=False) as session:
                return await work(session)
        finally:
            await engine.dispose()
    return asyncio.run(alone())


async def verify_and_tell(session: AsyncSession) -> int:
    """Checks every backup and tells the owner about the damaged ones."""
    damaged = await backups.verify_all(session, utcnow())
    if damaged:
        shops = ", ".join(sorted({b.shop_name or "?" for b in damaged}))
        await notify(session, "backup.damaged", "Sauvegardes abîmées sur le serveur", f"{len(damaged)} fichier(s) : {shops}.\nLe disque du serveur est peut-être en panne.", level="critical")
    return len(damaged)


@celery_app.task(name="backups.retention")
def retention() -> dict:
    return {"deleted": _run(lambda session: backups.apply_retention(session, utcnow()))}


@celery_app.task(name="backups.verify")
def verify() -> dict:
    return {"corrupt": _run(verify_and_tell)}
