import asyncio
from contextlib import asynccontextmanager

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware

from app.api.routes import (admin_accounts, admin_auth, audit, backups, devices, health, licenses, payments, plans, releases, restores, security, shops, sync,
                            system, telemetry)
from app.core.config import settings
from app.core.database import async_session_factory
from app.core.error_tracking import report_server_error
from app.core.ipallow import admin_ip_allowlist
from app.core.production_check import require_safe
from app.core.scheduler import scheduler_loop


@asynccontextmanager
async def lifespan(_: FastAPI):
    import app.jobs  # noqa: F401  registers the scheduled jobs

    task = asyncio.create_task(scheduler_loop(async_session_factory)) if settings.SCHEDULER_ENABLED else None
    try:
        yield
    finally:
        if task is not None:
            task.cancel()


require_safe(settings)
app = FastAPI(title=settings.PROJECT_NAME, lifespan=lifespan)
app.add_exception_handler(Exception, report_server_error)
app.middleware("http")(admin_ip_allowlist)
app.add_middleware(
    CORSMiddleware,
    allow_origins=settings.CORS_ORIGINS,
    allow_methods=["GET", "POST", "PATCH", "PUT", "DELETE"],
    allow_headers=["Authorization", "Content-Type", "X-Admin-Key", "X-Installation-Id", "X-Device-Fingerprint"],
)

app.include_router(health.router)
for _r in (admin_auth.router, admin_accounts.router, security.router, audit.router, telemetry.router, telemetry.admin_router,
           releases.router, releases.admin_router, system.router, plans.router,
           licenses.router, licenses.admin_router, devices.router, payments.router, shops.router, sync.router,
           backups.router, backups.admin_router, restores.router, restores.admin_router):
    app.include_router(_r, prefix=settings.API_V1_PREFIX)
