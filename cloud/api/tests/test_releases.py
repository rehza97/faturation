import base64
import json

from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey

from app.core.entitlement import public_key_b64
from tests.helpers import installer


async def _activate(session_factory, expires=None):
    from app.models.licensing import Activation, CustomerAccount, Device, License
    async with session_factory() as s:
        c = CustomerAccount(business_name="Shop")
        s.add(c)
        await s.flush()
        lic = License(customer_id=c.customer_id, seat_limit=3, activation_secret_hash="x", expires_at=expires)
        s.add(lic)
        await s.flush()
        d = Device(license_id=lic.license_id, credential_digest="x")
        s.add(d)
        await s.flush()
        s.add(Activation(device_id=d.device_id, license_id=lic.license_id, installation_id="inst-1"))
        await s.commit()


async def test_release_lifecycle_and_signed_manifest(client, admin_headers, session_factory, tmp_path, monkeypatch):
    from app.core.config import settings
    monkeypatch.setattr(settings, "RELEASES_DIR", str(tmp_path))
    await _activate(session_factory)
    h = admin_headers
    assert (await client.post("/api/v1/admin/releases", json={"version": "1.1.0"}, headers=h)).status_code == 201
    assert (await client.post("/api/v1/admin/releases/1.1.0/publish", headers=h)).status_code == 409  # no installer yet
    up = await client.post("/api/v1/admin/releases/1.1.0/files", files={"file": ("FacturationSetup.exe", installer("1.1.0"))}, headers=h)
    assert up.json()["files"][0]["size"] == len(installer("1.1.0"))
    assert (await client.post("/api/v1/admin/releases/1.1.0/publish", headers=h)).status_code == 200
    r = await client.get("/api/v1/updates/check", params={"version": "1.0.0"}, headers={"X-Installation-Id": "inst-1"})
    data = r.json()
    manifest = json.dumps(data["update"], sort_keys=True, separators=(",", ":")).encode()
    Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key_b64())).verify(base64.b64decode(data["signature"]), manifest)
    await client.post("/api/v1/admin/releases/1.1.0/block", headers=h)
    assert (await client.get("/api/v1/updates/check", params={"version": "1.0.0"}, headers={"X-Installation-Id": "inst-1"})).json()["update"] is None


async def test_unactivated_installation_gets_nothing(client):
    assert (await client.get("/api/v1/updates/check", params={"version": "1.0.0"}, headers={"X-Installation-Id": "nope"})).status_code == 403


async def test_unsafe_filename_rejected(client, admin_headers):
    await client.post("/api/v1/admin/releases", json={"version": "1.2.0"}, headers=admin_headers)
    r = await client.post("/api/v1/admin/releases/1.2.0/files", files={"file": ("../evil.exe", b"x")}, headers=admin_headers)
    assert r.status_code == 400


async def _shop_pc(client, h, **plan):
    """A PC activated through the real calls. Returns its headers."""
    customer = (await client.post("/api/v1/admin/customers", json={"business_name": "Shop"}, headers=h)).json()
    made = (await client.post("/api/v1/admin/plans", json={"name": "Plan test", "seats": 1, **plan}, headers=h)).json()
    lic = (await client.post("/api/v1/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": made["plan_id"]}, headers=h)).json()
    given = (await client.post("/api/v1/licenses/activate", json={"activation_key": lic["activation_key"], "installation_id": "inst-download", "public_identity": "pc"})).json()
    return {"X-Installation-Id": "inst-download", "X-Device-Credential": given["device_credential"]}


async def _publish(client, h, version, content=None):
    await client.post("/api/v1/admin/releases", json={"version": version, "notes": "Corrig\u00e9"}, headers=h)
    await client.post(f"/api/v1/admin/releases/{version}/files", files={"file": ("Setup.exe", content or installer(version))}, headers=h)
    await client.post(f"/api/v1/admin/releases/{version}/publish", headers=h)


