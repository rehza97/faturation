"""Backups of the shops: received whole or not at all, kept, checked, copied, and given back through a secret address."""
import hashlib
from datetime import datetime, timedelta, timezone
from pathlib import Path

import pytest
from sqlmodel import select

from app.core.config import settings
from app.jobs.server_copy import copy_everything
from app.models.backup import RestoreLink, ShopBackup
from app.services import backups as svc
from tests.helpers import API, activated, backup_file, upload

NOW = datetime.now(timezone.utc)


@pytest.fixture(autouse=True)
def folders(tmp_path, monkeypatch):
    for name in ("BACKUP_DIR", "COPIES_DIR", "DUMPS_DIR"):
        monkeypatch.setattr(settings, name, str(tmp_path / name.lower()))
    monkeypatch.setattr(settings, "MIN_FREE_DISK_GB", 0)
    return tmp_path


def files() -> list[Path]:
    return [f for f in Path(settings.BACKUP_DIR).rglob("*") if f.is_file()]


async def the_backup(client, headers) -> dict:
    return (await client.get(f"{API}/admin/backups", headers=headers)).json()["items"][0]


# ------------------------------------------------------------------ receive

async def test_a_backup_arrives_once_and_says_whose_it_is(client, admin_headers):
    shop, content = await activated(client, admin_headers), backup_file()
    first = (await upload(client, shop["proof"], content)).json()
    again = (await upload(client, shop["proof"], content)).json()
    assert again == {"backup_id": first["backup_id"], "known": True}
    seen = await the_backup(client, admin_headers)
    assert (seen["customer_name"], seen["pc_name"], seen["shop_name"], seen["made_at"], seen["size"]) == ("Epicerie", "COMPTOIR", "Épicerie d'Ali", "2026-12-29T09:00:00", len(content))
    assert [f.read_bytes() for f in files()] == [content]


@pytest.mark.parametrize(("content", "sha", "code"), [
    (backup_file(), "0" * 64, "backup_damaged"), (b"not a backup", None, "backup_unreadable"), (backup_file()[:-30], None, "backup_unreadable"),
    (backup_file(database=b"SQLite format 3\x00 in clear"), None, "backup_unreadable")])
async def test_a_bad_file_is_refused_and_leaves_nothing(client, admin_headers, content, sha, code):
    shop = await activated(client, admin_headers)
    answer = await upload(client, shop["proof"], content, sha)
    assert (answer.status_code, answer.json()["detail"]["code"]) == (422, code)
    assert files() == [] and (await client.get(f"{API}/admin/backups", headers=admin_headers)).json()["total"] == 0


async def test_strangers_big_files_too_many_and_a_full_disk_are_refused(client, admin_headers, monkeypatch):
    shop = await activated(client, admin_headers)
    assert (await upload(client, {**shop["proof"], "X-Device-Credential": "somebody-else"}, backup_file())).status_code == 403
    monkeypatch.setattr(settings, "MAX_BACKUPS_PER_DAY", 1)
    assert (await upload(client, shop["proof"], backup_file())).status_code == 200
    assert (await upload(client, shop["proof"], backup_file("other"))).status_code == 429
    monkeypatch.setattr(settings, "MAX_BACKUPS_PER_DAY", 9)
    monkeypatch.setattr(settings, "MIN_FREE_DISK_GB", 10**9)
    assert (await upload(client, shop["proof"], backup_file("other"))).status_code == 507
    monkeypatch.setattr(settings, "MIN_FREE_DISK_GB", 0)
    monkeypatch.setattr(settings, "MAX_BACKUP_MB", 0)
    assert (await upload(client, shop["proof"], backup_file("other"))).status_code == 413
    assert len(files()) == 1


async def test_a_size_that_lies_is_stopped_while_it_arrives(tmp_path, monkeypatch):
    monkeypatch.setattr(settings, "MAX_BACKUP_MB", 1)

    async def endless():
        while True:
            yield b"x" * 300_000
    with pytest.raises(svc.BackupRefused, match="backup_too_large"):
        await svc._write(tmp_path / "f", endless())


# ------------------------------------------------------------------ give back

