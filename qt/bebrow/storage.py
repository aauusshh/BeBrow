"""History, bookmarks and the download list, in one local SQLite file."""

from __future__ import annotations

import sqlite3
import time
from collections.abc import Callable, Iterable
from dataclasses import dataclass
from pathlib import Path
from typing import Any
from urllib.parse import urlsplit


@dataclass(frozen=True)
class Entry:
    url: str
    title: str
    when: float
    visits: int = 1
    folder: str = ""


TABLES = """
PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA cache_size=-512;
CREATE TABLE IF NOT EXISTS history(
  url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', visits INTEGER NOT NULL, last REAL NOT NULL);
CREATE INDEX IF NOT EXISTS history_last ON history(last DESC);
CREATE TABLE IF NOT EXISTS bookmarks(
  url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', added REAL NOT NULL,
  folder TEXT NOT NULL DEFAULT '');
CREATE TABLE IF NOT EXISTS downloads(
  id INTEGER PRIMARY KEY, url TEXT NOT NULL, path TEXT NOT NULL, size INTEGER NOT NULL,
  state TEXT NOT NULL, added REAL NOT NULL);
CREATE TABLE IF NOT EXISTS icons(host TEXT PRIMARY KEY, picture TEXT NOT NULL, added REAL NOT NULL);
"""


def host_of(url: str) -> str:
    try:
        return urlsplit(url).hostname or ""
    except ValueError:
        return ""


# A picture says that somebody was on a site. Without history or a bookmark of that site, it goes too.
LOST_ICONS = (
    "DELETE FROM icons WHERE host NOT IN (SELECT host_of(url) FROM history UNION SELECT host_of(url) FROM bookmarks)"
)


def _damaged(e: sqlite3.Error) -> bool:
    """The file itself is broken. A full disk or a file that another program holds is not a reason to set it aside."""
    return any(sign in str(e) for sign in ("malformed", "not a database"))


