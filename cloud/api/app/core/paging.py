"""Lists arrive one page at a time: {"items": [...], "total": n}."""
from dataclasses import dataclass
from typing import Annotated

from fastapi import Depends, Query
from sqlalchemy import Select, func, select

LARGEST_PAGE = 200


@dataclass(frozen=True)
class Page:
    """Which part of a list is asked for, and what was typed in the search box."""
    q: str
    limit: int
    offset: int


def _page(q: Annotated[str, Query(max_length=100)] = "", limit: Annotated[int, Query(ge=1, le=LARGEST_PAGE)] = 50,
          offset: Annotated[int, Query(ge=0)] = 0) -> Page:
    return Page(q, limit, offset)


PageDep = Annotated[Page, Depends(_page)]


async def read_page(session, query: Select, page: Page) -> tuple[list, int]:
    """The rows of one page, and how many there are in all. The query must have an order that never ties, or rows would jump between pages."""
    total = (await session.execute(select(func.count()).select_from(query.order_by(None).subquery()))).scalar_one()
    return list((await session.execute(query.limit(page.limit).offset(page.offset))).all()), total
