"""Bookmarks and history of another browser on this computer, brought over when somebody asks.

Bebrow reads copies, changes nothing there, and never opens the files with passwords or cookies.
"""

from __future__ import annotations

import json
import os
import shutil
import sqlite3
import subprocess
import sys
from collections.abc import Callable, Iterator
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from bebrow.storage import Entry

DAYS = 90 * 86400
SINCE_1601 = 11644473600

# Where the browsers built on Chromium keep their people: below Application Support on a Mac, below the home folder on Linux.
MAC = {
    "Google Chrome": ["Google/Chrome"],
    "Microsoft Edge": ["Microsoft Edge"],
    "Brave": ["BraveSoftware/Brave-Browser"],
    "Opera": ["com.operasoftware.Opera"],
    "Vivaldi": ["Vivaldi"],
    "Chromium": ["Chromium"],
}
LINUX = {
    "Google Chrome": [".config/google-chrome", ".var/app/com.google.Chrome/config/google-chrome"],
    "Microsoft Edge": [".config/microsoft-edge", ".var/app/com.microsoft.Edge/config/microsoft-edge"],
    "Brave": [
        ".config/BraveSoftware/Brave-Browser",
        ".var/app/com.brave.Browser/config/BraveSoftware/Brave-Browser",
        "snap/brave/current/.config/BraveSoftware/Brave-Browser",
    ],
    "Opera": [".config/opera", "snap/opera/current/.config/opera"],
    "Vivaldi": [".config/vivaldi"],
    "Chromium": [
        ".config/chromium",
        "snap/chromium/common/chromium",
        ".var/app/org.chromium.Chromium/config/chromium",
    ],
}
FIREFOX = {
    "darwin": ["Library/Application Support/Firefox/Profiles"],
    "linux": [
        ".mozilla/firefox",
        ".config/mozilla/firefox",
        "snap/firefox/common/.mozilla/firefox",
        ".var/app/org.mozilla.firefox/.mozilla/firefox",
    ],
}


@dataclass(frozen=True)
class OtherBrowser:
    name: str
    folder: Path
    firefox: bool = False


def _json(path: Path) -> dict[str, Any]:
    try:
        found = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError, RecursionError):
        return {}
    return found if isinstance(found, dict) else {}


def _folders(of: Path) -> list[Path]:
    try:
        return sorted(p for p in of.iterdir() if p.is_dir())
    except OSError:
        return []


def find(home: Path, system: str = sys.platform) -> list[OtherBrowser]:
    found: list[OtherBrowser] = []
    mac = system == "darwin"
    for name, places in (MAC if mac else LINUX).items():
        for place in places:
            at = home / "Library/Application Support" / place if mac else home / place
            people = [f for f in [at, *_folders(at)] if (f / "Bookmarks").is_file() or (f / "History").is_file()]
            known = _json(at / "Local State").get("profile", {}) if people else {}
            names = known.get("info_cache", {}) if isinstance(known, dict) else {}
            for f in people:
                own = (names.get(f.name) or {}).get("name") or f.name if isinstance(names, dict) else f.name
                found.append(OtherBrowser(name if len(people) == 1 else f"{name}, {own}", f))
    people = [f for place in FIREFOX["darwin" if mac else "linux"] for f in _folders(home / place)]
    people = [f for f in people if (f / "places.sqlite").is_file()]
    for f in people:
        own = f.name.partition(".")[2] or f.name
        found.append(OtherBrowser("Firefox" if len(people) == 1 else f"Firefox, {own}", f, True))
    return found


# How the other browsers are called on Linux, the usual one first.
COMMANDS = {
    "Google Chrome": ("google-chrome-stable", "google-chrome"),
    "Firefox": ("firefox", "firefox-esr"),
    "Chromium": ("chromium", "chromium-browser"),
    "Microsoft Edge": ("microsoft-edge-stable", "microsoft-edge"),
    "Brave": ("brave-browser", "brave"),
    "Opera": ("opera",),
    "Vivaldi": ("vivaldi-stable", "vivaldi"),
}
APPS = ("Safari", "Google Chrome", "Firefox", "Microsoft Edge", "Brave Browser", "Opera", "Vivaldi", "Chromium")


def installed(places: tuple[str, ...] = ("/Applications", "~/Applications")) -> list[tuple[str, list[str]]]:
    """The names of the other browsers here, and what starts each of them. The address goes after it."""
    if sys.platform == "darwin":
        there = [n for n in APPS if any((Path(p).expanduser() / f"{n}.app").exists() for p in places)]
        return [(n, ["/usr/bin/open", "-a", n]) for n in there]
    found = [(name, next((p for c in commands if (p := shutil.which(c))), None)) for name, commands in COMMANDS.items()]
    return [(name, [path]) for name, path in found if path]


def open_in(start: list[str], url: str) -> bool:
    """The address goes along as one argument, whatever is in it. Only web pages."""
    if not _web(url):
        return False
    try:
        subprocess.Popen(
            [*start, url],
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            start_new_session=True,
        )
    except OSError:
        return False
    return True


def _web(url: Any) -> bool:
    """Scripts saved as bookmarks and a browser's own pages stay behind."""
    return isinstance(url, str) and url.lower().startswith(("http://", "https://"))


