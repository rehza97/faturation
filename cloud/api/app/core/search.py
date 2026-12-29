"""Searching as people type: capitals and the order of the words make no difference, nor do accents in a `search_text` column."""
import unicodedata

from sqlalchemy import ColumnElement, and_, func, or_, true

MOST_WORDS = 8


def plain(text: str) -> str:
    """Small letters without accents."""
    return "".join(c for c in unicodedata.normalize("NFD", text) if not unicodedata.combining(c)).lower()


def matches(typed: str, *columns) -> ColumnElement[bool]:
    """Every typed word is somewhere in the columns, as it was typed or without its accents."""
    def anywhere(word: str) -> ColumnElement[bool]:
        return or_(*(func.lower(column).contains(form, autoescape=True) for column in columns for form in {word.lower(), plain(word)}))
    return and_(true(), *(anywhere(word) for word in typed.split()[:MOST_WORDS]))
