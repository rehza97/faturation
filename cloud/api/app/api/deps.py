import uuid
from typing import Annotated

import jwt
from fastapi import Depends, HTTPException, Security, status
from fastapi.security import APIKeyHeader, OAuth2PasswordBearer
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.config import settings
from app.core.database import get_session
from app.core.security import decode_access_token, keys_match
from app.models.admin import AdminAccount

admin_oauth2_scheme = OAuth2PasswordBearer(tokenUrl=f"{settings.API_V1_PREFIX}/auth/admin/login", auto_error=False)
admin_key_header = APIKeyHeader(name="X-Admin-Key", auto_error=False)

SessionDep = Annotated[AsyncSession, Depends(get_session)]


def _unauthorized() -> HTTPException:
    return HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid credentials")


async def get_current_admin(token: Annotated[str | None, Depends(admin_oauth2_scheme)], session: SessionDep) -> AdminAccount:
    if token is None:
        raise _unauthorized()
    try:
        payload = decode_access_token(token)
        admin_id = uuid.UUID(str(payload["sub"]))
    except (jwt.PyJWTError, KeyError, ValueError):
        raise _unauthorized()
    admin = await session.get(AdminAccount, admin_id)
    if payload.get("scope") != "admin" or admin is None or not admin.is_active or payload.get("tv", 0) != admin.token_version:
        raise _unauthorized()
    return admin


CurrentAdmin = Annotated[AdminAccount, Depends(get_current_admin)]


def require_admin_key(key: Annotated[str | None, Security(admin_key_header)]) -> None:
    if not keys_match(key, settings.ADMIN_API_KEY):
        raise HTTPException(status.HTTP_401_UNAUTHORIZED, "invalid admin key")


def must_enroll(admin: AdminAccount) -> bool:
    """True when the policy asks for a second factor and this person has none: only their own account page is open to them."""
    return settings.REQUIRE_ADMIN_2FA and not admin.totp_enabled


def require_roles(*roles: str):
    """Owner always passes; otherwise the admin's role must be listed. Usage: Depends(require_roles('support'))."""
    async def _guard(admin: CurrentAdmin) -> AdminAccount:
        if admin.role != "owner" and admin.role not in roles:
            raise HTTPException(status.HTTP_403_FORBIDDEN, "insufficient role")
        if must_enroll(admin):
            raise HTTPException(status.HTTP_403_FORBIDDEN, {"code": "second_factor_required"})
        return admin
    return _guard
