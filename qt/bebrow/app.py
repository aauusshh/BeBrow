"""Starting, stopping and everything that concerns the program as a whole."""

from __future__ import annotations

import argparse
import hashlib
import json
import logging
import os
import re
import shlex
import signal
import sys
import time
from collections.abc import Sequence
from datetime import datetime
from pathlib import Path
from typing import TYPE_CHECKING, Any

from bebrow import APP_NAME, TAGLINE, __version__, spelling
from bebrow.paths import default_data_dir, read_json

if TYPE_CHECKING:
    from PySide6.QtWidgets import QMenu

log = logging.getLogger(__name__)

# Switches that would take away a protection. Whoever sets them, they are dropped.
FORBIDDEN = (
    "--no-sandbox", "--disable-setuid-sandbox", "--disable-namespace-sandbox", "--disable-seccomp-filter-sandbox",
    "--disable-gpu-sandbox", "--disable-web-security", "--ignore-certificate-errors", "--allow-running-insecure-content",
    "--disable-site-isolation-trials", "--single-process", "--no-zygote-sandbox",
)  # fmt: skip


def engine_flags(extra: str, software: bool) -> str:
    """The Chromium switches BeBrow runs with. ``extra`` comes from the environment, for testing."""
    flags = [
        # Keep every site in its own process, embedded frames included, as other
        # Chromium browsers do. Qt leaves this off on some systems to save memory.
        "--site-per-process",
        # Do not keep an empty page process waiting in reserve.
        "--disable-features=SpareRendererForSitePerProcess",
        "--no-pings",
    ]
    if software:
        flags.append("--disable-gpu")
    for f in shlex.split(extra):
        if f.split("=")[0] not in FORBIDDEN:
            flags.append(f)
    return " ".join(f'"{f}"' if " " in f else f for f in flags)


def has_graphics_processor() -> bool:
    """On Linux, a missing render device means the processor would draw everything through a
    slow OpenGL emulation. Qt's own software drawing is about four times cheaper there."""
    if not sys.platform.startswith("linux"):
        return True
    return any(Path("/dev/dri").glob("renderD*")) or Path("/dev/nvidia0").exists()


def prepare_environment(folder: Path) -> None:
    """Must run before Qt WebEngine is imported."""
    os.environ.pop("QTWEBENGINE_DISABLE_SANDBOX", None)
    settings = read_json(folder / "settings.json")
    choice = settings.get("hardware_acceleration", "auto") if isinstance(settings, dict) else "auto"
    software = choice == "off" or (choice != "on" and not has_graphics_processor())
    if software:
        os.environ.setdefault("QT_QUICK_BACKEND", "software")
    os.environ["QTWEBENGINE_CHROMIUM_FLAGS"] = engine_flags(os.environ.get("QTWEBENGINE_CHROMIUM_FLAGS", ""), software)
    spelling.found = spelling.prepare(folder)


def ask_for_scheme(qt: Any, choice: str) -> bool:
    """Set light or dark for the whole program. Qt passes it on to pages, if this desktop lets it.
    Returns False on desktops that do not, such as plain Linux window managers."""
    from PySide6.QtCore import Qt

    wanted = {"light": Qt.ColorScheme.Light, "dark": Qt.ColorScheme.Dark}.get(choice, Qt.ColorScheme.Unknown)
    qt.styleHints().setColorScheme(wanted)
    return choice == "system" or qt.styleHints().colorScheme() == wanted


