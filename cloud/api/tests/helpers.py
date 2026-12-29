"""What several test files do the same way: sell a licence, activate a PC, make a backup file."""
import hashlib
import io
import json
import struct
import zipfile

API = "/api/v1"
PC = "installation-0001"


def installer(version: str, name: str = "Facturation & Caisse") -> bytes:
    """The parts of an installer that the server looks at."""
    major, minor, patch = (int(part) for part in version.split("."))
    return b"MZ" + b"\0" * 100 + struct.pack("<4I", 0xFEEF04BD, 0x10000, major << 16 | minor, patch << 16) + name.encode("utf-16-le")


async def sell(client, headers, name="Epicerie", contact="0550", **sale) -> dict:
    """One customer with one licence, as the panel does it."""
    customer = (await client.post(f"{API}/admin/customers", json={"business_name": name, "contact": contact}, headers=headers)).json()
    plans = (await client.get(f"{API}/admin/plans", headers=headers)).json()["items"]
    plan = plans[0] if plans else (await client.post(f"{API}/admin/plans", json={"name": "Test", "seats": 1, "price_centimes": 1_200_000}, headers=headers)).json()
    return (await client.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"], **sale}, headers=headers)).json()


async def activated(client, headers, name="Epicerie", pc=PC, **sale) -> dict:
    """A sold licence on one PC. Gives the headers by which that PC proves itself, under `proof`."""
    lic = await sell(client, headers, name, **sale)
    answer = (await client.post(f"{API}/licenses/activate", json={"activation_key": lic["activation_key"], "installation_id": pc, "pc_name": "COMPTOIR"})).json()
    return {**lic, "device_id": answer["device_id"], "proof": {"X-Installation-Id": pc, "X-Device-Credential": answer["device_credential"]}}


def backup_file(shop="Épicerie d'Ali", made_at="2026-12-29T09:00:00", database=b"locked bytes") -> bytes:
    """The same layout as the program writes."""
    memory = io.BytesIO()
    with zipfile.ZipFile(memory, "w") as archive:
        archive.writestr("shop.db", database)
        archive.writestr("recovery.wrap", b"locked key")
        archive.writestr("info.json", json.dumps({"Format": 1, "ShopName": shop, "MadeAt": made_at, "SchemaVersion": 12, "DatabaseHash": "x"}))
    return memory.getvalue()


def upload(client, proof: dict, content: bytes, sha: str | None = None):
    """Sends a backup like the program."""
    return client.post(f"{API}/backups", content=content, headers={**proof, "X-Backup-Sha256": sha or hashlib.sha256(content).hexdigest()})
