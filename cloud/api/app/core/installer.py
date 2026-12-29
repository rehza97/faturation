"""Checks that a file sent as a new version is really the installer of that version.

Windows keeps the name and number of a program in a small block inside the file ("version information"). The installer is made with the name of the
program and the number of the build, so both can be read here without running anything. The shops' PCs trust whatever is published: a wrong file
must be stopped before.
"""
import struct
from pathlib import Path

PROGRAM_NAME = "Facturation & Caisse".encode("utf-16-le")
_BLOCK = struct.pack("<I", 0xFEEF04BD)  # how every VS_FIXEDFILEINFO starts
_FIRST_PART = 8 * 1024 * 1024  # the block is in the small program at the start; the packed files come after it


def installer_version(file: Path) -> str | None:
    """The number of an installer of this program, for example "0.1.4"; None when the file is something else."""
    with file.open("rb") as source:
        start = source.read(_FIRST_PART)
    at = start.find(_BLOCK)
    if not start.startswith(b"MZ") or at < 0 or len(start) < at + 16 or PROGRAM_NAME not in start:
        return None
    high, low = struct.unpack_from("<2I", start, at + 8)
    return f"{high >> 16}.{high & 0xFFFF}.{low >> 16}"