def read(
    source: OtherBrowser, room: Path, now: float, bookmarks: bool, history: bool
) -> tuple[list[Entry] | None, list[Entry] | None]:
    """The bookmarks and the history, None in place of what could not be read or was not asked for."""
    marks: list[Entry] | None = None
    pages: list[Entry] | None = None
    if source.firefox:

        def both(db: sqlite3.Connection) -> tuple[list[Entry] | None, list[Entry] | None]:
            sql = (
                "SELECT url,title,visit_count,last_visit_date/1000000.0 FROM moz_places "
                "WHERE hidden=0 AND visit_count>0 AND last_visit_date>? ORDER BY last_visit_date DESC LIMIT 20000"
            )
            return (
                _firefox_bookmarks(db, now) if bookmarks else None,
                _pages(db, sql, (now - DAYS) * 1e6) if history else None,
            )

        marks, pages = _copied(source.folder / "places.sqlite", room, both) or (None, None)
    else:
        if bookmarks:
            marks = _chromium_bookmarks(source.folder / "Bookmarks", now)
        if history:
            sql = (
                f"SELECT url,title,visit_count,last_visit_time/1000000.0-{SINCE_1601} FROM urls "
                "WHERE hidden=0 AND visit_count>0 AND last_visit_time>? ORDER BY last_visit_time DESC LIMIT 20000"
            )
            pages = _copied(
                source.folder / "History", room, lambda db: _pages(db, sql, (now - DAYS + SINCE_1601) * 1e6)
            )
    return marks, pages


def _pages(db: sqlite3.Connection, sql: str, since: float) -> list[Entry]:
    return [Entry(u, t or "", when, visits) for u, t, visits, when in db.execute(sql, (int(since),)) if _web(u)]


def _chromium_bookmarks(file: Path, now: float) -> list[Entry] | None:
    if not file.exists():
        return []
    roots = _json(file).get("roots")
    if not isinstance(roots, dict):
        return None

    def under(at: Any, folder: str, depth: int) -> Iterator[Entry]:
        kids = at.get("children") if isinstance(at, dict) else None
        for x in kids if isinstance(kids, list) else ():
            if not isinstance(x, dict):
                continue
            name = str(x.get("name") or "").strip()
            if x.get("type") == "folder":
                if depth < 50:
                    yield from under(x, " / ".join(p for p in (folder, name) if p), depth + 1)
            elif _web(x.get("url")):
                try:
                    when = float(x.get("date_added") or 0) / 1e6 - SINCE_1601
                except (TypeError, ValueError):
                    when = 0
                yield Entry(x["url"], name, when if 0 < when <= now else now, folder=folder)

    # What lies on the bar there comes to the bar here. Everything else gets a folder, or the bar would be full of it.
    names = {"bookmark_bar": "", "synced": "Mobile bookmarks"}
    return [e for name, root in roots.items() for e in under(root, names.get(name, "Other bookmarks"), 0)]


def _firefox_bookmarks(db: sqlite3.Connection, now: float) -> list[Entry]:
    rows = db.execute(
        "SELECT b.id,b.parent,b.title,b.dateAdded/1000000.0,b.type,p.url,b.guid "
        "FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id=b.fk ORDER BY b.parent, b.position"
    ).fetchall()
    folders = {r[0]: (r[1], (r[2] or "").strip(), r[6] or "") for r in rows if r[4] == 2}
    found = []
    for _id, parent, title, when, kind, url, _guid in rows:
        if kind != 1 or not _web(url):
            continue
        path: list[str] = []
        at, tag = parent, False
        for _ in range(50):
            if at not in folders:
                break
            above, name, guid = folders[at]
            if guid.endswith("____"):  # one of Firefox's own folders. A tag is a second bookmark in a hidden one
                tag = guid.startswith("tags")
                own = {"menu": "Bookmarks menu", "mobile": "Mobile bookmarks", "unfiled": "Other bookmarks"}
                if guid.rstrip("_") in own:
                    path.insert(0, own[guid.rstrip("_")])
                break
            if name:
                path.insert(0, name)
            at = above
        if not tag:
            found.append(Entry(url, title or "", when if when and 0 < when <= now else now, folder=" / ".join(path)))
    return found


def _copied(file: Path, room: Path, look: Callable[[sqlite3.Connection], Any]) -> Any:
    """The other browser may be open and writing, so look at a copy. It is gone afterwards."""
    copy = room / "import.db"  # a name that the remover knows
    for _again in range(2):
        try:
            room.mkdir(parents=True, exist_ok=True)
            for extra in ("", "-wal"):
                if (part := file.with_name(file.name + extra)).exists():
                    shutil.copyfile(part, copy.with_name(copy.name + extra))
                    os.chmod(copy.with_name(copy.name + extra), 0o600)
            db = sqlite3.connect(copy)
            try:
                return look(db)
            finally:
                db.close()
        except (sqlite3.Error, OSError):
            continue
        finally:
            for extra in ("", "-wal", "-shm", "-journal"):
                copy.with_name(copy.name + extra).unlink(missing_ok=True)
    return None
