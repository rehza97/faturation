"""Release manager. Admin: create / upload installer / publish / block / resume. Client: update check + event reports.
The manifest the desktop service verifies is Ed25519-signed (same key family as licence entitlements)."""
import hashlib
import json
import re
import shutil
from datetime import datetime, timezone
from pathlib import Path

from fastapi import APIRouter, Depends, File, Header, HTTPException, UploadFile
from fastapi.responses import FileResponse
from sqlalchemy import distinct, func
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.config import settings
from app.core.entitlement import public_key_b64, sign_message
from app.core.installer import installer_version
from app.core.ratelimit import update_limiter
from app.core.security import hash_secret, keys_match
from app.core.updates import Policy, ReleaseInfo, choose_release, parse_version
from app.models.licensing import Activation, Device, License
from app.models.release import AppRelease, UpdateEvent
from app.schemas.release import ReleaseCreate, ReleaseUpdate, UpdateEventIn
from app.services.licensing import LicenseError, authenticate_device

admin_router = APIRouter(prefix="/admin/releases", tags=["admin"], dependencies=[Depends(require_roles())])
router = APIRouter(prefix="/updates", tags=["updates"], dependencies=[Depends(update_limiter)])
_SAFE_NAME = re.compile(r"^[A-Za-z0-9._-]{1,120}$")


def _manifest(rel: AppRelease) -> dict:
    return {"version": rel.version, "rpc_version": rel.rpc_version, "files": rel.files, "is_security": rel.is_security,
            "is_mandatory": rel.is_mandatory, "notes": rel.notes}


def _signed_text(rel: AppRelease) -> str:
    """The exact text that is signed. The PC receives it as it is, so both sides check the same bytes."""
    return json.dumps(_manifest(rel), sort_keys=True, separators=(",", ":"))


def _sign(rel: AppRelease) -> None:
    rel.signature = sign_message(_signed_text(rel).encode())


async def _get(session, version: str) -> AppRelease:
    rel = (await session.execute(select(AppRelease).where(AppRelease.version == version))).scalar_one_or_none()
    if rel is None:
        raise HTTPException(404, "release not found")
    return rel


@admin_router.get("")
async def list_releases(session: SessionDep):
    rows = (await session.execute(select(AppRelease).order_by(AppRelease.created_at.desc()))).scalars().all()
    # How many PCs reached each step of each version, so a bad update is seen before the telephone rings.
    steps: dict[str, dict[str, int]] = {}
    for version, event, count in (await session.execute(select(UpdateEvent.to_version, UpdateEvent.event, func.count(distinct(UpdateEvent.installation_id)))
                                                        .group_by(UpdateEvent.to_version, UpdateEvent.event))).all():
        steps.setdefault(version, {})[event] = count
    return [{**r.model_dump(), "steps": steps.get(r.version, {})} for r in rows]


@admin_router.delete("/{version}", status_code=204)
async def delete_draft(version: str, session: SessionDep, admin=Depends(require_roles())) -> None:
    """A version that was published stays in the list for ever; it can only be blocked."""
    rel = await _get(session, version)
    if rel.status != "draft":
        raise HTTPException(409, {"code": "release_not_draft"})
    await session.delete(rel)
    audit(session, admin.email, "release.delete", "release", version)
    await session.commit()
    shutil.rmtree(Path(settings.RELEASES_DIR) / version, ignore_errors=True)


@admin_router.post("", status_code=201)
async def create_release(body: ReleaseCreate, session: SessionDep, admin=Depends(require_roles())):
    if (await session.execute(select(AppRelease).where(AppRelease.version == body.version))).scalar_one_or_none():
        raise HTTPException(409, "version already exists")
    rel = AppRelease(**body.model_dump())
    session.add(rel)
    audit(session, admin.email, "release.create", "release", body.version)
    await session.commit()
    return rel


@admin_router.patch("/{version}")
async def update_release(version: str, body: ReleaseUpdate, session: SessionDep, admin=Depends(require_roles())):
    rel = await _get(session, version)
    changes = body.model_dump(exclude_none=True)
    for k, v in changes.items():
        setattr(rel, k, v)
    if "rollout_percent" in changes and rel.halted_at and rel.rollout_percent > 0:
        rel.halted_at, rel.halt_reason = None, ""  # admin resumed a halted release
    if rel.status == "published":
        _sign(rel)
    session.add(rel)
    audit(session, admin.email, "release.update", "release", version, **changes)
    await session.commit()
    return rel


