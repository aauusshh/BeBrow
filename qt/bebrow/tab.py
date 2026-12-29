"""One tab: its page, what it is doing, and what it must not lose."""

from __future__ import annotations

import base64
import itertools
import json
import secrets
import time
from collections.abc import Callable
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QByteArray, QDataStream, QIODevice, QObject, QPointF, QTimer, QUrl, Signal
from PySide6.QtGui import QIcon
from PySide6.QtWebEngineCore import (
    QWebEngineCertificateError,
    QWebEngineLoadingInfo,
    QWebEngineNavigationRequest,
    QWebEnginePage,
    QWebEnginePermission,
    QWebEngineProfile,
    QWebEngineScript,
    QWebEngineSettings,
)
from PySide6.QtWebEngineWidgets import QWebEngineView

from bebrow import reading
from bebrow.answers import LOOKS
from bebrow.grouping import TabGroup
from bebrow.meter import Cost
from bebrow.paths import resource
from bebrow.sleep import Level, Why
from bebrow.urls import display_url, is_local

if TYPE_CHECKING:
    from bebrow.context import Context

APP_WORLD = QWebEngineScript.ScriptWorldId.ApplicationWorld.value
OWN_SCHEMES = {
    "http",
    "https",
    "file",
    "about",
    "data",
    "blob",
    "javascript",
    "view-source",
    "chrome-error",
    "chrome",
    "chrome-extension",
}
State = QWebEnginePage.LifecycleState
Attr = QWebEngineSettings.WebAttribute

# Pages cannot guess this, so they cannot pretend to be the lite mode button.
LITE_TOKEN = f"bebrow-{secrets.token_hex(12)}:"
SAID_TOKEN = f"bebrow-{secrets.token_hex(12)}:"  # and nor this, the answer of a script that took its time
STEER = f"bebrow-{secrets.token_hex(12)}"  # the name of the event that steers reading aloud and the text cursor

_ids = itertools.count(1)
ABORTED = -3  # a download or a new address replaced this load; not an error


def script(name: str) -> str:
    return resource("scripts", name).read_text("utf-8")


def parse_answer(text: Any) -> dict[str, Any]:
    """What a page script answered. Empty when the page had nothing to say."""
    try:
        got = json.loads(text) if isinstance(text, str) and text else {}
    except ValueError:
        got = {}
    return got if isinstance(got, dict) else {}


class WebPage(QWebEnginePage):
    def __init__(self, profile: QWebEngineProfile, tab: Tab) -> None:
        super().__init__(profile, tab)
        self._tab = tab

    def javaScriptConsoleMessage(self, _level: Any, message: str, _line: int, _source: str) -> None:
        # Pages log a lot; BeBrow keeps none of it. The one message it listens for is its own.
        if message.startswith(LITE_TOKEN):
            self._tab.context.lite.allow(message[len(LITE_TOKEN) :], self._tab)
        elif message.startswith(SAID_TOKEN):
            self._tab.script_said(message[len(SAID_TOKEN) :])

    # Messages of the page. BeBrow shows them itself, so they say who is talking and can be silenced.

    def javaScriptAlert(self, origin: QUrl, text: str) -> None:
        self._tab.page_says("alert", origin, text)

    def javaScriptConfirm(self, origin: QUrl, text: str) -> bool:
        return self._tab.page_says("confirm", origin, text)[0]

    def javaScriptPrompt(self, origin: QUrl, text: str, default: str) -> tuple[bool, str]:
        return self._tab.page_says("prompt", origin, text, default)


class WebView(QWebEngineView):
    def __init__(self, tab: Tab) -> None:
        super().__init__()
        self._tab = tab

    def contextMenuEvent(self, event: Any) -> None:
        self._tab.context_menu.emit(self._tab, event.globalPos())


class Problem:
    """Why the page area shows a notice instead of a page."""

    def __init__(self, kind: str, title: str, text: str, detail: str = "", url: QUrl | None = None) -> None:
        self.kind, self.title, self.text, self.detail = kind, title, text, detail
        self.url = url or QUrl()


