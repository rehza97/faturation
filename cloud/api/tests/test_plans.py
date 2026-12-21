PLAN = {"name": "Starter", "seats": 1, "term_months": 12, "expiry_mode": "warn_only", "offline_grace_days": 14}


async def test_owner_creates_lists_and_updates_a_plan(client, admin_headers):
    r = await client.post("/api/v1/admin/plans", json=PLAN, headers=admin_headers)
    assert r.status_code == 201 and r.json()["expiry_mode"] == "warn_only"
    plan_id = r.json()["plan_id"]
    items = (await client.get("/api/v1/admin/plans", headers=admin_headers)).json()["items"]
    assert [p["name"] for p in items] == ["Starter"]
    r = await client.patch(f"/api/v1/admin/plans/{plan_id}", json={"expiry_mode": "read_only", "is_active": False}, headers=admin_headers)
    assert r.json()["expiry_mode"] == "read_only" and r.json()["is_active"] is False and r.json()["seats"] == 1


async def test_invalid_expiry_mode_and_duplicate_name_are_rejected(client, admin_headers):
    assert (await client.post("/api/v1/admin/plans", json={**PLAN, "expiry_mode": "delete_everything"}, headers=admin_headers)).status_code == 422
    await client.post("/api/v1/admin/plans", json=PLAN, headers=admin_headers)
    assert (await client.post("/api/v1/admin/plans", json=PLAN, headers=admin_headers)).status_code == 409


async def test_support_can_view_but_only_owner_can_change_plans(client, admin_headers, make_admin_headers):
    support = await make_admin_headers("support")
    assert (await client.get("/api/v1/admin/plans", headers=support)).status_code == 200
    assert (await client.post("/api/v1/admin/plans", json=PLAN, headers=support)).status_code == 403
