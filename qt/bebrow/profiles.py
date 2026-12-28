"""Several people, or work and home, each with tabs, cookies, history, bookmarks and settings of their own. A profile is a
data folder of its own, used by a Bebrow of its own, so nothing can get from one to the other."""

from __future__ import annotations

import shutil
import subprocess
import sys
from pathlib import Path

from bebrow.paths import default_data_dir, resource

mine = ""  # the profile that runs here. Empty for the first one, which has no name


def folder() -> Path:
    return default_data_dir() / "Profiles"


def data_of(name: str) -> Path:
    return folder() / name


def shown(name: str) -> str:
    return name or "First profile"


def clean(name: str) -> str:
    """A name as it can stand for a folder. Empty when nothing is left of it."""
    kept = "".join(c for c in name.strip()[:40] if c.isprintable() and c not in '/\\:*?"<>|').strip(" .")
    return kept


def every() -> list[str]:
    try:
        return sorted((p.name for p in folder().iterdir() if p.is_dir() and not p.is_symlink()), key=str.lower)
    except OSError:
        return []


def command(*args: str) -> list[str]:
    """How this program is started."""
    return [sys.executable, *([] if getattr(sys, "frozen", False) else ["-m", "bebrow"]), *args]


def start(name: str) -> bool:
    try:
        subprocess.Popen(
            command(*([f"--profile={name}"] if name else [])),
            cwd=resource().parent,
            start_new_session=True,
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
    except OSError:
        return False
    return True


def running(name: str) -> bool:
    from PySide6.QtNetwork import QLocalSocket

    from bebrow.app import server_name

    sock = QLocalSocket()
    sock.connectToServer(server_name(data_of(name)))
    there = sock.waitForConnected(300)
    sock.abort()
    return there


def delete(name: str) -> bool:
    at = data_of(clean(name))
    if not clean(name) or at.is_symlink() or not at.is_dir() or at.parent != folder():
        return False
    shutil.rmtree(at, ignore_errors=True)
    return not at.exists()