async def test_a_shop_downloads_its_backup_through_the_secret_address(client, admin_headers):
    shop, content = await activated(client, admin_headers), backup_file()
    await upload(client, shop["proof"], content)
    backup = await the_backup(client, admin_headers)
    link = (await client.post(f"{API}/admin/backups/{backup['backup_id']}/restore-link", headers=admin_headers)).json()
    assert link["address"] in link["message"] and "29/12/2026 à 09:00" in link["message"] and "token_hash" not in link
    path = link["address"].split("http://test", 1)[1]
    given = await client.get(path)
    assert given.content == content and ".fcsauv" in given.headers["content-disposition"]
    listed = (await client.get(f"{API}/admin/restores", headers=admin_headers)).json()["items"][0]
    assert (listed["downloads"], listed["is_open"], listed["customer_name"]) == (1, True, "Epicerie") and path.split("/")[-1] not in str(listed)
    await client.post(f"{API}/admin/restores/{link['link_id']}/cancel", headers=admin_headers)
    assert (await client.get(path)).status_code == (await client.get(f"{API}/restores/guess")).status_code == 404


async def test_an_address_ends_after_some_days(client, admin_headers, session_factory):
    shop = await activated(client, admin_headers)
    await upload(client, shop["proof"], backup_file())
    async with session_factory() as s:
        _, token = await svc.create_link(s, (await s.execute(select(ShopBackup))).scalar_one(), "x", NOW)
        await s.commit()
        assert await svc.open_link(s, token, NOW + timedelta(hours=71))
        with pytest.raises(svc.BackupRefused):
            await svc.open_link(s, token, NOW + timedelta(hours=72))


async def test_only_owner_and_support_reach_the_backups(client, admin_headers, make_admin_headers):
    finance = await make_admin_headers("finance")
    for path in ("backups", "restores"):
        assert (await client.get(f"{API}/admin/{path}", headers=finance)).status_code == 403


# ------------------------------------------------------------------ keep, check, copy

async def test_retention_counts_for_each_pc_and_spares_an_open_restore(client, admin_headers, session_factory, monkeypatch):
    monkeypatch.setattr(settings, "BACKUP_RETENTION_DAILY", 2)
    monkeypatch.setattr(settings, "BACKUP_RETENTION_MONTHLY", 1)
    busy = await activated(client, admin_headers, "Busy")
    quiet = await activated(client, admin_headers, "Quiet", pc="installation-0002")
    for day in range(5):
        await upload(client, busy["proof"], backup_file("busy", f"day {day}"))
    await upload(client, quiet["proof"], backup_file("quiet", "day 9"))
    async with session_factory() as s:
        rows = {b.made_at: b for b in (await s.execute(select(ShopBackup))).scalars()}
        for made_at, backup in rows.items():
            backup.received_at = NOW - timedelta(days=int(made_at[-1]))
        await svc.create_link(s, rows["day 4"], "x", NOW)
        await s.commit()
        assert await svc.apply_retention(s, NOW) == 2
        assert {b.made_at for b in (await s.execute(select(ShopBackup))).scalars()} == {"day 0", "day 1", "day 4", "day 9"}
        assert len(files()) == 4
        assert await svc.apply_retention(s, NOW + timedelta(days=4)) == 1  # the restore address ended
        assert (await s.execute(select(RestoreLink))).scalar_one().backup_id is None


async def test_a_file_that_changed_is_marked_cannot_be_given_back_and_may_be_sent_again(client, admin_headers, session_factory):
    shop, content = await activated(client, admin_headers), backup_file()
    await upload(client, shop["proof"], content)
    files()[0].write_bytes(content[:-1] + b"?")
    async with session_factory() as s:
        assert [b.shop_name for b in await svc.verify_all(s, NOW)] == ["Épicerie d'Ali"] and await svc.verify_all(s, NOW) == []
    backup = await the_backup(client, admin_headers)
    assert (await client.post(f"{API}/admin/backups/{backup['backup_id']}/restore-link", headers=admin_headers)).json()["detail"]["code"] == "backup_damaged"
    assert (await upload(client, shop["proof"], content)).json()["known"] is False
    assert (await the_backup(client, admin_headers))["damaged_at"] is None and hashlib.sha256(files()[0].read_bytes()).digest() == hashlib.sha256(content).digest()


async def test_the_second_copy_keeps_a_file_that_was_deleted_by_mistake(client, admin_headers, folders):
    shop = await activated(client, admin_headers)
    await upload(client, shop["proof"], backup_file())
    dump = folders / "dumps_dir" / "facturation-1.sql.gz"
    dump.parent.mkdir()
    dump.write_bytes(b"dump")
    assert copy_everything(NOW) == 2 and copy_everything(NOW + timedelta(hours=6)) == 0
    dump.unlink()
    copy = folders / "copies_dir" / "database" / dump.name
    copy_everything(NOW + timedelta(days=29))
    assert copy.read_bytes() == b"dump"
    copy_everything(NOW + timedelta(days=31))
    assert not copy.exists() and len(list((folders / "copies_dir" / "shops").rglob("*.fcsauv"))) == 1
