"""Extensions: getting them out of a file or folder, switching them, and what lies behind their buttons.

The engine runs extensions of the third generation (Manifest V3) from a folder, but forgets them at the end. So each one
lies unpacked in a folder of its own that BeBrow keeps, and is handed to the engine again at every start.
"""

from __future__ import annotations

import contextlib
import io
import json
import re
import shutil
import uuid
import zipfile
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path, PurePosixPath
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QObject, QTimer, QUrl, Signal

from bebrow.paths import read_json, write_json

if TYPE_CHECKING:
    from bebrow.context import Context

LARGEST = 300 << 20
RIGHTS = {
    "tabs": "see the addresses and titles of your tabs", "history": "read and change your history", "bookmarks": "read and change your bookmarks",
    "cookies": "read and change cookies, which hold your log-ins", "downloads": "start and manage downloads", "clipboardRead": "read what you copied",
    "management": "manage other extensions", "nativeMessaging": "talk to other programs on this computer", "proxy": "change how BeBrow reaches the internet",
    "webRequest": "see what pages load", "declarativeNetRequest": "block and change what pages load", "geolocation": "see where you are",
    "notifications": "show notifications", "debugger": "control pages completely", "privacy": "change privacy settings",
}  # fmt: skip


class Bad(Exception):
    """This is no extension, or not one that works here. The text says why."""


def manifest(folder: Path) -> dict[str, Any]:
    got = read_json(folder / "manifest.json")
    if not isinstance(got, dict):
        try:  # some makers leave comments in it, which the engine allows
            text = (folder / "manifest.json").read_text("utf-8-sig")
            got = json.loads(re.sub(r"^\s*//.*$", "", text, flags=re.M))
        except (OSError, ValueError):
            got = {}
    return got if isinstance(got, dict) else {}


def name_of(m: dict[str, Any], folder: Path, key: str = "name") -> str:
    """The name, or what the extension's own word list says for it."""
    text = str(m.get(key) or "")
    found = re.fullmatch(r"__MSG_(\w+)__", text)
    if not found:
        return text
    words = read_json(folder / "_locales" / str(m.get("default_locale") or "en") / "messages.json")
    entry = {k.lower(): v for k, v in words.items()}.get(found[1].lower()) if isinstance(words, dict) else None
    return str(entry.get("message", "")) if isinstance(entry, dict) else ""


def rights(m: dict[str, Any]) -> list[str]:
    """What it may do, in words for people."""

    def strings(x: Any) -> list[str]:
        return [v for v in x if isinstance(v, str)] if isinstance(x, list) else []

    asked = strings(m.get("permissions")) + strings(m.get("host_permissions"))
    scripts = [c for c in m.get("content_scripts") or [] if isinstance(c, dict)]
    patterns = [a for a in asked if a == "<all_urls>" or "://" in a] + [
        p for c in scripts for p in strings(c.get("matches"))
    ]
    sites = list(dict.fromkeys(_site(p) for p in patterns))
    out = []
    if "" in sites:
        out.append("read and change everything on every page you visit")
    elif sites:
        more = f" and {len(sites) - 3} more" if len(sites) > 3 else ""
        out.append(f"read and change pages on {', '.join(sites[:3])}{more}")
    return out + [
        w for k, w in RIGHTS.items() if any(a == k or k == "declarativeNetRequest" and a.startswith(k) for a in asked)
    ]


def _site(pattern: str) -> str:
    """The site a pattern stands for. Empty: every site."""
    host = "" if pattern == "<all_urls>" else pattern.partition("://")[2].split("/")[0]
    return "" if host in ("*", "*.*") else host.removeprefix("*.")


def unpack(file: Path, to: Path) -> None:
    """From a .zip, or a .crx, which is a zip behind a signature."""
    data = file.read_bytes() if file.stat().st_size <= LARGEST else b""
    if not data:
        raise Bad("the file is empty or too large")
    if data[:4] == b"Cr24":
        data = data[12 + int.from_bytes(data[8:12], "little") :] if int.from_bytes(data[4:8], "little") == 3 else b""
    try:
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            names = [i for i in z.infolist() if not i.is_dir()]
            if sum(i.file_size for i in names) > LARGEST or len(names) > 20_000:
                raise Bad("there is too much in it")
            tops = [PurePosixPath(i.filename) for i in names if PurePosixPath(i.filename).name == "manifest.json"]
            if not tops:
                raise Bad("there is no manifest.json in it")
            top = min(tops, key=lambda p: len(p.parts)).parent
            for i in names:
                path = PurePosixPath(i.filename)
                if path.is_absolute() or ".." in path.parts or "\\" in i.filename or ":" in i.filename:
                    raise Bad("it has a file that would land outside of its folder")
                if not path.is_relative_to(top):
                    continue
                part = path.relative_to(top)
                target = to.joinpath(*part.parts)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(z.read(i))
    except (zipfile.BadZipFile, NotImplementedError, RuntimeError, EOFError) as e:
        raise Bad("the file is damaged or no extension") from e