class BrowserApp:
    def __init__(self, qt: Any, folder: Path) -> None:
        from PySide6.QtCore import QTimer

        from bebrow.context import Context
        from bebrow.ui import theme

        self.qt = qt
        self.theme = theme
        # Where the desktop does not pass the look on to pages, the engine can still be told once, at its start.
        saved = read_json(folder / "settings.json")
        choice = saved.get("theme", "system") if isinstance(saved, dict) else "system"
        self.pages_follow_theme = ask_for_scheme(qt, choice)
        if not self.pages_follow_theme:
            flag = f"--blink-settings=preferredColorScheme={0 if choice == 'dark' else 1}"
            os.environ["QTWEBENGINE_CHROMIUM_FLAGS"] = f"{os.environ.get('QTWEBENGINE_CHROMIUM_FLAGS', '')} {flag}"
        self.context = Context(folder)
        self.server: Any = None
        self._quitting = False
        self._save = QTimer(singleShot=True, interval=1500)
        self._save.timeout.connect(self.context.save_session)
        self._apply_theme()
        self.context.settings.changed.connect(lambda n: self._apply_theme() if n == "theme" else None)
        qt.styleHints().colorSchemeChanged.connect(self._system_theme)

    # -- look ------------------------------------------------------------------------

    def _apply_theme(self) -> None:
        choice = self.context.settings["theme"]
        self.pages_follow_theme = ask_for_scheme(self.qt, choice)
        p = self.theme.current(choice)
        self.qt.setPalette(self.theme.qt_palette(p))
        self.qt.setStyleSheet(self.theme.style_sheet(p))

    def _system_theme(self) -> None:
        if self.context.settings["theme"] == "system":
            self._apply_theme()
            for w in self.context.windows:
                w.apply_theme()

    # -- windows -----------------------------------------------------------------------

    def marks_changed(self) -> None:
        """A bookmark was added, changed, moved or removed."""
        for w in self.context.windows:
            w.marks_changed()
        self.context.sharing.soon()

    def open_app(self, url: Any) -> Any:
        """A site in a window of its own, without tabs and address field."""
        from bebrow.ui.window import Window
        from bebrow.urls import origin_of

        for w in self.context.windows:
            if w.site and origin_of(address_argument(w.site)) == origin_of(url):
                w.raise_()
                w.activateWindow()
                return w
        w = Window(self.context, site=url.toString())
        self.context.windows.append(w)
        w.new_tab(url)
        w.show()
        return w

    def elsewhere(self, url: Any, background: bool = False) -> Any:
        """For a window that belongs to one site: a tab in a window with tabs."""
        w = next((w for w in self.context.windows if w.kept), None) or self.new_window(blank=False)
        tab = w.new_tab(url, background)
        if not background:
            w.raise_()
            w.activateWindow()
        return tab

    def new_window(self, private: bool = False, urls: list[Any] | None = None, blank: bool = True) -> Any:
        from bebrow.ui.window import Window

        w = Window(self.context, private)
        self.context.windows.append(w)
        self.context.had_window |= not private
        for url in urls or []:
            w.new_tab(url)
        if not w.tabs and blank:
            w.new_tab()
        w.show()
        return w

    def window_closing(self, window: Any) -> None:
        """Keep the last window's tabs in the saved session; a window closed earlier is really closed."""
        ctx = self.context
        ordinary = [w for w in ctx.windows if w.kept]
        if len(ctx.windows) == 1 or (window.kept and len(ordinary) == 1):
            ctx.save_session()
        if len(ctx.windows) == 1:
            self.quit()
            return
        ctx.windows.remove(window)
        window.dispose()
        window.deleteLater()
        if window.private and not any(w.private for w in ctx.windows):
            ctx.drop_private_profile()
        if not (len(ordinary) == 1 and window.kept):
            self.save_soon()

    def save_soon(self) -> None:
        if not self._quitting and not self._save.isActive():
            self._save.start()

    def restore(self, data: dict[str, Any]) -> int:
        """Open windows for a saved session. Only the tab in front loads its page."""
        n = 0
        for saved in data["windows"]:
            if not saved["tabs"]:
                continue
            w = self.new_window(blank=False)
            g = saved.get("geometry")
            if isinstance(g, list) and len(g) == 4 and all(isinstance(v, int) for v in g):
                w.place(*g)
            pairs: list[tuple[Any, Any]] = []
            for t in saved["tabs"]:
                if isinstance(t, dict) and t.get("url"):
                    pairs.append((w.restore_tab(t), t.get("pair")))
                    n += 1
            for (a, share), (b, _s) in zip(pairs, pairs[1:], strict=False):
                if isinstance(share, (int, float)) and not a.partner:
                    a.partner, b.partner = b, a
                    a.share = b.share = min(0.9, max(0.1, share))
            if w.tabs:
                at = saved.get("current", 0)
                w.show_tab(w.tabs[at if isinstance(at, int) and 0 <= at < len(w.tabs) else 0])
            else:
                w.new_tab()
            if saved.get("maximized"):
                w.showMaximized()
        return n

    def fill_sessions(self, menu: QMenu) -> None:
        from bebrow.session import tab_count

        any_ = False
        for path in self.context.session.backups():
            n = tab_count(read_json(path))
            m = re.search(r"(\d{8}-\d{6})", path.name)
            if n and m:
                when = datetime.strptime(m.group(1), "%Y%m%d-%H%M%S").strftime("%a %d %b, %H:%M")
                menu.addAction(f"{when}, {n} tab{'s' if n > 1 else ''}", lambda p=path: self.restore(read_json(p)))
                any_ = True
        if not any_:
            menu.addAction("None yet").setEnabled(False)

    # -- one copy at a time ---------------------------------------------------------------

    def listen(self, name: str) -> None:
        from PySide6.QtNetwork import QLocalServer

        self.server = QLocalServer(self.qt)
        self.server.setSocketOptions(QLocalServer.SocketOption.UserAccessOption)
        QLocalServer.removeServer(name)
        self.server.newConnection.connect(self._visitor)
        self.server.listen(name)

    def _visitor(self) -> None:
        sock = self.server.nextPendingConnection()

        def read() -> None:
            if not sock.canReadLine():
                return
            try:
                message = json.loads(bytes(sock.readLine().data()))
                if message.get("quit") is True:  # from "Remove BeBrow completely", which saves nothing itself
                    self.quit()
                    return
                urls = [str(u) for u in message.get("urls", [])][:50]
                private = message.get("private") is True
                site = str(message.get("app") or "")
            except (ValueError, AttributeError):
                return
            finally:
                sock.disconnectFromServer()
            if site and (to := site_argument(site)):
                self.open_app(to)
                return
            self.open_from_outside(urls, private)

        sock.readyRead.connect(read)
        read()

    def open_from_outside(self, urls: list[str], private: bool) -> None:
        targets = [u for u in map(address_argument, urls) if u]
        back = False
        w = next((w for w in self.context.windows if w.private == private and not w.site), None)
        if w is None and not private and not self.context.had_window and self.context.settings["startup"] == "restore":
            # Until now there was only a site in a window of its own. The tabs from last time come with the first other one.
            data = self.context.session.load()
            if data and self.restore(data):
                w, back = next(w for w in self.context.windows if w.kept), True
        if w is None:
            self.new_window(private=private, urls=targets)
            return
        for u in targets:
            if w.current and w.current.blank:
                w.open_url(u)
            else:
                w.new_tab(u)
        if not targets and not back:
            w.new_tab()
        w.raise_()
        w.activateWindow()

    # -- start and stop --------------------------------------------------------------------

    def start(self, urls: list[str], private: bool, site: str = "") -> None:
        ctx = self.context
        crashed = ctx.session.begin()
        ctx.updater.start()
        ctx.manager.start()
        targets = [u for u in map(address_argument, urls) if u]
        restored = 0
        alone = site_argument(site)
        if not private and not alone and (crashed or ctx.settings["startup"] == "restore"):
            data = ctx.session.load()
            if data:
                restored = self.restore(data)
        if alone:
            self.open_app(alone)
        elif private:
            self.new_window(private=True, urls=targets)
        elif not ctx.windows:
            self.new_window(urls=targets)
        else:
            for u in targets:
                ctx.windows[0].new_tab(u)
        if crashed and restored:
            w = ctx.windows[0]
            w.infobar.ask(
                f"BeBrow did not close properly last time. Your {restored} tab{'s are' if restored > 1 else ' is'} back.",
                [("Close message", w.infobar.hide, False)],
            )
        ctx.manager.nudge()
        ctx.sharing.start()

    def quit(self) -> None:
        if self._quitting:
            return
        self.shut_down()
        # Pages must be gone before the profiles they belong to.
        from PySide6.QtCore import QTimer

        QTimer.singleShot(0, self.qt.quit)

    def shut_down(self) -> None:
        self._quitting = True
        ctx = self.context
        self._save.stop()
        ctx.save_session()
        ctx.sharing.end()
        for w in list(ctx.windows):
            w._closing = True
            w.hide()
            w.dispose()
            w.deleteLater()
        ctx.windows.clear()
        ctx.session.end()
        ctx.shut_down()
        if self.server:
            self.server.close()


