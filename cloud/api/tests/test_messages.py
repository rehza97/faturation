"""What reaches the owner and the shops: the morning message, reminders, e-mails, and error reports that prove where they come from."""
from datetime import datetime, timedelta, timezone

import pytest
from sqlmodel import select

from app.core import mail
from app.core.config import settings
from app.core.notify import TRANSPORTS
from app.core.scheduler import _JOBS, run_job
from app.jobs.daily_message import dinars, send_if_due
from app.jobs.reminders import remind_customers
from app.models.licensing import Activation, Device, License
from tests.helpers import API, activated, sell

MORNING = datetime(2026, 12, 30, 7, 30, tzinfo=timezone.utc)  # 8:30 in Algeria


@pytest.fixture
def telegram(monkeypatch) -> list[str]:
    """Everything sent by Telegram; an exception put in `telegram.fails` makes it fail."""
    class Sent(list):
        fails = False
    sent = Sent()

    async def send(event, title, body, level):
        if sent.fails:
            raise RuntimeError("away")
        sent.append(f"{title}\n{body}")
    monkeypatch.setattr(settings, "TELEGRAM_BOT_TOKEN", "t")
    monkeypatch.setattr(settings, "TELEGRAM_CHAT_ID", "1")
    monkeypatch.setitem(TRANSPORTS, "telegram", send)
    return sent


@pytest.fixture
def mailbox(monkeypatch) -> list[tuple[str, str, str]]:
    sent = []

    async def send(to, subject, body):
        sent.append((to, subject, body))
    monkeypatch.setattr(settings, "SMTP_HOST", "smtp.test")
    monkeypatch.setattr(mail, "send_mail", send)
    return sent


# ------------------------------------------------------------------ the morning message

@pytest.mark.parametrize(("centimes", "text"), [(1_250_000, "12 500 DA"), (99, "0,99 DA"), (100_000_005, "1 000 000,05 DA")])
def test_amounts_are_written_as_in_the_program(centimes, text):
    assert dinars(centimes) == text


async def test_one_message_a_day_from_eight_o_clock_even_when_all_is_well(session_factory, telegram):
    async with session_factory() as s:
        assert not await send_if_due(s, MORNING - timedelta(hours=1))
        assert await send_if_due(s, MORNING) and not await send_if_due(s, MORNING + timedelta(hours=3))
        assert await send_if_due(s, MORNING + timedelta(days=1))
    assert len(telegram) == 2 and "Tout va bien" in telegram[0]


async def test_a_message_that_reached_nobody_is_sent_again(session_factory, telegram):
    async with session_factory() as s:
        telegram.fails = True
        assert not await send_if_due(s, MORNING)
        telegram.fails = False
        assert await send_if_due(s, MORNING + timedelta(minutes=15))


async def test_the_message_names_what_needs_attention(client, admin_headers, session_factory, telegram):
    await activated(client, admin_headers, "Epicerie", payment={"amount_centimes": 200_000})
    await activated(client, admin_headers, "Librairie", pc="installation-0002", price_centimes=0)
    async with session_factory() as s:
        lic, other = (await s.execute(select(License).order_by(License.billed_centimes.desc()))).scalars().all()
        lic.expires_at, other.expires_at = MORNING + timedelta(days=5), None
        silent = (await s.execute(select(Device).where(Device.license_id == other.license_id))).scalar_one()
        silent.last_seen = MORNING - timedelta(days=20)
        (await s.execute(select(Activation).where(Activation.license_id == lic.license_id))).scalar_one().created_at = MORNING - timedelta(days=8)
        await s.commit()
        await send_if_due(s, MORNING)
    text = telegram[0]
    assert "Epicerie : finit le 04/01/2027" in text and "Epicerie : 10 000 DA" in text and "Librairie : vu le 10/12/2026" in text
    assert "sans sauvegarde en ligne depuis 7 jours (1)\n- Epicerie" in text


async def test_a_job_that_fails_rings_once_a_day(session_factory, telegram, monkeypatch):
    async def broken(_):
        raise RuntimeError("disk")
    monkeypatch.setitem(_JOBS, "test-job", (timedelta(hours=1), broken))
    await run_job(session_factory, "test-job")
    await run_job(session_factory, "test-job")
    assert len(telegram) == 1 and "test-job" in telegram[0]


