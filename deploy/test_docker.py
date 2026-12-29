"""Runs the production server in Docker on this PC, uses it like a shop and like the admin panel, and removes it again.

    cloud/api/.venv/Scripts/python deploy/test_docker.py [--keep]

It has its own project name, ports, volumes and throwaway secrets, so it never touches another installation. --keep leaves it running.
"""
import base64
import gzip
import hashlib
import io
import json
import re
import ssl
import struct
import subprocess
import sys
import tempfile
import time
import uuid
import zipfile
from datetime import datetime, timezone
from pathlib import Path

import httpx
from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey

from make_secrets import api_values, server_values, write

ROOT = Path(__file__).resolve().parent.parent
PROJECT, HTTP, HTTPS = "facturation-test", 18080, 18443
SITE = f"https://localhost:{HTTPS}"
API = "/api/v1"
PASSWORD = "test-password-123"
failures = []


def check(ok, what: str) -> None:
    print(("PASS " if ok else "FAIL ") + what, flush=True)
    if not ok:
        failures.append(what)


class Server:
    """The containers of the test."""

    def __init__(self, folder: Path, site: str = "localhost") -> None:
        self.api_env, server_env = folder / "api.env", folder / "server.env"
        self.secrets = api_values("localhost")
        write(self.api_env, self.secrets)
        write(server_env, {**server_values("localhost"), "SITE_ADDRESS": site, "HTTP_PORT": HTTP, "HTTPS_PORT": HTTPS, "API_ENV_FILE": self.api_env.as_posix()})
        self._base = ["docker", "compose", "-p", PROJECT, "--env-file", str(server_env), "-f", str(ROOT / "docker-compose.yml"),
                      "-f", str(ROOT / "deploy/docker-compose.production.yml")]

    def compose(self, *args: str, binary: bool = False, may_fail: bool = False):
        done = subprocess.run([*self._base, *args], cwd=ROOT, capture_output=True, stdin=subprocess.DEVNULL)
        if done.returncode and not may_fail:
            raise RuntimeError(" ".join(args) + "\n" + done.stderr.decode("utf-8", "replace")[-3000:])
        return done.stdout if binary else (done.stdout + (done.stderr if may_fail else b"")).decode("utf-8", "replace").strip()

    def sh(self, service: str, command: str, binary: bool = False):
        return self.compose("exec", "-T", service, "sh", "-c", command, binary=binary)

    def sql(self, statement: str, database: str = "facturation") -> str:
        return self.sh("db", f'psql -U facturation -d {database} -tAc "{statement}"')


def wait_until(action, seconds: int = 60):
    """Repeats until the action gives something true."""
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        try:
            if result := action():
                return result
        except (httpx.HTTPError, RuntimeError):
            pass
        time.sleep(1)
    return None


def test_door(server: Server, web: httpx.Client) -> None:
    check(web.get("/health").json() == {"status": "ok"}, "HTTPS answers and its certificate is valid")
    check("max-age" in web.get("/").headers.get("strict-transport-security", ""), "browsers are told to stay on HTTPS")
    check("<div id=\"root\">" in web.get("/").text, "the admin panel is served")
    plain = httpx.get(f"http://localhost:{HTTP}/health", trust_env=False)
    check(plain.status_code in (301, 308) and plain.headers["location"].startswith("https://"), "plain HTTP only leads to HTTPS")
    ports = {c["Service"] for line in server.compose("ps", "--format", "json").splitlines() for c in [json.loads(line)]
             if any(p.get("PublishedPort") for p in c.get("Publishers") or [])}
    check(ports == {"caddy"}, f"only the HTTPS door can be reached from outside {sorted(ports)}")


def test_containers(server: Server) -> None:
    users = {s: server.sh(s, "id -u") for s in ("api", "worker", "beat")}
    check(all(u != "0" for u in users.values()), f"the programs run without administrator rights {users}")
    check(server.sh("api", "ls -a /srv").split().count(".env") == 0, "no secrets file inside the image")
    unsafe = server.compose("run", "--rm", "--no-deps", "-T", "-e", "SECRET_KEY=dev-only-change-me-dev-only-change-me", "api", "python", "-c", "import app.main", may_fail=True)
    check("SECRET_KEY must be" in unsafe, "the server refuses to start with a development secret")
    check("pong" in server.sh("worker", "celery -A app.core.celery_app.celery_app inspect ping --timeout 10"), "the background worker answers")


