import base64, json, uuid
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey
from cryptography.exceptions import InvalidSignature
import pytest
from app.core.entitlement import build_entitlement, public_key_b64
from app.models.licensing import LicensePlan

PLAN = LicensePlan(name="Pro", seats=3, expiry_mode="block_selling", post_expiry_grace_days=5, offline_grace_days=21)


def test_signed_entitlement_verifies_and_tamper_fails():  # E76
    stmt, sig = build_entitlement(license_id=uuid.uuid4(), device_id=uuid.uuid4(), installation_id="i1", plan=PLAN, expires_at=None)
    pub = Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key_b64()))
    pub.verify(base64.b64decode(sig), stmt.encode())
    tampered = json.loads(stmt); tampered["seats"] = 99
    with pytest.raises(InvalidSignature):
        pub.verify(base64.b64decode(sig), json.dumps(tampered, sort_keys=True, separators=(",", ":")).encode())


def test_entitlement_carries_the_plan_values_and_they_cannot_be_edited():  # ADR 0006 / E76
    stmt, sig = build_entitlement(license_id=uuid.uuid4(), device_id=uuid.uuid4(), installation_id="i1", plan=PLAN, expires_at=None)
    data = json.loads(stmt)
    assert (data["plan"], data["seats"], data["expiry_mode"], data["post_expiry_grace_days"], data["offline_grace_days"]) == ("Pro", 3, "block_selling", 5, 21)
    pub = Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key_b64()))
    data["expiry_mode"] = "warn_only"  # a shop trying to soften its own restriction
    with pytest.raises(InvalidSignature):
        pub.verify(base64.b64decode(sig), json.dumps(data, sort_keys=True, separators=(",", ":")).encode())
