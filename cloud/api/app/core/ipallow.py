import ipaddress
from functools import lru_cache

from fastapi import Request
from fastapi.responses import JSONResponse

from app.core.config import settings


@lru_cache(maxsize=8)
def _networks(spec: str) -> tuple:
    return tuple(ipaddress.ip_network(p.strip(), strict=False) for p in spec.split(",") if p.strip())


def ip_allowed(ip: str | None, spec: str) -> bool:
    """True when `spec` (comma-separated IPs/CIDRs) is empty or `ip` falls inside it."""
    nets = _networks(spec)
    if not nets:
        return True
    try:
        address = ipaddress.ip_address(ip or "")
    except ValueError:
        return False
    if isinstance(address, ipaddress.IPv6Address) and address.ipv4_mapped:
        address = address.ipv4_mapped
    return any(address in net for net in nets if net.version == address.version)


def is_admin_path(path: str) -> bool:
    p = settings.API_V1_PREFIX
    return path.startswith(f"{p}/admin") or path.startswith(f"{p}/auth/admin")


async def admin_ip_allowlist(request: Request, call_next):
    """Restricts every admin endpoint to ADMIN_ALLOWED_IPS (empty = no restriction)."""
    if settings.ADMIN_ALLOWED_IPS.strip() and is_admin_path(request.url.path):
        ip = request.client.host if request.client else None
        if not ip_allowed(ip, settings.ADMIN_ALLOWED_IPS):
            return JSONResponse({"detail": "network address not allowed for the admin panel"}, status_code=403)
    return await call_next(request)
