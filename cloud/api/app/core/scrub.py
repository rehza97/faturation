"""Redaction of SECRETS from telemetry (ADR 0006, policy 4).

Personal values (customer names, phone numbers, amounts) are deliberately KEPT so a bug can be reproduced; they are
protected instead by role restriction (owner/support only) and 90-day deletion. Secrets must never be stored,
even though the desktop client already removes them: the endpoint is unauthenticated, so it cannot trust the client.
"""
import re

# Words that mark a field name as a secret. A name is split into words first ("apiKey", "pairing_code" -> api, key / pairing, code).
SECRET_WORDS = {
    "password", "passwd", "pwd", "secret", "token", "authorization", "credential", "otp", "pin",
    "pairing", "activation", "recovery", "key", "apikey", "signature",
}
_WORD_SPLIT = re.compile(r"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+")
_TEXT_SECRET = re.compile(
    r"(?i)\b(password|passwd|pwd|secret|token|api[_-]?key|authorization|pin|otp|pairing[_-]?code|activation[_-]?secret|recovery[_-]?key)"
    r"\b(\s*[:=]\s*)(\"[^\"]*\"|'[^']*'|\S+)")
_BEARER = re.compile(r"(?i)\bBearer\s+[A-Za-z0-9._~+/=-]+")
MAX_CONTEXT_VALUE = 500
REDACTED = "[redacted]"


def is_secret_name(name: str) -> bool:
    """True when a field name looks like it holds a secret (over-redacting is the safe direction)."""
    return any(word.lower() in SECRET_WORDS for word in _WORD_SPLIT.findall(name))


def redact_secrets(value: str, max_length: int = 2000) -> str:
    """Removes secrets from free text (`password=abc`, `Bearer xyz`); everything else is kept."""
    value = _BEARER.sub("Bearer " + REDACTED, value)
    value = _TEXT_SECRET.sub(lambda m: f"{m.group(1)}{m.group(2)}{REDACTED}", value)
    return value[:max_length]


def redact_context(context: dict[str, str]) -> dict[str, str]:
    """Context = the values involved in the failing action. Secret-named fields are blanked, long values are cut."""
    clean: dict[str, str] = {}
    for name, raw in context.items():
        name = str(name)[:60]
        clean[name] = REDACTED if is_secret_name(name) else redact_secrets(str(raw), MAX_CONTEXT_VALUE)
    return clean