def first_admin(server: Server, web: httpx.Client) -> None:
    body = {"email": "test@example.com", "password": PASSWORD, "name": "Test"}
    check(web.post(f"{API}/auth/admin/bootstrap", json=body).status_code == 401, "a stranger cannot create the first admin")
    made = web.post(f"{API}/auth/admin/bootstrap", json=body, headers={"X-Bootstrap-Token": server.secrets["ADMIN_BOOTSTRAP_TOKEN"]})
    check(made.status_code == 201, "the owner creates the first admin")
    check(web.get(f"{API}/admin/licenses").status_code == 401, "the admin side needs a sign-in")
    login = web.post(f"{API}/auth/admin/login", json={"email": body["email"], "password": PASSWORD})
    web.headers["Authorization"] = "Bearer " + login.json()["access_token"]
    check(web.get(f"{API}/auth/admin/me").status_code == 200, "the admin signs in")


def is_signed(public_key: str, statement: bytes, signature: str) -> bool:
    try:
        Ed25519PublicKey.from_public_bytes(base64.b64decode(public_key)).verify(base64.b64decode(signature), statement)
        return True
    except InvalidSignature:
        return False


def activate(web: httpx.Client, key: str, installation: str) -> httpx.Response:
    return web.post(f"{API}/licenses/activate", json={"activation_key": key, "installation_id": installation, "public_identity": "test-pc", "pc_name": "COMPTOIR"})


def test_licence(web: httpx.Client) -> dict:
    customer = web.post(f"{API}/admin/customers", json={"business_name": "Epicerie Test"}).json()
    plan = web.post(f"{API}/admin/plans", json={"name": "Test 1 PC", "seats": 1, "price_centimes": 1_200_000}).json()
    licence = web.post(f"{API}/admin/licenses", json={"customer_id": customer["customer_id"], "plan_id": plan["plan_id"],
                                                             "payment": {"amount_centimes": 500_000}}).json()
    shop, key = "inst-" + uuid.uuid4().hex, licence["activation_key"]
    check(activate(web, key[:-3] + "xyz", shop).status_code == 403, "a wrong activation key is refused")
    given = activate(web, key.lower().replace("-", " "), shop).json()  # as a hurried person types it
    entitlement = given["entitlement"]
    statement = entitlement["statement"].encode()
    check(is_signed(given["public_key"], statement, entitlement["signature"]), "a shop PC activates and can check its licence offline")
    check(not is_signed(given["public_key"], statement.replace(b'"seats":1', b'"seats":9'), entitlement["signature"]), "an edited licence is noticed")
    second = activate(web, key, "inst-" + uuid.uuid4().hex)
    check(second.json()["detail"]["code"] == "seat_limit_reached", "a second PC is refused with one seat")
    device = {"X-Installation-Id": shop, "X-Device-Credential": given["device_credential"]}
    check(web.post(f"{API}/licenses/validate", headers=device).status_code == 200, "the shop PC renews its licence")
    where = f"{API}/admin/licenses/{licence['license_id']}"
    web.patch(where, json={"status": "suspended"})
    check(web.post(f"{API}/licenses/validate", headers=device).json()["detail"]["code"] == "license_suspended", "a suspended licence is refused")
    web.patch(where, json={"status": "active"})
    check(SITE in licence["message"] and key in licence["message"], "the message for the customer holds the key and the right address")
    paid = web.get(f"{API}/admin/payments").json()
    check(paid["sum_centimes"] == 500_000 and paid["items"][0]["receipt_number"].endswith("-0001"), "the first payment has receipt number 1")
    check(web.get(f"{API}/admin/licenses", params={"state": "unpaid", "q": "epicerie"}).json()["total"] == 1, "the licence that is not fully paid is found")
    check(web.get(f"{API}/admin/devices").json()["items"][0]["pc_name"] == "COMPTOIR", "the PC shows its Windows name")
    return {"device": device, "public_key": given["public_key"]}


