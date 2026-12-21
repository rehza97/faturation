"""Signed licence entitlement, verified offline by the desktop service (blueprint 3A, E76/E77).

The server signs a small canonical-JSON statement with Ed25519; the app ships the public key. An edited copy fails verification.
"""
import base64
import hashlib
import json
from datetime import datetime, timezone

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey

from app.core.config import settings


def _private_key() -> Ed25519PrivateKey:
    if settings.LICENSE_SIGNING_KEY:
        seed = base64.b64decode(settings.LICENSE_SIGNING_KEY)
    else:
        seed = hashlib.sha256(f"entitlement:{settings.SECRET_KEY}".encode()).digest()
    return Ed25519PrivateKey.from_private_bytes(seed)


def public_key_b64() -> str:
    raw = _private_key().public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
    return base64.b64encode(raw).decode()


def build_entitlement(*, license_id, device_id, installation_id: str, plan, expires_at: datetime | None,
                      entitlement_version: int = 1, now: datetime | None = None) -> tuple[str, str]:
    """Returns (statement, signature). The app verifies the signature over the statement bytes.

    `plan` is the LicensePlan; its values are copied in so the PC can enforce them offline (ADR 0006) and nobody can edit them (E76).
    `expires_at` is the licence end date (None = perpetual).
    """
    issued = (now or datetime.now(timezone.utc)).astimezone(timezone.utc)
    if expires_at is not None and expires_at.tzinfo is None:
        expires_at = expires_at.replace(tzinfo=timezone.utc)
    statement = json.dumps(
        {"v": 2, "license": str(license_id), "device": str(device_id), "install": installation_id,
         "plan": plan.name, "seats": plan.seats,
         "expires_at": expires_at.astimezone(timezone.utc).isoformat() if expires_at else None,
         "entitlement_version": entitlement_version, "expiry_mode": plan.expiry_mode, "post_expiry_grace_days": plan.post_expiry_grace_days,
         "offline_grace_days": plan.offline_grace_days, "updates_until_term_end": plan.updates_until_term_end,
         "issued_at": issued.isoformat()},
        sort_keys=True, separators=(",", ":"))
    return statement, base64.b64encode(_private_key().sign(statement.encode())).decode()


def sign_message(message: bytes) -> str:
    """Ed25519 signature (base64) - used to sign release manifests with the same key as entitlements."""
    return base64.b64encode(_private_key().sign(message)).decode()
