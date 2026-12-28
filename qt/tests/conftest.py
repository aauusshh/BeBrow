"""One application for the whole run, set up exactly as the real program sets itself up."""

from __future__ import annotations

import os
import sys
import tempfile
import time
import traceback
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parent.parent
sys.path[:0] = [str(ROOT), str(ROOT.parent / "shared")]

if sys.platform.startswith("linux") and "DISPLAY" not in os.environ and "WAYLAND_DISPLAY" not in os.environ:
    os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")

import testsite  # noqa: E402

SITE = testsite.Server().start()
# Names under .test all lead to the test server. A fake microphone and camera stand in for real ones.
os.environ["QTWEBENGINE_CHROMIUM_FLAGS"] = (
    f'--host-resolver-rules="{SITE.resolver_rules}" --use-fake-device-for-media-stream'
)

from bebrow.app import prepare_environment  # noqa: E402

prepare_environment(Path(tempfile.mkdtemp(prefix="bebrow-env-")))

from PySide6 import QtWebEngineWidgets  # noqa: E402, F401
from PySide6.QtCore import QEvent, QEventLoop, QPoint, Qt, QTimer  # noqa: E402
from PySide6.QtTest import QTest  # noqa: E402
from PySide6.QtWidgets import QApplication  # noqa: E402

QT = QApplication.instance() or QApplication(["bebrow-tests"])
QT.setQuitOnLastWindowClosed(False)


@pytest.fixture(scope="session")
def site():
    return SITE


def spin(ms: int) -> None:
    loop = QEventLoop()
    QTimer.singleShot(ms, loop.quit)
    loop.exec()


def wait_until(condition, timeout: float = 15.0, what: str = ""):
    """Let the application run until the condition holds. The result of the condition is returned."""
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        got = condition()
        if got:
            return got
        spin(30)
    raise AssertionError(f"timed out waiting for {what or condition}")


class Browser:
    """The real application, with a few shortcuts for tests."""

    def __init__(self, folder: Path) -> None:
        from bebrow.app import BrowserApp

        self.folder = folder
        self.app = BrowserApp(QT, folder)
        QT.bebrow = self.app
        self.context = self.app.context
        self.context.settings["freeze_minutes"] = 500.0  # tests decide when tabs sleep
        self.context.settings["discard_minutes"] = 500.0
        self.context.settings["quiet_busy_tabs"] = False
        self.context.settings["live_tab_limit"] = 50
        self.context.settings["battery_mode"] = "off"
        self.context.settings["auto_update_lists"] = False
        self.running = False

    def start(self, *urls: str, private: bool = False) -> Browser:
        self.app.start(list(urls), private)
        self.running = True
        return self

    def stop(self) -> None:
        if self.running:
            self.running = False
            self.app.shut_down()
            spin(50)
            QT.sendPostedEvents(None, QEvent.Type.DeferredDelete.value)
            self.context.deleteLater()
            spin(50)

    @property
    def window(self):
        return self.context.windows[0]

    @property
    def manager(self):
        return self.context.manager

    def open(self, url: str, wait: bool = True, background: bool = False):
        from PySide6.QtCore import QUrl

        w = self.window
        if w.current and w.current.blank and not background:
            w.current.load(QUrl(url))
            w._show_current()
            tab = w.current
        else:
            tab = w.new_tab(QUrl(url), background=background)
        if wait:
            self.loaded(tab)
        return tab

    @staticmethod
    def loaded(tab) -> None:
        wait_until(
            lambda: tab.problem or (tab.page and not tab.loading and tab.title), what=f"{tab.url.toString()} to load"
        )

    @staticmethod
    def js(tab, code: str, world: int = 0):
        box: list = []
        tab.page.runJavaScript(code, world, box.append)
        wait_until(lambda: box, 8, f"answer to {code[:60]}")
        return box[0]

    def focus(self, tab, element: str) -> None:
        """Put the keyboard into a field of the page, as a click there would."""
        self.activate()
        self.click(tab, element)
        tab.view.focusProxy().setFocus()
        self.js(tab, f"{element}.focus();1")
        wait_until(
            lambda: self.js(tab, f"document.hasFocus()&&document.activeElement==={element}"), 6, "keyboard focus"
        )
        spin(400)  # the engine learns a moment later that this field takes text

    def activate(self) -> None:
        w = self.window
        w.raise_()
        w.activateWindow()
        try:
            wait_until(w.isActiveWindow, 3)
        except AssertionError:  # no window manager: tell Qt directly
            QT.setActiveWindow(w)
        QT.focusWidget() and QT.focusWidget().clearFocus()

    def click(self, tab, element: str) -> None:
        """A real mouse click in the middle of an element."""
        import json

        spin(150)  # let the page be drawn, clicks land on what is on screen
        r = json.loads(self.js(tab, f"JSON.stringify({element}.getBoundingClientRect())"))
        at = QPoint(int(r["x"] + min(r["width"], 60) / 2), int(r["y"] + min(r["height"], 30) / 2))
        QTest.mouseClick(tab.view.focusProxy(), Qt.MouseButton.LeftButton, pos=at)


@pytest.fixture
def browser(tmp_path, monkeypatch):
    if hasattr(os, "geteuid") and os.geteuid() == 0:
        pytest.skip("the engine's sandbox does not work for root; run the tests as a normal user")
    SITE.log.reset()
    # Qt swallows what goes wrong inside its own calls. A test must not.
    wrong: list[str] = []
    monkeypatch.setattr(sys, "excepthook", lambda *e: wrong.append("".join(traceback.format_exception(*e))))
    b = Browser(tmp_path / "data")
    yield b
    b.stop()
    assert not wrong, "\n".join(wrong)
