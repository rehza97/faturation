import time
from collections import defaultdict, deque

from fastapi import HTTPException, Request, status

from app.core.config import settings


class RateLimiter:
    """In-memory sliding-window limiter used as a FastAPI dependency (per process; put Redis behind it to scale out)."""

    def __init__(self, scope: str, times: int, seconds: int) -> None:
        self.scope, self.times, self.seconds = scope, times, seconds
        self._hits: dict[str, deque[float]] = defaultdict(deque)

    def __call__(self, request: Request) -> None:
        if not settings.RATE_LIMIT_ENABLED:
            return
        client = request.client.host if request.client else "unknown"
        now = time.monotonic()
        window = self._hits[client]
        while window and now - window[0] > self.seconds:
            window.popleft()
        if len(window) >= self.times:
            raise HTTPException(status.HTTP_429_TOO_MANY_REQUESTS, "too many attempts, try later",
                                headers={"Retry-After": str(self.seconds)})
        window.append(now)

    def reset(self) -> None:
        self._hits.clear()


login_limiter = RateLimiter("login", times=10, seconds=60)
telemetry_limiter = RateLimiter("telemetry", times=60, seconds=60)
license_limiter = RateLimiter("license", times=20, seconds=60)   # activation: a guessed secret must stay impractical
sync_limiter = RateLimiter("sync", times=240, seconds=60)
update_limiter = RateLimiter("update", times=60, seconds=60)

backup_limiter = RateLimiter("backup", times=30, seconds=60)      # uploads, and guesses of a restore address

ALL_LIMITERS = [login_limiter, telemetry_limiter, license_limiter, sync_limiter, update_limiter, backup_limiter]
