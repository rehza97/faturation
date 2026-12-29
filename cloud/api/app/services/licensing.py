"""Licence business rules: create, activate, validate, deactivate (blueprint 3A, tests E71-E79; ADR 0006).

Routes stay thin and call these functions. Every function takes the time as a parameter so tests are exact.
Errors are raised as LicenseError(code, http_status); the `code` is a stable machine-readable string for the desktop app.
"""
import calendar
import re
import secrets
import uuid
from datetime import datetime
from types import SimpleNamespace

from sqlalchemy import func
from sqlmodel import select

from app.core.entitlement import build_entitlement
from app.core.security import hash_secret, keys_match
from app.models.licensing import Activation, Device, License, LicensePlan


class LicenseError(Exception):
    """A refusal the desktop app can act on. `code` is stable; `status` is the HTTP status."""

    def __init__(self, code: str, status: int = 403):
        super().__init__(code)
        self.code, self.status = code, status


# ---------------------------------------------------------------- activation key

# No I, O, 0 or 1: the key is read over the telephone and typed by hand. 20 of 32 signs = 100 bits, far beyond guessing.
KEY_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
KEY_GROUPS, KEY_GROUP_LENGTH = 4, 5


def new_activation_key() -> str:
    """The one string the shop owner types into the app, like ABCDE-FGHJK-LMNPQ-RSTUV. Shown once; only its hash is stored."""
    return "-".join("".join(secrets.choice(KEY_ALPHABET) for _ in range(KEY_GROUP_LENGTH)) for _ in range(KEY_GROUPS))


def hash_activation_key(key: str) -> str:
    """Small letters, spaces and missing dashes make no difference."""
    return hash_secret(re.sub(r"[^A-Z0-9]", "", key.upper()))


async def _license_of_key_locked(session, key: str) -> License | None:
    """The licence this key opens, or None: a malformed, an unknown and a wrong key all look the same (no hints for guessers).

    FOR UPDATE serialises concurrent activations of one licence so the seat count cannot be raced (E72). SQLite (tests) ignores it.
    """
    if "." not in key:
        return (await session.execute(select(License).where(License.activation_secret_hash == hash_activation_key(key)).with_for_update())).scalar_one_or_none()
    # Keys given out before the short form: <license_id>.<secret>. They stay valid.
    license_part, secret = key.strip().split(".", 1)
    try:
        license_id = uuid.UUID(license_part)
    except ValueError:
        return None
    lic = (await session.execute(select(License).where(License.license_id == license_id).with_for_update())).scalar_one_or_none()
    return lic if lic is not None and keys_match(hash_secret(secret), lic.activation_secret_hash) else None


def add_months(start: datetime, months: int) -> datetime:
    """The same day some calendar months later; the last day of the month when that day does not exist (31 January + 1 = 28 February)."""
    year, month = divmod(start.year * 12 + start.month - 1 + months, 12)
    return start.replace(year=year, month=month + 1, day=min(start.day, calendar.monthrange(year, month + 1)[1]))


def term_end(term_months: int | None, start: datetime) -> datetime | None:
    """End date of a new term, or None for a perpetual one. Calendar months: 12 months sold today end on the same date next year."""
    return None if term_months is None else add_months(start, term_months)


def copy_plan_terms(lic: License, plan: LicensePlan) -> None:
    """Copies the plan's current terms onto the licence. The only two callers are creation (the sale) and the owner's
    deliberate "apply plan terms" action. The end date is NOT changed here: a term already sold keeps its date."""
    lic.plan_id, lic.plan_name, lic.seat_limit = plan.plan_id, plan.name, plan.seats
    lic.term_months, lic.expiry_mode = plan.term_months, plan.expiry_mode
    lic.post_expiry_grace_days, lic.offline_grace_days = plan.post_expiry_grace_days, plan.offline_grace_days
    lic.updates_until_term_end = plan.updates_until_term_end


