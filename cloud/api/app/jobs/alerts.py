from datetime import timedelta

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.health_stats import version_error_rates
from app.core.notify import notify
from app.core.scheduler import register

SPIKE_WINDOW = timedelta(hours=48)
SPIKE_MIN_DEVICES = 3
SPIKE_ERRORS_PER_DEVICE = 2.0


async def check_error_spikes(session: AsyncSession) -> list[str]:
    alerted = []
    for rate in await version_error_rates(session, SPIKE_WINDOW):
        if rate.devices < SPIKE_MIN_DEVICES or rate.per_device < SPIKE_ERRORS_PER_DEVICE:
            continue
        delivered = await notify(session, "release.spike", f"Beaucoup d'erreurs dans la version {rate.version}",
                                 f"{rate.errors} erreurs en 48 h sur {rate.devices} PC ({rate.per_device:.1f} par PC).\n"
                                 "Réduisez la part des PC qui la reçoivent, ou bloquez-la.", level="critical",
                                 dedupe_key=f"spike:{rate.version}")
        if delivered:
            alerted.append(rate.version)
    return alerted


@register("error-spikes", timedelta(minutes=15))
async def error_spike_job(session: AsyncSession) -> None:
    await check_error_spikes(session)
