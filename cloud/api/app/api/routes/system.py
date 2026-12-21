from datetime import datetime, timezone
from pathlib import Path

from fastapi import APIRouter, Depends
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.config import settings
from app.core.notify import configured_channels
from app.core.runtime import read_backup_status
from app.core.scheduler import registered_jobs
from app.models.system import JobRun

router = APIRouter(prefix="/admin/system", tags=["admin"], dependencies=[Depends(require_roles("support"))])


@router.get("/health")
async def health(session: SessionDep) -> dict:
    import app.jobs  # noqa: F401
    runs = {r.name: r for r in (await session.execute(select(JobRun))).scalars().all()}
    jobs = [{"name": n, "every_seconds": int(every.total_seconds()), "last_status": runs[n].last_status if n in runs else "never",
             "last_finished_at": runs[n].last_finished_at if n in runs else None, "last_error": runs[n].last_error if n in runs else ""}
            for n, (every, _) in registered_jobs().items()]
    return {"time": datetime.now(timezone.utc), "backups": read_backup_status(Path(settings.DUMPS_DIR)),
            "alert_channels": configured_channels(), "jobs": jobs, "environment": settings.ENVIRONMENT}

