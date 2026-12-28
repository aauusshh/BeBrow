"""Handing memory back to the system.

When a tab sleeps, its pictures and page data are freed inside Bebrow's own process too. The C library
on Linux likes to keep such memory for later, so without this the system would see little of it."""

from __future__ import annotations

import ctypes
import sys

M_MMAP_THRESHOLD = -3


def _c_library() -> ctypes.CDLL | None:
    """The C library, if it is the one with these functions (glibc)."""
    if not sys.platform.startswith("linux"):
        return None
    lib = ctypes.CDLL(None)
    return lib if hasattr(lib, "malloc_trim") and hasattr(lib, "mallopt") else None


def prepare() -> None:
    """Large blocks get their own mapping, for good. Those go back to the system the moment they are freed.
    The library starts out this way and then raises the limit to 32 MB as it sees large blocks come and go."""
    if lib := _c_library():
        lib.mallopt(M_MMAP_THRESHOLD, 128 * 1024)


def give_back() -> None:
    """Return what is free but still held. Takes a few milliseconds, so not for every tick."""
    if lib := _c_library():
        lib.malloc_trim(0)
