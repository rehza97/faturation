import uuid
from datetime import datetime, timedelta, timezone
from typing import Annotated

import jwt
from fastapi import APIRouter, Depends, Header, HTTPException, Request, status
from sqlmodel import func, select

from app.api.deps import CurrentAdmin, SessionDep, must_enroll
from app.core.audit import audit
from app.core import mfa
from app.core.config import settings
from app.core.notify import notify
from app.core.ratelimit import login_limiter
from app.core.security import (create_admin_access_token, create_mfa_token, decode_access_token, hash_password,
                               keys_match, verify_password, verify_password_or_dummy)
from app.models.admin import AdminAccount
from app.models.audit import AdminLogin
from app.schemas.admin_auth import (AdminBootstrapRequest, AdminLoginRequest, MfaDisableRequest, MfaEnableRequest,
                                    MfaLoginRequest, PasswordChange)

router = APIRouter(prefix="/auth/admin", tags=["admin-auth"])
BAD = "invalid email or password"
BRUTE_FORCE_FAILURES, BRUTE_FORCE_WINDOW = 5, timedelta(minutes=15)


def _out(admin: AdminAccount) -> dict:
    return {"id": str(admin.id), "email": admin.email, "name": admin.name, "role": admin.role, "totp_enabled": admin.totp_enabled,
            "must_enroll_2fa": must_enroll(admin)}


def _token(admin: AdminAccount) -> dict:
    return {"access_token": create_admin_access_token(subject=str(admin.id), token_version=admin.token_version),
            "token_type": "bearer", "admin": _out(admin)}


async def _record(session, request: Request, email: str, ok: bool, reason: str) -> None:
    session.add(AdminLogin(email=email[:254], ip=(request.client.host if request.client else "")[:64],
                           user_agent=(request.headers.get("user-agent") or "")[:300], success=ok, reason=reason))
    await session.commit()
    if ok:
        return
    since = datetime.now(timezone.utc) - BRUTE_FORCE_WINDOW
    failures = (await session.execute(select(func.count()).select_from(AdminLogin).where(
        AdminLogin.email == email[:254], AdminLogin.success == False, AdminLogin.at >= since))).scalar_one()  # noqa: E712
    if failures >= BRUTE_FORCE_FAILURES:
        bucket = int(datetime.now(timezone.utc).timestamp() // BRUTE_FORCE_WINDOW.total_seconds())
        await notify(session, "security.bruteforce", f"Repeated failed admin logins: {email[:80]}",
                     f"{failures} failures in 15 minutes. Last IP: {request.client.host if request.client else '?'}",
                     level="critical", dedupe_key=f"bruteforce:{email[:80]}:{bucket}")


@router.get("/bootstrap-status")
async def bootstrap_status(session: SessionDep) -> dict[str, bool]:
    return {"needs_bootstrap": (await session.execute(select(func.count()).select_from(AdminAccount))).scalar_one() == 0,
            "token_required": bool(settings.ADMIN_BOOTSTRAP_TOKEN)}


@router.post("/bootstrap", status_code=201, dependencies=[Depends(login_limiter)])
async def bootstrap(body: AdminBootstrapRequest, session: SessionDep,
                    bootstrap_token: Annotated[str | None, Header(alias="X-Bootstrap-Token")] = None):
    if settings.ADMIN_BOOTSTRAP_TOKEN and not keys_match(bootstrap_token, settings.ADMIN_BOOTSTRAP_TOKEN):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid bootstrap token")
    if (await session.execute(select(func.count()).select_from(AdminAccount))).scalar_one() > 0:
        raise HTTPException(status.HTTP_409_CONFLICT, "first admin already created")
    admin = AdminAccount(email=body.email.lower(), password_hash=hash_password(body.password), name=body.name)
    session.add(admin)
    audit(session, admin.email, "account.first_owner", "admin", admin.email)
    await session.commit()
    return _token(admin)


@router.post("/login", dependencies=[Depends(login_limiter)])
async def login(body: AdminLoginRequest, request: Request, session: SessionDep):
    email = body.email.lower()
    admin = (await session.execute(select(AdminAccount).where(AdminAccount.email == email))).scalar_one_or_none()
    if not verify_password_or_dummy(body.password, admin.password_hash if admin else None):
        await _record(session, request, email, False, "bad_password" if admin else "unknown")
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, BAD)
    if not admin.is_active:
        await _record(session, request, email, False, "inactive")
        raise HTTPException(status.HTTP_403_FORBIDDEN, "account disabled")
    if admin.totp_enabled:  # logged as success only after the second factor
        return {"mfa_required": True, "mfa_token": create_mfa_token(subject=str(admin.id))}
    await _record(session, request, email, True, "ok")
    return _token(admin)