def address_argument(text: str) -> Any | None:
    from PySide6.QtCore import QUrl

    from bebrow.urls import parse_input

    if os.path.exists(text):
        return QUrl.fromLocalFile(os.path.abspath(text))
    url = parse_input(text, "")
    return url if url.isValid() and not url.isEmpty() else None


def site_argument(text: str) -> Any | None:
    url = address_argument(text) if text else None
    return url if url and url.scheme() in ("http", "https") and url.host() else None


def server_name(folder: Path) -> str:
    return "bebrow-" + hashlib.sha256(str(folder.resolve()).encode()).hexdigest()[:20]


def hand_over(name: str, urls: list[str], private: bool, site: str = "") -> bool:
    """Pass the addresses to a copy that is already running. False when there is none."""
    from PySide6.QtNetwork import QLocalSocket

    sock = QLocalSocket()
    sock.connectToServer(name)
    if not sock.waitForConnected(400):
        return False
    here = [os.path.abspath(u) if os.path.exists(u) else u for u in urls]
    sock.write(json.dumps({"urls": here, "private": private, "app": site}).encode() + b"\n")
    sock.waitForBytesWritten(2000)
    if sock.state() != QLocalSocket.LocalSocketState.UnconnectedState:
        sock.waitForDisconnected(2000)
    return True


