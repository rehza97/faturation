"""Pure update-policy logic: which release (if any) an installation may receive. No DB/HTTP, fully unit-testable."""
import hashlib
import re
from dataclasses import dataclass
from datetime import datetime, timezone
from typing import Iterable

VERSION_RE = re.compile(r"^(\d{1,4})\.(\d{1,4})\.(\d{1,4})$")


def parse_version(value: str) -> tuple[int, int, int] | None:
    m = VERSION_RE.match(value.strip())
    return (int(m[1]), int(m[2]), int(m[3])) if m else None


def as_utc(value: datetime) -> datetime:
    return value.replace(tzinfo=timezone.utc) if value.tzinfo is None else value.astimezone(timezone.utc)


def rollout_bucket(installation_id: str, version: str) -> int:
    """Stable 0-99 bucket: the same installation always gets the same answer for a release."""
    return int.from_bytes(hashlib.sha256(f"{installation_id}|{version}".encode()).digest()[:4], "big") % 100


@dataclass(frozen=True)
class ReleaseInfo:
    version: str
    status: str
    is_security: bool
    rollout_percent: int
    released_at: datetime | None
    is_mandatory: bool = False
    rpc_version: int = 1


@dataclass(frozen=True)
class Policy:
    entitled_until: datetime | None   # licence expiry; None = entitled to everything
    pinned_version: str | None = None  # highest version this shop may run
    host_rpc_version: int | None = None  # a client may only take a build that speaks the host's RPC (E128)


def is_allowed(release: ReleaseInfo, policy: Policy, current_version: str, installation_id: str) -> bool:
    target, current = parse_version(release.version), parse_version(current_version)
    if target is None or current is None:
        return False
    # Hard safety rules: apply to everyone, security fixes included.
    if release.status != "published":
        return False
    if policy.pinned_version:
        pinned = parse_version(policy.pinned_version)
        if pinned is not None and target > pinned:
            return False
    if policy.host_rpc_version is not None and release.rpc_version != policy.host_rpc_version:
        return False
    if release.rollout_percent < 100 and rollout_bucket(installation_id, release.version) >= release.rollout_percent:
        return False
    # Security/mandatory releases skip the commercial rules only.
    if release.is_security or release.is_mandatory:
        return True
    if policy.entitled_until is not None and release.released_at is not None:
        if as_utc(release.released_at) > as_utc(policy.entitled_until):
            return False
    return True


def choose_release(releases: Iterable[ReleaseInfo], policy: Policy, current_version: str, installation_id: str) -> ReleaseInfo | None:
    """Newest allowed release that is newer than what is installed."""
    current = parse_version(current_version)
    if current is None:
        return None
    best, best_key = None, None
    for r in releases:
        key = parse_version(r.version)
        if key is None or key <= current or not is_allowed(r, policy, current_version, installation_id):
            continue
        if best_key is None or key > best_key:
            best, best_key = r, key
    return best
