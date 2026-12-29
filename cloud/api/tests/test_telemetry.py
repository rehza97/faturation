from datetime import datetime, timezone

FP = "a" * 32


def body(**kw):
    return {"fingerprint": FP, "kind": "crash", "message": "NullReference for bob@shop.dz call 0555123456",
            "app_version": "1.0.0", "installation_id": "inst-1", "occurred_at": datetime.now(timezone.utc).isoformat(), **kw}


async def test_ingest_groups_scrubs_and_detects_regression(client, admin_headers):
    assert (await client.post("/api/v1/telemetry/errors", json=body())).status_code == 202
    await client.post("/api/v1/telemetry/errors", json=body(installation_id="inst-2"))
    issues = (await client.get("/api/v1/admin/errors", headers=admin_headers)).json()
    assert issues["total"] == 1 and issues["items"][0]["count"] == 2 and issues["items"][0]["affected_installs"] == 2
    detail = (await client.get(f"/api/v1/admin/errors/{FP}", headers=admin_headers)).json()
    # Policy (ADR 0006): personal values are KEPT so the bug can be reproduced.
    assert "bob@shop.dz" in detail["events"][0]["message"]
    await client.patch(f"/api/v1/admin/errors/{FP}", json={"status": "resolved", "resolved_in_version": "1.0.1"}, headers=admin_headers)
    await client.post("/api/v1/telemetry/errors", json=body(app_version="1.0.1"))
    after = (await client.get(f"/api/v1/admin/errors/{FP}", headers=admin_headers)).json()
    assert after["status"] == "open" and after["regressed"] is True


async def test_bad_payload_rejected(client):
    assert (await client.post("/api/v1/telemetry/errors", json=body(kind="<b>nope</b>"))).status_code == 422


async def test_unhandled_server_error_is_recorded(client, admin_headers):
    from app.main import app

    @app.get("/boom")
    async def boom():
        raise RuntimeError("kaboom")
    assert (await client.get("/boom")).status_code == 500
    items = (await client.get("/api/v1/admin/errors", headers=admin_headers)).json()["items"]
    assert any(i["kind"] == "server" for i in items)


async def test_context_keeps_personal_values_but_redacts_secrets(client, admin_headers):
    ctx = {"customer": "Karim B.", "phone": "0555123456", "amount": "12500", "password": "hunter2", "apiKey": "abc", "pairing_code": "123456"}
    await client.post("/api/v1/telemetry/errors", json=body(message="login failed password=hunter2 Bearer abc.def", context=ctx))
    event = (await client.get(f"/api/v1/admin/errors/{FP}", headers=admin_headers)).json()["events"][0]
    assert event["context"]["customer"] == "Karim B." and event["context"]["phone"] == "0555123456" and event["context"]["amount"] == "12500"
    assert event["context"]["password"] == event["context"]["apiKey"] == event["context"]["pairing_code"] == "[redacted]"
    assert "hunter2" not in event["message"] and "abc.def" not in event["message"]


async def test_context_is_only_visible_to_owner_or_support(client, admin_headers, make_admin_headers):
    await client.post("/api/v1/telemetry/errors", json=body(context={"customer": "Karim B."}))
    viewer = await make_admin_headers("viewer")
    assert (await client.get(f"/api/v1/admin/errors/{FP}", headers=viewer)).status_code == 403
    support = await make_admin_headers("support")
    assert (await client.get(f"/api/v1/admin/errors/{FP}", headers=support)).status_code == 200


async def test_a_report_from_any_part_of_the_program_is_kept(client):
    for kind in ("backup", "command", "server-check", "user_report"):
        assert (await client.post("/api/v1/telemetry/errors", json=body(kind=kind))).status_code == 202


async def test_the_title_says_where_in_the_program(client, admin_headers):
    stacks = {"b" * 32: "   at System.Linq.First()\n   at Facturation.App.Views.Replica.PurchaseScreen.<OnFinish>d__12.MoveNext()",
              "c" * 32: "   at Facturation.Service.Shop.MoneyCommands.MoveBank(ShopWriter shop)", "d" * 32: ""}
    for fingerprint, stack in stacks.items():
        await client.post("/api/v1/telemetry/errors", json=body(fingerprint=fingerprint, message="Object reference", stack=stack))
    titles = {i["fingerprint"][0]: i["title"] for i in (await client.get("/api/v1/admin/errors", headers=admin_headers)).json()["items"]}
    assert titles == {"b": "Object reference (PurchaseScreen.OnFinish)", "c": "Object reference (MoneyCommands.MoveBank)", "d": "Object reference"}
