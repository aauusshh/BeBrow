"""Keeping open tabs safe.

The open tabs are written to disk a moment after anything changes, always as a
complete new file that replaces the old one.  Older copies are kept, because the
complaint people have is not that restore is missing but that it failed once and
the only copy was already overwritten.
"""

from __future__ import annotations

import os
import time
from pathlib import Path
from typing import Any

from bebrow.paths import read_json, write_json

VERSION = 1
BACKUPS = 6


def valid(data: Any) -> bool:
    return (
        isinstance(data, dict)
        and data.get("version") == VERSION
        and isinstance(data.get("windows"), list)
        and all(isinstance(w, dict) and isinstance(w.get("tabs"), list) for w in data["windows"])
    )


def tab_count(data: dict[str, Any] | None) -> int:
    return sum(len(w["tabs"]) for w in data["windows"]) if data and valid(data) else 0


class SessionStore:
    def __init__(self, folder: Path) -> None:
        self.folder = folder
        self.current = folder / "session.json"
        self._marker = folder / "running"
        self._last: dict[str, Any] | None = None
        folder.mkdir(parents=True, exist_ok=True)

    def begin(self) -> bool:
        """Call once at start. True when the last run did not shut down properly."""
        crashed = self._marker.exists()
        try:
            self._marker.write_text(str(os.getpid()), "utf-8")
            self._rotate()
        except OSError:  # a full disk must not stop the start
            pass
        return crashed

    def end(self) -> None:
        """Call after the last save of a normal exit."""
        self._marker.unlink(missing_ok=True)

    def _rotate(self) -> None:
        """Keep the previous session as a dated copy before this run writes over it."""
        data = read_json(self.current)
        if not valid(data) or not tab_count(data):
            return
        copies = self.backups()
        if copies and read_json(copies[0]) == data:
            return
        stamp = time.strftime("%Y%m%d-%H%M%S", time.localtime(self.current.stat().st_mtime))
        write_json(self.folder / f"backup-{stamp}.json", data)
        for old in self.backups()[BACKUPS:]:
            old.unlink(missing_ok=True)

    def backups(self) -> list[Path]:
        """Newest first."""
        return sorted(self.folder.glob("backup-*.json"), key=lambda p: p.name, reverse=True)

    def save(self, data: dict[str, Any]) -> None:
        data = {"version": VERSION, **data}
        if data != self._last:
            write_json(self.current, data)
            self._last = data

    def load(self) -> dict[str, Any] | None:
        """The last session, or the newest copy that can still be read."""
        for path in (self.current, *self.backups()):
            data = read_json(path)
            if valid(data):
                return data
        return None

    def forget(self) -> None:
        """For 'clear browsing data': the copies hold addresses too."""
        for path in (*self.backups(), self.current):
            path.unlink(missing_ok=True)
        self._last = None
