"""The same bookmarks on several computers, through a folder that they all see, without an account or a server.

Each computer writes a file of its own into the folder and only reads those of the others, so two of them never write the
same file. For every address the newest change counts, wherever it was made. The version for Windows follows the same rules,
and shared/rules/share.json holds the cases that both must answer the same way.
"""

from __future__ import annotations

import logging
import platform
import re
import secrets
import sqlite3
import threading
import time
from collections.abc import Collection, Iterable
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path
from typing import TYPE_CHECKING, Any, NamedTuple

from PySide6.QtCore import QObject, QTimer, QUrl, Signal

from bebrow import profiles
from bebrow.paths import read_json, write_json
from bebrow.storage import Entry

if TYPE_CHECKING:
    from bebrow.context import Context

log = logging.getLogger(__name__)
MOST_TABS, MOST_SENT = 500, 30
MONTH, HALF_YEAR = 30 * 86400, 183 * 86400


class Mark(NamedTuple):
    """What is known of one bookmark on all computers together. One that was removed stays known for half a year, so that a
    computer which was off meanwhile hears of it."""

    title: str
    folder: str
    added: float
    changed: float
    gone: bool = False


class Sent(NamedTuple):
    key: str
    to: str
    url: str
    title: str
    when: float


Marks = dict[str, Mark]


def is_page(url: Any) -> bool:
    return isinstance(url, str) and len(url) < 8192 and url.lower().startswith(("https://", "http://")) and not re.search(r"[\x00-\x1f\x7f-\x9f]", url)  # fmt: skip


def is_id(text: Any) -> bool:
    return isinstance(text, str) and re.fullmatch("[0-9a-f]{12}", text) is not None


def new_id() -> str:
    return secrets.token_hex(6)


def tidy(text: Any, most: int = 500) -> str:
    return re.sub(r"[\x00-\x1f\x7f-\x9f]", " ", text)[:most].strip() if isinstance(text, str) else ""


def number(value: Any) -> float:
    return float(value) if isinstance(value, (int, float)) and not isinstance(value, bool) else 0.0


def file_name(name: str, ident: str) -> str:
    name = re.sub(r'[<>:"/\\|?*]', "-", tidy(name, 40))
    return f"Bebrow on {name or 'a computer'} ({ident}).json"


@dataclass
class Computer:
    """What one computer tells the others."""

    ident: str = ""
    name: str = ""
    when: float = 0
    marks: Marks = field(default_factory=dict)
    tabs: list[Entry] = field(default_factory=list)
    sent: list[Sent] = field(default_factory=list)

    def to_json(self) -> dict[str, Any]:
        def one(m: Mark) -> dict[str, Any]:
            if m.gone:
                return {"changed": m.changed, "gone": True}
            return {"title": m.title, "folder": m.folder, "added": m.added, "changed": m.changed}

        return {
            "bebrow": 1,
            "id": self.ident,
            "name": self.name,
            "when": self.when,
            "bookmarks": {u: one(m) for u, m in sorted(self.marks.items())},
            "tabs": [{"url": t.url, "title": t.title} for t in self.tabs],
            "sent": [s._asdict() for s in self.sent],
        }

    @staticmethod
    def read(data: Any) -> Computer | None:
        """What another computer wrote. The file lies where others may be able to write too, so anything that is not a web page
        with sensible texts is left out. None when it is no such file."""
        if not isinstance(data, dict) or data.get("bebrow") != 1 or not is_id(data.get("id")):
            return None
        c = Computer(data["id"], tidy(data.get("name"), 60), number(data.get("when")))
        marks, tabs, sent = data.get("bookmarks"), data.get("tabs"), data.get("sent")
        for url, m in marks.items() if isinstance(marks, dict) else ():
            changed = number(m.get("changed")) if isinstance(m, dict) else 0
            if not is_page(url) or not 0 < changed < 1e11:
                continue
            added = number(m.get("added"))
            c.marks[url] = Mark("", "", 0, changed, True) if m.get("gone") is True else Mark(
                tidy(m.get("title")), tidy(m.get("folder")), added if 0 < added < 1e11 else changed, changed)  # fmt: skip
        for t in tabs if isinstance(tabs, list) else ():
            if isinstance(t, dict) and is_page(t.get("url")) and len(c.tabs) < MOST_TABS:
                c.tabs.append(Entry(t["url"], tidy(t.get("title")), c.when, 1))
        for s in sent if isinstance(sent, list) else ():
            if isinstance(s, dict) and is_page(s.get("url")) and is_id(s.get("key")) and len(c.sent) < MOST_SENT:
                c.sent.append(Sent(s["key"], str(s.get("to")), s["url"], tidy(s.get("title")), number(s.get("when"))))
        return c