@admin_router.post("/{version}/files")
async def upload_file(version: str, session: SessionDep, file: UploadFile = File(...), admin=Depends(require_roles())):
    rel = await _get(session, version)
    if rel.status != "draft":
        raise HTTPException(409, "files can only be added to a draft")
    if not _SAFE_NAME.match(file.filename or ""):
        raise HTTPException(400, "unsafe file name")
    target = Path(settings.RELEASES_DIR) / rel.version
    target.mkdir(parents=True, exist_ok=True)
    sha, size, limit = hashlib.sha256(), 0, settings.MAX_RELEASE_FILE_MB * 1024 * 1024
    tmp = target / (file.filename + ".part")
    with tmp.open("wb") as out:
        while chunk := await file.read(1024 * 1024):
            size += len(chunk)
            if size > limit:
                out.close()
                tmp.unlink(missing_ok=True)
                raise HTTPException(413, "file too large")
            sha.update(chunk)
            out.write(chunk)
    found = installer_version(tmp)
    if found != rel.version or "testeurs" in file.filename.lower():
        tmp.unlink(missing_ok=True)
        code = "file_not_installer" if found is None else "installer_other_version" if found != rel.version else "installer_for_testers"
        raise HTTPException(422, {"code": code, "found": found})
    tmp.replace(target / file.filename)  # atomic
    rel.files = [f for f in rel.files if f["name"] != file.filename] + [{"name": file.filename, "sha256": sha.hexdigest(), "size": size, "kind": "installer"}]
    session.add(rel)
    audit(session, admin.email, "release.file", "release", version, name=file.filename, size=size)
    await session.commit()
    return rel


@admin_router.post("/{version}/publish")
async def publish(version: str, session: SessionDep, admin=Depends(require_roles())):
    rel = await _get(session, version)
    if not rel.files:
        raise HTTPException(409, "upload an installer first")
    rel.status, rel.released_at = "published", rel.released_at or datetime.now(timezone.utc)
    _sign(rel)
    session.add(rel)
    audit(session, admin.email, "release.publish", "release", version)
    await session.commit()
    return rel


@admin_router.post("/{version}/block")
async def block(version: str, session: SessionDep, admin=Depends(require_roles())):
    rel = await _get(session, version)
    rel.status = "blocked"
    session.add(rel)
    audit(session, admin.email, "release.block", "release", version)
    await session.commit()
    return rel


@admin_router.get("/{version}/events")
async def events(version: str, session: SessionDep):
    rows = (await session.execute(select(UpdateEvent).where(UpdateEvent.to_version == version).order_by(UpdateEvent.created_at.desc()).limit(200))).scalars().all()
    return [r.model_dump() for r in rows]


@router.get("/public-key")
async def public_key() -> dict:
    return {"alg": "ed25519", "public_key": public_key_b64()}


@router.get("/check")
async def check(session: SessionDep, version: str, x_installation_id: str = Header(...),
                x_device_credential: str | None = Header(None), host_rpc_version: int | None = None):
    """The desktop service asks whether a newer build is available for this installation."""
    act = (await session.execute(select(Activation).where(Activation.installation_id == x_installation_id, Activation.revoked_at.is_(None)))).scalar_one_or_none()
    if act is None:
        raise HTTPException(403, "installation is not activated")
    lic = await session.get(License, act.license_id)
    device = await session.get(Device, act.device_id)
    if parse_version(version) and device.app_version != version and keys_match(hash_secret(x_device_credential or ""), device.credential_digest):
        device.app_version = version  # shown to the helpdesk; only the PC itself can say it
        session.add(device)
        await session.commit()
    # The licence says whether updates end with it (ADR 0006); security fixes are never held back.
    policy = Policy(entitled_until=lic.expires_at if lic and lic.updates_until_term_end else None, host_rpc_version=host_rpc_version)
    rels = (await session.execute(select(AppRelease).where(AppRelease.status == "published"))).scalars().all()
    by_version = {r.version: r for r in rels}
    best = choose_release([ReleaseInfo(r.version, r.status, r.is_security, r.rollout_percent, r.released_at, r.is_mandatory, r.rpc_version) for r in rels],
                          policy, version, x_installation_id)
    if best is None:
        return {"update": None}
    rel = by_version[best.version]
    return {"update": _manifest(rel), "manifest": _signed_text(rel), "signature": rel.signature}


@router.get("/download/{version}/{name}")
async def download(version: str, name: str, session: SessionDep, x_installation_id: str = Header(...), x_device_credential: str = Header(...)):
    """The installer of a published release, for activated PCs only. The PC compares it with the signed manifest before it runs it."""
    try:
        await authenticate_device(session, x_installation_id, x_device_credential)
    except LicenseError as error:
        raise HTTPException(error.status, {"code": error.code}) from error
    rel = await _get(session, version)
    file = Path(settings.RELEASES_DIR) / rel.version / name
    # Only a name of the release's own list is opened, so the address can never lead to another file.
    if rel.status != "published" or name not in {f["name"] for f in rel.files} or not file.is_file():
        raise HTTPException(404, "file not found")
    return FileResponse(file, media_type="application/octet-stream", filename=name)


@router.post("/events", status_code=202)
async def report_event(body: UpdateEventIn, session: SessionDep):
    session.add(UpdateEvent(**body.model_dump()))
    await session.commit()
    return {"accepted": True}
