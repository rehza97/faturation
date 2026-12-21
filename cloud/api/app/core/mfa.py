"""TOTP two-factor authentication for admin accounts (RFC 6238, any authenticator app)."""
import base64
import hashlib
import re
import secrets
import time

import pyotp
from cryptography.fernet import Fernet, InvalidToken

from app.core.config import settings

ISSUER = "Facturation Admin"
RECOVERY_CODE_COUNT = 10
RECOVERY_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
STEP_SECONDS = 30
_TOTP_CODE = re.compile(r"^\d{6}$")


def _fernet() -> Fernet:
    key = settings.ENCRYPTION_KEY.strip()
    if not key:
        key = base64.urlsafe_b64encode(hashlib.sha256(f"totp|{settings.SECRET_KEY}".encode()).digest()).decode()
    return Fernet(key.encode())


def seal(secret: str) -> str:
    return _fernet().encrypt(secret.encode()).decode()


def unseal(token: str | None) -> str | None:
    if not token:
        return None
    try:
        return _fernet().decrypt(token.encode()).decode()
    except InvalidToken:
        return None


def new_secret() -> str:
    return pyotp.random_base32()


def provisioning_uri(secret: str, email: str) -> str:
    return pyotp.TOTP(secret).provisioning_uri(name=email, issuer_name=ISSUER)


def _hash_recovery(code: str) -> str:
    return hashlib.sha256(re.sub(r"[^A-Z0-9]", "", code.upper()).encode()).hexdigest()


def new_recovery_codes() -> tuple[list[str], list[str]]:
    """(codes shown once, hashes stored)."""
    def part():
        return "".join(secrets.choice(RECOVERY_ALPHABET) for _ in range(5))
    codes = [f"{part()}-{part()}" for _ in range(RECOVERY_CODE_COUNT)]
    return codes, [_hash_recovery(c) for c in codes]


def verify_totp(admin, code: str, now: float | None = None) -> bool:
    """Current code +/- one step; a code works once (replay-safe)."""
    secret = unseal(admin.totp_secret_enc)
    if not secret or not _TOTP_CODE.match(code):
        return False
    now = time.time() if now is None else now
    totp = pyotp.TOTP(secret)
    current = int(now // STEP_SECONDS)
    for offset in (-1, 0, 1):
        step = current + offset
        if secrets.compare_digest(totp.at(step * STEP_SECONDS), code):
            if step <= admin.totp_last_step:
                return False
            admin.totp_last_step = step
            return True
    return False


def verify_second_factor(admin, code: str, now: float | None = None) -> bool:
    """A 6-digit authenticator code or a single-use recovery code."""
    code = code.strip()
    if _TOTP_CODE.match(code):
        return verify_totp(admin, code, now)
    hashed = _hash_recovery(code)
    remaining = list(admin.recovery_codes or [])
    if hashed in remaining:
        remaining.remove(hashed)
        admin.recovery_codes = remaining  # reassign so SQLAlchemy sees the change
        return True
    return False