@dataclass
class Extension:
    folder: Path
    name: str
    version: str
    about: str
    rights: list[str]
    on: bool
    info: Any = None  # what the engine knows of it, while it runs
    trouble: str = ""

    @property
    def popup(self) -> QUrl:
        return self.info.actionPopupUrl() if self.info else QUrl()

    @property
    def options(self) -> QUrl:
        m = manifest(self.folder)
        ui = m.get("options_ui")
        page = m.get("options_page") or (ui.get("page") if isinstance(ui, dict) else "") or ""
        return QUrl(f"chrome-extension://{self.info.id()}/{str(page).lstrip('/')}") if self.info and page else QUrl()


class Extensions(QObject):
    changed = Signal()

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self.folder = context.folder / "extensions"
        self._manager = context.profile.extensionManager()  # none where the engine was built without
        self.all: list[Extension] = []
        if self._manager is None:
            return
        self._manager.loadFinished.connect(self._loaded)
        off = self._off()
        if self.folder.is_dir():
            for f in sorted(self.folder.iterdir()):
                if f.name.startswith("new-"):  # somebody never said yes to it
                    shutil.rmtree(f, ignore_errors=True)
                elif (f / "manifest.json").is_file():
                    self._take(f, f.name not in off)

    @property
    def possible(self) -> bool:
        return self._manager is not None

    def _off(self) -> list[str]:
        got = read_json(self.folder / "off.json")
        return [x for x in got if isinstance(x, str)] if isinstance(got, list) else []

    @staticmethod
    def look(folder: Path, on: bool = True) -> Extension:
        m = manifest(folder)
        return Extension(
            folder, name_of(m, folder) or folder.name, str(m.get("version") or ""), name_of(m, folder, "description"), rights(m), on
        )  # fmt: skip

    def _take(self, folder: Path, on: bool) -> None:
        x = self.look(folder, on)
        self.all = sorted([*self.all, x], key=lambda e: e.name.lower())
        if on:
            self._manager.loadExtension(str(folder))

    def _loaded(self, info: Any) -> None:
        x = next((e for e in self.all if Path(info.path()) == e.folder), None)
        if x is None:
            return
        x.trouble = info.error()
        # The engine is still busy with it, and what it hands over here does not last. So look again a moment later.
        QTimer.singleShot(0, self, lambda: self._ready(x))

    def _ready(self, x: Extension) -> None:
        x.info = next((i for i in self._manager.extensions() if Path(i.path()) == x.folder), None)
        if x.info and x not in self.all:
            self._manager.unloadExtension(x.info)
        elif x.info and x.info.isEnabled() != x.on:
            self._manager.setExtensionEnabled(x.info, x.on)
        self.changed.emit()

    # -- for people -------------------------------------------------------------------------

    def prepare(self, source: Path) -> Extension:
        """Unpacks beside the others, so that the person can be asked with its own words in view."""
        to = self.folder / f"new-{uuid.uuid4().hex[:12]}"
        try:
            if source.is_dir():
                if not (source / "manifest.json").is_file():
                    raise Bad("that folder holds no extension: there is no manifest.json in it")
                shutil.copytree(source, to, ignore=shutil.ignore_patterns(".git", "node_modules"))
            else:
                to.mkdir(parents=True)
                unpack(source, to)
            m = manifest(to)
            if not m.get("name"):
                raise Bad("its manifest.json cannot be read")
            if m.get("manifest_version") != 3:
                raise Bad("it was made for an older kind of browser (Manifest V2), which the engine no longer runs")
        except (Bad, OSError) as e:
            shutil.rmtree(to, ignore_errors=True)
            raise e if isinstance(e, Bad) else Bad("its files could not be read or written") from e
        return self.look(to)

    def drop(self, x: Extension) -> None:
        shutil.rmtree(x.folder, ignore_errors=True)

    def add(self, x: Extension) -> Path:
        """The person said yes. One with the same name takes the place, and with it the id and what it saved."""
        stem = re.sub(r"[^\w -]", "", x.name).strip()[:40] or "extension"
        to = self.folder / stem
        for old in [e for e in self.all if e.folder == to]:
            self.remove(old)
        shutil.rmtree(to, ignore_errors=True)
        x.folder.rename(to)
        self._take(to, True)
        if to.name in (off := self._off()):  # an older one with this name was switched off
            write_json(self.folder / "off.json", [n for n in off if n != to.name])
        self.changed.emit()
        return to

    def switch(self, x: Extension, on: bool) -> None:
        x.on = on
        off = [n for n in self._off() if n != x.folder.name] + ([] if on else [x.folder.name])
        with contextlib.suppress(OSError):
            write_json(self.folder / "off.json", off)
        if x.info:
            self._manager.setExtensionEnabled(x.info, on)
        elif on:
            self._manager.loadExtension(str(x.folder))
        self.changed.emit()

    def remove(self, x: Extension) -> None:
        if x.info:
            self._manager.unloadExtension(x.info)
        self.all.remove(x)
        shutil.rmtree(x.folder, ignore_errors=True)
        self.changed.emit()


def add_with_question(window: Any, source: Path, ask: Callable[[Extension], bool] | None = None) -> None:
    """From a file or folder, also one that was dropped on the window."""
    all_ = window.context.extensions
    try:
        x = all_.prepare(source)
    except Bad as e:
        window.area.toast.say(f"{source.name} was not added: {e}", seconds=10)
        return
    if (ask or window.ask_extension)(x):
        all_.add(x)
        window.area.toast.say(f"{x.name} was added")
    else:
        all_.drop(x)