def apply_plan_terms(lic: License, plan: LicensePlan) -> dict:
    """Owner action: bring an existing licence up to the plan's current terms. Returns {field: [old, new]} for the audit log.
    Bumps entitlement_version so every PC sees a changed entitlement at its next check."""
    fields = ("plan_name", "seat_limit", "term_months", "expiry_mode", "post_expiry_grace_days", "offline_grace_days", "updates_until_term_end")
    before = {f: getattr(lic, f) for f in fields}
    copy_plan_terms(lic, plan)
    changes = {f: [before[f], getattr(lic, f)] for f in fields if before[f] != getattr(lic, f)}
    if changes:
        lic.entitlement_version += 1
    return changes


# ---------------------------------------------------------------- admin side

def create_license(customer_id: uuid.UUID, plan: LicensePlan, now: datetime) -> tuple[License, str]:
    """Returns the new (unsaved) licence and its raw activation key. The key cannot be recovered later, only rotated."""
    if not plan.is_active:
        raise LicenseError("plan_inactive", 409)
    key = new_activation_key()
    lic = License(customer_id=customer_id, seat_limit=plan.seats, issued_at=now,
                  expires_at=term_end(plan.term_months, now), activation_secret_hash=hash_activation_key(key))
    copy_plan_terms(lic, plan)
    return lic, key


def set_end_date(lic: License, expires_at: datetime) -> None:
    """Owner correction or a gift of some days. A licence without end keeps none."""
    if lic.expires_at is None:
        raise LicenseError("license_is_perpetual", 409)
    lic.expires_at = expires_at
    lic.entitlement_version += 1


def renew_license(lic: License, now: datetime, months: int | None = None) -> None:
    """Adds `months`, or the licence's own sold term, from the later of (now, current end), so renewing early never loses paid time."""
    if lic.expires_at is None:
        raise LicenseError("license_is_perpetual", 409)
    start = max(now, lic.expires_at.replace(tzinfo=now.tzinfo) if lic.expires_at.tzinfo is None else lic.expires_at)
    lic.expires_at = add_months(start, months or lic.term_months or 12)
    lic.entitlement_version += 1


def rotate_secret(lic: License) -> str:
    """Replaces the activation secret (lost or leaked). Already-activated PCs keep working; new activations need the new key."""
    key = new_activation_key()
    lic.activation_secret_hash = hash_activation_key(key)
    return key


# ---------------------------------------------------------------- device side

def _sold_terms(lic: License) -> SimpleNamespace:
    """The licence's own terms under the attribute names build_entitlement reads from a plan (name, seats, ...)."""
    return SimpleNamespace(name=lic.plan_name, seats=lic.seat_limit, expiry_mode=lic.expiry_mode,
                           post_expiry_grace_days=lic.post_expiry_grace_days, offline_grace_days=lic.offline_grace_days,
                           updates_until_term_end=lic.updates_until_term_end)


def _entitlement_for(lic: License, device: Device, installation_id: str, now: datetime) -> dict:
    # The licence itself carries the sold terms (name, seats, expiry mode, graces), so it is passed where a plan is expected.
    statement, signature = build_entitlement(license_id=lic.license_id, device_id=device.device_id, installation_id=installation_id,
                                             plan=_sold_terms(lic), expires_at=lic.expires_at, entitlement_version=lic.entitlement_version, now=now)
    return {"statement": statement, "signature": signature}