def test_backup(server: Server, web: httpx.Client, device: dict) -> None:
    memory = io.BytesIO()
    with zipfile.ZipFile(memory, "w") as archive:
        archive.writestr("shop.db", b"locked" * 1_000_000)
        archive.writestr("recovery.wrap", b"locked key")
        archive.writestr("info.json", json.dumps({"Format": 1, "ShopName": "Epicerie Test", "MadeAt": "2026-12-29T09:00:00", "SchemaVersion": 1, "DatabaseHash": "x"}))
    content, shop = memory.getvalue(), {**device, "Authorization": ""}

    def send(headers: dict) -> httpx.Response:
        return web.post(f"{API}/backups", content=content, headers={**headers, "X-Backup-Sha256": hashlib.sha256(content).hexdigest()})
    check(send({**shop, "X-Device-Credential": "somebody-else"}).status_code == 403, "a stranger cannot leave a backup")
    check(send(shop).json()["known"] is False and send(shop).json()["known"] is True, f"the shop PC sends its backup ({len(content) // 1_000_000} MB), kept once")
    backup = web.get(f"{API}/admin/backups").json()["items"][0]
    link = web.post(f"{API}/admin/backups/{backup['backup_id']}/restore-link").json()
    check(link["address"].startswith(SITE) and web.get(link["address"], headers={"Authorization": ""}).content == content, "the shop downloads it through the secret address, byte for byte")
    web.post(f"{API}/admin/restores/{link['link_id']}/cancel")
    check(web.get(link["address"]).status_code == 404, "a stopped address gives nothing")
    server.sh("api", "python -c 'from datetime import datetime, timezone; from app.jobs.server_copy import copy_everything; copy_everything(datetime.now(timezone.utc))'")
    check(server.sh("api", "cat /copies/shops/*/*.fcsauv | wc -c").strip() == str(len(content)), "the second copy on this server holds it too")
    retention = server.sh("worker", "python -c 'from app.workers.backups import verify, retention; print(verify(), retention())'")
    check(server.sh("api", "ls /backups/*/*.fcsauv | wc -l").strip() == "1", f"the background check reads it and keeps it ({retention})")


def test_errors(web: httpx.Client) -> None:
    fingerprint = uuid.uuid4().hex
    report = {"fingerprint": fingerprint, "kind": "backup", "message": "Test problem", "context": {"password": "very-secret-1"},
              "app_version": "1.0.0", "installation_id": "inst-test-0001", "occurred_at": datetime.now(timezone.utc).isoformat()}
    check(web.post(f"{API}/telemetry/errors", json=report, headers={"Authorization": ""}).status_code == 202, "a shop PC sends an error report")
    seen = web.get(f"{API}/admin/errors/{fingerprint}")
    check(seen.status_code == 200 and "Test problem" in seen.text, "the report is in the admin panel")
    check("very-secret-1" not in seen.text, "a password inside a report was blanked")


def make_installer(version: str) -> bytes:
    """A 3 MB file with the parts of an installer that the server looks at."""
    major, minor, patch = (int(part) for part in version.split("."))
    block = struct.pack("<4I", 0xFEEF04BD, 0x10000, major << 16 | minor, patch << 16)
    return b"MZ" + block + "Facturation & Caisse".encode("utf-16-le") + b"test installer" * 250_000


def test_update(web: httpx.Client, device: dict) -> None:
    where, installer = f"{API}/admin/releases", make_installer("9.9.9")
    web.post(where, json={"version": "9.9.9", "notes": "test"})
    sent = web.post(f"{where}/9.9.9/files", files={"file": ("setup-9.9.9.exe", installer)})
    check(sent.status_code == 200, f"an installer is uploaded ({len(installer) // 1_000_000} MB)")
    web.post(f"{where}/9.9.9/publish")
    offer = web.get(f"{API}/updates/check", params={"version": "1.0.0"}, headers=device).json()
    key = web.get(f"{API}/updates/public-key").json()["public_key"]
    check(is_signed(key, offer["manifest"].encode(), offer["signature"]), "the shop PC is offered the update, with a valid signature")
    download = f"{API}/updates/download/9.9.9/setup-9.9.9.exe"
    check(web.get(download, headers=device).content == installer, "the shop PC downloads the installer, byte for byte")
    check(web.get(download, headers={**device, "X-Device-Credential": "somebody-else"}).status_code == 403, "nobody else can download it")
    check(web.get(f"{API}/updates/check", params={"version": "9.9.9"}, headers=device).json()["update"] is None, "an up-to-date PC is offered nothing")


