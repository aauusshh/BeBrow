"""Extensions that many people look for, free software all of them, and where their makers put the finished files. Bebrow
gets them there, straight from the maker, when somebody presses Add. No store takes part in it."""

from __future__ import annotations

import json
import tempfile
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QObject, QUrl, Signal
from PySide6.QtNetwork import QNetworkAccessManager, QNetworkReply, QNetworkRequest

from bebrow import __version__
from bebrow.extensions import Bad, Extension
from bebrow.paths import read_json, write_json

if TYPE_CHECKING:
    from bebrow.context import Context

LARGEST = 200 << 20


@dataclass(frozen=True)
class Maker:
    key: str
    name: str
    about: str
    repository: str
    tag: str  # how the names of its versions begin, where one place holds several programs
    file: str

    @property
    def releases(self) -> str:
        return f"https://api.github.com/repos/{self.repository}/releases?per_page=40"

    def fits(self, name: str) -> bool:
        start, star, end = self.file.partition("*")
        if star:
            return name.startswith(start) and name.endswith(end)
        return name.endswith(self.file) if self.file[0] in "._" else name == self.file

    def newest(self, text: str) -> tuple[str, str] | None:
        """Version and address of the newest finished file in GitHub's list of releases."""
        try:
            found = json.loads(text)
        except ValueError:
            return None
        start = f"https://github.com/{self.repository}/releases/download/".lower()
        for r in found if isinstance(found, list) else []:
            if not isinstance(r, dict) or r.get("draft") or r.get("prerelease"):
                continue
            tag = str(r.get("tag_name") or "")
            if not tag.startswith(self.tag):
                continue
            for a in r.get("assets") or []:
                url = str(a.get("browser_download_url") or "") if isinstance(a, dict) else ""
                if url.lower().startswith(start) and self.fits(str(a.get("name") or "")):
                    return tag, url
        return None


MAKERS = (
    Maker("ubol", "uBlock Origin Lite", "Blocks ads and trackers, with its own lists. Bebrow blocks many already.", "uBlockOrigin/uBOL-home", "", ".chromium.mv3.zip"),
    Maker("bitwarden", "Bitwarden", "Password manager. Needs a Bitwarden account.", "bitwarden/clients", "browser-v", "dist-chrome-*.zip"),
    Maker("keepassxc", "KeePassXC-Browser", "Passwords from the KeePassXC program on this computer.", "keepassxreboot/keepassxc-browser", "", "_chromium.zip"),
    Maker("darkreader", "Dark Reader", "Dark pages, with settings for each site.", "darkreader/darkreader", "v", "darkreader-chrome-mv3.zip"),
    Maker("sponsorblock", "SponsorBlock", "Skips advertising inside YouTube videos.", "ajayyy/SponsorBlock", "", "ChromeExtension.zip"),
    Maker("violentmonkey", "Violentmonkey", "Runs small scripts that change pages.", "violentmonkey/violentmonkey", "v", "Violentmonkey-mv3-*.zip"),
)  # fmt: skip


class Makers(QObject):
    changed = Signal()

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self._all = context.extensions
        self._file = self._all.folder / "makers.json"
        self._net: QNetworkAccessManager | None = None
        self.busy: set[str] = set()

    def have(self) -> dict[str, dict[str, Any]]:
        """Which of the extensions that are here came from their makers, by key: folder and version."""
        got = read_json(self._file)
        here = {e.folder.name for e in self._all.all}
        items = got.items() if isinstance(got, dict) else ()
        return {k: v for k, v in items if isinstance(v, dict) and v.get("folder") in here}

    def _fetch(self, url: str, most: int, done: Callable[[bytes | None], None]) -> None:
        if self._net is None:
            self._net = QNetworkAccessManager(self)
            self._net.setAutoDeleteReplies(True)
            self._net.setTransferTimeout(60_000)
        request = QNetworkRequest(QUrl(url))
        request.setRawHeader(b"User-Agent", f"Bebrow/{__version__} (extensions)".encode())
        reply = self._net.get(request)
        reply.downloadProgress.connect(lambda got, _all: reply.abort() if got > most else None)

        def finished() -> None:
            ok = reply.error() == QNetworkReply.NetworkError.NoError
            done(bytes(reply.readAll().data()) if ok else None)

        reply.finished.connect(finished)

    def get(self, m: Maker, window: Any) -> None:
        """Fetches the finished file. The person is asked with its own words before it is added."""
        if m.key in self.busy:
            return
        self.busy.add(m.key)
        self.changed.emit()

        def over(why: str = "") -> None:
            self.busy.discard(m.key)
            self.changed.emit()
            if why:
                window.area.toast.say(f"{m.name} was not added: {why}", seconds=10)

        def listed(data: bytes | None) -> None:
            if data is None:
                over("its maker could not be reached")
            elif not (found := m.newest(data.decode("utf-8", "replace"))):
                over("its maker has no finished file for it at the moment")
            else:
                self._fetch(found[1], LARGEST, lambda file: came(file, found[0]))

        def came(data: bytes | None, version: str) -> None:
            if data is None:
                over("the file could not be fetched")
                return
            x: Extension | None = None
            try:
                with tempfile.TemporaryDirectory() as t:
                    file = Path(t) / f"{m.key}.zip"
                    file.write_bytes(data)
                    x = self._all.prepare(file)
            except (Bad, OSError) as e:
                over(str(e) if isinstance(e, Bad) else "its files could not be written")
                return
            self.busy.discard(m.key)
            if window.ask_extension(x):
                folder = self._all.add(x)
                write_json(self._file, {**self.have(), m.key: {"folder": folder.name, "version": version}})
                window.area.toast.say(f"{x.name} was added")
            else:
                self._all.drop(x)
            self.changed.emit()

        self._fetch(m.releases, 8 << 20, listed)

    def look_for_newer(self, window: Any) -> None:
        """Asks the makers of those that came from there. A newer one is offered like a new one, so nothing changes unseen."""
        have = self.have()
        mine = [m for m in MAKERS if m.key in have]
        left = {m.key for m in mine}
        newer: list[Maker] = []
        failed: list[Maker] = []

        def one(m: Maker, data: bytes | None) -> None:
            left.discard(m.key)
            found = m.newest(data.decode("utf-8", "replace")) if data is not None else None
            if found is None:
                failed.append(m)
            elif found[0] != have[m.key].get("version"):
                newer.append(m)
            if left:
                return
            if newer:
                names = ", ".join(x.name for x in newer)
                window.area.toast.say(f"Newer: {names}", "Get it", lambda: [self.get(x, window) for x in newer], 12)
            elif failed:
                window.area.toast.say("Could not look for updates: a maker could not be reached")
            else:
                window.area.toast.say("Your extensions are up to date")

        for m in mine:
            self._fetch(m.releases, 8 << 20, lambda data, m=m: one(m, data))