def gone_here(known: Marks, here: Iterable[Entry]) -> int:
    there = {e.url for e in here}
    return sum(not m.gone and u not in there for u, m in known.items())


def many_gone(known: Marks, here: Iterable[Entry]) -> bool:
    """More than half of them at once may be a damaged file and no wish."""
    gone = gone_here(known, here)
    return gone > 10 and gone * 2 > sum(not m.gone for m in known.values())


def notice(known: Marks, here: Iterable[Entry], now: float) -> None:
    """Writes into ``known`` what was added, changed and removed here since the last look."""
    there = set()
    for e in here:
        if not is_page(e.url):
            continue
        there.add(e.url)
        title, folder, was = tidy(e.title), tidy(e.folder), known.get(e.url)
        if was is None:
            known[e.url] = Mark(title, folder, e.when, now)
        elif was.gone or (was.title, was.folder) != (title, folder):
            # A clock that was ahead must not make later changes count for nothing.
            known[e.url] = Mark(title, folder, e.when, max(now, was.changed + 1))
    for url, was in list(known.items()):
        if was.gone and now - was.changed > HALF_YEAR:
            del known[url]
        elif not was.gone and url not in there:
            known[url] = Mark("", "", 0, max(now, was.changed + 1), True)


def join(known: Marks, here: Iterable[Entry], others: Iterable[Computer], now: float) -> None:
    """The first look on a computer that joins. An older name or folder for the same page gives way to that of the others, but
    nothing that is here goes because it was once removed somewhere else."""
    gone = {u for o in others for u, m in o.marks.items() if m.gone}
    for e in here:
        if is_page(e.url):
            known[e.url] = Mark(tidy(e.title), tidy(e.folder), e.when, now if e.url in gone else min(e.when, now))


def _rank(m: Mark) -> tuple[Any, ...]:
    """At the very same moment, there being goes before gone, and then the texts decide, so that all come to the same end."""
    return (
        m.changed,
        not m.gone,
        m.folder.encode("utf-16-be", "surrogatepass"),
        m.title.encode("utf-16-be", "surrogatepass"),
    )


def take(known: Marks, others: Iterable[Computer]) -> None:
    """Takes over what is newer on the others."""
    for o in others:
        for url, m in o.marks.items():
            was = known.get(url)
            if was is None or _rank(m) > _rank(was):
                known[url] = m


def steps(known: Marks, here: Iterable[Entry]) -> tuple[list[Entry], list[Entry], list[str]]:
    """What has to be done here to get there: bookmarks to add, to change and to remove."""
    there = {e.url: e for e in here}
    add, change, remove = [], [], []
    for url, m in known.items():
        e = there.get(url)
        entry = Entry(url, m.title, m.added, 1, m.folder)
        if m.gone:
            if e:
                remove.append(url)
        elif not e:
            add.append(entry)
        elif (tidy(e.title), tidy(e.folder)) != (m.title, m.folder):
            change.append(entry)
    return sorted(add, key=lambda e: (e.when, e.url)), change, remove


def newest(every: Iterable[Computer], mine: str) -> list[Computer]:
    """One file for each computer: a service that copies the folder may have made a second one when two copies met."""
    best: dict[str, Computer] = {}
    for c in every:
        if c.ident != mine and (c.ident not in best or c.when > best[c.ident].when):
            best[c.ident] = c
    return sorted(best.values(), key=lambda c: (c.name.lower(), c.ident))


def arrived(others: Iterable[Computer], mine: str, seen: Collection[str], now: float) -> list[tuple[Computer, Sent]]:
    """Pages sent to this computer that it has not shown yet, oldest first."""
    found = [(o, s) for o in others for s in o.sent if s.to == mine and s.key not in seen and now - s.when < MONTH]
    return sorted(found, key=lambda x: x[1].when)


