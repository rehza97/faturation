"""Refuses to start a production server that still has development secrets (ADR 0025)."""
import base64
import binascii

from cryptography.fernet import Fernet

from app.core.config import Settings

MIN_SECRET_LENGTH = 32


def _is_signing_key(value: str) -> bool:
    try:
        return len(base64.b64decode(value, validate=True)) == 32
    except (binascii.Error, ValueError):
        return False


def _is_encryption_key(value: str) -> bool:
    try:
        Fernet(value.encode())
        return True
    except (binascii.Error, ValueError):
        return False


def problems(settings: Settings) -> list[str]:
    """What must be fixed before this configuration may serve real shops. Names only, never values. Empty outside production."""
    if settings.ENVIRONMENT != "production":
        return []
    found = []
    for name in ("SECRET_KEY", "ADMIN_API_KEY", "ADMIN_BOOTSTRAP_TOKEN"):
        value = getattr(settings, name) or ""
        if len(value) < MIN_SECRET_LENGTH or value.startswith("dev-"):
            found.append(f"{name} must be a random value of at least {MIN_SECRET_LENGTH} characters")
    if not _is_signing_key(settings.LICENSE_SIGNING_KEY):
        found.append("LICENSE_SIGNING_KEY must be 32 random bytes in base64")
    if not _is_encryption_key(settings.ENCRYPTION_KEY):
        found.append("ENCRYPTION_KEY must be a Fernet key")
    if settings.DATABASE_URL.startswith("sqlite"):
        found.append("DATABASE_URL must point to PostgreSQL")
    return found


def require_safe(settings: Settings) -> None:
    """Stops the start with a clear message when something is unsafe."""
    found = problems(settings)
    if found:
        raise RuntimeError("unsafe production configuration: " + "; ".join(found))
