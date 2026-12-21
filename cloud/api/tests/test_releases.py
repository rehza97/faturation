import base64
import json

from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey

from app.core.entitlement import public_key_b64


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
    up = await client.post("/api/v1/admin/releases/1.1.0/files", files={"file": ("FacturationSetup.exe", b"binary-bytes")}, headers=h)
    assert up.json()["files"][0]["size"] == len(b"binary-bytes")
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
