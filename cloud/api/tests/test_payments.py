"""Money for the licences: what is owed, receipts, and cancelled payments."""
from tests.helpers import API, sell

CASH = {"amount_centimes": 500_000, "method": "cash"}


async def _licence(client, headers) -> dict:
    return (await client.get(f"{API}/admin/licenses", headers=headers)).json()["items"][0]


async def test_a_sale_takes_the_price_of_the_plan_and_a_first_payment(client, admin_headers):
    sold = await sell(client, admin_headers, payment=CASH)
    seen = await _licence(client, admin_headers)
    assert (seen["billed_centimes"], seen["paid_centimes"]) == (1_200_000, 500_000)
    receipt = (await client.get(f"{API}/admin/payments/{sold['payment_id']}", headers=admin_headers)).json()
    assert receipt["receipt_number"].endswith("-0001") and receipt["customer_name"] == "Epicerie" and receipt["recorded_by"] == "owner@x.dz"


async def test_the_seller_may_change_the_price_and_a_renewal_adds_to_what_is_owed(client, admin_headers):
    lic = await sell(client, admin_headers, price_centimes=1_000_000)
    where = f"{API}/admin/licenses/{lic['license_id']}"
    assert (await client.post(f"{where}/renew", headers=admin_headers)).json()["billed_centimes"] == 2_200_000
    assert (await client.post(f"{where}/renew", json={"months": 1, "price_centimes": 0, "payment": CASH}, headers=admin_headers)).json()["billed_centimes"] == 2_200_000
    assert (await _licence(client, admin_headers))["paid_centimes"] == 500_000


async def test_receipt_numbers_follow_each_other_and_a_refused_payment_leaves_no_hole(client, admin_headers):
    where = f"{API}/admin/licenses/{(await sell(client, admin_headers))['license_id']}/payments"
    first = (await client.post(where, json=CASH, headers=admin_headers)).json()["receipt_number"]
    for wrong in ({"amount_centimes": 0}, {"amount_centimes": -5}, {**CASH, "method": "bitcoin"}, {**CASH, "paid_on": "2999-01-01"}):
        assert (await client.post(where, json=wrong, headers=admin_headers)).status_code == 422
    second = (await client.post(where, json=CASH, headers=admin_headers)).json()["receipt_number"]
    assert (first[-4:], second[-4:]) == ("0001", "0002")


async def test_a_cancelled_payment_stays_in_the_list_and_counts_no_more(client, admin_headers):
    paid = await sell(client, admin_headers, payment=CASH)
    where = f"{API}/admin/payments/{paid['payment_id']}/cancel"
    assert (await client.post(where, json={"reason": ""}, headers=admin_headers)).status_code == 422
    assert (await client.post(where, json={"reason": "wrong shop"}, headers=admin_headers)).status_code == 200
    assert (await client.post(where, json={"reason": "again"}, headers=admin_headers)).json()["detail"]["code"] == "payment_already_cancelled"
    page = (await client.get(f"{API}/admin/payments", headers=admin_headers)).json()
    assert (page["total"], page["sum_centimes"], page["items"][0]["cancel_reason"]) == (1, 0, "wrong shop")
    assert (await _licence(client, admin_headers))["paid_centimes"] == 0


async def test_the_unpaid_licences_are_found_and_the_first_page_has_the_sum(client, admin_headers):
    await sell(client, admin_headers, "Paid", payment={"amount_centimes": 1_200_000})
    await sell(client, admin_headers, "Owes", payment=CASH)
    unpaid = (await client.get(f"{API}/admin/licenses", params={"state": "unpaid"}, headers=admin_headers)).json()
    assert [row["customer_name"] for row in unpaid["items"]] == ["Owes"] and unpaid["total"] == 1
    assert (await client.get(f"{API}/admin/system/overview", headers=admin_headers)).json()["owed_centimes"] == 700_000


async def test_only_the_seller_sees_and_takes_money(client, admin_headers, make_admin_headers):
    lic = await sell(client, admin_headers)
    support, finance = await make_admin_headers("support"), await make_admin_headers("finance")
    assert (await client.get(f"{API}/admin/payments", headers=support)).status_code == 403
    assert (await client.post(f"{API}/admin/licenses/{lic['license_id']}/payments", json=CASH, headers=support)).status_code == 403
    assert (await client.post(f"{API}/admin/licenses/{lic['license_id']}/payments", json=CASH, headers=finance)).status_code == 201
