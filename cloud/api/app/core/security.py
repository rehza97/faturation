import hashlib
import secrets
from datetime import datetime, timedelta, timezone

import bcrypt
import jwt

from app.core.config import settings

MIN_PASSWORD_LENGTH = 10
MAX_PASSWORD_BYTES = 72  # bcrypt ignores anything beyond this


def validate_password_strength(password: str) -> str:
    if len(password) < MIN_PASSWORD_LENGTH:
        raise ValueError(f"password must be at least {MIN_PASSWORD_LENGTH} characters")
    if len(password.encode("utf-8")) > MAX_PASSWORD_BYTES:
        raise ValueError("password too long")
    if password.isdigit() or password.isalpha():
        raise ValueError("password must mix letters and digits")
    return password


def hash_password(password: str) -> str:
    return bcrypt.hashpw(password.encode("utf-8"), bcrypt.gensalt()).decode("ascii")


_DUMMY_HASH = hash_password("dummy-password-for-timing")


def verify_password(password: str, hashed: str) -> bool:
    return bcrypt.checkpw(password.encode("utf-8")[:MAX_PASSWORD_BYTES], hashed.encode("ascii"))


def verify_password_or_dummy(password: str, hashed: str | None) -> bool:
    """Same cost whether or not the account exists (no timing-based enumeration)."""
    if hashed is None:
        verify_password(password, _DUMMY_HASH)
        return False
    return verify_password(password, hashed)


def create_admin_access_token(*, subject: str, token_version: int = 0) -> str:
    expire = datetime.now(timezone.utc) + timedelta(minutes=settings.ACCESS_TOKEN_EXPIRE_MINUTES)
    payload = {"sub": subject, "scope": "admin", "tv": token_version, "jti": secrets.token_hex(8), "exp": expire}
    return jwt.encode(payload, settings.SECRET_KEY, algorithm=settings.ALGORITHM)


def decode_access_token(token: str) -> dict:
    return jwt.decode(token, settings.SECRET_KEY, algorithms=[settings.ALGORITHM])


def keys_match(provided: str | None, expected: str) -> bool:
    if provided is None:
        return False
    return secrets.compare_digest(provided.encode("utf-8"), expected.encode("utf-8"))


def hash_secret(raw: str) -> str:
    """SHA-256 for high-entropy secrets (licence activation secret, device credentials). Never log the raw value."""
    return hashlib.sha256(raw.strip().encode("utf-8")).hexdigest()


def create_mfa_token(*, subject: str) -> str:
    """Short-lived proof the password step passed; only good for the second-factor endpoint."""
    expire = datetime.now(timezone.utc) + timedelta(minutes=5)
    return jwt.encode({"sub": subject, "scope": "mfa", "jti": secrets.token_hex(8), "exp": expire}, settings.SECRET_KEY, algorithm=settings.ALGORITHM)