async def test_the_owner_tries_the_alerts(client, admin_headers, telegram, monkeypatch):
    assert (await client.post(f"{API}/admin/system/test-alert", headers=admin_headers)).json() == {"delivered": ["telegram"], "failed": []}
    telegram.fails = True
    assert (await client.post(f"{API}/admin/system/test-alert", headers=admin_headers)).json()["failed"] == ["telegram"]
    monkeypatch.setattr(settings, "TELEGRAM_BOT_TOKEN", "")
    assert (await client.post(f"{API}/admin/system/test-alert", headers=admin_headers)).json()["detail"]["code"] == "no_alert_channel"


# ------------------------------------------------------------------ e-mail to the shops

async def test_a_shop_is_reminded_once_at_each_stage(client, admin_headers, session_factory, mailbox):
    await sell(client, admin_headers, contact="0550 12 34 56, ali@shop.dz")
    await sell(client, admin_headers, "No address")
    async with session_factory() as s:
        for lic in (await s.execute(select(License))).scalars():
            lic.expires_at = MORNING + timedelta(days=40)
        await s.commit()
        sent = [await remind_customers(s, MORNING + timedelta(days=day)) for day in (0, 11, 12, 34, 39, 41)]
    assert sent == [0, 1, 0, 1, 1, 0] and {to for to, _, _ in mailbox} == {"ali@shop.dz"} and "08/02/2027" in mailbox[0][1]


async def test_a_message_only_goes_to_the_address_of_the_customer(client, admin_headers, mailbox):
    lic = await sell(client, admin_headers, contact="ali@shop.dz")
    where = f"{API}/admin/customers/{lic['customer_id']}/email"
    assert (await client.post(where, json={"subject": "La clé", "body": lic["message"]}, headers=admin_headers)).json() == {"sent_to": "ali@shop.dz"}
    assert mailbox[0][2] == lic["message"] and lic["activation_key"] in lic["message"]
    assert (await client.post(where, json={"subject": "La\nclé", "body": "text"}, headers=admin_headers)).status_code == 422
    assert lic["activation_key"] not in (await client.get(f"{API}/admin/audit", headers=admin_headers)).text
    none = await sell(client, admin_headers, "Other")
    assert (await client.post(f"{API}/admin/customers/{none['customer_id']}/email", json={"subject": "abc", "body": "abc"}, headers=admin_headers)).json()["detail"]["code"] == "customer_has_no_email"


# ------------------------------------------------------------------ error reports

def report(**changes) -> dict:
    return {"fingerprint": "ab" * 16, "kind": "crash", "message": "x", "app_version": "1.0.0", "installation_id": "installation-0001",
            "occurred_at": datetime.now(timezone.utc).isoformat(), **changes}


async def test_only_a_report_with_the_right_proof_is_proven_and_rings(client, admin_headers, telegram):
    proof = (await activated(client, admin_headers))["proof"]
    wrong = {**proof, "X-Device-Credential": "somebody-else"}
    for headers, body in (({}, report()), (wrong, report()), (proof, report(installation_id="somebody-else"))):
        assert (await client.post(f"{API}/telemetry/errors", json=body, headers=headers)).status_code == 202
    assert telegram == []
    await client.post(f"{API}/telemetry/errors", json=report(fingerprint="cd" * 16), headers=proof)
    assert len(telegram) == 1
    events = [(await client.get(f"{API}/admin/errors/{fp * 16}", headers=admin_headers)).json()["events"] for fp in ("ab", "cd")]
    assert [[e["is_proven"] for e in found] for found in events] == [[False] * 3, [True]]


async def test_strangers_together_cannot_fill_the_server(client, admin_headers, monkeypatch):
    monkeypatch.setattr(settings, "MAX_UNPROVEN_REPORTS_PER_DAY", 2)
    proof = (await activated(client, admin_headers))["proof"]
    assert [(await client.post(f"{API}/telemetry/errors", json=report())).status_code for _ in range(3)] == [202, 202, 429]
    assert (await client.post(f"{API}/telemetry/errors", json=report(), headers=proof)).status_code == 202
