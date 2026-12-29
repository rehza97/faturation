"""The customer accounts: how they are found and how they are reached."""
import re

from app.core.search import plain
from app.models.licensing import CustomerAccount

_EMAIL = re.compile(r"[^\s,;<>]+@[^\s,;<>]+\.[^\s,;<>]+")


def refresh_search_text(customer: CustomerAccount) -> None:
    """To call after every change of the customer."""
    customer.search_text = plain(" ".join((customer.business_name, customer.city, customer.contact, customer.note)))


def email_in(contact: str) -> str | None:
    """The e-mail address inside the free contact text ("0550 12 34 56, shop@example.com"), or None."""
    found = _EMAIL.search(contact)
    return found.group() if found else None
