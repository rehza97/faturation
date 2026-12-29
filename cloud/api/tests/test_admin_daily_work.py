"""What the admin does every day: short keys, end dates, customers, the PCs and the first page."""
from datetime import datetime, timedelta, timezone

import pytest
from sqlmodel import select

from app.core.security import hash_secret
from app.models.licensing import Device, License
from app.services import licensing as svc
from tests.helpers import installer

API = "/api/v1"
PC = "installation-0001"


async def sell(client, headers, name="Epicerie", seats=1) -> dict:
    """One customer with one licence, as the panel does it."""
    customer = (await client.post(f"{API}/admin/customers", json={"business_name": name, "contact": "0550"}, headers=headers)).json()
    plans = (await client.get(f"{API}/admin/plans", headers=headers)).json()["items"]
    plan = plans[0] if plans else (await client.post(f"{API}/admin/plans", json={"name": "Test", "seats": seats}, headers=headers)).json()
    return (await client.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"]}, headers=headers)).json()


def activate(client, key, pc=PC):
    return client.post(f"{API}/licenses/activate", json={"activation_key": key, "installation_id": pc, "public_identity": "COMPTOIR"})


# ------------------------------------------------------------------ the key

async def test_the_key_is_short_and_forgives_how_it_is_typed(client, admin_headers):
    key = (await sell(client, admin_headers))["activation_key"]
    assert [len(part) for part in key.split("-")] == [5, 5, 5, 5] and not set(key) & set("IO01")
    assert (await activate(client, f"  {key.lower().replace('-', ' ')} ")).status_code == 200


@pytest.mark.parametrize("wrong", ["AAAAA-AAAAA-AAAAA-AAAAA", "----------", "not-a-uuid.secret-secret", "..........", "é" * 12])
async def test_every_wrong_key_gets_the_same_answer(client, admin_headers, wrong):
    await sell(client, admin_headers)
    answer = await activate(client, wrong)
    assert answer.status_code == 403 and answer.json()["detail"]["code"] == "invalid_activation"


async def test_a_long_key_given_out_before_still_works(client, admin_headers, session_factory):
    lic = await sell(client, admin_headers)
    async with session_factory() as s:
        row = (await s.execute(select(License))).scalar_one()
        row.activation_secret_hash = hash_secret("Old-Secret_1")
        await s.commit()
    assert (await activate(client, f"{lic['license_id']}.Old-Secret_1")).status_code == 200
    assert (await activate(client, f"{lic['license_id']}.old-secret_1")).status_code == 403


# ------------------------------------------------------------------ dates

@pytest.mark.parametrize(("start", "months", "end"), [("2026-12-29", 12, "2027-12-29"), ("2027-01-31", 1, "2027-02-28"),
                                                      ("2028-02-29", 12, "2029-02-28"), ("2026-11-30", 3, "2027-02-28"), ("2026-12-31", 1, "2027-01-31")])
def test_months_are_calendar_months(start, months, end):
    assert svc.add_months(datetime.fromisoformat(start), months) == datetime.fromisoformat(end)


async def test_renew_for_a_chosen_number_of_months_and_set_the_end_date(client, admin_headers):
    lic = await sell(client, admin_headers)
    where, before = f"{API}/admin/licenses/{lic['license_id']}", datetime.fromisoformat(lic["expires_at"])
    renewed = (await client.post(f"{where}/renew", json={"months": 3}, headers=admin_headers)).json()
    assert datetime.fromisoformat(renewed["expires_at"]) == svc.add_months(before, 3)
    moved = (await client.patch(where, json={"expires_at": "2030-01-15T00:00:00Z", "note": " paid by cash "}, headers=admin_headers)).json()
    assert moved["expires_at"].startswith("2030-01-15") and moved["note"] == "paid by cash" and moved["status"] == "active"
    assert moved["entitlement_version"] == lic["entitlement_version"] + 2  # every PC sees the change at its next check


async def test_a_licence_without_end_keeps_none(client, admin_headers):
    await client.post(f"{API}/admin/plans", json={"name": "Forever", "seats": 1, "term_months": None}, headers=admin_headers)
    lic = await sell(client, admin_headers)
    answer = await client.patch(f"{API}/admin/licenses/{lic['license_id']}", json={"expires_at": "2030-01-15T00:00:00Z"}, headers=admin_headers)
    assert answer.status_code == 409 and answer.json()["detail"]["code"] == "license_is_perpetual"


# ------------------------------------------------------------------ customers

async def test_a_customer_is_corrected_but_no_two_have_one_name(client, admin_headers):
    first = (await client.post(f"{API}/admin/customers", json={"business_name": "Epicerie"}, headers=admin_headers)).json()
    assert (await client.post(f"{API}/admin/customers", json={"business_name": " epicerie "}, headers=admin_headers)).json()["detail"]["code"] == "customer_exists"
    await client.post(f"{API}/admin/customers", json={"business_name": "Librairie"}, headers=admin_headers)
    where = f"{API}/admin/customers/{first['customer_id']}"
    assert (await client.patch(where, json={"business_name": "LIBRAIRIE"}, headers=admin_headers)).status_code == 409
    changed = (await client.patch(where, json={"business_name": "EPICERIE", "city": "Oran"}, headers=admin_headers)).json()
    assert changed["business_name"] == "EPICERIE" and changed["city"] == "Oran"


async def test_only_a_customer_without_licence_is_deleted(client, admin_headers):
    lic = await sell(client, admin_headers)
    assert (await client.delete(f"{API}/admin/customers/{lic['customer_id']}", headers=admin_headers)).json()["detail"]["code"] == "customer_has_licenses"
    typo = (await client.post(f"{API}/admin/customers", json={"business_name": "Epicreie"}, headers=admin_headers)).json()
    assert (await client.delete(f"{API}/admin/customers/{typo['customer_id']}", headers=admin_headers)).status_code == 204


# ------------------------------------------------------------------ PCs and the first page

async def test_the_helpdesk_sees_whose_pc_it_is_and_its_version(client, admin_headers):
    lic = await sell(client, admin_headers)
    credential = (await activate(client, lic["activation_key"])).json()["device_credential"]

    async def told(version, secret):
        await client.get(f"{API}/updates/check", params={"version": version}, headers={"X-Installation-Id": PC, "X-Device-Credential": secret})
        return (await client.get(f"{API}/admin/devices", headers=admin_headers)).json()["items"][0]
    assert (await told("0.1.3", credential))["app_version"] == "0.1.3"
    seen = await told("9.9.9", "somebody-else")
    assert (seen["app_version"], seen["customer_name"], seen["plan_name"]) == ("0.1.3", "Epicerie", "Test")


async def test_the_first_page_says_who_to_call(client, admin_headers, session_factory):
    lic = await sell(client, admin_headers)
    await activate(client, lic["activation_key"])
    page = (await client.get(f"{API}/admin/system/overview", headers=admin_headers)).json()
    assert (page["customers"], page["licenses"], page["devices"], page["ending"], page["silent"]) == (1, 1, 1, [], [])
    async with session_factory() as s:
        now = datetime.now(timezone.utc)
        (await s.execute(select(License))).scalar_one().expires_at = now + timedelta(days=5)
        (await s.execute(select(Device))).scalar_one().last_seen = now - timedelta(days=20)
        await s.commit()
    page = (await client.get(f"{API}/admin/system/overview", headers=admin_headers)).json()
    assert page["ending"][0]["business_name"] == page["silent"][0]["business_name"] == "Epicerie" and page["ending"][0]["contact"] == "0550"


async def test_an_error_names_the_customer_to_call_back(client, admin_headers):
    lic = await sell(client, admin_headers)
    await activate(client, lic["activation_key"])
    report = {"fingerprint": "ab" * 16, "kind": "crash", "message": "x", "installation_id": PC, "occurred_at": datetime.now(timezone.utc).isoformat()}
    await client.post(f"{API}/telemetry/errors", json=report)
    assert (await client.get(f"{API}/admin/errors/{'ab' * 16}", headers=admin_headers)).json()["events"][0]["customer_name"] == "Epicerie"


async def test_only_a_draft_version_is_deleted_and_steps_are_counted(client, admin_headers, tmp_path, monkeypatch):
    monkeypatch.setattr("app.core.config.settings.RELEASES_DIR", str(tmp_path))
    where = f"{API}/admin/releases"
    for version in ("1.0.0", "1.0.1"):
        await client.post(where, json={"version": version}, headers=admin_headers)
        await client.post(f"{where}/{version}/files", files={"file": ("setup.exe", installer(version))}, headers=admin_headers)
    await client.post(f"{where}/1.0.0/publish", headers=admin_headers)
    assert (await client.delete(f"{where}/1.0.0", headers=admin_headers)).status_code == 409
    assert (await client.delete(f"{where}/1.0.1", headers=admin_headers)).status_code == 204 and not (tmp_path / "1.0.1").exists()
    for _ in range(2):  # one PC that says it twice counts once
        await client.post(f"{API}/updates/events", json={"installation_id": PC, "to_version": "1.0.0", "event": "installed"})
    assert (await client.get(where, headers=admin_headers)).json()[0]["steps"] == {"installed": 1}


async def test_the_journal_names_the_customer_of_a_licence_and_a_pc(client, admin_headers):
    lic = await sell(client, admin_headers)
    pc = (await activate(client, lic["activation_key"])).json()
    await client.post(f"{API}/admin/devices/{pc['device_id']}/revoke", headers=admin_headers)
    rows = (await client.get(f"{API}/admin/audit", headers=admin_headers)).json()["items"]
    assert {r["action"]: r["customer_name"] for r in rows if r["target_type"] in ("license", "device")} == {"license.create": "Epicerie", "device.revoke": "Epicerie"}