async def activate(session, activation_key: str, installation_id: str, public_identity: str, now: datetime, pc_name: str = "") -> dict:
    """Activates this PC (or repeats an earlier activation, E73). Returns the device credential (shown once) and the entitlement."""
    lic = await _license_of_key_locked(session, activation_key)
    if lic is None:
        raise LicenseError("invalid_activation")
    if lic.status != "active":
        raise LicenseError("license_" + lic.status)

    activation = (await session.execute(select(Activation).where(Activation.installation_id == installation_id))).scalar_one_or_none()
    if activation is not None and activation.revoked_at is None and activation.license_id != lic.license_id:
        raise LicenseError("installation_active_elsewhere", 409)

    already_counted = activation is not None and activation.revoked_at is None and activation.license_id == lic.license_id
    if not already_counted:
        used = (await session.execute(select(func.count()).select_from(Activation)
                                      .where(Activation.license_id == lic.license_id, Activation.revoked_at.is_(None)))).scalar_one()
        if used >= lic.seat_limit:
            raise LicenseError("seat_limit_reached", 409)

    raw_credential = secrets.token_urlsafe(32)
    if activation is None:
        device = Device(license_id=lic.license_id, credential_digest=hash_secret(raw_credential), public_identity=public_identity, pc_name=pc_name, last_seen=now)
        session.add(device)
        await session.flush()
        activation = Activation(device_id=device.device_id, license_id=lic.license_id, installation_id=installation_id,
                                created_at=now, entitlement_version=lic.entitlement_version)
        session.add(activation)
    else:
        # Repeat or re-activation of a known installation: reuse its device, rotate the credential (the old one was shown once).
        device = await session.get(Device, activation.device_id)
        device.license_id, device.status, device.last_seen = lic.license_id, "active", now
        device.credential_digest, device.public_identity = hash_secret(raw_credential), public_identity
        device.pc_name = pc_name or device.pc_name
        activation.license_id, activation.revoked_at, activation.entitlement_version = lic.license_id, None, lic.entitlement_version
        session.add(device)
        session.add(activation)
    return {"device_id": str(device.device_id), "device_credential": raw_credential,
            "entitlement": _entitlement_for(lic, device, installation_id, now)}


async def authenticate_device(session, installation_id: str, raw_credential: str) -> tuple[Device, Activation, License]:
    """Resolves a PC from its installation id and credential. Raises LicenseError when it may not use the licence."""
    activation = (await session.execute(select(Activation).where(Activation.installation_id == installation_id))).scalar_one_or_none()
    device = await session.get(Device, activation.device_id) if activation else None
    if device is None or not keys_match(hash_secret(raw_credential), device.credential_digest):
        raise LicenseError("invalid_device")
    if activation.revoked_at is not None or device.status != "active":
        raise LicenseError("device_revoked")
    lic = await session.get(License, activation.license_id)
    if lic.status != "active":
        raise LicenseError("license_" + lic.status)
    return device, activation, lic


async def is_known_pc(session, installation_id: str | None, raw_credential: str | None) -> bool:
    """True when the caller holds the credential of this activated PC, whatever the state of its licence."""
    if not installation_id or not raw_credential:
        return False
    digest = (await session.execute(select(Device.credential_digest).join(Activation, Activation.device_id == Device.device_id)
                                    .where(Activation.installation_id == installation_id))).scalar_one_or_none()
    return digest is not None and keys_match(hash_secret(raw_credential), digest)


async def validate(session, installation_id: str, raw_credential: str, now: datetime, pc_name: str = "", backup_is_off: bool = False) -> dict:
    """Fresh entitlement for an activated PC. An EXPIRED licence is still answered: the PC applies the plan's expiry mode (ADR 0006)."""
    device, activation, lic = await authenticate_device(session, installation_id, raw_credential)
    device.last_seen, activation.entitlement_version = now, lic.entitlement_version
    device.pc_name, device.backup_is_off = pc_name or device.pc_name, backup_is_off  # older programs do not tell the name
    session.add(device)
    session.add(activation)
    return {"entitlement": _entitlement_for(lic, device, installation_id, now)}


async def deactivate(session, installation_id: str, raw_credential: str, now: datetime) -> None:
    """The PC gives its seat back (moving to a new computer). Safe to repeat: a second call on a freed seat is refused as revoked."""
    device, activation, _ = await authenticate_device(session, installation_id, raw_credential)
    activation.revoked_at, device.status = now, "revoked"
    session.add(device)
    session.add(activation)


async def revoke_device(session, device_id: uuid.UUID, now: datetime) -> Device | None:
    """Admin/helpdesk frees a seat (stolen or dead PC). Data on that PC is untouched; it simply cannot validate any more."""
    device = await session.get(Device, device_id)
    if device is None:
        return None
    device.status = "revoked"
    session.add(device)
    for act in (await session.execute(select(Activation).where(Activation.device_id == device_id, Activation.revoked_at.is_(None)))).scalars():
        act.revoked_at = now
        session.add(act)
    return device