@router.post("/login/mfa", dependencies=[Depends(login_limiter)])
async def login_mfa(body: MfaLoginRequest, request: Request, session: SessionDep):
    try:
        payload = decode_access_token(body.mfa_token)
        if payload.get("scope") != "mfa":
            raise ValueError
        admin = await session.get(AdminAccount, uuid.UUID(payload["sub"]))
    except (jwt.PyJWTError, ValueError, KeyError):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid or expired token")
    if admin is None or not admin.is_active or not mfa.verify_second_factor(admin, body.code):
        await _record(session, request, admin.email if admin else "?", False, "bad_mfa")
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid code")
    session.add(admin)
    await session.commit()  # persists totp_last_step / consumed recovery code
    await _record(session, request, admin.email, True, "ok_mfa")
    return _token(admin)


@router.get("/me")
async def me(admin: CurrentAdmin):
    return _out(admin)


@router.post("/password", dependencies=[Depends(login_limiter)])
async def change_password(body: PasswordChange, admin: CurrentAdmin, session: SessionDep):
    """One's own password. Every other open session ends; this one goes on with the new token."""
    if not verify_password(body.current, admin.password_hash):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, {"code": "wrong_password"})
    admin.password_hash = hash_password(body.new)
    admin.token_version += 1
    session.add(admin)
    audit(session, admin.email, "account.password_change", "admin", admin.email)
    await session.commit()
    return _token(admin)


@router.post("/mfa/setup")
async def mfa_setup(admin: CurrentAdmin, session: SessionDep):
    if admin.totp_enabled:
        raise HTTPException(status.HTTP_409_CONFLICT, "2FA already enabled")
    secret = mfa.new_secret()
    admin.totp_secret_enc = mfa.seal(secret)
    session.add(admin)
    await session.commit()
    return {"secret": secret, "otpauth_uri": mfa.provisioning_uri(secret, admin.email)}


@router.post("/mfa/enable")
async def mfa_enable(body: MfaEnableRequest, admin: CurrentAdmin, session: SessionDep):
    if admin.totp_enabled or not admin.totp_secret_enc:
        raise HTTPException(status.HTTP_409_CONFLICT, "run setup first")
    if not mfa.verify_totp(admin, body.code.strip()):
        raise HTTPException(status.HTTP_400_BAD_REQUEST, "invalid code")
    codes, hashes = mfa.new_recovery_codes()
    admin.totp_enabled, admin.recovery_codes = True, hashes
    session.add(admin)
    audit(session, admin.email, "account.2fa_on", "admin", admin.email)
    await session.commit()
    return {"recovery_codes": codes}  # shown once


@router.post("/mfa/disable")
async def mfa_disable(body: MfaDisableRequest, admin: CurrentAdmin, session: SessionDep):
    if not admin.totp_enabled:
        raise HTTPException(status.HTTP_409_CONFLICT, "2FA is not enabled")
    if settings.REQUIRE_ADMIN_2FA:
        raise HTTPException(status.HTTP_403_FORBIDDEN, "2FA is mandatory")
    if not verify_password(body.password, admin.password_hash) or not mfa.verify_second_factor(admin, body.code):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid password or code")
    admin.totp_enabled, admin.totp_secret_enc, admin.recovery_codes = False, None, []
    session.add(admin)
    audit(session, admin.email, "account.2fa_off", "admin", admin.email)
    await session.commit()
    return {"ok": True}