async def test_only_an_activated_pc_downloads_a_published_installer(client, admin_headers, tmp_path, monkeypatch):
    from app.core.config import settings
    monkeypatch.setattr(settings, "RELEASES_DIR", str(tmp_path))
    pc = await _shop_pc(client, admin_headers)
    await _publish(client, admin_headers, "2.0.0")
    (tmp_path / "2.0.0" / "other.txt").write_text("not in the list")
    where = "/api/v1/updates/download/2.0.0/"
    got = await client.get(where + "Setup.exe", headers=pc)
    assert (got.status_code, got.content) == (200, installer("2.0.0"))
    assert (await client.get(where + "Setup.exe", headers={**pc, "X-Device-Credential": "wrong"})).status_code == 403
    assert (await client.get(where + "Setup.exe")).status_code == 422
    assert (await client.get(where + "other.txt", headers=pc)).status_code == 404
    assert (await client.get(where + "..%2F..%2Fsecret", headers=pc)).status_code == 404
    await client.post("/api/v1/admin/releases/2.0.0/block", headers=admin_headers)
    assert (await client.get(where + "Setup.exe", headers=pc)).status_code == 404


async def test_the_signed_text_is_sent_as_it_was_signed(client, admin_headers, tmp_path, monkeypatch):
    from app.core.config import settings
    monkeypatch.setattr(settings, "RELEASES_DIR", str(tmp_path))
    pc = await _shop_pc(client, admin_headers)
    await _publish(client, admin_headers, "2.0.0")
    offer = (await client.get("/api/v1/updates/check", params={"version": "1.0.0"}, headers=pc)).json()
    Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key_b64())).verify(base64.b64decode(offer["signature"]), offer["manifest"].encode())
    assert json.loads(offer["manifest"]) == offer["update"]


async def test_updates_after_the_end_follow_the_licence(client, admin_headers, session_factory, tmp_path, monkeypatch):
    from datetime import datetime, timedelta, timezone

    from sqlmodel import select

    from app.core.config import settings
    from app.models.licensing import License
    monkeypatch.setattr(settings, "RELEASES_DIR", str(tmp_path))
    pc = await _shop_pc(client, admin_headers, term_months=1)
    await _publish(client, admin_headers, "2.0.0")
    for stops_at_end, expected in ((True, None), (False, "2.0.0")):
        async with session_factory() as s:
            lic = (await s.execute(select(License))).scalar_one()
            lic.expires_at, lic.updates_until_term_end = datetime.now(timezone.utc) - timedelta(days=1), stops_at_end
            s.add(lic)
            await s.commit()
        offer = (await client.get("/api/v1/updates/check", params={"version": "1.0.0"}, headers=pc)).json()["update"]
        assert (offer and offer["version"]) == expected


async def test_only_the_installer_of_that_version_is_taken(client, admin_headers, tmp_path, monkeypatch):
    monkeypatch.setattr("app.core.config.settings.RELEASES_DIR", str(tmp_path))
    where = "/api/v1/admin/releases"
    await client.post(where, json={"version": "3.1.0"}, headers=admin_headers)
    for name, content, code in [
        ("photo.exe", b"MZ something else", "file_not_installer"),
        ("Setup.exe", b"PK" + installer("3.1.0")[2:], "file_not_installer"),
        ("Setup.exe", installer("3.1.0", "Another program"), "file_not_installer"),
        ("Setup.exe", installer("3.0.9"), "installer_other_version"),
        ("FacturationSetup-3.1.0-testeurs.exe", installer("3.1.0"), "installer_for_testers"),
    ]:
        refused = await client.post(f"{where}/3.1.0/files", files={"file": (name, content)}, headers=admin_headers)
        assert (refused.status_code, refused.json()["detail"]["code"]) == (422, code)
    assert not any((tmp_path / "3.1.0").iterdir()) and (await client.post(f"{where}/3.1.0/publish", headers=admin_headers)).status_code == 409
    assert (await client.post(f"{where}/3.1.0/files", files={"file": ("Setup.exe", installer("3.1.0"))}, headers=admin_headers)).status_code == 200
