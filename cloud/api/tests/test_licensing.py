"""Licence lifecycle: create from a plan, activate, validate, deactivate (E71-E79, ADR 0006)."""
import base64
import json
import uuid
from datetime import datetime, timedelta, timezone

import pytest
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey
from sqlmodel import select

from app.models.licensing import License
from app.services import licensing as svc

API = "/api/v1"


async def make_license(client, headers, *, seats=1, term_months=12, mode="block_selling", offline=21):
    """Creates customer + plan + licence through the admin API. Returns (license_json, activation_key)."""
    customer = (await client.post(f"{API}/admin/customers", json={"business_name": "Epicerie Test"}, headers=headers)).json()
    plan = (await client.post(f"{API}/admin/plans", json={"name": f"P{uuid.uuid4().hex[:6]}", "seats": seats, "term_months": term_months,
                                                         "expiry_mode": mode, "offline_grace_days": offline}, headers=headers)).json()
    r = await client.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"]}, headers=headers)
    assert r.status_code == 201, r.text
    body = r.json()
    return body, body["activation_key"]


def activate(client, key, install="install-0001"):
    return client.post(f"{API}/licenses/activate", json={"activation_key": key, "installation_id": install, "public_identity": "pc-fingerprint"})


def device_headers(install, credential):
    return {"X-Installation-Id": install, "X-Device-Credential": credential}


def verify(entitlement, public_key_b64) -> dict:
    """What the desktop does offline: check the Ed25519 signature, then read the statement."""
    Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key_b64)).verify(
        base64.b64decode(entitlement["signature"]), entitlement["statement"].encode())
    return json.loads(entitlement["statement"])


async def test_activation_issues_a_signed_entitlement_with_the_plan_values(client, admin_headers):  # E71 E76
    lic, key = await make_license(client, admin_headers, seats=3, mode="read_only", offline=30)
    r = await activate(client, key)
    assert r.status_code == 200
    data = r.json()
    stmt = verify(data["entitlement"], data["public_key"])
    assert (stmt["seats"], stmt["expiry_mode"], stmt["offline_grace_days"], stmt["install"]) == (3, "read_only", 30, "install-0001")
    assert stmt["license"] == lic["license_id"] and stmt["expires_at"] is not None


async def test_the_activation_key_is_shown_once_and_never_listed(client, admin_headers):
    lic, key = await make_license(client, admin_headers)
    listing = (await client.get(f"{API}/admin/licenses", headers=admin_headers)).json()["items"]
    assert key not in json.dumps(listing) and "activation_secret_hash" not in json.dumps(listing)
    assert listing[0]["seats_used"] == 0


async def test_activating_the_same_installation_twice_uses_one_seat(client, admin_headers):  # E73
    lic, key = await make_license(client, admin_headers, seats=1)
    first = (await activate(client, key)).json()
    second = (await activate(client, key)).json()
    assert first["device_id"] == second["device_id"]
    assert (await client.get(f"{API}/admin/licenses", headers=admin_headers)).json()["items"][0]["seats_used"] == 1
    # The credential rotates: the first one no longer works, the second does.
    old = await client.post(f"{API}/licenses/validate", headers=device_headers("install-0001", first["device_credential"]))
    new = await client.post(f"{API}/licenses/validate", headers=device_headers("install-0001", second["device_credential"]))
    assert (old.status_code, new.status_code) == (403, 200)


async def test_seat_limit_blocks_a_second_pc_until_a_seat_is_freed(client, admin_headers):  # E72 E74
    lic, key = await make_license(client, admin_headers, seats=1)
    first = (await activate(client, key, "install-0001")).json()
    blocked = await activate(client, key, "install-0002")
    assert (blocked.status_code, blocked.json()["detail"]["code"]) == (409, "seat_limit_reached")
    # PC 1 moves away: deactivate gives the seat back.
    assert (await client.post(f"{API}/licenses/deactivate", headers=device_headers("install-0001", first["device_credential"]))).status_code == 204
    assert (await activate(client, key, "install-0002")).status_code == 200


async def test_wrong_key_and_unknown_license_look_identical(client, admin_headers):  # no probing for valid licence ids
    lic, key = await make_license(client, admin_headers)
    wrong_secret = await activate(client, f"{lic['license_id']}.not-the-secret")
    unknown = await activate(client, f"{uuid.uuid4()}.whatever-secret")
    garbage = await activate(client, "totally-not-a-key")
    assert [r.status_code for r in (wrong_secret, unknown, garbage)] == [403, 403, 403]
    assert wrong_secret.json() == unknown.json() == garbage.json() == {"detail": {"code": "invalid_activation"}}


