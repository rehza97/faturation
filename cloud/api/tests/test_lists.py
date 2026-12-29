"""Lists come page by page and are searched on the server; the shops page says who needs attention."""
from datetime import datetime, timedelta, timezone
from uuid import UUID

from sqlmodel import select

from app.core.config import settings
from app.models.licensing import Activation, Device
from tests.helpers import API, PC, activated, backup_file, sell, upload


async def _names(client, headers, path, field, **params) -> tuple[list[str], int]:
    page = (await client.get(f"{API}/admin/{path}", params=params, headers=headers)).json()
    return [row[field] for row in page["items"]], page["total"]


async def test_customers_come_in_pages_that_neither_repeat_nor_skip(client, admin_headers):
    for n in range(5):
        await client.post(f"{API}/admin/customers", json={"business_name": f"Shop {n}"}, headers=admin_headers)
    pages = [await _names(client, admin_headers, "customers", "business_name", limit=2, offset=o) for o in (0, 2, 4, 6)]
    assert [names for names, _ in pages] == [["Shop 0", "Shop 1"], ["Shop 2", "Shop 3"], ["Shop 4"], []] and {total for _, total in pages} == {5}
    assert (await client.get(f"{API}/admin/customers", params={"limit": 1000}, headers=admin_headers)).status_code == 422


async def test_a_search_forgives_accents_capitals_and_order_and_knows_no_wildcards(client, admin_headers):
    first = (await client.post(f"{API}/admin/customers", json={"business_name": "Épicerie Ali", "city": "Béjaïa"}, headers=admin_headers)).json()
    await client.post(f"{API}/admin/customers", json={"business_name": "Librairie 100%"}, headers=admin_headers)
    for typed, found in (("bejaia EPIC", ["Épicerie Ali"]), ("épicerie", ["Épicerie Ali"]), ("%", ["Librairie 100%"]), ("_", []), ("", ["Librairie 100%", "Épicerie Ali"])):
        assert sorted((await _names(client, admin_headers, "customers", "business_name", q=typed))[0]) == found, typed
    await client.patch(f"{API}/admin/customers/{first['customer_id']}", json={"city": "Oran"}, headers=admin_headers)
    assert (await _names(client, admin_headers, "customers", "business_name", q="oran"))[1] == 1


async def test_licences_pcs_and_connections_are_searched_too(client, admin_headers):
    await activated(client, admin_headers)
    await sell(client, admin_headers, "Librairie")
    assert await _names(client, admin_headers, "licenses", "customer_name", q="libr test") == (["Librairie"], 1)
    assert await _names(client, admin_headers, "devices", "pc_name", q="comptoir") == (["COMPTOIR"], 1)
    assert await _names(client, admin_headers, "devices", "pc_name", q="nobody") == ([], 0)
    assert (await _names(client, admin_headers, "security/logins", "email", q="owner"))[1] == 1


async def test_a_pc_has_its_windows_name_and_a_better_one_from_the_panel(client, admin_headers):
    shop = await activated(client, admin_headers)
    where = f"{API}/admin/devices/{shop['device_id']}"
    await client.patch(where, json={"label": " Caisse 1 "}, headers=admin_headers)
    await client.post(f"{API}/licenses/validate", json={"pc_name": "COMPTOIR-2"}, headers=shop["proof"])
    await client.post(f"{API}/licenses/validate", headers=shop["proof"])  # an older program tells nothing
    seen = (await client.get(f"{API}/admin/devices", headers=admin_headers)).json()["items"][0]
    assert (seen["pc_name"], seen["label"], seen["installation_id"]) == ("COMPTOIR-2", "Caisse 1", PC)


async def test_the_shops_that_need_attention(client, admin_headers, session_factory, tmp_path, monkeypatch):
    monkeypatch.setattr(settings, "BACKUP_DIR", str(tmp_path))
    monkeypatch.setattr(settings, "MIN_FREE_DISK_GB", 0)
    good = await activated(client, admin_headers, "Good")
    silent = await activated(client, admin_headers, "Silent", pc="installation-0002")
    await activated(client, admin_headers, "Unsaved", pc="installation-0003")
    private = await activated(client, admin_headers, "Private", pc="installation-0004")
    for shop in (good, silent):
        await upload(client, shop["proof"], backup_file(shop["device_id"]))
    await client.post(f"{API}/licenses/validate", json={"backup_is_off": True}, headers=private["proof"])
    async with session_factory() as s:
        device = (await s.execute(select(Device).where(Device.device_id == UUID(silent["device_id"])))).scalar_one()
        device.last_seen = datetime.now(timezone.utc) - timedelta(days=20)
        await s.commit()
    assert (await _names(client, admin_headers, "shops", "business_name", attention=True))[0] == ["Silent"]  # a shop of today is not late
    assert (await client.get(f"{API}/admin/system/overview", headers=admin_headers)).json()["without_backup"] == 0
    async with session_factory() as s:
        for pc in (await s.execute(select(Activation).where(Activation.installation_id.in_(["installation-0003", "installation-0004"])))).scalars():
            pc.created_at = datetime.now(timezone.utc) - timedelta(days=8)
        await s.commit()
    assert (await client.get(f"{API}/admin/system/overview", headers=admin_headers)).json()["without_backup"] == 1
    everyone = (await client.get(f"{API}/admin/shops", headers=admin_headers)).json()["items"]
    assert {s["business_name"]: (s["is_silent"], s["is_unsaved"], s["backup_is_off"]) for s in everyone} == {
        "Good": (False, False, False), "Private": (False, False, True), "Silent": (True, False, False), "Unsaved": (False, True, False)}
    assert (await _names(client, admin_headers, "shops", "business_name", attention=True))[0] == ["Silent", "Unsaved"]
    report = {"fingerprint": "ab" * 16, "kind": "crash", "message": "x", "installation_id": PC, "occurred_at": datetime.now(timezone.utc).isoformat()}
    await client.post(f"{API}/telemetry/errors", json=report, headers=good["proof"])
    assert (await _names(client, admin_headers, "shops", "business_name", attention=True))[0] == ["Good", "Silent", "Unsaved"]
    assert [(await _names(client, admin_headers, "errors", "title", customer_id=s["customer_id"]))[1] for s in (good, silent)] == [1, 0]


async def test_a_suspended_shop_stays_in_the_lists_and_needs_no_call(client, admin_headers, session_factory):
    shop = await activated(client, admin_headers)
    async with session_factory() as s:
        (await s.execute(select(Device))).scalar_one().last_seen = datetime.now(timezone.utc) - timedelta(days=20)
        await s.commit()
    assert (await _names(client, admin_headers, "shops", "business_name", attention=True))[1] == 1
    license_id = (await client.get(f"{API}/admin/licenses", headers=admin_headers)).json()["items"][0]["license_id"]
    await client.patch(f"{API}/admin/licenses/{license_id}", json={"status": "suspended"}, headers=admin_headers)
    seen = (await client.get(f"{API}/admin/shops", headers=admin_headers)).json()["items"][0]
    assert (seen["customer_id"], seen["is_suspended"], seen["is_silent"], seen["is_unsaved"]) == (shop["customer_id"], True, False, False) and seen["last_seen"]
    assert (await _names(client, admin_headers, "shops", "business_name", attention=True))[1] == 0
    assert (await client.get(f"{API}/admin/devices", headers=admin_headers)).json()["items"][0]["license_status"] == "suspended"
