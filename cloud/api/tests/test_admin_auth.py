import pyotp

from app.core import mfa


async def test_login_and_me(client, admin_headers):
    assert (await client.post("/api/v1/auth/admin/login", json={"email": "owner@x.dz", "password": "wrong"})).status_code == 401
    me = await client.get("/api/v1/auth/admin/me", headers=admin_headers)
    assert me.json()["email"] == "owner@x.dz"


async def test_failed_logins_are_recorded(client, admin_headers):
    await client.post("/api/v1/auth/admin/login", json={"email": "ghost@x.dz", "password": "whatever123"})
    rows = (await client.get("/api/v1/admin/security/logins?failed_only=true", headers=admin_headers)).json()["items"]
    assert any(r["email"] == "ghost@x.dz" and r["reason"] == "unknown" for r in rows)


async def test_two_factor_flow(client, admin_headers):
    setup = (await client.post("/api/v1/auth/admin/mfa/setup", headers=admin_headers)).json()
    code = pyotp.TOTP(setup["secret"]).now()
    enabled = await client.post("/api/v1/auth/admin/mfa/enable", json={"code": code}, headers=admin_headers)
    assert len(enabled.json()["recovery_codes"]) == mfa.RECOVERY_CODE_COUNT
    step1 = (await client.post("/api/v1/auth/admin/login", json={"email": "owner@x.dz", "password": "Str0ngPass99"})).json()
    assert step1["mfa_required"] and "access_token" not in step1
    assert (await client.post("/api/v1/auth/admin/login/mfa", json={"mfa_token": step1["mfa_token"], "code": code})).status_code == 401  # replay
    rec = enabled.json()["recovery_codes"][0]
    ok = await client.post("/api/v1/auth/admin/login/mfa", json={"mfa_token": step1["mfa_token"], "code": rec})
    assert ok.status_code == 200 and "access_token" in ok.json()
    assert (await client.post("/api/v1/auth/admin/login/mfa", json={"mfa_token": step1["mfa_token"], "code": rec})).status_code == 401  # single use
