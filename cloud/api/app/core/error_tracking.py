import hashlib
import logging
import re
import traceback
from datetime import datetime, timezone

from fastapi import Request
from fastapi.responses import JSONResponse
from sqlalchemy.exc import IntegrityError
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.database import get_session
from app.core.notify import notify
from app.core.scrub import redact_secrets
from app.models.error_event import ErrorEvent, ErrorIssue
from app.schemas.telemetry import ErrorEventIn

logger = logging.getLogger("facturation.errors")


# "at Facturation.App.Views.PurchaseScreen.<OnFinish>d__12.MoveNext()" or "at Facturation.App.Views.PurchaseScreen.OnFinish(...)"
_PLACE = re.compile(r"\bFacturation(?:\.\w+)*?\.(\w+)\.(?:<(\w+)>|(\w+)\()")


def _title(message: str, stack: str = "") -> str:
    """The first line of the message and the place in the program, so two errors that say the same can be told apart."""
    first = message.strip().splitlines()[0] if message.strip() else "(no message)"
    place = _PLACE.search(stack or "")
    return first[:200] if place is None else f"{first[:120]} ({place[1]}.{place[2] or place[3]})"[:200]


def _bump(issue: ErrorIssue, payload: ErrorEventIn, now: datetime) -> bool:
    """Updates counters; True when a resolved issue just came back."""
    issue.count += 1
    issue.last_seen, issue.last_version = now, payload.app_version
    if issue.status == "resolved":
        issue.status, issue.regressed = "open", True
        return True
    return False


async def record_error(session: AsyncSession, payload: ErrorEventIn, is_proven: bool) -> ErrorIssue:
    """Stores the event and creates/updates its issue (count, versions, regression). Only a proven one rings the owner at once; the daily message counts the others."""
    now = datetime.now(timezone.utc)
    new_issue = regressed = False
    issue = await session.get(ErrorIssue, payload.fingerprint)
    if issue is None:
        issue = ErrorIssue(fingerprint=payload.fingerprint, kind=payload.kind, title=_title(payload.message, payload.stack),
                           first_seen=now, last_seen=now, first_version=payload.app_version, last_version=payload.app_version)
        session.add(issue)
        try:
            await session.flush()
            new_issue = True
        except IntegrityError:  # another request created it first
            await session.rollback()
            issue = await session.get(ErrorIssue, payload.fingerprint)
            regressed = _bump(issue, payload, now)
            session.add(issue)
    else:
        regressed = _bump(issue, payload, now)
        session.add(issue)

    occurred = payload.occurred_at if payload.occurred_at.tzinfo else payload.occurred_at.replace(tzinfo=timezone.utc)
    session.add(ErrorEvent(
        fingerprint=payload.fingerprint, kind=payload.kind, message=payload.message, stack=payload.stack,
        breadcrumbs=[c.model_dump(mode="json") for c in payload.breadcrumbs], context=payload.context, app_version=payload.app_version,
        runtime_version=payload.runtime_version, platform=payload.platform, installation_id=payload.installation_id, is_proven=is_proven,
        shop_name=payload.shop_name, os_release=payload.os_release, app_uptime_s=payload.app_uptime_s,
        memory_mb=payload.memory_mb, locale=payload.locale, db_schema_version=payload.db_schema_version,
        user_note=payload.user_note, occurred_at=min(occurred, now), received_at=now))  # never trust a future client clock
    await session.commit()
    if not is_proven:
        return issue

    if payload.kind == "user_report":
        await notify(session, "error.user_report", f"Un client signale un problème : {payload.shop_name or 'magasin inconnu'}",
                     f"{payload.user_note or '(sans message)'}\nVersion: {payload.app_version or '?'}", level="warning",
                     dedupe_key=f"report:{payload.fingerprint}:{now.isoformat()}")
    elif new_issue or regressed:
        await notify(session, "error.new" if new_issue else "error.regression",
                     f"{'Nouvelle erreur' if new_issue else 'Erreur revenue'} : {issue.title}",
                     f"Partie : {issue.kind}\nVersion : {payload.app_version or '?'}\nFois : {issue.count}",
                     level="warning" if new_issue else "critical",
                     dedupe_key=f"issue:{issue.fingerprint}" if new_issue else f"regression:{issue.fingerprint}:{payload.app_version}")
    return issue


def _server_fingerprint(request: Request, exc: Exception) -> str:
    frames = traceback.extract_tb(exc.__traceback__)
    top = f"{frames[-1].filename.split('/')[-1]}:{frames[-1].name}" if frames else ""
    route = request.scope.get("route")
    path = getattr(route, "path", "") or request.url.path
    return hashlib.sha1(f"server|{request.method}|{path}|{type(exc).__name__}|{top}".encode()).hexdigest()


async def report_server_error(request: Request, exc: Exception) -> JSONResponse:
    """Handler for unhandled errors: records a `server` event (never the request body)."""
    try:
        route = request.scope.get("route")
        path = getattr(route, "path", "") or request.url.path
        payload = ErrorEventIn(
            fingerprint=_server_fingerprint(request, exc), kind="server",
            message=redact_secrets(f"{type(exc).__name__}: {exc}", 500) + f" [{request.method} {path}]",
            stack=redact_secrets("".join(traceback.format_exception(exc)), 8000), platform="backend",
            occurred_at=datetime.now(timezone.utc))
        provider = request.app.dependency_overrides.get(get_session, get_session)
        async for session in provider():
            await record_error(session, payload, is_proven=True)
    except Exception:  # pragma: no cover - telemetry must never mask the original error
        logger.exception("failed to record server error")
    return JSONResponse({"detail": "Internal Server Error"}, status_code=500)

