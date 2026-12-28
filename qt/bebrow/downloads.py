"""Downloads: where they go, how far they are, and which tab they belong to."""

from __future__ import annotations

import os
from pathlib import Path
from typing import TYPE_CHECKING

from PySide6.QtCore import QObject, QStandardPaths, QTimer, Signal
from PySide6.QtWebEngineCore import QWebEngineDownloadRequest

if TYPE_CHECKING:
    from bebrow.context import Context
    from bebrow.tab import Tab

State = QWebEngineDownloadRequest.DownloadState

# Opening one of these runs it. Bebrow has no malware check, so it asks first.
RUNS_CODE = set(
    ".exe .msi .bat .cmd .com .scr .ps1 .vbs .js .jse .wsf .hta .lnk .reg .jar .app .dmg .pkg .command .sh .run "
    ".deb .rpm .appimage .desktop .py .pyw .dll .cpl .msix .appx .iso .img .docm .xlsm .pptm .msc .pif .url .vhd .vhdx "
    ".appinstaller .msixbundle "
    ".scf .library-ms .search-ms .searchconnector-ms .settingcontent-ms .chm .wsh .vbe .vb .jnlp .application .gadget .inf .xll .xlam .xltm "
    ".xlsb .dotm .potm .ppam .ppsm .sldm .one .slk .msp .mst .ps1xml .psm1 .psd1 .psc1 .ws .wsc "
    ".sct .ocx .theme .themepack .diagcab .rdp .job .iqy .contact .website .bash .zsh .ksh .csh .fish .rb "
    ".pl .workflow .action .terminal .scpt .applescript .mpkg .xpi .crx .flatpakref .snap .service".split()
)


def runs_code(path: str) -> bool:
    return Path(path).suffix.lower() in RUNS_CODE


def default_folder() -> str:
    return QStandardPaths.writableLocation(QStandardPaths.StandardLocation.DownloadLocation) or str(Path.home())


class Download(QObject):
    changed = Signal()

    def __init__(self, parent: Downloads, name: str, path: str, url: str, size: int, state: str) -> None:
        super().__init__(parent)
        self.name, self.path, self.url, self.size, self.state = name, path, url, size, state
        self.received = size if state == "done" else 0
        self.reason = ""
        self.row = 0
        self.request: QWebEngineDownloadRequest | None = None
        self.private = False

    @property
    def active(self) -> bool:
        return self.state in ("active", "paused")

    @property
    def exists(self) -> bool:
        return self.state == "done" and os.path.exists(self.path)

    def cancel(self) -> None:
        if self.request:
            self.request.cancel()

    def toggle_pause(self) -> None:
        if self.request:
            self.request.resume() if self.request.isPaused() else self.request.pause()


class Downloads(QObject):
    changed = Signal()
    started = Signal(object)
    finished = Signal(object)

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self._context = context
        self.items: list[Download] = []
        self.ask_next = False  # "Save link as…" asks once, whatever the setting says
        for row, url, path, size, state, _added in context.library.downloads():
            if state in ("active", "paused"):  # was cut off by a crash or a quick exit
                state = "failed"
                context.library.update_download(row, size, state)
            d = Download(self, os.path.basename(path), path, url, size, state)
            d.row = row
            self.items.append(d)
        self._tidy = QTimer(self, singleShot=True, interval=200)
        self._tidy.timeout.connect(self.changed)

    def folder(self) -> str:
        chosen = self._context.settings["download_dir"]
        return chosen if chosen and os.path.isdir(chosen) else default_folder()

    def active(self) -> list[Download]:
        return [d for d in self.items if d.active]

    def handle(self, request: QWebEngineDownloadRequest) -> None:
        page = request.page()
        tab: Tab | None = getattr(page, "_tab", None)
        folder = self.folder()
        os.makedirs(folder, exist_ok=True)
        ask, self.ask_next = self.ask_next or self._context.settings["ask_download_location"], False
        if ask and not request.isSavePageDownload():
            chosen = self._context.choose_save_path(tab, os.path.join(folder, request.downloadFileName()))
            if not chosen:
                request.cancel()
                return
            request.setDownloadDirectory(os.path.dirname(chosen))
            request.setDownloadFileName(os.path.basename(chosen))
        elif not request.isSavePageDownload():
            request.setDownloadDirectory(folder)
        path = os.path.join(request.downloadDirectory(), request.downloadFileName())
        d = Download(
            self, os.path.basename(path), path, request.url().toString(), max(0, request.totalBytes()), "active"
        )
        d.request = request
        d.private = bool(tab and tab.private)
        if not d.private:
            d.row = self._context.library.add_download(d.url, d.path, d.size, "active")
        self.items.insert(0, d)
        if tab:
            tab.downloads += 1

        def progress() -> None:
            d.received, d.size = request.receivedBytes(), max(0, request.totalBytes())
            d.changed.emit()
            self._tidy.start()

        def state_changed(*_: object) -> None:
            if not d.active:
                return
            now = request.state()
            if now == State.DownloadCompleted:
                d.state = "done"
                d.received = d.size = max(request.receivedBytes(), request.totalBytes())
            elif now == State.DownloadCancelled:
                d.state = "cancelled"
            elif now == State.DownloadInterrupted:
                d.state, d.reason = "failed", request.interruptReasonString()
            else:
                d.state = "paused" if request.isPaused() else "active"
            if not d.active:
                d.request = None
                if d.row:
                    self._context.library.update_download(d.row, d.size, d.state)
                if tab:
                    tab.downloads = max(0, tab.downloads - 1)
                if d.state == "done":
                    self.finished.emit(d)
            d.changed.emit()
            self.changed.emit()

        request.receivedBytesChanged.connect(progress)
        request.totalBytesChanged.connect(progress)
        request.stateChanged.connect(state_changed)
        request.isPausedChanged.connect(state_changed)
        request.accept()
        self.started.emit(d)
        self.changed.emit()
        if tab and tab.page and tab.page.history().count() == 0:
            self._context.only_downloaded(tab)

    def drop_private(self) -> None:
        """The last private window closed. Its downloads leave the list, the files stay."""
        for d in [d for d in self.items if d.private]:
            d.cancel()
            self.items.remove(d)
        self.changed.emit()

    def forget(self, d: Download) -> None:
        if not d.active and d in self.items:
            self.items.remove(d)
            self._context.library.remove_download(d.row)
            self.changed.emit()

    def clear(self) -> None:
        self.items = self.active()
        self._context.library.clear_downloads()
        self.changed.emit()