def parse_args(argv: list[str]) -> argparse.Namespace:
    ap = argparse.ArgumentParser(prog="bebrow", description=TAGLINE)
    ap.add_argument("urls", nargs="*", help="addresses or files to open")
    ap.add_argument("--private", action="store_true", help="open a private window")
    ap.add_argument(
        "--data-dir", type=Path, help="keep settings, history and cookies in this folder instead of the usual one"
    )
    ap.add_argument("--profile", default="", help="use the profile with this name, with data of its own")
    ap.add_argument("--app", default="", metavar="ADDRESS", help="open this site in a window of its own")
    ap.add_argument("--remove", action="store_true", help="remove BeBrow and everything it keeps from this computer")
    ap.add_argument("--version", action="version", version=f"{APP_NAME} {__version__}")
    return ap.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    logging.basicConfig(level=logging.WARNING, format="%(name)s: %(message)s")
    if hasattr(os, "geteuid") and os.geteuid() == 0:
        print(
            "BeBrow does not run as root. The part of the engine that isolates web pages from your computer "
            "does not work for root, and BeBrow will not run without it. Start it as a normal user.",
            file=sys.stderr,
        )
        return 2
    from bebrow import profiles

    name = profiles.clean(args.profile)
    if name and not args.data_dir:
        profiles.mine = name
    folder: Path = args.data_dir or (profiles.data_of(name) if name else default_data_dir())
    if args.remove:
        from bebrow.ui.remove import run

        return run(folder)
    folder.mkdir(parents=True, exist_ok=True)
    prepare_environment(folder)

    from bebrow import memory, sandbox

    memory.prepare()

    if not sandbox.available():
        return _explain(sandbox.advice(folder))

    from PySide6.QtNetwork import QNetworkProxyFactory

    name = server_name(folder)
    if hand_over(name, args.urls, args.private, args.app):
        return 0

    from PySide6 import QtWebEngineWidgets  # noqa: F401  (must be loaded before the application object)

    if sys.platform == "win32":  # an icon of its own in the taskbar, not Python's
        import ctypes

        ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID("Bebrow.Bebrow")
    saved = read_json(folder / "settings.json")
    size = saved.get("interface_size") if isinstance(saved, dict) else None
    if isinstance(size, (int, float)) and 75 <= size <= 250 and size != 100:
        try:
            before = float(os.environ.get("QT_SCALE_FACTOR") or 1)
        except ValueError:
            before = 1.0
        os.environ["QT_SCALE_FACTOR"] = str(round(before * size / 100, 3))
    qt = _application()
    qt.setApplicationName("Bebrow")  # this names folders of the engine, so it keeps its first spelling
    qt.setApplicationVersion(__version__)
    qt.setDesktopFileName("bebrow")
    qt.setStyle("Fusion")
    qt.setQuitOnLastWindowClosed(False)
    QNetworkProxyFactory.setUseSystemConfiguration(True)
    app = BrowserApp(qt, folder)
    qt.bebrow = app
    app.listen(name)
    app.start(args.urls, args.private, args.app)
    # Ctrl+C in a terminal and a shutdown request both save the session first.
    for sig in (signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, lambda *_: app.quit())
    if os.name == "posix":
        _wake_on_signal(qt)
    qt.commitDataRequest.connect(lambda _m: app.context.save_session())
    qt.outside = _Links(app, args.urls)
    code = qt.exec()
    return int(code)