async def test_suspended_license_refuses_new_and_existing_pcs(client, admin_headers):  # E77
    lic, key = await make_license(client, admin_headers, seats=2)
    pc = (await activate(client, key, "install-0001")).json()
    await client.patch(f"{API}/admin/licenses/{lic['license_id']}", json={"status": "suspended"}, headers=admin_headers)
    assert (await client.post(f"{API}/licenses/validate", headers=device_headers("install-0001", pc["device_credential"]))).json()["detail"]["code"] == "license_suspended"
    assert (await activate(client, key, "install-0002")).json()["detail"]["code"] == "license_suspended"


async def test_an_expired_license_still_validates_so_the_pc_can_apply_its_expiry_mode(client, admin_headers, session_factory):  # ADR 0006
    lic, key = await make_license(client, admin_headers)
    pc = (await activate(client, key)).json()
    async with session_factory() as s:
        row = (await s.execute(select(License))).scalar_one()
        row.expires_at = datetime.now(timezone.utc) - timedelta(days=40)
        s.add(row)
        await s.commit()
    r = await client.post(f"{API}/licenses/validate", headers=device_headers("install-0001", pc["device_credential"]))
    assert r.status_code == 200
    stmt = json.loads(r.json()["entitlement"]["statement"])
    assert stmt["expiry_mode"] == "block_selling" and datetime.fromisoformat(stmt["expires_at"]) < datetime.now(timezone.utc)


async def test_support_revokes_a_device_and_frees_the_seat(client, admin_headers, make_admin_headers):  # E75
    lic, key = await make_license(client, admin_headers, seats=1)
    pc = (await activate(client, key, "install-0001")).json()
    support = await make_admin_headers("support")
    assert (await client.post(f"{API}/admin/devices/{pc['device_id']}/revoke", headers=support)).status_code == 200
    assert (await client.post(f"{API}/licenses/validate", headers=device_headers("install-0001", pc["device_credential"]))).json()["detail"]["code"] == "device_revoked"
    assert (await activate(client, key, "install-0002")).status_code == 200  # the seat is free again


async def test_a_deactivated_pc_can_come_back_with_the_key(client, admin_headers):
    lic, key = await make_license(client, admin_headers)
    pc = (await activate(client, key)).json()
    await client.post(f"{API}/licenses/deactivate", headers=device_headers("install-0001", pc["device_credential"]))
    again = await activate(client, key)
    assert again.status_code == 200 and again.json()["device_id"] == pc["device_id"]


async def test_renew_adds_a_term_from_the_later_of_now_and_the_end_date(client, admin_headers):
    lic, _ = await make_license(client, admin_headers, term_months=12)
    before = datetime.fromisoformat(lic["expires_at"])
    renewed = (await client.post(f"{API}/admin/licenses/{lic['license_id']}/renew", headers=admin_headers)).json()
    assert datetime.fromisoformat(renewed["expires_at"]) == svc.add_months(before, 12)
    assert renewed["entitlement_version"] == 2


