"""The team: roles, blocking, new passwords and the second factor that the policy can demand."""
import pyotp
import pytest

API = "/api/v1"
NEW = {"email": "Aide@x.dz", "name": "Aide", "role": "support", "password": "Premier123"}


async def sign_in(client, email, password) -> dict:
    answer = await client.post(f"{API}/auth/admin/login", json={"email": email, "password": password})
    return {"Authorization": f"Bearer {answer.json()['access_token']}"} if answer.status_code == 200 else {}


async def add(client, headers, **changes) -> dict:
    return (await client.post(f"{API}/admin/accounts", json={**NEW, **changes}, headers=headers)).json()


async def test_the_owner_adds_a_person_who_signs_in(client, admin_headers):
    person = await add(client, admin_headers)
    assert person["email"] == "aide@x.dz" and not {"password_hash", "totp_secret_enc", "recovery_codes"} & person.keys()
    assert (await client.post(f"{API}/admin/accounts", json=NEW, headers=admin_headers)).json()["detail"]["code"] == "email_taken"
    assert (await client.post(f"{API}/admin/accounts", json={**NEW, "email": "b@x.dz", "password": "short1"}, headers=admin_headers)).status_code == 422
    theirs = await sign_in(client, "aide@x.dz", NEW["password"])
    assert (await client.get(f"{API}/admin/licenses", headers=theirs)).status_code == 200
    assert (await client.get(f"{API}/admin/accounts", headers=theirs)).status_code == 403


@pytest.mark.parametrize(("role", "sells", "sees_errors"), [("support", 403, 200), ("finance", 201, 403)])
async def test_each_role_does_its_own_work(client, make_admin_headers, role, sells, sees_errors):
    theirs = await make_admin_headers(role)
    assert (await client.post(f"{API}/admin/customers", json={"business_name": "Epicerie"}, headers=theirs)).status_code == sells
    assert (await client.get(f"{API}/admin/errors", headers=theirs)).status_code == sees_errors
    assert (await client.get(f"{API}/admin/system/overview", headers=theirs)).status_code == 200
    assert (await client.post(f"{API}/admin/plans", json={"name": "Plan", "seats": 1}, headers=theirs)).status_code == 403


async def test_a_blocked_person_is_out_at_once(client, admin_headers):
    person = await add(client, admin_headers)
    theirs = await sign_in(client, "aide@x.dz", NEW["password"])
    await client.patch(f"{API}/admin/accounts/{person['id']}", json={"is_active": False}, headers=admin_headers)
    assert (await client.get(f"{API}/auth/admin/me", headers=theirs)).status_code == 401
    assert await sign_in(client, "aide@x.dz", NEW["password"]) == {}


async def test_the_last_owner_cannot_lock_the_door_behind_them(client, admin_headers):
    me = (await client.get(f"{API}/auth/admin/me", headers=admin_headers)).json()
    for change in ({"is_active": False}, {"role": "support"}):
        assert (await client.patch(f"{API}/admin/accounts/{me['id']}", json=change, headers=admin_headers)).json()["detail"]["code"] == "last_owner"
    await add(client, admin_headers, role="owner")
    assert (await client.patch(f"{API}/admin/accounts/{me['id']}", json={"role": "support"}, headers=admin_headers)).status_code == 200


async def test_the_owner_gives_a_new_password_and_removes_a_lost_phone(client, admin_headers):
    person = await add(client, admin_headers)
    theirs = await sign_in(client, "aide@x.dz", NEW["password"])
    secret = (await client.post(f"{API}/auth/admin/mfa/setup", headers=theirs)).json()["secret"]
    await client.post(f"{API}/auth/admin/mfa/enable", json={"code": pyotp.TOTP(secret).now()}, headers=theirs)
    where = f"{API}/admin/accounts/{person['id']}/password"
    changed = (await client.post(where, json={"password": "Second1234", "remove_second_factor": True}, headers=admin_headers)).json()
    assert changed["totp_enabled"] is False
    assert (await client.get(f"{API}/auth/admin/me", headers=theirs)).status_code == 401
    assert await sign_in(client, "aide@x.dz", NEW["password"]) == {} and await sign_in(client, "aide@x.dz", "Second1234")


async def test_changing_ones_own_password_ends_the_other_sessions(client, admin_headers):
    where = f"{API}/auth/admin/password"
    assert (await client.post(where, json={"current": "wrong", "new": "Nouveau1234"}, headers=admin_headers)).json()["detail"]["code"] == "wrong_password"
    answer = (await client.post(where, json={"current": "Str0ngPass99", "new": "Nouveau1234"}, headers=admin_headers)).json()
    assert (await client.get(f"{API}/auth/admin/me", headers=admin_headers)).status_code == 401
    assert (await client.get(f"{API}/auth/admin/me", headers={"Authorization": f"Bearer {answer['access_token']}"})).status_code == 200


async def test_a_demanded_second_factor_really_blocks(client, admin_headers, monkeypatch):
    monkeypatch.setattr("app.core.config.settings.REQUIRE_ADMIN_2FA", True)
    refused = await client.get(f"{API}/admin/licenses", headers=admin_headers)
    assert refused.status_code == 403 and refused.json()["detail"]["code"] == "second_factor_required"
    assert (await client.get(f"{API}/auth/admin/me", headers=admin_headers)).json()["must_enroll_2fa"] is True
    secret = (await client.post(f"{API}/auth/admin/mfa/setup", headers=admin_headers)).json()["secret"]
    await client.post(f"{API}/auth/admin/mfa/enable", json={"code": pyotp.TOTP(secret).now()}, headers=admin_headers)
    assert (await client.get(f"{API}/admin/licenses", headers=admin_headers)).status_code == 200


async def test_the_actions_on_the_team_are_in_the_journal_without_the_password(client, admin_headers):
    person = await add(client, admin_headers)
    await client.post(f"{API}/admin/accounts/{person['id']}/password", json={"password": "Second1234"}, headers=admin_headers)
    journal = (await client.get(f"{API}/admin/audit", params={"action": "account."}, headers=admin_headers)).text
    assert "account.create" in journal and "account.password_reset" in journal and "Second1234" not in journal and NEW["password"] not in journal
