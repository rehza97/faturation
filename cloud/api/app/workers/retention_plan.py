"""Which backups may go. No files and no database here, so every rule can be tested alone."""
from collections.abc import Hashable
from datetime import datetime
from typing import TypeVar

Name = TypeVar("Name", bound=Hashable)


def plan_retention(files: list[tuple[Name, datetime]], keep_daily: int, keep_monthly: int, pinned: set[Name] | None = None) -> set[Name]:
    """What to DELETE from the backups of ONE PC: the newest of each of the last `keep_daily` days stays, then one per month for
    `keep_monthly` months, and always a pinned one (chosen by a restore that is going on, E84)."""
    ordered = sorted(files, key=lambda f: f[1], reverse=True)
    keep: set[Name] = set(pinned or ())
    days: set = set()
    months: set = set()
    for name, moment in ordered:
        day, month = moment.date(), (moment.year, moment.month)
        if day not in days and len(days) < keep_daily:
            days.add(day)
            keep.add(name)
        if month not in months and len(months) < keep_monthly:
            months.add(month)
            keep.add(name)
    return {name for name, _ in ordered if name not in keep}
