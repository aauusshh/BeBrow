"""Where BeBrow keeps its files, and safe ways to write them."""

from __future__ import annotations

import json
import os
import sys
import tempfile
import time
from pathlib import Path
from typing import Any


def default_data_dir() -> Path:
    """The per-user folder for the current system. Nothing is stored elsewhere."""
    if sys.platform == "win32":
        base = Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData" / "Local")
        return base / "Bebrow"
    if sys.platform == "darwin":
        return Path.home() / "Library" / "Application Support" / "Bebrow"
    base = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local" / "share")
    return base / "bebrow"


def resource(*parts: str) -> Path:
    """A file that ships inside the package (also works in a PyInstaller build)."""
    return Path(__file__).resolve().parent.joinpath(*parts)


def write_atomic(path: Path, data: bytes) -> None:
    """Write so that a crash or power cut leaves the old file or the new one, never half."""
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, tmp = tempfile.mkstemp(prefix=path.name + ".", suffix=".tmp", dir=path.parent)
    try:
        with os.fdopen(fd, "wb") as f:
            f.write(data)
            f.flush()
            os.fsync(f.fileno())
        for wait in (0.02, 0.05, 0.1, 0.2, 0):
            try:
                os.replace(tmp, path)
                break
            except PermissionError:  # on Windows, a virus scanner may hold the old file for a moment
                if not wait:
                    raise
                time.sleep(wait)
    except BaseException:
        try:
            os.unlink(tmp)
        except OSError:
            pass
        raise


def write_json(path: Path, value: Any) -> None:
    write_atomic(path, json.dumps(value, ensure_ascii=False, separators=(",", ":")).encode("utf-8"))


def read_json(path: Path) -> Any | None:
    """The parsed file, or None when it is missing or damaged."""
    try:
        return json.loads(path.read_text("utf-8"))
    except (OSError, ValueError):
        return None