async def test_a_perpetual_license_cannot_be_renewed(client, admin_headers):
    customer = (await client.post(f"{API}/admin/customers", json={"business_name": "Forever Shop"}, headers=admin_headers)).json()
    plan = (await client.post(f"{API}/admin/plans", json={"name": "Perpetual", "seats": 1, "term_months": None}, headers=admin_headers)).json()
    lic = (await client.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"]}, headers=admin_headers)).json()
    assert lic["expires_at"] is None
    assert (await client.post(f"{API}/admin/licenses/{lic['license_id']}/renew", headers=admin_headers)).status_code == 409


async def test_rotating_the_secret_invalidates_the_old_key(client, admin_headers):
    lic, old_key = await make_license(client, admin_headers, seats=2)
    new_key = (await client.post(f"{API}/admin/licenses/{lic['license_id']}/rotate-secret", headers=admin_headers)).json()["activation_key"]
    assert (await activate(client, old_key)).status_code == 403
    assert (await activate(client, new_key)).status_code == 200


async def test_only_the_owner_creates_licenses_and_inactive_plans_are_refused(client, admin_headers, make_admin_headers):
    lic, _ = await make_license(client, admin_headers)
    support = await make_admin_headers("support")
    body = {"customer_id": str(uuid.uuid4()), "plan_id": str(uuid.uuid4())}
    assert (await client.post(f"{API}/admin/licenses", json=body, headers=support)).status_code == 403
    customer = (await client.get(f"{API}/admin/customers", headers=admin_headers)).json()["items"][0]
    plan = (await client.get(f"{API}/admin/plans", headers=admin_headers)).json()["items"][0]
    await client.patch(f"{API}/admin/plans/{plan['plan_id']}", json={"is_active": False}, headers=admin_headers)
    r = await client.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"]}, headers=admin_headers)
    assert (r.status_code, r.json()["detail"]["code"]) == (409, "plan_inactive")


# ---------------------------------------------------------------- sold terms (ADR 0009 #5)

async def _plan_of(client, headers, lic):
    return next(p for p in (await client.get(f"{API}/admin/plans", headers=headers)).json()["items"] if p["plan_id"] == lic["plan_id"])


async def test_editing_a_plan_does_not_change_a_licence_already_sold(client, admin_headers):
    lic, key = await make_license(client, admin_headers, seats=2, mode="block_selling", offline=21)
    plan = await _plan_of(client, admin_headers, lic)
    # The vendor later makes the plan stricter and smaller.
    await client.patch(f"{API}/admin/plans/{plan['plan_id']}", json={"seats": 1, "expiry_mode": "read_only", "offline_grace_days": 3}, headers=admin_headers)
    edited = await _plan_of(client, admin_headers, lic)
    assert (edited["seats"], edited["expiry_mode"]) == (1, "read_only")  # control: the plan really did change
    data = (await activate(client, key)).json()
    stmt = verify(data["entitlement"], data["public_key"])
    assert (stmt["seats"], stmt["expiry_mode"], stmt["offline_grace_days"]) == (2, "block_selling", 21)  # still as sold
    assert stmt["entitlement_version"] == 1


async def test_renewing_uses_the_term_the_licence_was_sold_with(client, admin_headers):
    lic, _ = await make_license(client, admin_headers, term_months=12)
    plan = await _plan_of(client, admin_headers, lic)
    await client.patch(f"{API}/admin/plans/{plan['plan_id']}", json={"term_months": 1}, headers=admin_headers)
    before = datetime.fromisoformat(lic["expires_at"])
    renewed = (await client.post(f"{API}/admin/licenses/{lic['license_id']}/renew", headers=admin_headers)).json()
    assert datetime.fromisoformat(renewed["expires_at"]) == svc.add_months(before, 12)  # not the new 1


async def test_the_owner_can_deliberately_apply_the_current_plan_terms(client, admin_headers):
    lic, key = await make_license(client, admin_headers, seats=2, mode="block_selling", offline=21)
    plan = await _plan_of(client, admin_headers, lic)
    await client.patch(f"{API}/admin/plans/{plan['plan_id']}", json={"expiry_mode": "warn_only", "offline_grace_days": 5}, headers=admin_headers)
    r = await client.post(f"{API}/admin/licenses/{lic['license_id']}/apply-plan-terms", headers=admin_headers)
    assert r.status_code == 200
    assert r.json()["changes"] == {"expiry_mode": ["block_selling", "warn_only"], "offline_grace_days": [21, 5]}
    assert r.json()["entitlement_version"] == 2 and r.json()["expires_at"] == lic["expires_at"]  # the sold end date is kept
    stmt = verify((await activate(client, key)).json()["entitlement"], (await activate(client, key)).json()["public_key"])
    assert (stmt["expiry_mode"], stmt["offline_grace_days"], stmt["entitlement_version"]) == ("warn_only", 5, 2)
    # Applying again changes nothing and does not bump the version.
    again = (await client.post(f"{API}/admin/licenses/{lic['license_id']}/apply-plan-terms", headers=admin_headers)).json()
    assert again["changes"] == {} and again["entitlement_version"] == 2
    audit_rows = (await client.get(f"{API}/admin/audit", headers=admin_headers)).json()
    assert any(row["action"] == "license.apply_plan_terms" for row in audit_rows["items"])


async def test_support_cannot_apply_plan_terms(client, admin_headers, make_admin_headers):
    lic, _ = await make_license(client, admin_headers)
    support = await make_admin_headers("support")
    r = await client.post(f"{API}/admin/licenses/{lic['license_id']}/apply-plan-terms", headers=support)
    assert r.status_code == 403
