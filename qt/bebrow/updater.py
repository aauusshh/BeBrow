"""Keeps the filter lists up to date.

This is the only thing Bebrow fetches on its own.  It downloads the public list
files from the people who maintain them, sends nothing about the person, and can
be switched off in Settings.
"""

from __future__ import annotations

import logging
import time
from typing import TYPE_CHECKING

from PySide6.QtCore import QObject, QRunnable, QThreadPool, QTimer, QUrl, Signal
from PySide6.QtNetwork import QNetworkAccessManager, QNetworkReply, QNetworkRequest

from bebrow import __version__
from bebrow.blocking import LISTS, Blocker, Compiled, list_version, looks_like_filter_list
from bebrow.paths import read_json, write_atomic, write_json

if TYPE_CHECKING:
    from pathlib import Path

    from bebrow.settings import Settings

log = logging.getLogger(__name__)
EVERY = 4 * 24 * 3600.0


class _Job(QRunnable):
    def __init__(self, blocker: Blocker, keys: tuple[str, ...], done: Signal) -> None:
        super().__init__()
        self._blocker, self._keys, self._done = blocker, keys, done

    def run(self) -> None:
        try:
            self._done.emit(self._blocker.prepare(self._keys), self._keys)
        except Exception:  # a broken list must never take the browser down
            log.exception("could not prepare filter lists")


class ListUpdater(QObject):
    ready = Signal()  # rules were loaded or replaced
    status = Signal(str)
    _compiled = Signal(object, object)

    def __init__(self, blocker: Blocker, settings: Settings, folder: Path, parent: QObject | None = None) -> None:
        super().__init__(parent)
        self._blocker, self._settings = blocker, settings
        self._log = folder / "updates.json"
        self._net: QNetworkAccessManager | None = None
        self._left: set[str] = set()
        self._changed = False
        self._failed: list[str] = []
        self._compiled.connect(self._install)
        self._timer = QTimer(self, interval=6 * 3600 * 1000)
        self._timer.timeout.connect(self.check)

    def keys(self) -> tuple[str, ...]:
        cookies = ("cookies",) if self._settings["cookie_notices"] == "hide" else ()
        return ("easylist", "easyprivacy", *cookies, *(("own",) if self._settings["own_rules"].strip() else ()))

    def start(self) -> None:
        """Rules first, on the calling thread when cached (about 15 ms), then updates in the background."""
        self._blocker.load(self.keys())
        self.ready.emit()
        self._timer.start()
        QTimer.singleShot(20_000, self, self.check)

    def own_changed(self) -> None:
        """The rules of the person are one more list, kept as a file so that they are compiled only once."""
        text = self._settings["own_rules"].strip()
        try:
            write_atomic(self._log.with_name("own.txt"), (text + "\n").encode()) if text else None
        except OSError:
            return
        self.reload()

    def reload(self) -> None:
        QThreadPool.globalInstance().start(_Job(self._blocker, self.keys(), self._compiled))

    def _install(self, compiled: Compiled, keys: tuple[str, ...]) -> None:
        if keys == self.keys():
            self._blocker.install(compiled, keys)
            self.ready.emit()

    def last_update(self) -> float:
        times = read_json(self._log)
        stamps = [times.get(k, 0) for k in self.keys() if k != "own"] if isinstance(times, dict) else []
        return min(stamps, default=0) if all(isinstance(t, (int, float)) for t in stamps) else 0

    def check(self) -> None:
        if self._settings["auto_update_lists"] and time.time() - self.last_update() > EVERY:
            self.update_now()

    def update_now(self) -> None:
        if self._left:
            return
        if self._net is None:
            self._net = QNetworkAccessManager(self)
            self._net.setAutoDeleteReplies(True)
            self._net.setTransferTimeout(60_000)
        wanted = [x for x in LISTS if x.key in self.keys()]
        self._left, self._changed, self._failed = {x.key for x in wanted}, False, []
        self.status.emit("Updating filter lists…")
        for item in wanted:
            request = QNetworkRequest(QUrl(item.url))
            request.setRawHeader(b"User-Agent", f"Bebrow/{__version__} (filter list update)".encode())
            reply = self._net.get(request)
            reply.finished.connect(lambda key=item.key, r=reply: self._got(key, r))

    def _got(self, key: str, reply: QNetworkReply) -> None:
        self._left.discard(key)
        ok = reply.error() == QNetworkReply.NetworkError.NoError
        text = bytes(reply.readAll().data()).decode("utf-8", "replace") if ok else ""
        if ok and looks_like_filter_list(text):
            if text != self._blocker.list_text(key):
                self._changed |= self._blocker.store_list(key, text)
            times = read_json(self._log)
            times = times if isinstance(times, dict) else {}
            write_json(self._log, {**times, key: time.time()})
            log.info("%s is at version %s", key, list_version(text))
        else:
            self._failed.append(key)
        if not self._left:
            if self._changed:
                self.reload()
            self.status.emit(
                "Could not reach the list servers. The current lists stay in use."
                if self._failed
                else "Filter lists are up to date."
            )