class Tab(QObject):
    changed = Signal(object)  # title, icon, state, cost: anything the interface shows
    left = Signal(object)  # another page is coming into the tab
    address_changed = Signal(object)
    view_changed = Signal(object)  # a page appeared or was replaced by a notice
    context_menu = Signal(object, object)
    asks = Signal(object)  # a permission question is waiting

    def __init__(self, context: Context, profile: QWebEngineProfile, private: bool = False) -> None:
        super().__init__(context)
        self.context = context
        self.profile = profile
        self.private = private
        self.uid = next(_ids)
        self.page: WebPage | None = None
        self.view: WebView | None = None

        self.url = QUrl()
        self.title = ""
        self._icon = QIcon()
        self.pinned = False
        self.group: TabGroup | None = None
        self.partner: Tab | None = None  # the page beside this one
        self.share = 0.5  # how much of the width the left one of the two has
        self.level = Level.ASLEEP
        self.loading = False
        self._loading_since = 0.0
        self.progress = 0
        self.visible = False
        self.last_active = time.monotonic()
        self.cost = Cost()
        self.freed = 0  # last measured memory before this tab was put to sleep
        self.sleep_reason = ""
        self.busy_since: float | None = None
        self.blocked = 0
        self.blocked_hosts: dict[str, int] = {}
        self.downloads = 0
        self.form = False
        self.files = False
        self.call = False
        self.posted = False
        self.local_files = False  # a page from this computer may load its neighbours, because the person said so
        self.reader = False
        self.typed_without_scheme = False
        self.problem: Problem | None = None
        self.permissions: list[QWebEnginePermission] = []
        self.messages = 0  # dialogs this page has opened
        self.silenced = False
        self.stayed = False  # the page asked not to be closed, and the person agreed
        self.opener: Tab | None = None  # the tab whose page opened this one as a small window
        self.children_open = 0
        self._scroll: QPointF | None = None
        self._history: bytes | None = None
        self._history_stale = False
        self._page_script: QWebEngineScript | None = None
        self._pages = 0  # counts them, so that a look meant for the page before does nothing
        self._noes = ("", 0, 0.0)  # address, how often its notice was answered without a pause, when
        self._visited = ""
        self._waiting: Callable[[Any], None] | None = None
        self.caret = self.aloud = False
        self._raised = QUrl()  # the encrypted form of an address that came without encryption

    # -- facts ----------------------------------------------------------------

    @property
    def blank(self) -> bool:
        return self.url.isEmpty() and self.problem is None

    @property
    def host(self) -> str:
        return self.url.host()

    @property
    def label(self) -> str:
        if self.problem and self.problem.kind != "crash":
            return self.problem.url.host() or self.problem.title
        return self.title or display_url(self.url) or "New tab"

    @property
    def awake(self) -> bool:
        return self.level is not Level.ASLEEP

    @property
    def moving(self) -> bool:
        """On its way: worth a sign in the tab. A paused page stands still, whatever is missing."""
        return self.loading and not self.problem and self.level is Level.LIVE

    @property
    def audible(self) -> bool:
        return bool(self.page and self.page.recentlyAudible())

    @property
    def muted(self) -> bool:
        return bool(self.page and self.page.isAudioMuted())

    def pid(self) -> int:
        return self.page.renderProcessPid() if self.page and self.awake else 0

    def keep_reasons(self) -> frozenset[Why]:
        """Everything that forbids sleeping right now. See also check_unsaved()."""
        if not self.page:
            return frozenset()
        found = {
            Why.VISIBLE: self.visible,
            Why.PINNED: self.pinned,
            Why.AUDIO: self.audible,
            Why.DOWNLOAD: self.downloads > 0,
            Why.FORM: self.form,
            Why.FILES: self.files,
            Why.NOTIFY: self.host in self.context.may_notify,
            Why.CALL: self.call or self._capturing(),
            Why.POSTED: self.posted,
            Why.OPENER: self.children_open > 0,
            # Many pages never finish: an advertisement or a counter hangs. A minute is enough.
            Why.LOADING: self.loading and time.monotonic() - self._loading_since < 60,
            Why.SITE: self.context.settings.site(self.host, "never_sleep") is True,
            Why.DEVTOOLS: self.page.devToolsPage() is not None,
        }
        return frozenset(why for why, yes in found.items() if yes)

    def _capturing(self) -> bool:
        """The engine keeps a hidden page 'Active' only while it is loading, audible or
        using a camera, microphone or screen. The first two are checked on their own."""
        return bool(
            self.page
            and not self.visible
            and not self.loading
            and not self.audible
            and self.level is Level.LIVE
            and self.page.recommendedState() == State.Active
        )

    # -- the page -------------------------------------------------------------

    def _make_page(self) -> WebPage:
        page = WebPage(self.profile, self)
        self._page_script = None
        page.titleChanged.connect(self._on_title)
        page.iconChanged.connect(self._on_icon)
        page.urlChanged.connect(self._on_url)
        page.navigationRequested.connect(self._on_navigation)
        page.loadStarted.connect(self._on_load_started)
        page.loadProgress.connect(self._on_progress)
        page.loadingChanged.connect(self._on_loading)
        page.loadFinished.connect(self._on_load_finished)
        page.recentlyAudibleChanged.connect(lambda _on: self.changed.emit(self))
        page.audioMutedChanged.connect(lambda _on: self.changed.emit(self))
        page.renderProcessTerminated.connect(self._on_crash)
        page.certificateError.connect(self._on_certificate)
        page.permissionRequested.connect(self._on_permission)
        page.authenticationRequired.connect(lambda url, auth: self.context.sign_in(self, url, auth))
        page.proxyAuthenticationRequired.connect(lambda url, auth, proxy: self.context.sign_in(self, url, auth, proxy))
        page.registerProtocolHandlerRequested.connect(lambda r: r.reject())
        s = page.settings()
        s.setAttribute(Attr.ErrorPageEnabled, False)  # BeBrow shows its own notice
        s.setAttribute(Attr.FullScreenSupportEnabled, True)
        s.setAttribute(Attr.PluginsEnabled, True)  # only used for the built-in PDF viewer
        s.setAttribute(Attr.ScreenCaptureEnabled, True)  # still asks every time
        s.setAttribute(Attr.HyperlinkAuditingEnabled, False)
        s.setAttribute(Attr.DnsPrefetchEnabled, False)
        # A page saved to this computer may not read other files here, nor the web. Qt allows the first.
        s.setAttribute(Attr.LocalContentCanAccessFileUrls, self.local_files)
        s.setAttribute(Attr.LocalContentCanAccessRemoteUrls, False)
        s.setAttribute(Attr.AllowRunningInsecureContent, False)
        s.setAttribute(Attr.JavascriptCanAccessClipboard, True)  # "copy" buttons work; reading still asks
        s.setAttribute(Attr.JavascriptCanPaste, False)
        self.view = WebView(self)
        self.view.setPage(page)
        self.page = page
        self.level = Level.LIVE
        page.newWindowRequested.connect(lambda r: self.context.open_requested(self, r))
        page.fullScreenRequested.connect(lambda r: self.context.full_screen(self, r))
        page.windowCloseRequested.connect(lambda: self.context.close_requested(self))
        page.linkHovered.connect(lambda url: self.context.link_hovered(self, url))
        page.desktopMediaRequested.connect(lambda r: self.context.share_screen(self, r))
        page.findTextFinished.connect(lambda r: self.context.found(self, r))
        return page

    def ensure_page(self) -> None:
        """Bring the tab to life: first visit after a restore, or a blank tab getting an address."""
        if self.page or self.url.isEmpty():
            return
        page = self._make_page()
        self._apply_site_settings(self.url)
        restored = False
        if self._history:
            data = QByteArray(self._history)
            stream = QDataStream(data, QIODevice.OpenModeFlag.ReadOnly)
            stream >> page.history()
            restored = stream.status() == QDataStream.Status.Ok and page.history().count() > 0
        if not restored:
            page.load(self.url)
        self.view_changed.emit(self)

    def load(self, url: QUrl, typed_without_scheme: bool = False) -> None:
        self.typed_without_scheme = typed_without_scheme
        self.clear_problem()
        self.reader = False
        fresh = self.page is None
        self.url = url
        if fresh:
            self._history = None
            self._make_page()
        assert self.page
        if self.level is not Level.LIVE:
            self.wake()
        self._apply_site_settings(url)
        self.page.load(url)
        if fresh:
            self.view_changed.emit(self)
        self.address_changed.emit(self)
        self.changed.emit(self)

    def wait_with(self, url: QUrl) -> None:
        """Take the address without loading it. The page loads when someone looks at the tab."""
        self.url = url
        self.sleep_reason = "waiting, because the live tab limit is reached. It loads when you open it"
        self.changed.emit(self)

    def reload(self, skip_cache: bool = False) -> None:
        self.reader = False
        problem = self.problem
        self.clear_problem()
        if self.page is None:
            self.ensure_page()
        elif problem and not problem.url.isEmpty():
            self.load(problem.url, self.typed_without_scheme)
        else:
            action = QWebEnginePage.WebAction
            self._apply_site_settings(self.url)
            self.page.triggerAction(action.ReloadAndBypassCache if skip_cache else action.Reload)

    def stop(self) -> None:
        if self.page:
            self.page.triggerAction(QWebEnginePage.WebAction.Stop)

    def show_problem(self, problem: Problem) -> None:
        self.problem = problem
        self.loading = False
        self.view_changed.emit(self)
        self.changed.emit(self)

    def clear_problem(self) -> None:
        if self.problem:
            self.problem = None
            self.view_changed.emit(self)

    # -- choices that apply to the site ----------------------------------------

    def _apply_site_settings(self, url: QUrl) -> None:
        if not self.page:
            return
        host, prefs, s = url.host(), self.context.settings, self.page.settings()
        lite = prefs.lite_on(host)
        s.setAttribute(Attr.JavascriptEnabled, prefs.javascript_on(host))
        s.setAttribute(Attr.PlaybackRequiresUserGesture, lite)
        dark = prefs["dark_pages"] and prefs.site(host, "dark") is not False
        if s.testAttribute(Attr.ForceDarkMode) != dark:
            s.setAttribute(Attr.ForceDarkMode, dark)
        s.setFontSize(QWebEngineSettings.FontSize.MinimumFontSize, prefs["minimum_text"])
        still = QWebEngineSettings.ImageAnimationPolicy.AnimateOnce if prefs["less_motion"] else None
        s.setImageAnimationPolicy(still or QWebEngineSettings.ImageAnimationPolicy.Allow)
        zoom = prefs.site(host, "zoom") or self.usual_zoom
        if abs(self.page.zoomFactor() - zoom) > 0.001:
            self.page.setZoomFactor(zoom)
        parts = []
        css = reading.css(prefs)
        if css and url.scheme() in ("http", "https", "file"):
            parts.append(f"__bebrow.style('reading', {json.dumps(css)})")
        if url.scheme() in ("http", "https"):
            if prefs.blocking_on(host):
                css, _general = self.context.blocker.page_css(url.toString())
                if css:
                    parts.append(f"__bebrow.style('ads', {json.dumps(css)})")
            if lite:
                parts.append(script("lite_images.js").replace("BEBROW_TOKEN", LITE_TOKEN))
        sc = QWebEngineScript()
        sc.setName("bebrow-page")
        sc.setSourceCode("if(window.__bebrow){" + ";".join(parts) + "}" if parts else ";")
        sc.setInjectionPoint(QWebEngineScript.InjectionPoint.DocumentCreation)
        sc.setWorldId(APP_WORLD)
        # Add the new script before removing the old one. Qt 6.12 crashes when a page that
        # had a script of its own has none left and then creates a frame.
        scripts = self.page.scripts()
        scripts.insert(sc)
        if self._page_script is not None:
            scripts.remove(self._page_script)
        self._page_script = sc

    @property
    def usual_zoom(self) -> float:
        return self.context.settings["page_zoom"] / 100

    def read_anew(self, name: str) -> None:
        """A wish for reading changed. An open page follows at once."""
        if not self.page:
            return
        self._apply_site_settings(self.url)
        if name in reading.NAMES and self.level is Level.LIVE:
            css = json.dumps(reading.css(self.context.settings))
            self.page.runJavaScript(f"window.__bebrow&&__bebrow.style('reading',{css})", APP_WORLD)

    # -- help with reading and the keyboard -------------------------------------

    def _ask_slowly(self, code: str, done: Callable[[Any], None]) -> None:
        """Runs a script whose answer comes later: the engine's own way does not wait for it."""
        self._waiting = done
        if self.page:
            token = json.dumps(SAID_TOKEN)
            self.page.runJavaScript(
                f"({code.strip().rstrip(';')}).then(x=>console.log({token}+JSON.stringify(x??'')))", APP_WORLD
            )

    def script_said(self, text: str) -> None:
        done, self._waiting = self._waiting, None
        if done:
            try:
                done(json.loads(text))
            except ValueError:
                done("")

    def show_hints(self, done: Callable[[str], None]) -> None:
        if self.view:
            self.view.setFocus()
        self._ask_slowly(script("hints.js"), done)

    def toggle_caret(self) -> bool:
        if not self.page:
            return False
        self.caret = not self.caret
        code = script("caret.js").replace("KEY", STEER) if self.caret else f"dispatchEvent(new Event('{STEER}-caret'))"
        self.page.runJavaScript(code, APP_WORLD)
        return self.caret

    def read_aloud(self, done: Callable[[str], None]) -> None:
        """Reads the page or the marked text. Once more: stops."""
        if self.aloud:
            self.steer("stop")
            return
        self.aloud = True

        def ended(how: Any) -> None:
            self.aloud = False
            done(how if isinstance(how, str) else "")

        code = script("aloud.js").replace("KEY", STEER).replace("VOICE", '""')
        self._ask_slowly(code.replace("RATE", json.dumps(self.context.settings["reading_speed"])), ended)

    def steer(self, how: str) -> None:
        if self.page:
            self.page.runJavaScript(
                f"dispatchEvent(new CustomEvent('{STEER}-aloud',{{detail:{json.dumps(how)}}}))", APP_WORLD
            )

    def headings(self, done: Callable[[list[tuple[int, str]]], None]) -> None:
        def got(text: Any) -> None:
            try:
                done([(int(n), str(t)) for n, t in json.loads(text)])
            except (TypeError, ValueError):
                done([])

        if self.page:
            code = script("outline.js").replace("TO", "-1").strip().rstrip(";")
            self.page.runJavaScript(f"JSON.stringify({code})", APP_WORLD, got)

    def go_to_heading(self, i: int) -> None:
        if self.page and self.view:
            self.view.setFocus()
            self.page.runJavaScript(script("outline.js").replace("TO", str(i)), APP_WORLD)

    def pick(self, done: Callable[[str], None]) -> None:
        """The person points at something on the page. The answer is a style selector for it, or empty."""
        if self.view:
            self.view.setFocus()
        self._ask_slowly(script("pick.js"), lambda x: done(x if isinstance(x, str) else ""))

    def hide_now(self, selector: str) -> None:
        self._style("picked", selector + "{display:none!important}")

    def show_again(self) -> None:
        self._style("picked", "")
        self.reload()

    def _style(self, name: str, css: str) -> None:
        if self.page:
            self.page.runJavaScript(f"window.__bebrow&&__bebrow.style({json.dumps(name)},{json.dumps(css)})", APP_WORLD)

    def _hide_leftovers(self) -> None:
        """Second look once the page has its elements: general rules for the names it uses."""
        url = self.url.toString()
        blocker = self.context.blocker
        if not self.page or self.level is not Level.LIVE:
            return
        if not self.context.settings.blocking_on(self.host) or not blocker.page_css(url)[1]:
            return

        def got(answer: Any) -> None:
            names = parse_answer(answer)
            if self.page and names and self.url.toString() == url:
                css = blocker.css_for_names(url, list(names.get("classes", ())), list(names.get("ids", ())))
                if css:
                    self.page.runJavaScript(f"window.__bebrow&&__bebrow.style('ads2',{json.dumps(css)})", APP_WORLD)

        self.page.runJavaScript("window.__bebrow?__bebrow.names():null", APP_WORLD, got)

    def _say_no(self, page: int) -> None:
        """Answers the page's cookie notice with no, for those who want that."""
        answers, many, frames, went = self.context.answers, -1, set[str](), False
        main = QWebEngineScript.ScriptWorldId.MainWorld.value

        def here() -> bool:
            return (
                self.page is not None
                and self._pages == page
                and self.level is Level.LIVE
                and self.url.scheme() in ("http", "https")
            )

        def started() -> None:
            nonlocal went
            if not went:
                went = True
                url, times, at = self._noes
                again = url == self.url.toString() and time.monotonic() - at < 60
                self._noes = (self.url.toString(), times + 1 if again else 1, time.monotonic())

        def ask_frames(frame: Any) -> None:
            for child in frame.children():
                url = child.url().toString()
                if url not in frames and (code := answers.in_frame(url)):
                    frames.add(url)
                    child.runJavaScript(code, main)
                    started()
                ask_frames(child)

        def got(answer: Any) -> None:
            nonlocal many
            look = parse_answer(answer)
            if went or not look or not here():
                return
            many = int(look["many"])
            if code := answers.page(self.host, look["names"], bool(look["refuses"]), bool(look["hint"])):
                self.page.runJavaScript(code, main, lambda yes: started() if yes is True else None)

        def look_now() -> None:
            if went or not here() or not self.context.settings.blocking_on(self.host):
                return
            url, times, at = self._noes
            if url == self.url.toString() and times >= 2 and time.monotonic() - at < 60:
                return  # a site that asks again after every no is left alone
            ask_frames(self.page.mainFrame())
            if not went:
                self.page.runJavaScript(f"JSON.stringify({answers.probe(many)})", main, got)

        for ms in LOOKS:
            QTimer.singleShot(ms, self, look_now)

    # -- sleeping ---------------------------------------------------------------

    def check_unsaved(self, then: Callable[[bool], None]) -> None:
        """Ask the page (and its frames) about unsaved text and calls, then report if it may sleep."""
        if not self.page or self.level is not Level.LIVE:
            then(True)
            return
        waiting = [0]
        found = {"form": False, "files": False, "call": False}
        done = [False]

        def finish(certain: bool) -> None:
            if done[0]:
                return
            done[0] = True
            self.form, self.files, self.call = found["form"], found["files"], found["call"]
            then(certain and not any(found.values()))

        def answer(text: Any) -> None:
            state = parse_answer(text)
            for key in found:
                found[key] |= bool(state.get(key))
            waiting[0] -= 1
            if waiting[0] == 0:
                finish(True)

        def ask(frame: Any) -> None:
            waiting[0] += 1
            frame.runJavaScript("window.__bebrow?__bebrow.state():null", APP_WORLD, answer)
            for child in frame.children():
                ask(child)

        ask(self.page.mainFrame())
        # A page that does not answer may be busy with something. Leave it alone.
        QTimer.singleShot(2000, self, lambda: finish(False))

    def freeze(self, reason: str = "") -> bool:
        if not self.page or self.level is not Level.LIVE or self.visible:
            return False
        self.page.setLifecycleState(State.Frozen)
        if self.page.lifecycleState() != State.Frozen:
            return False
        self.level = Level.FROZEN
        self.sleep_reason = reason
        self.busy_since = None
        self.changed.emit(self)
        return True

    def discard(self, reason: str = "") -> bool:
        if not self.page or self.level is Level.ASLEEP or self.visible:
            return False
        self._scroll = self.page.scrollPosition()
        self.page.setLifecycleState(State.Discarded)
        if self.page.lifecycleState() != State.Discarded:
            return False
        # A shared process stays for the other tabs, so nothing can be claimed for it.
        self.freed = self.cost.memory if self.cost.shared_by == 1 else 0
        self.level = Level.ASLEEP
        self.sleep_reason = reason
        self.loading = False
        self.cost = Cost()
        self.busy_since = None
        self.changed.emit(self)
        return True

    def wake(self) -> None:
        self.last_active = time.monotonic()
        self.form = self.files = self.call = False
        if self.page is None:
            self.ensure_page()
        elif self.level is not Level.LIVE:
            self.page.setLifecycleState(State.Active)  # reloads by itself if it was discarded
            self.level = Level.LIVE
            self.freed = 0
            self.sleep_reason = ""
        self.changed.emit(self)

    def set_visible(self, on: bool) -> None:
        self.visible = on
        self.last_active = time.monotonic()
        if on:
            self.busy_since = None
            self.wake()

    # -- signals from the page ---------------------------------------------------

    def _on_title(self, title: str) -> None:
        if self.level is Level.ASLEEP:
            return
        if title and title != self.url.toString():
            self.title = title
            if not self.private:
                self.context.library.set_title(self.url.toString(), title)
        self.changed.emit(self)

    def _on_icon(self, icon: QIcon) -> None:
        if not icon.isNull() or self.level is Level.LIVE:
            self._icon = icon
            url = self.url.toString()
            web = url.startswith(("http://", "https://")) and not self.private and not self.problem
            if web and self.context.icons.keep(url, icon):
                self.context.icons_changed.emit()
            self.changed.emit(self)

    @property
    def icon(self) -> QIcon:
        """The page's own small picture, or the one kept from last time."""
        if self._icon.isNull() and not self.private:
            return self.context.icons.of(self.url.toString())
        return self._icon

    def _on_url(self, url: QUrl) -> None:
        if url.isEmpty() or url.toString() == "about:blank" and not self.url.isEmpty():
            return
        self.url = url
        self._history_stale = True
        address = url.toString().split("#")[0]
        if address != self._visited:
            self._visited = address
            self.context.visited(self)
        self.address_changed.emit(self)
        self.changed.emit(self)

    # -- only with encryption ------------------------------------------------------

    def _raise_to_https(self, request: QWebEngineNavigationRequest) -> bool:
        """True when the visit was stopped, to be made with encryption instead or decided by the person."""
        url = request.url()
        prefs = self.context.settings
        plain = url.scheme() == "http" and not is_local(url.host()) and url.host() not in self.context.unencrypted
        if not prefs["https_only"] or not plain:
            if url != self._raised:
                self._raised = QUrl()
            return False
        safe = QUrl(url)
        safe.setScheme("https")
        if safe.port() == 80:
            safe.setPort(-1)
        T = QWebEngineNavigationRequest.NavigationType
        again = (
            request.navigationType() not in (T.RedirectNavigation, T.FormSubmittedNavigation) and safe != self._raised
        )
        self._raised = safe if again else QUrl()
        QTimer.singleShot(0, self, lambda: self.load(safe) if again else self._not_encrypted(safe))
        return True

    def _not_encrypted(self, safe: QUrl) -> None:
        self.url = safe
        self.stop()
        text = (
            f"What you read and type at {safe.host()} could be seen and changed on the way. "
            "You chose to open sites only with encryption."
        )
        self.show_problem(Problem("open", "This site has no encrypted connection", text, "", safe))

    def _on_navigation(self, request: QWebEngineNavigationRequest) -> None:
        if request.url().scheme() not in OWN_SCHEMES:  # mailto:, tel:, or worse: another program's business
            request.reject()
            self.context.other_program(self, request.url())
            return
        if request.isMainFrame() and self._raise_to_https(request):
            request.reject()
            return
        if request.isMainFrame():
            if self.local_files and request.navigationType() != request.NavigationType.ReloadNavigation:
                self.local_files = False  # the yes was for one page
                self.page.settings().setAttribute(Attr.LocalContentCanAccessFileUrls, False)
            self.posted = request.hasFormData()
            self.reader = self.caret = self.aloud = False
            self._waiting = None
            self.messages, self.silenced = 0, False
            self._apply_site_settings(request.url())
            for p in self.permissions:
                p.deny()
            self.permissions.clear()
            self.left.emit(self)
        request.accept()

    def _on_load_started(self) -> None:
        self.loading, self.progress = True, 0
        self._loading_since = time.monotonic()
        self.blocked = 0
        self.blocked_hosts = {}
        self.clear_problem()
        self._pages += 1
        if self.context.settings["cookie_notices"] == "no":
            self._say_no(self._pages)
        self.changed.emit(self)

    def _on_progress(self, percent: int) -> None:
        if percent - self.progress >= 10 or percent == 100:
            self.progress = percent
            self.changed.emit(self)

    def _on_loading(self, info: QWebEngineLoadingInfo) -> None:
        if info.status() != QWebEngineLoadingInfo.LoadStatus.LoadFailedStatus:
            return
        if info.errorCode() in (ABORTED, 0) or self.problem:
            return
        http = info.errorDomain() == QWebEngineLoadingInfo.ErrorDomain.HttpStatusCodeDomain
        if http:  # the server answered with its own error page; let it show
            return
        D = QWebEngineLoadingInfo.ErrorDomain
        if self._raised.isValid() and info.url() == self._raised and info.errorDomain() != D.DnsErrorDomain:
            self._raised = QUrl()
            self._not_encrypted(info.url())
            return
        host = info.url().host() or "This page"
        text = {
            QWebEngineLoadingInfo.ErrorDomain.DnsErrorDomain: f"No site was found at {host}. Check the spelling.",
            QWebEngineLoadingInfo.ErrorDomain.CertificateErrorDomain: f"{host} did not offer a secure connection.",
        }.get(info.errorDomain(), f"{host} did not answer, or this computer is offline.")
        self.show_problem(Problem("load", "This page did not load", text, info.errorString(), info.url()))

    def _on_load_finished(self, ok: bool) -> None:
        self.loading = False
        self._history_stale = True
        if ok:
            self._hide_leftovers()
            QTimer.singleShot(1500, self, self._hide_leftovers)
            if self.url.isLocalFile() and not self.local_files:
                self._look_for_neighbours()
            if self._scroll and (self._scroll.y() or self._scroll.x()):
                self._restore_scroll(self._scroll, 6)
            self._scroll = None
        self.changed.emit(self)

    def _look_for_neighbours(self) -> None:
        """Does this local page want pictures, styles or scripts from files next to it?"""
        code = (
            "[...document.querySelectorAll('img[src],script[src],link[rel~=stylesheet],iframe[src],source[src]')]"
            ".some(e=>(e.src||e.href).startsWith('file:'))"
        )
        assert self.page
        self.page.runJavaScript(code, APP_WORLD, lambda yes: yes is True and self.context.wants_neighbours(self))

    def allow_neighbours(self) -> None:
        self.local_files = True
        if self.page:
            self.page.settings().setAttribute(Attr.LocalContentCanAccessFileUrls, True)
            self.reload()

    def _restore_scroll(self, where: QPointF, tries: int) -> None:
        if not self.page or self.level is not Level.LIVE or tries <= 0:
            return

        def check(y: Any) -> None:
            if isinstance(y, (int, float)) and abs(y - where.y()) > 4:
                QTimer.singleShot(250, self, lambda: self._restore_scroll(where, tries - 1))

        self.page.runJavaScript(f"scrollTo({where.x()},{where.y()});scrollY", APP_WORLD, check)

    def _on_crash(self, status: QWebEnginePage.RenderProcessTerminationStatus, code: int) -> None:
        if status == QWebEnginePage.RenderProcessTerminationStatus.NormalTerminationStatus:
            return
        self.level = Level.LIVE
        self.show_problem(
            Problem(
                "crash",
                "This tab stopped working",
                "The page's process ended. Your other tabs are not affected.",
                f"{status.name}, code {code}",
                self.url,
            )
        )

    def _on_certificate(self, error: QWebEngineCertificateError) -> None:
        # There is deliberately no way past this, for the person or for the page.
        error.rejectCertificate()
        if error.isMainFrame() and self._raised.isValid() and error.url() == self._raised:
            self._raised = QUrl()  # it was never offered as an encrypted site
            self._not_encrypted(error.url())
        elif error.isMainFrame():
            self.show_problem(
                Problem(
                    "certificate",
                    "The connection to this site is not safe",
                    f"{error.url().host()} could not prove that it is the real site, so BeBrow did not open it. "
                    "Someone may be intercepting the connection, the site's certificate may be out of date, "
                    "or this computer's clock may be wrong.",
                    error.description(),
                    error.url(),
                )
            )

    def _on_permission(self, permission: QWebEnginePermission) -> None:
        kept = None if self.private else self.context.kept_answer(permission)
        if kept is not None:
            permission.grant() if kept else permission.deny()
            return
        self.permissions.append(permission)
        self.asks.emit(self)

    def page_says(self, kind: str, origin: QUrl, text: str, default: str = "") -> tuple[bool, str]:
        """Show a page's message and return the answer. A tab in the background may not interrupt,
        and a page that keeps on talking can be told to stop."""
        # The engine's own question when a page with unsaved work is closed or left. Never a dead end.
        leaving = kind == "confirm" and text.startswith("Are you sure you want to leave this page?")
        if self.silenced or not (self.visible or leaving):
            return leaving, ""
        self.messages += 1
        ok, answer, silence = self.context.page_dialog(self, kind, origin, text, default, self.messages > 1)
        self.silenced = silence
        self.stayed = kind == "confirm" and not ok
        return ok, answer

    # -- actions -----------------------------------------------------------------

    def set_muted(self, on: bool) -> None:
        if self.page:
            self.page.setAudioMuted(on)

    def set_zoom(self, factor: float) -> None:
        factor = min(5.0, max(0.25, round(factor, 2)))
        if self.page:
            self.page.setZoomFactor(factor)
            if self.host and not self.private:
                same = abs(factor - self.usual_zoom) < 0.005
                self.context.settings.set_site(self.host, "zoom", None if same else factor)
            self.changed.emit(self)

    def toggle_reader(self, failed: Callable[[], None]) -> None:
        if not self.page:
            return
        if self.reader:
            self.reload()
            return

        def done(result: Any) -> None:
            if result == "ok":
                self.reader = True
                self.changed.emit(self)
            else:
                failed()

        self.page.runJavaScript(script("Readability.js") + ";\n" + script("reader.js"), APP_WORLD, done)

    def dispose(self) -> None:
        """Let go of the page now, not at some later garbage collection."""
        for p in self.permissions:
            p.deny()
        self.permissions.clear()
        if self.opener:
            self.opener.children_open -= 1
            self.opener = None
        view, page = self.view, self.page
        self.view = self.page = None
        self.level = Level.ASLEEP
        if view:
            view.hide()
            view.setParent(None)
        if page:
            page.deleteLater()
        if view:
            view.deleteLater()

    # -- saving ------------------------------------------------------------------

    def to_dict(self) -> dict[str, Any]:
        if self.page and self._history_stale:
            data = QByteArray()
            stream = QDataStream(data, QIODevice.OpenModeFlag.WriteOnly)
            stream << self.page.history()
            self._history = bytes(data.data())
            self._history_stale = False
        out: dict[str, Any] = {"url": self.url.toString(), "title": self.title}
        if self.pinned:
            out["pinned"] = True
        if self.group:
            out["group"] = self.group.to_dict()
        if self._history:
            out["history"] = base64.b64encode(self._history).decode("ascii")
        return out

    def from_dict(self, data: dict[str, Any]) -> None:
        self.url = QUrl(str(data.get("url", "")))
        self.title = str(data.get("title", ""))
        self.pinned = data.get("pinned") is True
        try:
            self._history = base64.b64decode(data["history"], validate=True) if data.get("history") else None
        except (ValueError, TypeError):
            self._history = None
