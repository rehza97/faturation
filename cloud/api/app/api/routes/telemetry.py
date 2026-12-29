import uuid
from datetime import timedelta
from typing import Annotated

from fastapi import APIRouter, Depends, Header, HTTPException, Query
from sqlalchemy import distinct, func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.config import settings
from app.core.error_tracking import record_error
from app.core.ratelimit import telemetry_limiter
from app.models.base import utcnow
from app.models.error_event import ErrorEvent, ErrorIssue
from app.models.licensing import Activation, CustomerAccount, License
from app.schemas.telemetry import ErrorEventIn, ErrorIssueUpdate
from app.services.licensing import is_known_pc

# Desktop apps post here without auth (the app may be locked out); heavily rate-limited and scrubbed server-side.
router = APIRouter(prefix="/telemetry", tags=["telemetry"])
admin_router = APIRouter(prefix="/admin/errors", tags=["admin"], dependencies=[Depends(require_roles("support"))])


@router.post("/errors", status_code=202, dependencies=[Depends(telemetry_limiter)])
async def ingest(payload: ErrorEventIn, session: SessionDep, x_installation_id: Annotated[str | None, Header(max_length=64)] = None,
                 x_device_credential: Annotated[str | None, Header(max_length=200)] = None) -> dict:
    """An activated PC proves itself like for its licence. A report without a proof is kept too, for testers and locked-out PCs, but counts for nothing
    automatic, and all of them together are limited so that nobody can fill the server."""
    is_proven = payload.installation_id == x_installation_id and await is_known_pc(session, x_installation_id, x_device_credential)
    if not is_proven:
        today = (await session.execute(select(func.count()).select_from(ErrorEvent)
                                       .where(ErrorEvent.is_proven.is_(False), ErrorEvent.received_at > utcnow() - timedelta(days=1)))).scalar_one()
        if today >= settings.MAX_UNPROVEN_REPORTS_PER_DAY:
            raise HTTPException(429, "too many reports today")  # the program keeps its report and tries later
    await record_error(session, payload, is_proven)
    return {"accepted": True}


@admin_router.get("")
async def list_issues(session: SessionDep, status: str | None = None, version: str | None = None, customer_id: uuid.UUID | None = None,
                      limit: Annotated[int, Query(ge=1, le=200)] = 50, offset: Annotated[int, Query(ge=0)] = 0):
    q = select(ErrorIssue)
    if status:
        q = q.where(ErrorIssue.status == status)
    if version:
        q = q.where(ErrorIssue.last_version == version)
    if customer_id:
        installed = select(Activation.installation_id).join(License, License.license_id == Activation.license_id).where(License.customer_id == customer_id)
        q = q.where(ErrorIssue.fingerprint.in_(select(ErrorEvent.fingerprint).where(ErrorEvent.is_proven, ErrorEvent.installation_id.in_(installed))))
    total = (await session.execute(select(func.count()).select_from(q.subquery()))).scalar_one()
    issues = (await session.execute(q.order_by(ErrorIssue.last_seen.desc()).limit(limit).offset(offset))).scalars().all()
    installs = dict((await session.execute(select(ErrorEvent.fingerprint, func.count(distinct(ErrorEvent.installation_id)))
                                            .where(ErrorEvent.fingerprint.in_([i.fingerprint for i in issues])).group_by(ErrorEvent.fingerprint))).all())
    return {"total": total, "items": [{**i.model_dump(), "affected_installs": installs.get(i.fingerprint, 0)} for i in issues]}


@admin_router.get("/{fingerprint}")
async def issue_detail(fingerprint: str, session: SessionDep, admin=Depends(require_roles("support"))):
    issue = await session.get(ErrorIssue, fingerprint)
    if issue is None:
        raise HTTPException(404, "issue not found")
    events = (await session.execute(select(ErrorEvent).where(ErrorEvent.fingerprint == fingerprint)
                                    .order_by(ErrorEvent.received_at.desc()).limit(50))).scalars().all()
    # Who to call back: the customer whose licence is on that PC, when it is activated.
    customers = dict((await session.execute(select(Activation.installation_id, CustomerAccount.business_name)
                                            .join(License, License.license_id == Activation.license_id)
                                            .join(CustomerAccount, CustomerAccount.customer_id == License.customer_id)
                                            .where(Activation.installation_id.in_({e.installation_id for e in events})))).all())
    versions: dict[str, int] = {}
    for e in events:
        versions[e.app_version] = versions.get(e.app_version, 0) + 1
    # Event context holds personal values (ADR 0006): only owner/support reach this route, and each view is audited.
    audit(session, admin.email, "error.view_context", "error_issue", fingerprint)
    await session.commit()
    return {**issue.model_dump(), "versions": versions, "events": [{**e.model_dump(), "customer_name": customers.get(e.installation_id, "")} for e in events]}


@admin_router.patch("/{fingerprint}")
async def update_issue(fingerprint: str, body: ErrorIssueUpdate, session: SessionDep, admin=Depends(require_roles("support"))):
    issue = await session.get(ErrorIssue, fingerprint)
    if issue is None:
        raise HTTPException(404, "issue not found")
    issue.status, issue.resolved_in_version = body.status, body.resolved_in_version
    if body.status == "open":
        issue.regressed = False
    session.add(issue)
    audit(session, admin.email, "error.update", "error_issue", fingerprint, status=body.status)
    await session.commit()
    return issue