def test_sizes(web: httpx.Client) -> None:
    big = b"x" * 3_000_000
    check(web.post(f"{API}/telemetry/errors", content=big, headers={"Authorization": ""}).status_code == 413, "3 MB sent to an ordinary address is refused at the door")
    check(web.post(f"{API}/admin/releases/9.9.9/files", content=big, headers={"Authorization": ""}).status_code == 401, "the address of the installers takes big files, with a sign-in only")


def test_visitor_addresses(server: Server, web: httpx.Client) -> None:
    """Another container plays a second visitor: it must have its own limit, whatever address it claims."""
    script = ("for i in $(seq 1 25); do wget -q -O /dev/null --header 'X-Forwarded-For: 203.0.113.'$i --no-check-certificate "
              "--header 'Host: localhost' --post-data '' https://localhost/api/v1/licenses/validate 2>&1 | grep -o 'HTTP/1.1 [0-9]*'; done | sort | uniq -c")
    answers = server.compose("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "--name", f"{PROJECT}-visitor", "caddy", "-c",
                             "DOOR=$(getent hosts caddy | cut -d' ' -f1); grep -v localhost /etc/hosts > /tmp/h; echo $DOOR localhost >> /tmp/h; cat /tmp/h > /etc/hosts; " + script, may_fail=True)
    counts = {code: int(times) for times, code in re.findall(r"(\d+) HTTP/1\.1 (\d{3})", answers)}
    check(counts == {"422": 20, "429": 5}, f"a visitor who tries too often is stopped, even with invented addresses {counts}")
    check(web.get(f"{API}/licenses/validate").status_code != 429 and web.post(f"{API}/licenses/validate").status_code == 422, "the other shops are not stopped with it")


def test_restart(server: Server, web: httpx.Client, shop: dict) -> None:
    server.compose("restart", "db", "redis", "api", "caddy")
    check(wait_until(lambda: web.get("/health").status_code == 200), "the server comes back after a restart")
    again = web.post(f"{API}/licenses/validate", headers=shop["device"])
    check(again.status_code == 200, "the shop PC is still activated after a restart")
    check(web.get(f"{API}/updates/public-key").json()["public_key"] == shop["public_key"], "the signing key is the same after a restart")


def test_dump(server: Server) -> None:
    server.compose("restart", "--timeout", "2", "backup")
    wanted = server.sql("SELECT count(*) FROM licenses")
    name = wait_until(lambda: server.sh("backup", "sleep 2; cat /backups/latest.json; ls -1t /backups/*.sql.gz | head -1").splitlines()[-1], 20)
    dump = gzip.decompress(server.sh("backup", f"cat {name}", binary=True))
    server.sql("CREATE DATABASE restored")
    subprocess.run(["docker", "exec", "-i", server.compose("ps", "-q", "db"), "psql", "-q", "-U", "facturation", "-d", "restored"], input=dump, capture_output=True, check=True)
    check(server.sql("SELECT count(*) FROM licenses", "restored") == wanted == "1", "the daily copy of the server database can be restored")


def main(keep: bool) -> int:
    with tempfile.TemporaryDirectory() as folder:
        server = Server(Path(folder))
        try:
            started = time.monotonic()
            server.compose("up", "-d", "--build")
            print(f"server built and started in {time.monotonic() - started:.0f} s", flush=True)
            started = time.monotonic()
            authority = wait_until(lambda: server.sh("caddy", "cat /data/caddy/pki/authorities/local/root.crt"))
            trust = ssl.create_default_context(cadata=authority)  # only this test trusts it; Windows is not changed
            with httpx.Client(base_url=SITE, verify=trust, timeout=30, trust_env=False) as web:
                check(wait_until(lambda: web.get("/health").status_code == 200), "the server is up")
                test_door(server, web)
                test_containers(server)
                first_admin(server, web)
                shop = test_licence(web)
                test_backup(server, web, shop["device"])
                test_errors(web)
                test_update(web, shop["device"])
                test_sizes(web)
                test_visitor_addresses(server, web)
                test_restart(server, web, shop)
                test_dump(server)
            print(f"checks took {time.monotonic() - started:.0f} s")
        except Exception:
            print(server.compose("logs", "--tail", "25", "api", "caddy", may_fail=True)[-4000:])
            raise
        finally:
            if not keep:
                server.compose("down", "--volumes", "--remove-orphans", may_fail=True)
    print("failures:", len(failures), failures)
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main("--keep" in sys.argv))