class Library:
    closed = False
    _last: int | None = None
    only_in_memory = False  # the file could not be opened, for example on a full disk

    def __init__(self, path: Path | None = None, failed: Callable[[Exception], None] | None = None) -> None:
        """`failed` hears of changes that could not be written. Without it, such an error is raised."""
        self._failed = failed
        try:
            self._db = self._find(path)
        except (sqlite3.Error, OSError) as e:
            if not failed:
                raise
            self._db = self._open(None)
            self.only_in_memory = True
            failed(e)

    def _find(self, path: Path | None) -> sqlite3.Connection:
        if path:
            path.parent.mkdir(parents=True, exist_ok=True)
        try:
            return self._open(path)
        except sqlite3.DatabaseError as e:
            if path is None or not _damaged(e):
                raise
            # A damaged file must not stop the browser. Keep it aside and start a new one.
            path.replace(path.with_suffix(".damaged"))
            return self._open(path)

    def _write(self, *steps: tuple[str, tuple[Any, ...]] | str) -> bool:
        if self.closed:  # a page can still report while BeBrow is quitting
            return False
        try:
            for step in steps:
                sql, args = (step, ()) if isinstance(step, str) else step
                self._last = self._db.execute(sql, args).lastrowid
        except sqlite3.Error as e:
            if not self._failed:
                raise
            self._failed(e)
            return False
        return True

    def _together(self, steps: list[tuple[str, tuple[Any, ...]] | str]) -> bool:
        """All of them or none."""
        done = self._write("BEGIN", *steps, "COMMIT")
        if self._db.in_transaction:
            self._db.execute("ROLLBACK")
        return done

    @staticmethod
    def _open(path: Path | None) -> sqlite3.Connection:
        db = sqlite3.connect(str(path) if path else ":memory:", isolation_level=None)
        try:
            db.create_function("host_of", 1, host_of)
            db.executescript(TABLES)
            # Files from before 0.2 have no folder column.
            if not any(row[1] == "folder" for row in db.execute("PRAGMA table_info(bookmarks)")):
                db.execute("ALTER TABLE bookmarks ADD COLUMN folder TEXT NOT NULL DEFAULT ''")
        except BaseException:
            db.close()  # Windows cannot move a file that is still open
            raise
        return db

    def close(self) -> None:
        self.closed = True
        self._db.close()

    # -- history --------------------------------------------------------------

    def add_visit(self, url: str, title: str = "", when: float | None = None) -> None:
        sql = (
            "INSERT INTO history VALUES(?,?,1,?) ON CONFLICT(url) DO UPDATE SET "
            "visits=visits+1, last=excluded.last, title=CASE WHEN excluded.title!='' THEN excluded.title ELSE title END"
        )
        self._write((sql, (url, title, when or time.time())))

    def set_title(self, url: str, title: str) -> None:
        if title:
            self._write(("UPDATE history SET title=? WHERE url=? AND title!=?", (title, url, title)))

    def history(self, search: str = "", limit: int = 200) -> list[Entry]:
        sql = "SELECT url,title,last,visits FROM history"
        where, args = self._match(search)
        rows = self._db.execute(f"{sql}{where} ORDER BY last DESC LIMIT ?", (*args, limit))
        return [Entry(*r) for r in rows]

    def delete_visit(self, url: str) -> None:
        self._write(
            "PRAGMA secure_delete=ON",
            ("DELETE FROM history WHERE url=?", (url,)),
            LOST_ICONS,
            "PRAGMA wal_checkpoint(TRUNCATE)",  # or the address stays readable in the journal
        )

    def clear_history(self, since: float = 0) -> bool:
        """False when the history on the disk is still there."""
        return not self.only_in_memory and self._write(
            "PRAGMA secure_delete=ON",
            ("DELETE FROM history WHERE last>=?", (since,)),
            LOST_ICONS,
            "PRAGMA wal_checkpoint(TRUNCATE)",
            "VACUUM",  # so deleted addresses do not linger in the file
        )

    @staticmethod
    def _match(search: str, also: str = "''") -> tuple[str, tuple[str, ...]]:
        words = [w for w in search.split() if w][:6]
        if not words:
            return "", ()
        clause = " AND ".join(f"(url||' '||title||' '||{also}) LIKE ? ESCAPE '\\'" for _ in words)
        args: list[str] = []
        for w in words:
            w = w.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_")
            args.append(f"%{w}%")
        return f" WHERE {clause}", tuple(args)

    def suggest(self, text: str, limit: int = 6) -> list[Entry]:
        """Pages for the address bar: often and recently visited first."""
        where, args = self._match(text)
        if not where:
            return []
        rows = self._db.execute(
            f"SELECT url,title,last,visits FROM history{where} "
            "ORDER BY visits * 1.0 / (1 + (? - last) / 604800.0) DESC LIMIT ?",
            (*args, time.time(), limit),
        )
        return [Entry(*r) for r in rows]

    def site_starting(self, typed: str) -> tuple[str, str] | None:
        """The site whose name begins with what was typed: the one visited most, or a bookmarked one, and its address."""
        typed = typed.lower()
        if not typed or not all(ch.isalnum() or ch in ".-" for ch in typed):
            return None
        weights: dict[str, float] = {}
        secure: dict[str, bool] = {}
        now = time.time()
        for sql in (
            "SELECT url,title,last,visits FROM history WHERE url LIKE ? OR url LIKE ? ORDER BY last DESC LIMIT 400",
            "SELECT url,title,added,-1 FROM bookmarks WHERE url LIKE ? OR url LIKE ? LIMIT 100",
        ):
            for url, _title, when, visits in self._db.execute(sql, (f"%://{typed}%", f"%://www.{typed}%")):
                parts = urlsplit(url)
                host = parts.netloc.rpartition("@")[2].lower()
                name = host if typed.startswith("www.") else host.removeprefix("www.")
                if parts.scheme not in ("http", "https") or not name.startswith(typed):
                    continue
                weights[host] = weights.get(host, 0) + (1 if visits < 0 else visits / (1 + (now - when) / 604800))
                secure[host] = secure.get(host, False) or parts.scheme == "https"
        if not weights:
            return None
        best = max(weights, key=lambda h: weights[h])
        shown = best if typed.startswith("www.") else best.removeprefix("www.")
        return shown, f"{'https' if secure[best] else 'http'}://{best}/"

    def top_sites(self, limit: int = 8) -> list[Entry]:
        rows = self._db.execute(
            "SELECT url,title,last,visits FROM history WHERE visits>=2 ORDER BY visits DESC, last DESC LIMIT 60"
        )
        seen: set[str] = set()
        out: list[Entry] = []
        for r in rows:
            host = r[0].split("/")[2] if "//" in r[0] else r[0]
            if host not in seen:
                seen.add(host)
                out.append(Entry(*r))
                if len(out) == limit:
                    break
        return out

    # -- bookmarks ------------------------------------------------------------

    def is_bookmarked(self, url: str) -> bool:
        return self._db.execute("SELECT 1 FROM bookmarks WHERE url=?", (url,)).fetchone() is not None

    def add_bookmark(self, url: str, title: str, folder: str = "") -> bool:
        return self._write(("INSERT OR REPLACE INTO bookmarks VALUES(?,?,?,?)", (url, title, time.time(), folder)))

    def bookmark(self, url: str) -> Entry | None:
        row = self._db.execute("SELECT url,title,added,1,folder FROM bookmarks WHERE url=?", (url,)).fetchone()
        return Entry(*row) if row else None

    def bookmarks_in_order(self) -> list[Entry]:
        """In the order in which they came, for the bar. Folders stand where their first bookmark does."""
        return [Entry(*r) for r in self._db.execute("SELECT url,title,added,1,folder FROM bookmarks ORDER BY rowid")]

    def edit_bookmark(self, url: str, title: str, folder: str) -> bool:
        """Changes the name and the folder. In a new folder it comes last, so that the folder stays where it is."""
        there = self.bookmarks_in_order()
        was = next((e for e in there if e.url == url), None)
        if not self._write(("UPDATE bookmarks SET title=?, folder=? WHERE url=?", (title, folder, url))):
            return False
        top = folder.split(" / ")[0]
        beside = [i for i, e in enumerate(there) if top and e.url != url and e.folder.split(" / ")[0] == top]
        if not was or was.folder == folder or not beside:
            return True
        order = [e.url for e in there]
        order.insert(beside[-1] + 1, "")
        order.remove(url)
        return self.order_bookmarks([u or url for u in order])

    def folders(self) -> list[str]:
        sql = "SELECT DISTINCT folder FROM bookmarks WHERE folder<>'' ORDER BY folder COLLATE NOCASE"
        return [r[0] for r in self._db.execute(sql)]

    def rename_folder(self, was: str, to: str) -> bool:
        """Folders inside it go with it."""
        inside = [e for e in self.bookmarks_in_order() if e.folder == was or e.folder.startswith(was + " / ")]
        change = "UPDATE bookmarks SET folder=? WHERE url=?"
        return self._together([(change, (to + e.folder[len(was) :], e.url)) for e in inside])

    def order_bookmarks(self, urls: list[str]) -> bool:
        """Puts them in this order. Those that are not named come after the others, in the order they had."""
        there = [e.url for e in self.bookmarks_in_order()]
        every = list(dict.fromkeys([u for u in urls if u in set(there)] + there))
        changes = [("UPDATE bookmarks SET rowid=? WHERE url=?", (-i - 1, u)) for i, u in enumerate(every)]
        return self._together([*changes, "UPDATE bookmarks SET rowid=-rowid"])

    def import_bookmarks(self, entries: Iterable[Entry]) -> int:
        """Add what is not there yet, all or nothing. Returns how many were new."""
        return self._add("bookmarks", ((e.url, e.title, e.when, e.folder) for e in entries))

    def import_history(self, entries: Iterable[Entry]) -> int:
        return self._add("history", ((e.url, e.title, e.visits, e.when) for e in entries))

    def _add(self, table: str, rows: Iterable[tuple[Any, ...]]) -> int:
        before = self._db.total_changes
        self._db.execute("BEGIN")
        try:
            self._db.executemany(f"INSERT OR IGNORE INTO {table} VALUES(?,?,?,?)", rows)
        except BaseException:
            self._db.execute("ROLLBACK")
            raise
        self._db.execute("COMMIT")
        return self._db.total_changes - before

    def remove_bookmark(self, url: str) -> bool:
        return self._write(("DELETE FROM bookmarks WHERE url=?", (url,)))

    def bookmarks(self, search: str = "") -> list[Entry]:
        """Loose ones first, newest on top, then folder by folder."""
        where, args = self._match(search, "folder")
        rows = self._db.execute(
            f"SELECT url,title,added,1,folder FROM bookmarks{where} ORDER BY folder COLLATE NOCASE, added DESC", args
        )
        return [Entry(*r) for r in rows]

    # -- the small pictures of sites ------------------------------------------

    def keep_icon(self, host: str, picture: str) -> bool:
        return self._write(
            ("INSERT OR REPLACE INTO icons VALUES(?,?,?)", (host, picture, time.time())),
            "DELETE FROM icons WHERE host NOT IN (SELECT host FROM icons ORDER BY added DESC LIMIT 1500)",
        )

    def icon(self, host: str) -> str:
        """Asked for while a window is being drawn, so it never fails."""
        if self.closed:
            return ""
        try:
            row = self._db.execute("SELECT picture FROM icons WHERE host=?", (host,)).fetchone()
        except sqlite3.Error:
            return ""
        return row[0] if row else ""

    # -- downloads ------------------------------------------------------------

    def add_download(self, url: str, path: str, size: int, state: str) -> int:
        sql = "INSERT INTO downloads(url,path,size,state,added) VALUES(?,?,?,?,?)"
        return int(self._last or 0) if self._write((sql, (url, path, size, state, time.time()))) else 0

    def update_download(self, row: int, size: int, state: str) -> None:
        self._write(("UPDATE downloads SET size=?, state=? WHERE id=?", (size, state, row)))

    def downloads(self, limit: int = 50) -> list[tuple[int, str, str, int, str, float]]:
        return list(
            self._db.execute("SELECT id,url,path,size,state,added FROM downloads ORDER BY id DESC LIMIT ?", (limit,))
        )

    def remove_download(self, row: int) -> None:
        self._write(("DELETE FROM downloads WHERE id=?", (row,)))

    def clear_downloads(self) -> bool:
        return self._write("DELETE FROM downloads WHERE state!='active'")
