"""Writes the two secret files of a new server. It never replaces a file that exists: a lost LICENSE_SIGNING_KEY makes every sold licence useless.

    python deploy/make_secrets.py <domain> [folder]
"""
import base64
import secrets
import sys
from pathlib import Path


def server_values(site: str) -> dict[str, str]:
    """What Docker Compose needs."""
    return {"SITE_ADDRESS": site, "POSTGRES_PASSWORD": secrets.token_hex(24)}


def api_values(site: str) -> dict[str, str]:
    """What the API needs."""
    return {"ENVIRONMENT": "production", "SECRET_KEY": secrets.token_urlsafe(48), "ADMIN_API_KEY": secrets.token_urlsafe(32),
            "ADMIN_BOOTSTRAP_TOKEN": secrets.token_urlsafe(32), "LICENSE_SIGNING_KEY": base64.b64encode(secrets.token_bytes(32)).decode(),
            "ENCRYPTION_KEY": base64.urlsafe_b64encode(secrets.token_bytes(32)).decode(), "CORS_ORIGINS": f'["https://{site}"]'}


def write(path: Path, values: dict[str, str]) -> None:
    """Writes one file that only its owner can read, and refuses to replace one."""
    with path.open("x", encoding="utf-8", newline="\n") as out:
        out.writelines(f"{name}={value}\n" for name, value in values.items())
    path.chmod(0o600)


def main(site: str, folder: str = "deploy") -> None:
    server, api = Path(folder) / "server.env", Path(folder) / "api.env"
    if server.exists() or api.exists():
        sys.exit(f"{server} or {api} exists already; nothing was changed")
    write(server, {**server_values(site), "API_ENV_FILE": api.resolve().as_posix()})
    write(api, api_values(site))
    print(f"written: {server} and {api}. Keep a copy of both away from the server.")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    main(*sys.argv[1:3])