def _application() -> Any:
    """The application object, which lets _Links see its own events first.

    An event filter would see the events of every object, half-made ones too, and Python cannot hold those.
    """
    from PySide6.QtCore import QEvent
    from PySide6.QtWidgets import QApplication

    class Application(QApplication):
        outside: Any = None

        def event(self, event: QEvent) -> bool:
            return bool(self.outside and self.outside.take(event)) or super().event(event)

    return Application([APP_NAME])


def _Links(app: BrowserApp, given: Sequence[str] = ()) -> Any:
    """What a Mac sends as events: links and files to open, and the wish to quit when somebody logs out."""
    from PySide6.QtCore import QEvent, QEventLoop, QTimer

    from bebrow.sleep import Level

    class Links:
        def __init__(self) -> None:
            self._given = [os.path.abspath(u) for u in given]
            self._until = time.monotonic() + 10

        def again(self, file: str) -> bool:
            """A Mac takes the addresses of a command line for files and sends each of them once more after the start."""
            if not file or time.monotonic() > self._until or os.path.abspath(file) not in self._given:
                return False
            self._given.remove(os.path.abspath(file))
            return True

        def take(self, event: QEvent) -> bool:
            if event.type() == QEvent.Type.Quit and sys.platform == "darwin":
                self.ask_pages()
            if event.type() != QEvent.Type.FileOpen:
                return False
            if self.again(event.file()):
                return True
            app.open_from_outside([event.url().toString() or event.file()], False)
            return True

        def ask_pages(self) -> None:
            """The answer has to be there at once, or the Mac says that BeBrow stopped the log-out. So wait for the pages here."""
            live = [t for t in app.context.tabs() if t.page and t.level is Level.LIVE and not t.problem]
            left, loop = [len(live)], QEventLoop()

            def one(_may_sleep: bool) -> None:
                left[0] -= 1
                if left[0] == 0:
                    loop.quit()

            for t in live:
                t.check_unsaved(one)
            if left[0] > 0:
                QTimer.singleShot(1500, loop.quit)
                loop.exec()
            if not any(t.form for t in live):
                for w in app.context.windows:
                    w._may_close = True

    return Links()


def _explain(text: str) -> int:
    """Say why BeBrow does not start, in the terminal and, where there is a screen, in a window."""
    print(text, file=sys.stderr)
    if os.environ.get("DISPLAY") or os.environ.get("WAYLAND_DISPLAY"):
        from PySide6.QtCore import Qt
        from PySide6.QtWidgets import QApplication, QMessageBox

        _app = QApplication([APP_NAME])
        box = QMessageBox(QMessageBox.Icon.Warning, APP_NAME, text)
        box.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        box.exec()
    return 3


def _wake_on_signal(qt: Any) -> None:
    """Python only runs signal handlers between Qt events, so let the signal itself make one.
    A repeating timer would do the same but wake the processor for nothing."""
    import socket

    from PySide6.QtCore import QSocketNotifier

    ours, theirs = socket.socketpair()
    for s in (ours, theirs):
        s.setblocking(False)
    signal.set_wakeup_fd(theirs.fileno())
    note = QSocketNotifier(ours.fileno(), QSocketNotifier.Type.Read, qt)
    note.activated.connect(lambda *_: ours.recv(64))
    qt._signal_sockets = (ours, theirs, note)