def kept(sent: Iterable[Sent], now: float) -> list[Sent]:
    return sorted((s for s in sent if now - s.when < MONTH), key=lambda s: s.when)[-MOST_SENT:]


def remove_files(folder: Path, ident: str, but: str = "") -> None:
    """The files of one computer, but for the one with this name."""
    try:
        for f in list(folder.glob(f"Bebrow on * ({ident}).json")):
            if f.name != but:
                f.unlink()
    except OSError as e:
        log.warning("cannot remove from the shared folder: %s", e)


class Sharing(QObject):
    """Looks into the folder once a minute. Off until a folder is chosen, and then nothing of this runs."""

    changed = Signal()
    _found = Signal(object, object)
    _wrote = Signal(bool)

    def __init__(self, context: Context) -> None:
        super().__init__()
        self._ctx = context
        self.others: list[Computer] = []
        self.status = ""
        self._me = Computer()
        self._seen: list[str] = []
        self._folder = self._told = self._told_tabs = ""
        self._when_wrote, self._tabs_at = 0.0, -1e9
        self._joined = self._loaded = self._busy = self._again = self._asked = self._sure = False
        self._read_before: dict[str, tuple[int, int, Computer | None]] = {}  # only used by the one look under way
        self._soon = QTimer(self, singleShot=True, interval=2000)
        self._soon.timeout.connect(self.look)
        self._timer = QTimer(self, interval=60_000)
        self._timer.timeout.connect(self.look)
        self._found.connect(self._merge_found)
        self._wrote.connect(self._written)
        context.settings.changed.connect(
            lambda n: self.start() if n in ("share_folder", "share_name", "share_tabs") else None
        )

    @property
    def on(self) -> bool:
        return bool(self._folder)

    @property
    def folder(self) -> str:
        return self._folder

    @property
    def name(self) -> str:
        host = (platform.node() or "a computer").removesuffix(".local")
        return tidy(self._ctx.settings["share_name"], 40) or host + (f" ({profiles.mine})" if profiles.mine else "")

    def start(self) -> None:
        folder = self._ctx.settings["share_folder"]
        if not folder and not self.on:
            return
        self._load(folder)
        if folder != self._folder:
            left = self._folder
            self._folder, self._told, self._told_tabs, self.others = folder, "", "", []
            if left:
                # What this computer told the others does not stay behind in a folder it no longer uses. And another folder may
                # belong to other computers, whose removals must not count against these bookmarks.
                remove_files(Path(left), self._me.ident)
                self._joined = False
                self._me.marks, self._me.sent = {}, []
            self._read_before = {}
            if self.on:
                self._timer.start()
            else:
                self._timer.stop()
                self._note()
            self._say("Looking into the folder…" if self.on else "")
        if self.on:
            self.look()

    def soon(self) -> None:
        """Something changed here. The others hear of it a moment later."""
        if self.on:
            self._soon.start()

    @property
    def _state(self) -> Path:
        return self._ctx.folder / "share.json"

    def _load(self, folder: str) -> None:
        if self._loaded:
            return
        self._loaded = True
        s = read_json(self._state)
        me = Computer.read(s.get("computer")) if isinstance(s, dict) else None
        if me:
            self._me = me
            self._seen = [k for k in s.get("seen", []) if is_id(k)]
            self._when_wrote = number(s.get("wrote"))
            self._joined = s.get("folder") == folder
            if not self._joined:
                me.marks = {}
        else:
            self._me.ident = new_id()

    def _say(self, text: str) -> None:
        if text != self.status:
            self.status = text
            self.changed.emit()

    # -- looking ---------------------------------------------------------------------------

    def look(self) -> None:
        if not self.on:
            return
        if self._busy:
            self._again = True
            return
        self._busy = True
        folder = self._folder

        def work() -> None:
            found = None
            try:
                if Path(folder).is_dir():
                    found = self._read(Path(folder))
            except OSError as e:
                log.warning("cannot read the shared folder: %s", e)
            try:
                self._found.emit(folder, found)
            except RuntimeError:
                pass  # Bebrow has closed meanwhile

        threading.Thread(target=work, daemon=True).start()

    def _read(self, folder: Path) -> list[Computer]:
        """Reads the files in the folder, each only when it has changed."""
        every, there = [], set()
        for f in sorted(folder.glob("Bebrow on *.json"))[:200]:
            st = f.stat()
            if st.st_size > 20 << 20:
                continue
            there.add(f.name)
            was = self._read_before.get(f.name)
            if was is None or was[:2] != (st.st_size, st.st_mtime_ns) or was[2] is None:
                was = (st.st_size, st.st_mtime_ns, Computer.read(read_json(f)))
                self._read_before[f.name] = was
            if was[2]:
                every.append(was[2])
        for name in set(self._read_before) - there:
            del self._read_before[name]
        return every

    def _merge_found(self, folder: str, found: list[Computer] | None) -> None:
        self._busy = False
        if folder != self._folder:
            self.look()
            return
        if found is None:
            self._say("The folder is not there at the moment. Bebrow looks again in a minute.")
        else:
            self._merge(found)
        if self._again:
            self._again = False
            self.look()

    def _merge(self, found: list[Computer]) -> None:
        # A data folder that was copied to a second computer brings its number along. Then this one takes a new number.
        if any(c.ident == self._me.ident and c.when > self._when_wrote + 1 for c in found):
            self._me.ident, self._me.sent, self._told = new_id(), [], ""
        others, lib, now = newest(found, self._me.ident), self._ctx.library, time.time()
        if lib.only_in_memory or lib.closed:
            self._say("The bookmarks cannot be read at the moment, so nothing is compared.")
            return
        known, here = dict(self._me.marks), lib.bookmarks_in_order()
        if not self._joined:
            join(known, here, others, now)
        elif not self._sure and many_gone(known, here):
            self._ask_about_many(gone_here(known, here))
            return
        else:
            notice(known, here, now)
        take(known, others)
        add, change, remove = steps(known, here)
        try:
            # Only when every step has worked is it known from now on. Otherwise what is missing here would look like something removed.
            if add:
                lib.import_bookmarks(add)
            if not all(lib.edit_bookmark(e.url, e.title, e.folder) for e in change) or not all(
                lib.remove_bookmark(u) for u in remove
            ):
                return
        except sqlite3.Error:
            self._say("The bookmarks could not be saved. The disk may be full.")
            return
        self._me.marks, self._joined, self._sure, self.others = known, True, False, others
        if add or change or remove:
            self._marks_changed()
        self._tell()
        self._say(
            f"Last looked at {datetime.now():%H:%M}."
            if others
            else "No other computer has written into this folder yet."
        )
        self._receive(now)
        self.changed.emit()

    def _marks_changed(self) -> None:
        for w in self._ctx.windows:
            w.marks_changed()

    def _ask_about_many(self, gone: int) -> None:
        """A damaged file or a copy from long ago looks like many bookmarks removed at once. That must not go to all unasked."""
        self._say(f"{gone} bookmarks are gone on this computer. Bebrow asks before it removes them on the others.")
        w = next((w for w in self._ctx.windows if w.kept), None)
        if self._asked or not w:
            return
        self._asked = True

        def back() -> None:
            w.infobar.hide()
            self._asked = False
            try:
                self._ctx.library.import_bookmarks(steps(self._me.marks, self._ctx.library.bookmarks_in_order())[0])
            except sqlite3.Error:
                w.area.toast.say("The bookmarks could not be saved. The disk may be full.")
                return
            self._marks_changed()
            self.look()

        def everywhere() -> None:
            w.infobar.hide()
            self._asked, self._sure = False, True
            self.look()

        w.infobar.ask(
            f"{gone} bookmarks are gone on this computer. Should they go on your other computers too?",
            [("Bring them back here", back, True), ("Remove them everywhere", everywhere, False)],
        )

    # -- telling the others ------------------------------------------------------------------

    def _tell(self, at_once: bool = False) -> None:
        """Writes this computer's file when something in it has changed. Tabs alone wait for five minutes, or each one that is
        opened would have the folder copied again."""
        me, before = self._me, self._me.name
        me.name, me.sent, me.when, me.tabs = self.name, kept(me.sent, time.time()), 0, []
        now = repr(me.to_json())
        if self._ctx.settings["share_tabs"]:
            pages = [t for w in self._ctx.windows if w.kept for t in w.tabs if is_page(t.url.toString())]
            me.tabs = [Entry(t.url.toString(), tidy(t.label), 0, 1) for t in pages[:MOST_TABS]]
        tabs = repr(me.tabs)
        if now == self._told and (tabs == self._told_tabs or not at_once and time.monotonic() - self._tabs_at < 300):
            return
        me.when = self._when_wrote = time.time()
        # First noted here, then told: a file that is newer than this note is not by this computer.
        if not self._note():
            return
        self._told, self._told_tabs, self._tabs_at = now, tabs, time.monotonic()
        folder, name, data, ident = Path(self._folder), file_name(me.name, me.ident), me.to_json(), me.ident
        renamed = before != me.name

        def work() -> None:
            ok = False
            try:
                if folder.is_dir():
                    write_json(folder / name, data)
                    if str(folder) != str(Path(self._folder)):  # left while this was being written
                        remove_files(folder, ident)
                    elif renamed:
                        remove_files(folder, ident, name)
                    ok = True
            except OSError as e:
                log.warning("cannot write to the shared folder: %s", e)
            try:
                self._wrote.emit(ok)
            except RuntimeError:
                pass

        thread = threading.Thread(target=work, daemon=True)
        thread.start()
        if at_once:
            thread.join(2)

    def _written(self, ok: bool) -> None:
        if not ok:
            self._told = ""
            self._say("The folder cannot be written to. Bebrow tries again in a minute.")

    def _note(self) -> bool:
        state = {
            "computer": self._me.to_json(),
            "seen": self._seen[-1000:],
            "wrote": self._when_wrote,
            "folder": self._folder,
        }
        try:
            write_json(self._state, state)
            return True
        except OSError:
            self._say("The bookmarks cannot be compared, because the disk is full.")
            return False

    def end(self) -> None:
        """Bebrow closes: the last changes and the tabs as they are now."""
        self._timer.stop()
        self._soon.stop()
        lib = self._ctx.library
        if not self.on or not self._joined or lib.closed:
            return
        here = lib.bookmarks_in_order()
        if not lib.only_in_memory and not many_gone(self._me.marks, here):
            notice(self._me.marks, here, time.time())
        self._tell(True)

    # -- one page to another computer -----------------------------------------------------------

    def send(self, to: Computer, url: str, title: str) -> bool:
        if not is_page(url):
            return False
        self._me.sent.append(Sent(new_id(), to.ident, url, tidy(title), time.time()))
        self.look()
        return True

    def received(self) -> list[tuple[Computer, Sent]]:
        """What the others have sent here during the last month, newest first."""
        return arrived(self.others, self._me.ident, (), time.time())[::-1]

    def _receive(self, now: float) -> None:
        fresh = arrived(self.others, self._me.ident, self._seen, now)
        w = next((w for w in self._ctx.windows if w.kept and w.isActiveWindow()), None)
        if not fresh or not w or w.infobar.isVisible():
            return  # wait until somebody is there and no other question is open
        self._seen += [s.key for _o, s in fresh]
        if not self._note():
            return
        who = " and ".join(dict.fromkeys(o.name for o, _s in fresh))
        first = fresh[0][1]
        # The address is shown, because the title is whatever the page calls itself.
        about = f"{first.title}, " if first.title else ""
        what = f"{who} sent {len(fresh)} pages here." if len(fresh) > 1 else f"{who} sent this page: {about}{first.url.split('/')[2]}"  # fmt: skip

        def open_them() -> None:
            w.infobar.hide()
            for _o, s in fresh:
                w.new_tab(QUrl(s.url))

        w.infobar.ask(what, [("Not now", w.infobar.hide, False), ("Open all" if len(fresh) > 1 else "Open", open_them, True)])  # fmt: skip

    def forget(self, ident: str) -> None:
        """A computer that is no longer used. Its bookmarks have been taken over long ago, so only its file goes."""
        if not self.on or not is_id(ident) or ident == self._me.ident:
            return
        remove_files(Path(self._folder), ident)
        self.others = [o for o in self.others if o.ident != ident]
        self.changed.emit()
        self.soon()
