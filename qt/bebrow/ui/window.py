"""The browser window: puts the parts together and carries out what people ask for."""

from __future__ import annotations

import os
import sqlite3
import sys
import time
from collections.abc import Callable
from pathlib import Path
from typing import TYPE_CHECKING, Any
from urllib.parse import quote_plus

from PySide6.QtCore import QDate, QEvent, QLocale, QPoint, QSize, Qt, QTimer, QUrl
from PySide6.QtGui import QAction, QCloseEvent, QDesktopServices, QGuiApplication, QIcon, QKeySequence
from PySide6.QtNetwork import QAuthenticator
from PySide6.QtPrintSupport import QPrintDialog, QPrinter
from PySide6.QtWebEngineCore import (
    QWebEngineContextMenuRequest,
    QWebEngineNewWindowRequest,
    QWebEnginePage,
    QWebEnginePermission,
)
from PySide6.QtWebEngineWidgets import QWebEngineView
from PySide6.QtWidgets import (
    QApplication,
    QFileDialog,
    QHBoxLayout,
    QInputDialog,
    QMainWindow,
    QMenu,
    QMessageBox,
    QStackedWidget,
    QToolButton,
    QVBoxLayout,
    QWidget,
)

from bebrow import APP_NAME, bookmarks_file, profiles, tidy
from bebrow.context import RIGHT_NAMES
from bebrow.extensions import add_with_question
from bebrow.links import clean
from bebrow.settings import SEARCH_ENGINES, may_keep, site_key
from bebrow.shortcuts import sequence
from bebrow.sleep import Level
from bebrow.storage import Entry
from bebrow.tab import Tab
from bebrow.ui import theme
from bebrow.ui.addressbar import AddressBar
from bebrow.ui.bookmarks import BookmarkBar, EditBookmark
from bebrow.ui.extras import SPEEDS, CommandSearch, Extras
from bebrow.ui.groups import Groups
from bebrow.ui.panel import Panel
from bebrow.ui.parts import FindBar, InfoBar, NewTab, Notice, TabSearch, Toast, label, tip, tool
from bebrow.ui.split import Pair, Split
from bebrow.ui.tabstrip import TabStrip
from bebrow.urls import display_url, human_bytes, is_local, origin_of, parse_input, shown_host, site_of

if TYPE_CHECKING:
    from bebrow.context import Context

Ask = QWebEnginePermission.PermissionType
PERMISSION_WORDS = {
    Ask.MediaAudioCapture: "use your microphone",
    Ask.MediaVideoCapture: "use your camera",
    Ask.MediaAudioVideoCapture: "use your camera and microphone",
    Ask.Geolocation: "know your location",
    Ask.Notifications: "show notifications",
    Ask.MouseLock: "lock your mouse pointer",
    Ask.DesktopVideoCapture: "see your screen",
    Ask.DesktopAudioVideoCapture: "see your screen and hear your sound",
    Ask.ClipboardReadWrite: "read and change what you have copied",
    Ask.LocalFontsAccess: "list the fonts on this computer",
}
Action = QWebEnginePage.WebAction
WEB = ("http", "https")
MAC = sys.platform == "darwin"
PASSING_MS = 250


class PageArea(QStackedWidget):
    """Holds the pages. Messages float over it."""

    def __init__(self, parent: QWidget) -> None:
        super().__init__(parent)
        self.toast = Toast(self)
        self.status = label("", "status")
        self.status.setParent(self)
        self.status.hide()

    def resizeEvent(self, event: Any) -> None:
        super().resizeEvent(event)
        self.toast.place()
        for bar in self.findChildren(FindBar):
            bar.place()
        self.status.move(0, self.height() - self.status.height())

    def show_status(self, text: str) -> None:
        if not text:
            self.status.hide()
            return
        width = min(620, self.width() - 40)
        self.status.setText(self.status.fontMetrics().elidedText(text, Qt.TextElideMode.ElideMiddle, width - 24))
        self.status.adjustSize()
        self.status.move(0, self.height() - self.status.height())
        self.status.show()
        self.status.raise_()


NO_ROOM = (
    "BeBrow cannot save your tabs, history and settings. The disk may be full, or another program holds BeBrow's files."
)


class Window(QMainWindow, Groups, Split, Extras):
    def __init__(self, context: Context, private: bool = False, site: str = "") -> None:
        super().__init__()
        self.context = context
        self.private = private
        self.site = site  # the address of the site that has this window for itself
        self.tabs: list[Tab] = []
        self.current: Tab | None = None
        self.closed: list[tuple[int, dict[str, Any]]] = []
        self.palette_ = theme.current(context.settings["theme"])
        self._full: Any = None
        self._was_maximized = False
        self._closing = False
        self._unsent: Tab | None = None  # the tab we asked about before closing it
        self._may_close = False
        self.setWindowTitle(APP_NAME)
        self.setWindowIcon(theme.app_icon())
        self.setMinimumSize(520, 380)
        self._question: Any = None
        self._other_program = False
        self.place()
        self.setAcceptDrops(True)
        self._build()
        self._actions()
        self.context.manager.measured.connect(self._figures)
        self.context.manager.slept.connect(self._slept)  # a lambda would outlive the window
        self.context.manager.quieted.connect(self._quieted)
        self.context.blocked_changed.connect(self._blocked)
        self.context.downloads.started.connect(self._download_started)
        self.context.downloads.finished.connect(self._download_finished)
        self.context.downloads.changed.connect(self._download_button)
        self.context.settings.changed.connect(self._setting_changed)
        self.context.icons_changed.connect(self._icons_changed)
        QApplication.instance().focusChanged.connect(self._focus_moved)  # type: ignore[union-attr]

    @property
    def kept(self) -> bool:
        """Its tabs come back at the next start."""
        return not self.private and not self.site

    # -- building ------------------------------------------------------------------

    def _build(self) -> None:
        old = self.centralWidget()
        root = QWidget()
        self.strip = TabStrip()
        self.strip.private = self.private
        self.strip.describe = self._describe
        self.strip.picked.connect(self.show_tab)
        self.strip.close_asked.connect(self.ask_close)
        self.strip.new_asked.connect(lambda: self.new_tab())
        self.strip.all_asked.connect(lambda: self.search.open())
        self.strip.moved.connect(self._move_tab)
        self.strip.menu_asked.connect(self.tab_menu)
        self.strip.group_asked.connect(self.toggle_group)
        self.strip.group_menu_asked.connect(self.group_menu)
        self.strip.group_moved.connect(self.move_group)

        self.bar = QWidget()
        self.bar.setObjectName("toolbar")
        self.bar.setAttribute(Qt.WidgetAttribute.WA_StyledBackground)
        self.bar.setFixedHeight(theme.S["toolbar"])
        self.address = AddressBar(self)
        self.address.go.connect(self._go)
        self.address.switch_to.connect(self.go_to_tab)

        self.marks = BookmarkBar(self)
        self.infobar = InfoBar(self)
        self.area = PageArea(self)
        self.area.setMinimumWidth(120)  # so the side panel fits beside it in a narrow window
        self.newtab = NewTab(self)
        self.newtab.go.connect(lambda t: self._go(t, False))
        self.notice = Notice(self)
        self.notice.retry.connect(lambda: self.current and self.current.reload())
        self.notice.leave.connect(self._leave_problem)
        self.notice.insecure.connect(self._try_http)
        self.area.addWidget(self.newtab)
        self.area.addWidget(self.notice)
        self.pair = Pair(self)
        self.pair.splitterMoved.connect(self._divided)
        self.area.addWidget(self.pair)
        self.area.toast.time = lambda: self.context.settings["message_time"]
        self.findbar = FindBar(self)
        self.search = TabSearch(self)
        self.command_search = CommandSearch(self)
        self.panel: Panel | None = None

        self._toolbar()
        middle = QVBoxLayout()
        middle.setContentsMargins(0, 0, 0, 0)
        middle.setSpacing(0)
        middle.addWidget(self.bar)
        middle.addWidget(self.marks)
        middle.addWidget(self.infobar)
        self.body = QHBoxLayout()
        self.body.setContentsMargins(0, 0, 0, 0)
        self.body.setSpacing(0)
        pages = QVBoxLayout()
        pages.setSpacing(0)
        pages.addWidget(self.area, 1)
        self.body.addLayout(pages, 1)
        middle.addLayout(self.body, 1)
        self.outer = QVBoxLayout(root) if self.context.settings["tab_layout"] == "top" else QHBoxLayout(root)
        self.outer.setContentsMargins(0, 0, 0, 0)
        self.outer.setSpacing(0)
        side = self.context.settings["tab_layout"] == "side"
        self.strip.set_side(side)
        self.strip.setVisible(not self.site)
        self.outer.addWidget(self.strip)
        self.outer.addLayout(middle, 1)
        self.setCentralWidget(root)
        if old:
            old.deleteLater()
        self._paint_theme()
        if self.context.manager.snapshot.total:
            self._figures()

    def _toolbar(self) -> None:
        row = QHBoxLayout(self.bar)
        row.setContentsMargins(6, 0, 6, 0)
        row.setSpacing(2)
        c = self.palette_
        self.b_back = tool(self.bar, "back", "Back", c.ink, lambda: self._page(Action.Back), "Alt+Left")
        self.b_forward = tool(self.bar, "forward", "Forward", c.ink, lambda: self._page(Action.Forward), "Alt+Right")
        self.b_reload = tool(self.bar, "reload", "Reload", c.ink, self._reload_or_stop, "Ctrl+R")
        self.b_site = tool(self.bar, "tune", "Choices for this site", c.ink, self.site_menu)
        self.b_star = tool(self.bar, "star", "Bookmark this page", c.ink, self.toggle_bookmark, "Ctrl+D")
        self.b_shield = QToolButton(self.bar)
        self.b_shield.setObjectName("shield")
        self.b_shield.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
        self.b_shield.setIconSize(QSize(15, 15))
        self.b_shield.clicked.connect(self.toggle_blocking)
        self.b_meter = QToolButton(self.bar)
        self.b_meter.setObjectName("meter")
        self.b_meter.setToolTip(tip("What tabs cost", "Shift+Esc"))
        self.b_meter.setAccessibleName("What tabs cost")
        self.b_meter.setText("…")
        self.b_meter.clicked.connect(lambda: self.toggle_panel("costs"))
        self.b_down = tool(self.bar, "download", "Downloads", c.ink, lambda: self.toggle_panel("downloads"), "Ctrl+J")
        self.b_menu = tool(self.bar, "menu", "Menu", c.ink, self._main_menu)
        for w in (self.b_back, self.b_forward, self.b_reload):
            row.addWidget(w)
        row.addSpacing(4)
        self.address.setFixedHeight(theme.S["field"])
        self.address.hold(self.b_site, self.b_shield, self.b_star)
        row.addWidget(self.address, 1)
        self.site_name = label("", "soft")
        self.mark = label("Private" if self.private else profiles.mine, "soft")
        self.mark.setVisible(bool(self.mark.text()))
        if self.site:
            self.address.hide()
            row.addWidget(self.site_name, 1)
        row.addSpacing(4)
        row.addWidget(self.mark)
        row.addSpacing(4)
        for w in (self.b_meter, self.b_down, self.b_menu):
            row.addWidget(w)

    def _paint_theme(self) -> None:
        c = self.palette_
        self.strip.palette_ = c
        self.strip.show_cost = self.context.settings["show_tab_cost"]
        self.strip.still = self.context.settings["less_motion"]
        for b, name in ((self.b_back, "back"), (self.b_forward, "forward")):
            b.setIcon(theme.icon(name, c.ink, disabled=c.faint))

    def apply_theme(self) -> None:
        """Rebuild the widgets in the new colours, keeping the tabs and pages as they are."""
        self.palette_ = theme.current(self.context.settings["theme"])
        self.pair.clear_to(self.area)
        for t in self.tabs:
            if t.view:
                self.area.removeWidget(t.view)
                t.view.setParent(None)
        kind = self.panel.kind if self.panel and self.panel.isVisible() else ""
        self._build()
        for t in self.tabs:
            if t.view:
                self.area.addWidget(t.view)
        self._show_current()
        if kind:
            self.toggle_panel(kind)

    def _actions(self) -> None:
        self._key_actions: dict[str, QAction] = {}

        def on(keys: list[QKeySequence], do: Any) -> QAction:
            a = QAction(self)
            a.setShortcuts(keys)
            a.triggered.connect(lambda _=False: do())
            self.addAction(a)
            return a

        for n in range(1, 10):
            on([QKeySequence(f"Ctrl+{n}")], lambda n=n: self._nth(-1 if n == 9 else n - 1))
        on([QKeySequence("Esc")], self._escape)
        for ident, do in self.key_commands().items():
            self._key_actions[ident] = on([], do)
        self._set_keys()

    def key_commands(self) -> dict[str, Any]:
        """What the commands of shared/rules/keys.json do here."""

        def tab(do: Any) -> Any:
            return lambda: self.current and do(self.current)

        def web(do: Any) -> Any:
            return lambda: self.current and self.current.url.scheme() in WEB and do()

        app = self.app()
        return {
            "new_tab": lambda: self.new_tab(),
            "new_window": lambda: app.new_window(),
            "private_window": lambda: app.new_window(private=True),
            "close_tab": tab(self.ask_close),
            "close_window": self.close,
            "reopen_tab": self.reopen,
            "next_tab": lambda: self._step(1),
            "previous_tab": lambda: self._step(-1),
            "search_tabs": lambda: self.search.open(),
            "duplicate_tab": tab(self.duplicate),
            "pin_tab": tab(self._pin),
            "group_tab": tab(lambda t: self.edit_group(self.new_group([t]))),
            "mute_tab": self.toggle_mute,
            "sleep_others": self.sleep_others,
            "costs": lambda: self.toggle_panel("costs"),
            "address": self.focus_address,
            "next_part": self.focus_address,
            "back": lambda: self._page(Action.Back),
            "forward": lambda: self._page(Action.Forward),
            "home": lambda: self.new_tab(),
            "reload": tab(lambda t: t.reload()),
            "reload_all": tab(lambda t: t.reload(True)),
            "find": self.findbar_open,
            "find_next": lambda: self.findbar.search(False),
            "find_previous": lambda: self.findbar.search(True),
            "zoom_in": lambda: self.zoom(1),
            "zoom_out": lambda: self.zoom(-1),
            "zoom_usual": lambda: self.zoom(0),
            "full_screen": self.toggle_full_screen,
            "bookmark": self.toggle_bookmark,
            "bookmark_all": self.bookmark_all,
            "read_later": self.read_later,
            "bookmarks": lambda: self.toggle_panel("bookmarks"),
            "bookmarks_bar": lambda: self._toggle("bookmarks_bar"),
            "history": lambda: self.toggle_panel("history"),
            "downloads": lambda: self.toggle_panel("downloads"),
            "split": self.toggle_split,
            "swap_sides": self.swap_sides,
            "other_side": self.other_half,
            "reader": self.toggle_reader,
            "read_aloud": self.read_aloud,
            "headings": self.headings,
            "hints": self.show_hints,
            "caret": self.toggle_caret,
            "dark_pages": lambda: self._toggle("dark_pages"),
            "lite": lambda: self._toggle("lite_mode"),
            "video_faster": lambda: self.video_speed(1),
            "video_slower": lambda: self.video_speed(-1),
            "translate": lambda: self.can_translate() and self.translate(),
            "copy_clean": web(lambda: self.copy_clean(self.current.url.toString())),
            "qr": web(self.show_qr),
            "save": self.save_page,
            "save_pdf": self.save_pdf,
            "print": self.print_page,
            "open_file": self.open_file,
            "source": self.view_source,
            "tools": self.dev_tools,
            "clear": self.clear_data,
            "settings": self.open_settings,
            "find_command": lambda: self.command_search.open(),
            "menu": self._main_menu,
            "quit": self.ask_quit,
        }

    def _set_keys(self) -> None:
        S = QKeySequence.StandardKey
        for ident, a in self._key_actions.items():
            keys = [sequence(k) for k in self.context.keys.every(ident)]
            if ident in ("back", "forward") and not self.context.keys.changed(ident):
                keys.append(QKeySequence(S.Back if ident == "back" else S.Forward))  # what this system uses for it
            # The same key with and without Shift, and as Qt names the place of "+" on many keyboards.
            keys += [QKeySequence("Ctrl+=")] if ident == "zoom_in" else []
            keys += [QKeySequence("Ctrl+|")] if ident == "swap_sides" and not self.context.keys.changed(ident) else []
            a.setShortcuts(list(dict.fromkeys(keys)))

    def view_source(self) -> None:
        tab = self.current
        if tab and tab.url.scheme() in ("http", "https"):
            self.new_tab(QUrl("view-source:" + tab.url.toString()), after=tab)

    @staticmethod
    def app() -> Any:
        return QApplication.instance().bebrow  # type: ignore[union-attr]

    # -- tabs -------------------------------------------------------------------------

    def _links(self, tab: Tab) -> list[tuple[Any, Any]]:
        return [
            (tab.changed, self._tab_changed),
            (tab.left, self.page_left),
            (tab.address_changed, self._address_changed),
            (tab.view_changed, self._view_changed),
            (tab.context_menu, self._page_menu),
            (tab.asks, self._asked),
        ]

    def _adopt(self, tab: Tab, index: int | None = None) -> None:
        for signal, slot in self._links(tab):
            signal.connect(slot)
        pinned = sum(1 for t in self.tabs if t.pinned)
        if index is None:
            index = len(self.tabs)
        index = min(index, pinned) if tab.pinned else max(index, pinned)
        self.tabs.insert(index, tab)
        if tab.group is None or tab.pinned:
            self.settle(tab)

    def make_tab(self) -> Tab:
        profile = self.context.private_profile() if self.private else self.context.profile
        return Tab(self.context, profile, self.private)

    def new_tab(self, url: QUrl | None = None, background: bool = False, after: Tab | None = None) -> Tab:
        if self.site and self.tabs:  # such a window has one tab. Everything else belongs into a window with tabs
            return self.app().elsewhere(url, background)
        tab = self.make_tab()
        index = self.tabs.index(after) + 1 if after in self.tabs else None
        if after and after in self.tabs and not after.pinned:
            tab.group = after.group
            if after.partner in self.tabs[index : index + 1]:
                index += 1  # not between two that show side by side
        self._adopt(tab, index)
        if url and not url.isEmpty():
            if background and not self.context.manager.room_for_one():
                tab.wait_with(url)
            else:
                tab.load(url)
        if background:
            self._sync()
            self.context.manager.nudge()
        else:
            self.show_tab(tab)
            if tab.blank:
                self.focus_address()
        self.app().save_soon()
        return tab

    def restore_tab(self, data: dict[str, Any], index: int | None = None) -> Tab:
        """The tab takes its place but its page is not made until someone looks at it."""
        tab = self.make_tab()
        tab.from_dict(data)
        if isinstance(data.get("group"), dict) and not tab.pinned:
            tab.group = self.group_from(data["group"])
        self._adopt(tab, index)
        if tab.group:
            self.gather()
        return tab

    def show_tab(self, tab: Tab, passing: bool = False) -> None:
        """``passing``: the person may be on the way to another tab, so a sleeping one gets a moment."""
        if tab not in self.tabs:
            return
        if self._full:
            self._leave_full_screen()
        before = self.current
        if tab.group and tab.group.closed:
            tab.group.closed = False
        if before is not tab:
            self.findbar.close_bar()
            self.search.hide()
            self.command_search.hide()
            if self._unsent:
                self._keep_open()
            if not tab.blank:  # picking a tab means wanting to use its page
                self.address.clearFocus()
        self.current = tab
        for old in (before, before.partner if before else None):
            if old and old not in (tab, tab.partner):
                old.set_visible(False) if old.page else setattr(old, "visible", False)
        self._show_current()
        if passing and not tab.awake and not tab.blank:
            tab.visible = True  # so it is not put to sleep, and drawn as the one in front
            QTimer.singleShot(PASSING_MS, self, lambda: self._arrive(tab))
        else:
            self._arrive(tab)

    def _arrive(self, tab: Tab) -> None:
        if tab is not self.current:
            return
        tab.set_visible(True)
        if self.beside:
            self.beside.set_visible(True)
        self._show_current()
        self.context.manager.nudge()
        self.app().save_soon()

    def _show_current(self) -> None:
        tab = self.current
        if not tab:
            return
        front: QWidget | None = None
        if tab.problem:
            self.notice.show_problem(tab, tab.problem)
            front = self.notice
        elif tab.view:
            front = tab.view
        elif tab.blank:
            self.newtab.refresh()
            front = self.newtab
        if front and self.beside:
            self._show_pair(front)
        elif front:
            self.pair.clear_to(self.area)
            if self.area.indexOf(front) < 0:
                self.area.addWidget(front)
            self.area.setCurrentWidget(front)
        if front is tab.view and front and not self.address.hasFocus():
            front.setFocus()
        self._show_question()
        self._sync()

    def _sync(self) -> None:
        """Bring the strip, buttons and title in line with the current tab."""
        self.strip.set_tabs(self.tabs, self.current)
        tab = self.current
        if not tab:
            return
        c = self.palette_
        self.setWindowTitle(f"{tab.label} - {APP_NAME}{' (private)' if self.private else ''}")
        history = tab.page.history() if tab.page else None
        if self.site:  # another site says who it is
            home = shown_host(QUrl(self.site))
            here = shown_host(tab.url)
            self.site_name.setText(tab.label if here in ("", home) else f"{tab.label}, on {here}")
        self.b_back.setEnabled(bool(history and history.canGoBack()))
        self.b_forward.setEnabled(bool(history and history.canGoForward()))
        self.b_reload.setIcon(theme.icon("stop" if tab.loading else "reload", c.ink))
        self.b_reload.setToolTip(tip("Stop", "Esc") if tab.loading else tip("Reload", "Ctrl+R"))
        self.address.show_url(tab.problem.url if tab.problem and not tab.problem.url.isEmpty() else tab.url)
        web = tab.url.scheme() in WEB
        self.b_site.setEnabled(web)
        here = tab.host in ("localhost", "127.0.0.1", "::1")
        secure = (tab.url.scheme() != "http" or here) and not (tab.problem and tab.problem.kind == "certificate")
        name = "globe" if tab.blank else "document" if not web or (here and secure) else "lock" if secure else "warning"
        self.b_site.setIcon(theme.icon(name, c.soft if secure else c.danger, disabled=c.soft))
        self.b_site.setToolTip(
            "This page comes from this computer. Choices for this site"
            if web and here
            else "Connection is encrypted. Choices for this site"
            if web and secure
            else "Connection is not encrypted. Choices for this site"
            if web
            else "Choices for this site"
        )
        self.b_star.setEnabled(web)
        self.refresh_star()
        self._shield()

    def _tab_changed(self, tab: Tab) -> None:
        if tab is self.current:
            self._sync()
        else:
            self.strip.refresh()

    def _address_changed(self, tab: Tab) -> None:
        if tab is self.current:
            self._sync()
        self.app().save_soon()

    def _view_changed(self, tab: Tab) -> None:
        if tab.view and self.area.indexOf(tab.view) < 0 and not self.pair.holds(tab.view):
            self.area.addWidget(tab.view)
        if tab is self.current or tab is self.beside:
            self._show_current()

    def go_to_tab(self, tab: Tab) -> None:
        w = self.context.window_of(tab)
        if w:
            w.show_tab(tab)
            if w is not self:
                w.raise_()
                w.activateWindow()

    def _move_tab(self, tab: Tab, index: int) -> None:
        self.tabs.remove(tab)
        self.tabs.insert(index, tab)
        self.settle(tab)
        if tab.partner:
            tab.partner.group = tab.group
        self.groups_changed(stays=tab)

    def ask_close(self, tab: Tab) -> None:
        """Close a tab, but not silently when text was typed into it that would be lost."""
        if tab not in self.tabs:
            return
        if self._unsent is tab or not tab.page or tab.level is not Level.LIVE or tab.problem:
            self.close_tab(tab)
            return

        def answered(_may_sleep: bool) -> None:
            if tab not in self.tabs:
                return
            if not tab.form:
                self._close_politely(tab)
                return
            self.show_tab(tab)
            self._unsent = tab
            self.infobar.ask(
                "You typed something on this page that has not been sent. Closing the tab loses it.",
                [("Close tab", lambda: self.close_tab(tab), False), ("Keep it open", self._keep_open, True)],
            )

        tab.check_unsaved(answered)

    def _close_politely(self, tab: Tab) -> None:
        """Let the page object, as editors do that have not saved yet. One that does not answer is closed."""
        page = tab.page
        if not page:
            self.close_tab(tab)
            return
        tab.stayed, before = False, tab.messages
        page.triggerAction(Action.RequestClose)  # comes back as close_requested when the page agrees

        def look_again() -> None:
            if tab in self.tabs and tab.page is page and tab.messages == before:
                self.close_tab(tab)

        QTimer.singleShot(1500, self, look_again)

    def move_out(self, tab: Tab) -> None:
        """Take the tab to a window of its own, page and all. Nothing reloads."""
        if tab not in self.tabs or len(self.tabs) < 2:
            return
        if tab is self.beside:
            self.end_split()
        self._part(tab)
        tab.group = None
        if tab is self.current:
            i = self.tabs.index(tab)
            self.show_tab(self.tabs[i + 1] if i + 1 < len(self.tabs) else self.tabs[i - 1])
        self.tabs.remove(tab)
        if tab.view:
            self.area.removeWidget(tab.view)
        for signal, slot in self._links(tab):
            signal.disconnect(slot)
        self._sync()
        new = self.app().new_window(private=self.private, blank=False)
        new.resize(self.size())
        new.adopt(tab)

    def adopt(self, tab: Tab) -> None:
        self._adopt(tab)
        self.show_tab(tab)

    def close_others(self, keep: Tab) -> None:
        self.close_these([t for t in self.tabs if t is not keep])

    def close_these(self, tabs: list[Tab], done: Callable[[], None] | None = None) -> None:
        """Close several at once. Pinned tabs and tabs with unsent text stay."""
        waiting = [t for t in tabs if t in self.tabs and not t.pinned]
        kept: list[Tab] = []

        def look(t: Tab) -> None:
            def answered(_may_sleep: bool) -> None:
                if t.form and t.page:
                    kept.append(t)
                else:
                    self.close_tab(t)
                waiting.remove(t)
                if waiting:
                    return
                if done:
                    done()
                if n := len(kept):
                    self.area.toast.say(f"{n} tab{'s' if n > 1 else ''} stayed open: text there has not been sent")

            t.check_unsaved(answered)

        for t in [*waiting]:
            look(t)

    # -- order among many tabs ---------------------------------------------------------------------

    def _loose(self) -> list[Tab]:
        return [t for t in self.tabs if not t.pinned]

    def _order(self) -> list[int]:
        return tidy.by_site(["" if t.blank else site_of(t.host) or t.url.toString() for t in self._loose()])

    def _doubles(self) -> list[Tab]:
        loose = self._loose()
        front = loose.index(self.current) if self.current in loose else -1
        return [loose[i] for i in tidy.twice(["" if t.blank else t.url.toString() for t in loose], front)]

    def _put(self, order: list[Tab]) -> None:
        self.tabs[:] = order
        self.gather()
        self._sync()
        self.app().save_soon()

    def same_sites_together(self) -> None:
        before, loose = list(self.tabs), self._loose()
        self._put([t for t in self.tabs if t.pinned] + [loose[i] for i in self._order()])

        def undo() -> None:
            self._put([t for t in before if t in self.tabs] + [t for t in self.tabs if t not in before])

        self.area.toast.say("Tabs of the same site are together", "Undo", undo)

    def close_doubles(self) -> None:
        had = {id(data) for _i, data in self.closed}

        def told() -> None:
            these = [one for one in self.closed if id(one[1]) not in had]
            if n := len(these):
                self.area.toast.say(f"{n} tab{'s' if n > 1 else ''} closed", "Undo", lambda: undo(these))

        def undo(these: list[tuple[int, dict[str, Any]]]) -> None:
            for one in reversed(these):
                if one in self.closed:
                    self.closed.remove(one)
                    self.restore_tab(one[1], one[0])
            self._sync()

        self.close_these(self._doubles(), told)

    def bookmark_all(self) -> None:
        """All pages of this window in a folder of their own, to be opened together again."""
        lib = self.context.library
        pages = {t.url.toString(): t.label for t in self.tabs if not t.blank and self.can_bookmark(t)}
        day = f"Tabs of {QLocale.c().toString(QDate.currentDate(), 'd MMMM')}"
        taken, folder, n = lib.folders(), day, 2
        while folder in taken:
            folder, n = f"{day} ({n})", n + 1
        # A page that is bookmarked already stays where the person put it.
        added = lib.import_bookmarks([Entry(u, name, time.time(), folder=folder) for u, name in pages.items()])
        if not added:
            self.area.toast.say("All of them are bookmarked already" if pages else "There is no page to bookmark")
            return

        def back() -> None:
            for e in lib.bookmarks_in_order():
                if e.folder == folder:
                    lib.remove_bookmark(e.url)
            self.app().marks_changed()

        self.app().marks_changed()
        text = f"{added} {'page' if added == 1 else 'pages'} in the folder “{folder}”"
        self.area.toast.say(text, "Undo", back, 8)

    # -- translation ---------------------------------------------------------------------------------

    def can_translate(self) -> bool:
        t = self.current
        return bool(t and not t.blank and t.url.scheme() in ("http", "https") and not is_local(t.host))

    def translate(self) -> None:
        """Google fetches the page itself and shows it translated. BeBrow sends it the address and nothing else, and
        only when asked to, so the menu says whose service it is."""
        if self.current and self.can_translate():
            code = QLocale.system().bcp47Name() or "en"
            code = (
                ("zh-TW" if "TW" in code or "Hant" in code else "zh-CN")
                if code.startswith("zh")
                else code.split("-")[0]
            )
            address = quote_plus(self.current.url.toString(QUrl.ComponentFormattingOption.FullyEncoded))
            url = QUrl.fromEncoded(f"https://translate.google.com/translate?sl=auto&tl={code}&u={address}".encode())
            self.new_tab(url, after=self.current)

    def _keep_open(self) -> None:
        self._unsent = None
        self.infobar.hide()
        self._show_question()
        self.focus_page()

    def close_tab(self, tab: Tab) -> None:
        if tab not in self.tabs:
            return
        if self._unsent is tab:
            self._keep_open()
        if self.site:
            QTimer.singleShot(0, self, self.close)
            return
        i = self.tabs.index(tab)
        if not tab.blank:
            self.closed.append((i, tab.to_dict()))
            del self.closed[:-100]
        beside = self.beside
        if tab is beside:
            self.end_split()
        self._part(tab)
        if tab is self.current:
            seen = self.seen_tabs()
            near = [t for t in self.tabs[i + 1 :] + self.tabs[:i][::-1] if t in seen]
            if beside:
                self.show_tab(beside)
            elif not near:
                self.new_tab()
            else:
                # Prefer a neighbour that is awake: closing a tab should not cost a reload.
                self.show_tab(next((t for t in near[:2] if t.awake), near[0]))
        self.tabs.remove(tab)
        if tab.view:
            self.area.removeWidget(tab.view)
        tab.dispose()
        tab.deleteLater()
        self._sync()
        self.app().save_soon()
        self.context.manager.nudge()
        self.context.manager.tidy_up()

    def reopen(self) -> None:
        if self.closed:
            i, data = self.closed.pop()
            self.show_tab(self.restore_tab(data, i))
        else:
            self.area.toast.say("No recently closed tabs in this window")

    def _fill_others(self, menu: QMenu) -> None:
        """For a site that does not work here."""
        from bebrow import other_browsers

        url = self.current.url if self.current else QUrl()
        menu.setEnabled(url.scheme() in ("http", "https"))
        address = bytes(url.toEncoded().data()).decode()

        def go(name: str, start: list[str]) -> None:
            if not other_browsers.open_in(start, address):
                self.area.toast.say(f"{name} did not start")

        for name, start in other_browsers.installed():
            menu.addAction(name, lambda n=name, s=start: go(n, s))
        if menu.isEmpty():
            menu.addAction("No other browser found").setEnabled(False)

    def fill_closed(self, menu: QMenu) -> None:
        """The tabs closed last, newest first. One of them comes back where it was."""

        def back(one: tuple[int, dict[str, Any]]) -> None:
            if one in self.closed:
                self.closed.remove(one)
                self.show_tab(self.restore_tab(one[1], one[0]))

        for one in self.closed[:-16:-1]:
            url = str(one[1].get("url") or "")
            text = str(one[1].get("title") or display_url(QUrl(url)))
            short = menu.fontMetrics().elidedText(text, Qt.TextElideMode.ElideRight, 360).replace("&", "&&")
            icon = QIcon() if self.private else self.context.icons.of(url)
            menu.addAction(
                theme.icon("globe", self.palette_.soft) if icon.isNull() else icon, short, lambda one=one: back(one)
            )
        if not self.closed:
            menu.addAction("No closed tabs in this window").setEnabled(False)

    def _step(self, by: int) -> None:
        seen = self.seen_tabs()
        if self.current in seen and len(seen) > 1:
            self.show_tab(seen[(seen.index(self.current) + by) % len(seen)], passing=True)

    def _nth(self, n: int) -> None:
        seen = self.seen_tabs()
        if -len(seen) <= n < len(seen):
            self.show_tab(seen[n])

    def sleep_others(self) -> None:
        for t in self.context.tabs():
            if not t.visible and t.awake and t.page:
                self.context.manager.sleep_now(t)
        QTimer.singleShot(700, self, self._figures)

    def _describe(self, tab: Tab) -> str:
        lines = [tab.label]
        if not tab.blank:
            lines.append(display_url(tab.url)[:90])
        m = self.context.manager
        if tab.blank:
            pass
        elif not tab.awake:
            why = f": {tab.sleep_reason}" if tab.sleep_reason else ". It loads when you open it"
            lines.append(f"Asleep{why}")
            if tab.freed:
                lines.append(f"Gave back about {human_bytes(tab.freed)}")
        else:
            if tab.cost.memory:
                share = f" (process shared by {tab.cost.shared_by} tabs)" if tab.cost.shared_by > 1 else ""
                lines.append(f"{human_bytes(tab.cost.memory)}, CPU {tab.cost.cpu:.0f}%{share}")
            if tab.level is Level.FROZEN:
                lines.append(f"Paused: {tab.sleep_reason}")
            elif m.why_awake(tab):
                lines.append(f"Kept awake: {m.why_awake(tab)}")
            if tab.blocked:
                lines.append(f"{tab.blocked} ads and trackers blocked")
        return "\n".join(lines)

    # -- going places -------------------------------------------------------------------

    def _go(self, text: str, new_tab: bool) -> None:
        url = parse_input(text, self.context.settings.search_url())
        if url.isEmpty():
            return
        bare = "://" not in text
        self.open_url(url, new_tab, bare and url.scheme() == "https")

    def open_url(self, url: QUrl, new_tab: bool = False, bare: bool = False) -> None:
        if new_tab or not self.current:
            self.new_tab(url)
        else:
            self.current.load(url, bare)
            self._show_current()
        self.focus_page()

    def search_name(self) -> str:
        key = self.context.settings["search_engine"]
        return "your search address" if key == "custom" else SEARCH_ENGINES[key][0]

    def focus_page(self) -> None:
        if self.current and self.current.view and not self.current.problem:
            self.current.view.setFocus()
        else:
            self.area.currentWidget().setFocus()

    def focus_address(self) -> None:
        self.address.setFocus(Qt.FocusReason.ShortcutFocusReason)
        self.address.selectAll()

    def _page(self, action: Action) -> None:
        t = self.current
        if t and t.page:
            t.clear_problem()
            t.page.triggerAction(action)

    def _reload_or_stop(self) -> None:
        if self.current:
            self.current.stop() if self.current.loading else self.current.reload()

    def _leave_problem(self) -> None:
        t = self.current
        if not t:
            return
        if t.page and t.page.history().canGoBack():
            t.clear_problem()
            t.page.triggerAction(Action.Back)
        else:
            self.close_tab(t)

    def _try_http(self) -> None:
        if self.current and self.current.problem:
            url = QUrl(self.current.problem.url)
            self.context.unencrypted.add(url.host())
            url.setScheme("http")
            self.open_url(url)

    def _escape(self) -> None:
        if self._full or self.isFullScreen():
            self._leave_full_screen()
        elif self._unsent:
            self._keep_open()
        elif self.findbar.isVisible():
            self.findbar.close_bar()
        elif self.current and self.current.aloud:
            self.current.steer("stop")
        elif self.current and self.current.loading:
            self.current.stop()

    def open_requested(self, tab: Tab, request: QWebEngineNewWindowRequest) -> None:
        D = QWebEngineNewWindowRequest.DestinationType
        if not request.isUserInitiated():
            url = request.requestedUrl()
            self.area.toast.say(
                f"{tab.host} tried to open a window", "Open it", lambda: self.new_tab(url, after=tab), 8
            )
            return
        if request.destination() == D.InNewBackgroundTab and not self.context.manager.room_for_one():
            self.new_tab(request.requestedUrl(), background=True, after=tab)
            return
        if self.site and request.destination() not in (D.InNewDialog, D.InNewWindow):  # log-ins in small windows stay
            self.new_tab(request.requestedUrl(), background=request.destination() == D.InNewBackgroundTab)
            return
        new = self.make_tab()
        at = self.tabs.index(tab) + 1 if tab in self.tabs else None
        if at is not None and not tab.pinned:
            new.group = tab.group
            at += tab.partner in self.tabs[at : at + 1]
        self._adopt(new, at)
        new.url = request.requestedUrl()
        if request.destination() in (D.InNewDialog, D.InNewWindow):  # as log-ins with another account do
            new.opener = tab
            tab.children_open += 1
        page = new._make_page()
        new._apply_site_settings(new.url)
        request.openIn(page)
        self.area.addWidget(new.view)
        if request.destination() == D.InNewBackgroundTab:
            self._sync()
            self.context.manager.nudge()
        else:
            self.show_tab(new)
        self.app().save_soon()

    # -- blocking and choices per site ----------------------------------------------------

    def _shield(self) -> None:
        t, c = self.current, self.palette_
        web = bool(t and t.url.scheme() in WEB)
        on = bool(t and web and self.context.settings.blocking_on(t.host))
        self.b_shield.setEnabled(web)
        self.b_shield.setIcon(
            theme.icon("shield" if on or not web else "shield-off", c.soft if on or not web else c.warn, 15)
        )
        self.b_shield.setText((str(t.blocked) if t.blocked else "") if t and on else "off" if web else "")
        self.b_shield.setVisible(web)
        self.b_star.setVisible(web)
        self.address.arrange()
        if t and web:
            host = site_key(t.host)
            tip = (
                f"{t.blocked} ads and trackers blocked on this page.\nClick to stop blocking on {host}."
                if on
                else f"Blocking is off on {host}.\nClick to turn it back on."
            )
        else:
            tip = "Ad and tracker blocking"
        self.b_shield.setToolTip(tip)
        self.b_shield.setAccessibleName(tip)

    def _blocked(self, tab: Tab) -> None:
        if tab is self.current:
            self._shield()

    def toggle_blocking(self) -> None:
        t, s = self.current, self.context.settings
        if not t or not t.host:
            return
        if not s["blocking"]:
            s["blocking"] = True
            s.set_site(t.host, "blocking", None)
        else:
            s.set_site(t.host, "blocking", False if s.blocking_on(t.host) else None)
        on = s.blocking_on(t.host)
        t.reload(True)  # past the cache, or scripts already in memory would run again unchecked
        self._sync()
        host = site_key(t.host)
        self.area.toast.say(f"Blocking is {'on' if on else 'off'} for {host}", "Undo", self.toggle_blocking)

    def site_menu(self) -> None:
        t, s = self.current, self.context.settings
        if not t or t.url.scheme() not in WEB:
            return
        host = site_key(t.host)
        menu = QMenu(self)
        title = menu.addAction(host)
        title.setEnabled(False)
        safe = menu.addAction(
            "This page comes from this computer"
            if t.host in ("localhost", "127.0.0.1", "::1")
            else "Connection is encrypted"
            if t.url.scheme() == "https"
            else "Connection is not encrypted. Others could read or change it"
        )
        safe.setEnabled(False)
        menu.addSeparator()

        def switch(text: str, on: bool, key: str, normal: bool) -> None:
            a = menu.addAction(text)
            a.setCheckable(True)
            a.setChecked(on)

            def flip(now: bool) -> None:
                s.set_site(t.host, key, None if now == normal else now)
                if key != "never_sleep":
                    t.reload(True)
                self._sync()

            a.triggered.connect(flip)

        switch("Block ads and trackers", s.blocking_on(t.host), "blocking", s["blocking"])
        switch("Allow JavaScript", s.javascript_on(t.host), "javascript", s["javascript"])
        switch("Lite mode (no autoplay, web fonts or large pictures)", s.lite_on(t.host), "lite", s["lite_mode"])
        switch("Never put this site to sleep", s.site(t.host, "never_sleep") is True, "never_sleep", False)
        if s["dark_pages"]:
            switch("Dark page", s.site(t.host, "dark") is not False, "dark", True)
        origin = origin_of(t.url)
        kept = {} if self.private else s.rights().get(origin, {})
        if kept:
            menu.addSeparator()
            for name, yes in kept.items():
                text = f"{'Always' if yes else 'Never'} allowed: {name}. Ask again next time"
                menu.addAction(text, lambda n=name: self._forget_kept(origin, n))
        granted = [p for p in t.profile.listPermissionsForOrigin(t.url) if p.state() != QWebEnginePermission.State.Ask]
        if granted:
            menu.addSeparator()
            for p in granted:
                word = PERMISSION_WORDS.get(p.permissionType(), p.permissionType().name)
                state = "May" if p.state() == QWebEnginePermission.State.Granted else "May not"
                menu.addAction(f"{state} {word}. Ask again next time", lambda p=p: self._forget_answer(p))
        if t.blocked_hosts:
            menu.addSeparator()
            sub = menu.addMenu(f"{t.blocked} blocked on this page")
            for h, n in sorted(t.blocked_hosts.items(), key=lambda x: -x[1])[:25]:
                sub.addAction(f"{h}  ({n})").setEnabled(False)
        menu.exec(self.b_site.mapToGlobal(QPoint(0, self.b_site.height() + 3)))

    def _forget_kept(self, origin: str, name: str) -> None:
        self.context.settings.set_right(origin, name, None)
        if name == "notifications":
            self.context.may_notify.discard(QUrl(origin).host())

    def _forget_answer(self, permission: QWebEnginePermission) -> None:
        if permission.permissionType() == Ask.Notifications:
            self.context.may_notify.discard(permission.origin().host())
        permission.reset()

    # -- questions from pages -----------------------------------------------------------

    def _asked(self, tab: Tab) -> None:
        if tab is self.current:
            self._show_question()

    def page_left(self, tab: Tab) -> None:
        """Another page came into the tab. The questions of the one before go."""
        if tab is not self.current:
            return
        if self._other_program:
            self._other_program = False
            self.infobar.hide()
        self._show_question()

    def _show_question(self) -> None:
        t = self.current
        if not t or not t.permissions:
            if self._question:
                self.infobar.hide()
            self._question = None
            return
        p = t.permissions[0]
        self._question = p
        word = PERMISSION_WORDS.get(p.permissionType(), "use " + p.permissionType().name)

        names = RIGHT_NAMES.get(p.permissionType(), ())
        origin = origin_of(p.origin())

        def answer(yes: bool, always: bool = False) -> None:
            if p in t.permissions:
                t.permissions.remove(p)
                for name in names if always else ():
                    self.context.settings.set_right(origin, name, yes)
                p.grant() if yes else p.deny()
                if yes and p.permissionType() == Ask.Notifications:
                    self.context.may_notify.add(p.origin().host())
            self._show_question()

        what = f"{shown_host(p.origin())} wants to {word}."

        def block() -> None:
            answer(False)
            self.area.toast.say("Blocked until you close BeBrow", "Always block", never, 8)

        def never() -> None:
            for name in names:
                self.context.settings.set_right(origin, name, False)

        if names and may_keep(origin) and not self.private:
            allow = [
                ("Allow this time", lambda: answer(True), False),
                ("Always allow", lambda: answer(True, True), False),
            ]
            self.infobar.ask(what, [("Block", block, False), *allow])
            return
        self.infobar.ask(
            f"{what} Your answer lasts until you close BeBrow.",
            [("Block", lambda: answer(False), False), ("Allow", lambda: answer(True), False)],
        )

    def other_program(self, tab: Tab, url: QUrl) -> None:
        """A link for another program, such as mailto:. Ask, because such links have been used for attacks."""
        if tab is not self.current:
            return
        host = shown_host(tab.url) or "This page"
        names = {"mailto": "your mail program", "tel": "a program for calls", "sms": "a program for text messages"}
        what = names.get(url.scheme(), f"another program for “{url.scheme()}:” links")
        short = url.toDisplayString()[:90]

        def done(yes: bool) -> None:
            self._other_program = False
            self.infobar.hide()
            self._show_question()
            if yes:
                QDesktopServices.openUrl(url)

        self._other_program = True
        self.infobar.ask(
            f"{host} wants to open {what}: {short}",
            [("Cancel", lambda: done(False), True), ("Open", lambda: done(True), False)],
        )

    def wants_neighbours(self, tab: Tab) -> None:
        if tab is not self.current:
            return

        def allow() -> None:
            self.infobar.hide()
            tab.allow_neighbours()

        self.infobar.ask(
            "This page is a file on your computer and wants to load others, such as pictures. "
            "A page allowed to do that can also read your files. Allow it only if you trust it.",
            [("Not now", self.infobar.hide, True), ("Allow for this page", allow, False)],
        )

    def page_dialog(
        self, tab: Tab, kind: str, origin: QUrl, text: str, default: str, again: bool
    ) -> tuple[bool, str, bool]:
        from bebrow.ui.dialogs import PageDialog

        self.go_to_tab(tab)
        dialog = PageDialog(self, kind, shown_host(origin) or "This page", text, default, again)
        ok = bool(dialog.exec())
        dialog.deleteLater()
        return ok, dialog.answer.text(), dialog.silence.isChecked()

    def sign_in(self, tab: Tab, url: QUrl, auth: QAuthenticator, proxy: str) -> None:
        from bebrow.ui.dialogs import SignInDialog

        self.go_to_tab(tab)  # so it is clear which page is asking
        local = url.host() in ("localhost", "127.0.0.1", "::1")
        dialog = SignInDialog(self, proxy or shown_host(url), auth.realm(), url.scheme() == "https" or local)
        if dialog.exec():
            auth.setUser(dialog.name.text())
            auth.setPassword(dialog.password.text())
        else:
            auth.swap(QAuthenticator()) if hasattr(auth, "swap") else tab.stop()

    def share_screen(self, _tab: Tab, request: Any) -> None:
        screens, windows = request.screensModel(), request.windowsModel()
        names = [f"Screen: {screens.index(i, 0).data()}" for i in range(screens.rowCount())]
        names += [f"Window: {windows.index(i, 0).data()}" for i in range(windows.rowCount())]
        if not names:
            request.cancel()
            return
        choice, ok = QInputDialog.getItem(
            self, "Share your screen", "This page asks to see your screen. Choose what to share:", names, 0, False
        )
        if not ok:
            request.cancel()
            return
        i = names.index(choice)
        if i < screens.rowCount():
            request.selectScreen(screens.index(i, 0))
        else:
            request.selectWindow(windows.index(i - screens.rowCount(), 0))

    def show_notification(self, note: Any) -> None:
        def open_it() -> None:
            note.click()
            self.raise_()
            self.activateWindow()

        note.show()
        self.area.toast.say(f"{note.origin().host()}: {note.title()}  {note.message()[:120]}", "Show", open_it, 9)

    def link_hovered(self, tab: Tab, url: str) -> None:
        if tab is self.current:
            self.area.show_status(url)

    # -- find, zoom, reader, print --------------------------------------------------------

    def findbar_open(self) -> None:
        if self.current and self.current.page:
            self.findbar.open()

    def find_text(self, text: str, back: bool) -> None:
        if self.current and self.current.page:
            flags = QWebEnginePage.FindFlag.FindBackward if back else QWebEnginePage.FindFlag(0)
            self.current.page.findText(text, flags)

    def found(self, tab: Tab, result: Any) -> None:
        if tab is self.current:
            self.findbar.show_result(result.activeMatch(), result.numberOfMatches())

    ZOOMS = (0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0, 5.0)

    def zoom(self, step: int) -> None:
        t = self.current
        if not t or not t.page:
            return
        now = t.page.zoomFactor()
        if step > 0:
            new = next((z for z in self.ZOOMS if z > now + 0.01), now)
        elif step < 0:
            new = next((z for z in reversed(self.ZOOMS) if z < now - 0.01), now)
        else:
            new = t.usual_zoom
        t.set_zoom(new)
        self.area.toast.say(f"Zoom {new:.0%}", "Reset" if new != t.usual_zoom else "", lambda: self.zoom(0), 2)

    def toggle_reader(self) -> None:
        if self.current:
            self.current.toggle_reader(lambda: self.area.toast.say("No article was found on this page"))

    def toggle_caret(self) -> None:
        if self.current and self.current.page:
            on = self.current.toggle_caret()
            self.area.toast.say("Text cursor on. F7 switches it off." if on else "Text cursor off")

    def show_hints(self) -> None:
        t = self.current
        if not t or not t.page:
            return

        def done(answer: str) -> None:
            if answer == "none":
                self.area.toast.say("There is nothing to press on this page")
            elif answer:
                self.new_tab(QUrl(answer), background=True, after=t)

        t.show_hints(done)

    def read_aloud(self) -> None:
        t = self.current
        if not t or not t.page:
            return
        if t.aloud:
            t.steer("stop")
            return

        def ended(how: str) -> None:
            self._reading = False
            self.infobar.hide()
            self._show_question()
            if how == "voice":
                self.area.toast.say("This computer has no voice that can read aloud", seconds=8)

        t.read_aloud(ended)
        self._reading = True
        self.infobar.ask(
            "Reading aloud",
            [
                ("Back", lambda: t.steer("back"), False),
                ("Pause or go on", lambda: t.steer("pause"), False),
                ("Next", lambda: t.steer("next"), False),
                ("Stop", lambda: t.steer("stop"), False),
            ],
        )

    def headings(self) -> None:
        t = self.current
        if not t or not t.page:
            return

        def show(found: list[tuple[int, str]]) -> None:
            if not found:
                self.area.toast.say("This page has no headings")
                return
            menu = QMenu(self)
            for i, (level, text) in enumerate(found[:60]):
                short = (text if len(text) < 70 else text[:68] + "…").replace("&", "&&")
                menu.addAction("    " * (level - 1) + short, lambda i=i: t.go_to_heading(i))
            menu.exec(self.area.mapToGlobal(QPoint(16, 8)))

        t.headings(show)

    # -- extensions ----------------------------------------------------------------------

    def ask_extension(self, x: Any) -> bool:
        box = QMessageBox(self)
        box.setWindowTitle("Add this extension?")
        box.setText(f"{x.name} {x.version}".strip())
        able = "".join(f"\n•  {r[0].upper()}{r[1:]}" for r in x.rights[:8])
        box.setInformativeText(
            (x.about[:300] + "\n\n" if x.about else "")
            + (f"It will be able to:{able}" if able else "It asks for no special rights.")
            + "\n\nAdd it only if you know who made it. BeBrow did not check what it does."
        )
        yes = box.addButton("Add it", QMessageBox.ButtonRole.AcceptRole)
        box.setDefaultButton(box.addButton("Cancel", QMessageBox.ButtonRole.RejectRole))
        box.exec()
        return box.clickedButton() is yes

    def open_extension(self, x: Any, options: bool = False) -> None:
        """What lies behind its button, in a tab: the engine has no window of its own for it."""
        url = x.options if options else x.popup
        if not url.isEmpty():
            self.new_tab(url, after=self.current)

    def _fill_extensions(self, menu: QMenu) -> None:
        for x in self.context.extensions.all:
            if x.on and not x.popup.isEmpty():
                menu.addAction(x.name.replace("&", "&&"), lambda x=x: self.open_extension(x))
        if not menu.isEmpty():
            menu.addSeparator()
        menu.addAction("Add or remove extensions…", lambda: self.open_settings("Extensions"))

    def changeEvent(self, event: Any) -> None:
        # A page that nobody can see need not draw. Sound goes on.
        if event.type() == QEvent.Type.WindowStateChange:
            for t in self.tabs:
                if t.visible and t.page:
                    t.page.setVisible(not self.isMinimized())
        super().changeEvent(event)

    def toggle_mute(self) -> None:
        if self.current:
            self.current.set_muted(not self.current.muted)

    def toggle_bookmark(self) -> None:
        t = self.current
        if not t or t.url.scheme() not in WEB:
            return
        lib, url = self.context.library, t.url.toString()
        if lib.is_bookmarked(url):
            self.remove_bookmark(url)
        elif lib.add_bookmark(url, t.label):
            self.area.toast.say("Bookmark added", "Edit…", lambda: EditBookmark(self, url).open(), 6)
            self.app().marks_changed()

    @staticmethod
    def can_bookmark(tab: Tab) -> bool:
        return tab.url.scheme() in WEB

    def remove_bookmark(self, url: str) -> None:
        """With a way back: name, folder and place are kept until the message has gone."""
        lib = self.context.library
        was, order = lib.bookmark(url), [e.url for e in lib.bookmarks_in_order()]
        if not was or not lib.remove_bookmark(url):
            return

        def back() -> None:
            if lib.add_bookmark(url, was.title, was.folder):
                lib.order_bookmarks(order)
            self.app().marks_changed()

        self.area.toast.say("Bookmark removed", "Undo", back)
        self.app().marks_changed()

    def marks_changed(self) -> None:
        if self.marks.wanted:
            self.marks.refresh()
        self.refresh_star()
        if self.panel and self.panel.isVisible() and self.panel.kind == "bookmarks":
            self.panel.refresh()

    def _icons_changed(self) -> None:
        self.marks.show_icons()

    def bring_over(self) -> None:
        from bebrow.ui.dialogs import BringOverDialog

        BringOverDialog(self, self.import_bookmarks).open()

    def import_bookmarks(self) -> None:
        path, _ = QFileDialog.getOpenFileName(self, "Import bookmarks", "", "Bookmarks (*.html *.htm)")
        if not path:
            return
        toast = self.area.toast
        try:
            found = bookmarks_file.read(Path(path).read_text(encoding="utf-8", errors="replace"))
        except OSError as e:
            toast.say(f"That file could not be read: {e.strerror}")
            return
        try:
            new = self.context.library.import_bookmarks(found)
        except sqlite3.Error:
            toast.say("The bookmarks could not be saved. The disk may be full.")
            return
        self.app().marks_changed()
        if not found:
            text = "No bookmarks were found in that file"
        else:
            had = len(found) - new
            text = f"{new} bookmark{'' if new == 1 else 's'} added" + (f", {had} you already had" if had else "")
        toast.say(text)

    def refresh_star(self) -> None:
        t, c = self.current, self.palette_
        on = bool(t and self.context.library.is_bookmarked(t.url.toString()))
        self.b_star.setIcon(theme.icon("star-on" if on else "star", c.accent if on else c.soft, disabled=c.faint))
        self.b_star.setToolTip(tip("Remove bookmark" if on else "Bookmark this page", "Ctrl+D"))

    def print_page(self) -> None:
        t = self.current
        if not t or not t.view:
            return
        self._printer = QPrinter(QPrinter.PrinterMode.HighResolution)
        if QPrintDialog(self._printer, self).exec():
            t.view.print(self._printer)

    def save_pdf(self) -> None:
        t = self.current
        if t and t.page:
            name = "".join(ch for ch in t.label if ch.isalnum() or ch in " -_")[:80].strip() or "page"
            path, _ = QFileDialog.getSaveFileName(
                self, "Save as PDF", os.path.join(self.context.downloads.folder(), f"{name}.pdf"), "PDF (*.pdf)"
            )
            if path:
                t.page.printToPdf(path)
                self.area.toast.say(f"Saved {Path(path).name}")

    def save_page(self) -> None:
        if self.current and self.current.page:
            self._page(Action.SavePage)

    def open_file(self) -> None:
        path, _ = QFileDialog.getOpenFileName(self, "Open file")
        if path:
            self.open_url(QUrl.fromLocalFile(path), new_tab=not (self.current and self.current.blank))

    def dev_tools(self) -> None:
        t = self.current
        if not t or not t.page:
            return
        if t.page.devToolsPage():
            return
        view = QWebEngineView()
        view.setWindowTitle(f"Developer tools - {t.label}")
        view.resize(1000, 640)
        view.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        view.page().setInspectedPage(t.page)
        self._tools = view
        view.show()

    # -- when nothing can be written ------------------------------------------------------------

    def cannot_save(self) -> None:
        def again() -> None:
            if not self.context.save_again():
                self.area.toast.say("It still does not work")

        if self.infobar.isVisible():
            self.area.toast.say(NO_ROOM, seconds=12)
        else:
            self.infobar.ask(NO_ROOM, [("Close message", self.infobar.hide, False), ("Try again", again, True)])

    def can_save_again(self) -> None:
        if self.infobar.isVisible() and self.infobar.text.text() == NO_ROOM:
            self.infobar.hide()
            self.area.toast.say("Saved")

    # -- full screen ------------------------------------------------------------------------

    def full_screen(self, _tab: Tab, request: Any) -> None:
        request.accept()
        if request.toggleOn():
            self._full = request
            self._was_maximized = self.isMaximized()
            self._chrome(False)
            self.showFullScreen()
            self.area.toast.say("Press Esc to leave full screen", seconds=3)
        else:
            self._full = None
            self._leave_full_screen()

    def _chrome(self, on: bool) -> None:
        for h in self.pair.halves:
            h.setVisible(on or bool(self.current and h.held is self.current.view))
        self.strip.setVisible(on and not self.site)
        self.bar.setVisible(on)
        if not on:
            self.close_panel()
            self.infobar.hide()

    def _leave_full_screen(self) -> None:
        if self._full:
            self._full = None
            self._page(Action.ExitFullScreen)
        self._chrome(True)
        if self.isFullScreen():
            self.showMaximized() if self._was_maximized else self.showNormal()

    def toggle_full_screen(self) -> None:
        if self.isFullScreen():
            self._leave_full_screen()
        else:
            self._was_maximized = self.isMaximized()
            self.showFullScreen()

    # -- panel, figures, downloads --------------------------------------------------------------

    def toggle_panel(self, kind: str, keep: bool = False) -> None:
        if self.panel is None or self.panel.parent() is None:
            self.panel = Panel(self)
            self.body.addWidget(self.panel)
        if self.panel.isVisible() and self.panel.kind == kind and not keep:
            self.close_panel()
            return
        if kind == "costs":
            self.context.manager.measure()
        self.panel.open(kind)

    def close_panel(self) -> None:
        """Take the panel apart rather than hide it, so it holds nothing while closed."""
        if self.panel:
            self.panel.hide()
            self.body.removeWidget(self.panel)
            self.panel.deleteLater()
            self.panel = None
            self.focus_page()

    def _slept(self, _tab: Tab) -> None:
        self._figures()

    def _figures(self) -> None:
        snap = self.context.manager.snapshot
        if snap.total:
            self.b_meter.setText(human_bytes(snap.total))
        if self.panel and self.panel.isVisible() and self.panel.kind == "costs":
            self.panel.refresh()
        if self.area.currentWidget() is self.newtab:
            self.newtab.refresh(sites=False)
        self.strip.refresh()

    def _quieted(self, tab: Tab) -> None:
        if tab not in self.tabs or not tab.host:
            return

        def let_it_run() -> None:
            self.context.settings.set_site(tab.host, "never_sleep", True)
            if tab.level is Level.FROZEN:
                tab.wake()

        self.area.toast.say(
            f"Paused {tab.label[:40]}: it kept the processor busy",
            f"Always let {site_key(tab.host)} run",
            let_it_run,
            9,
        )

    def _download_started(self, d: Any) -> None:
        if self.isActiveWindow() or self in self.context.windows[:1]:
            self.area.toast.say(f"Downloading {d.name}", "Show", lambda: self.toggle_panel("downloads", True))

    def _download_finished(self, d: Any) -> None:
        if self.isActiveWindow() or self in self.context.windows[:1]:
            self.area.toast.say(f"{d.name} has finished", "Show", lambda: self.toggle_panel("downloads", True))

    def _download_button(self) -> None:
        busy = bool(self.context.downloads.active())
        self.b_down.setIcon(theme.icon("download", self.palette_.accent if busy else self.palette_.ink))

    def only_downloaded(self, tab: Tab) -> None:
        """The tab was opened for something that turned out to be a file. No page will come."""
        tab.loading = False
        if len(self.tabs) > 1:
            QTimer.singleShot(0, self, lambda: self._close_empty(tab))
        else:
            QTimer.singleShot(0, self, lambda: self._clear(tab))

    def _close_empty(self, tab: Tab) -> None:
        self.close_tab(tab)
        if self.closed and self.closed[-1][1].get("url") == tab.url.toString():
            self.closed.pop()  # nothing there worth bringing back

    def _clear(self, tab: Tab) -> None:
        if tab in self.tabs:
            self.new_tab()
            self._close_empty(tab)

    # -- menus --------------------------------------------------------------------------------

    def tab_menu(self, tab: Tab, at: QPoint) -> None:
        menu = QMenu(self)
        s = self.context.settings
        menu.addAction("Reload", tab.reload)
        menu.addAction("Duplicate", lambda: self.duplicate(tab))
        menu.addAction("Unpin" if tab.pinned else "Pin (stays awake)", lambda: self._pin(tab))
        if not tab.pinned:
            self.fill_group_menu(menu.addMenu("Group"), tab)
        if tab.partner:
            menu.addAction("One page again", lambda: (self.show_tab(tab), self.end_split()))
        elif self.current and tab is not self.current and not tab.blank and not self.current.blank:
            menu.addAction("Show beside the tab in front", lambda: self.show_beside(tab))
        if tab.page and tab.awake:
            menu.addAction("Unmute" if tab.muted else "Mute", lambda: tab.set_muted(not tab.muted))
        menu.addSeparator()
        if tab.awake and not tab.visible and not tab.blank:
            menu.addAction("Put to sleep now", lambda: self._sleep_one(tab))
        if tab.host:
            keep = menu.addAction(f"Never put {site_key(tab.host)} to sleep")
            keep.setCheckable(True)
            keep.setChecked(s.site(tab.host, "never_sleep") is True)
            keep.triggered.connect(lambda on: s.set_site(tab.host, "never_sleep", True if on else None))
        menu.addSeparator()
        if len(self.tabs) > 1:
            menu.addAction("Move to a new window", lambda: self.move_out(tab))
        after = self.tabs[self.tabs.index(tab) + 1 :] if tab in self.tabs else []
        menu.addAction("Close tabs after this one", lambda: self.close_these(after)).setEnabled(
            any(not t.pinned for t in after)
        )
        menu.addAction("Close other tabs", lambda: self.close_others(tab)).setEnabled(len(self.tabs) > 1)
        menu.addAction("Close", lambda: self.ask_close(tab))
        menu.exec(at)

    def _sleep_one(self, tab: Tab) -> None:
        why = self.context.manager.why_awake(tab)
        if why:
            self.area.toast.say(f"This tab stays awake: {why}")
        else:
            self.context.manager.sleep_now(tab)

    def duplicate(self, tab: Tab) -> None:
        if tab in self.tabs:
            self.show_tab(self.restore_tab(tab.to_dict(), self.tabs.index(tab) + 1))

    def _pin(self, tab: Tab) -> None:
        both = [t for t in self.tabs if t is tab or t is tab.partner]
        pinned = not tab.pinned
        for t in both:
            t.pinned, t.group = pinned, None
            self.tabs.remove(t)
        at = sum(1 for t in self.tabs if t.pinned)
        self.tabs[at:at] = both
        self.groups_changed()

    def _page_menu(self, tab: Tab, at: QPoint) -> None:
        if not tab.view or not tab.page:
            return
        r = tab.view.lastContextMenuRequest()
        if r is None:
            return
        menu = QMenu(self)
        page = tab.page
        link, picture = r.linkUrl(), r.mediaUrl()
        text = r.selectedText().strip()
        E = QWebEngineContextMenuRequest.EditFlag
        if not link.isEmpty():
            menu.addAction("Open link in new tab", lambda: self.new_tab(link, background=True, after=tab))
            if not self.private:
                menu.addAction("Open link in private window", lambda: self.app().new_window(private=True, urls=[link]))
            if link.scheme() in WEB:
                if not self.beside:
                    menu.addAction("Open link beside this page", lambda: self.open_beside(link))
                menu.addAction("Keep link for later", lambda: self.read_later(link, r.linkText()))
            menu.addAction("Copy link", lambda: QGuiApplication.clipboard().setText(link.toString()))
            if clean(link.toString()) != link.toString():
                menu.addAction("Copy link without tracking", lambda: self.copy_clean(link.toString()))
            menu.addAction("Save link as…", lambda: self._save_as(page, Action.DownloadLinkToDisk))
            menu.addSeparator()
        if r.mediaType() == QWebEngineContextMenuRequest.MediaType.MediaTypeImage:
            menu.addAction("Open picture in new tab", lambda: self.new_tab(picture, background=True, after=tab))
            menu.addAction("Save picture as…", lambda: self._save_as(page, Action.DownloadImageToDisk))
            menu.addAction("Copy picture", lambda: page.triggerAction(Action.CopyImageToClipboard))
            menu.addSeparator()
        if r.isContentEditable():
            for word in r.spellCheckerSuggestions()[:4]:
                menu.addAction(word, lambda w=word: page.replaceMisspelledWord(w))
            for caption, action, flag in (
                ("Undo", Action.Undo, E.CanUndo), ("Cut", Action.Cut, E.CanCut), ("Copy", Action.Copy, E.CanCopy),
                ("Paste", Action.Paste, E.CanPaste), ("Select all", Action.SelectAll, E.CanSelectAll),
            ):  # fmt: skip
                menu.addAction(caption, lambda a=action: page.triggerAction(a)).setEnabled(bool(r.editFlags() & flag))
        elif text:
            menu.addAction("Copy", lambda: page.triggerAction(Action.Copy))
            short = text if len(text) < 28 else text[:26] + "…"
            url = QUrl(self.context.settings.search_url().replace("%s", quote_plus(text)))
            menu.addAction(f"Search for “{short}”", lambda: self.new_tab(url, after=tab))
        if link.isEmpty() and not text and not r.isContentEditable():
            back = menu.addAction("Back", lambda: self._page(Action.Back))
            back.setEnabled(page.history().canGoBack())
            menu.addAction("Reload", tab.reload)
            menu.addAction("Leave reader view" if tab.reader else "Reader view", self.toggle_reader)
            menu.addAction("Translate with Google", self.translate).setEnabled(self.can_translate())
            menu.addAction("Hide something on this page…", self.hide_something).setEnabled(bool(tab.host))
            menu.addAction("Save as PDF…", self.save_pdf)
            menu.addAction("View source", self.view_source)
        menu.addSeparator()
        menu.addAction("Inspect", self.dev_tools)
        menu.exec(at)

    def _save_as(self, page: QWebEnginePage, action: Action) -> None:
        self.context.downloads.ask_next = True
        page.triggerAction(action)

    def _main_menu(self) -> None:
        menu = self.build_menu()
        at = self.b_menu.mapToGlobal(QPoint(self.b_menu.width(), self.b_menu.height() + 3))
        menu.exec(at - QPoint(menu.sizeHint().width(), 0))

    def build_menu(self) -> QMenu:
        menu = QMenu(self)
        s = self.context.settings

        def add(target: QMenu, text: str, keys: str, action: Any) -> QAction:
            a = target.addAction(text)
            if keys := self.context.keys.shown(keys):
                a.setShortcut(sequence(keys))
                a.setShortcutVisibleInContextMenu(True)
                a.setShortcutContext(Qt.ShortcutContext.WidgetShortcut)
            a.triggered.connect(lambda _=False: action())
            return a

        app = self.app()
        add(menu, "New tab", "Ctrl+T", self.new_tab)
        add(menu, "New window", "Ctrl+N", app.new_window)
        add(menu, "New private window", "Ctrl+Shift+N", lambda: app.new_window(private=True))
        self.fill_profiles(menu.addMenu("Profiles"))
        menu.addSeparator()
        add(menu, "Search open tabs", "Ctrl+Shift+A", self.search.open)
        add(menu, "What tabs cost", "Shift+Esc", lambda: self.toggle_panel("costs", True))
        add(menu, "Sleep all other tabs", "Ctrl+Shift+S", self.sleep_others)
        tidying = menu.addMenu("Tidy up tabs")
        order, n = self._order(), len(self._doubles())
        add(tidying, "Put the same sites together", "", self.same_sites_together).setEnabled(order != sorted(order))
        text = f"Close {n} duplicates" if n > 1 else "Close duplicates"
        add(tidying, text, "", self.close_doubles).setEnabled(n > 0)
        add(tidying, "Make groups of the same sites", "", self.group_sites)
        add(tidying, "Bookmark all tabs", "Ctrl+Shift+D", self.bookmark_all)
        sides = menu.addMenu("Side by side")
        add(
            sides,
            "One page again" if self.beside else "Show another tab beside this one…",
            "Ctrl+\\",
            self.toggle_split,
        )
        add(sides, "Change sides", "Ctrl+Shift+\\", self.swap_sides).setEnabled(self.beside is not None)
        add(sides, "Go to the other page", "Alt+Shift+O", self.other_half).setEnabled(self.beside is not None)
        if any(t.audible or t.muted for t in self.context.tabs()):
            playing = menu.addMenu("Playing sound")
            playing.setProperty("changing", True)
            self.fill_playing(playing)
        menu.addSeparator()
        add(menu, "Bookmarks", "Ctrl+B", lambda: self.toggle_panel("bookmarks", True))
        add(menu, "History", "Ctrl+H", lambda: self.toggle_panel("history", True))
        add(menu, "Downloads", "Ctrl+J", lambda: self.toggle_panel("downloads", True))
        later = menu.addMenu("Read later")
        later.setProperty("changing", True)
        self.fill_later(later)
        if self.context.sharing.on and not self.private:
            others = menu.addMenu("Other computers")
            others.setProperty("changing", True)
            self.fill_computers(others)
        closed = menu.addMenu("Recently closed")
        closed.setProperty("changing", True)
        self.fill_closed(closed)
        closed.addSeparator()
        app.fill_sessions(closed.addMenu("Earlier sessions"))
        menu.addSeparator()
        page = menu.addMenu("This page")
        add(page, "Find", "Ctrl+F", self.findbar_open)
        add(page, "Reader view", "F9", self.toggle_reader)
        add(page, "Translate with Google", "", self.translate).setEnabled(self.can_translate())
        others = page.addMenu("Open in another browser")
        others.setProperty("changing", True)
        self._fill_others(others)
        here = self.current.url.toString() if self.current else ""
        web = bool(self.current and self.current.url.scheme() in WEB)
        for text, keys, do, on in (
            ("Hide something on this page…", "", self.hide_something, web),
            ("Copy address without tracking", "", lambda: self.copy_clean(here), web),
            ("QR code for a phone", "", self.show_qr, web),
            ("Keep for later", "Ctrl+Shift+E", self.read_later, web),
            ("Make it a window of its own…", "", self.make_app, web and not self.private),
        ):
            add(page, text, keys, do).setEnabled(on)
        speed = page.addMenu("Speed of the video")
        for x in SPEEDS:
            add(speed, "Normal" if x == 1 else f"{x:g} times", "", lambda x=x: self.set_speed(str(x)))
        add(page, "Zoom in", "Ctrl++", lambda: self.zoom(1))
        add(page, "Zoom out", "Ctrl+-", lambda: self.zoom(-1))
        add(page, "Actual size", "Ctrl+0", lambda: self.zoom(0))
        add(page, "Print…", "Ctrl+P", self.print_page)
        add(page, "Save as PDF…", "", self.save_pdf)
        add(page, "Developer tools", "F12", self.dev_tools)
        page.setEnabled(bool(self.current and self.current.page))
        read = menu.addMenu("Read and move about")
        add(read, "Read aloud or stop", "Ctrl+Shift+U", self.read_aloud)
        add(read, "Headings of this page…", "Ctrl+Shift+H", self.headings)
        add(read, "Letters on links and buttons", "Ctrl+Shift+L", self.show_hints)
        add(read, "Text cursor", "F7", self.toggle_caret)
        read.setEnabled(page.isEnabled())
        if self.context.extensions.possible:
            self._fill_extensions(menu.addMenu("Extensions"))
        show = menu.addMenu("Show")

        def switch(text: str, keys: str, on: bool, action: Any) -> None:
            a = add(show, text, keys, action)
            a.setCheckable(True)
            a.setChecked(on)

        switch("Bookmarks bar", "Ctrl+Shift+B", s["bookmarks_bar"], lambda: self._toggle("bookmarks_bar"))
        side = s["tab_layout"] == "side"
        switch("Tabs down the side", "", side, lambda: s.__setitem__("tab_layout", "top" if side else "side"))
        switch("What each tab costs", "", s["show_tab_cost"], lambda: self._toggle("show_tab_cost"))
        add(show, "Full screen", "F11", self.toggle_full_screen)
        lite = add(menu, "Lite mode", "", lambda: self._toggle("lite_mode"))
        lite.setCheckable(True)
        lite.setChecked(s["lite_mode"])
        menu.addSeparator()
        add(menu, "Settings", "Ctrl+,", self.open_settings)
        add(menu, "Find a command…", "F1", self.command_search.open)
        add(menu, "Quit", "", self.ask_quit)
        return menu

    def _toggle(self, name: str) -> None:
        s = self.context.settings
        s[name] = not s[name]
        if name == "lite_mode":
            if self.current and self.current.page:
                self.current.reload()
            self.area.toast.say(
                "Lite mode is on: no autoplay, web fonts or large pictures" if s[name] else "Lite mode is off"
            )

    def open_settings(self, part: str = "") -> None:
        from bebrow.ui.dialogs import SettingsDialog

        d = SettingsDialog(self, part)
        d.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        d.open()

    def clear_data(self) -> None:
        from bebrow.ui.dialogs import ClearDataDialog

        if ClearDataDialog(self).exec():
            self.area.toast.say("Browsing data cleared")
            if self.panel:
                self.panel.refresh()

    def _setting_changed(self, name: str) -> None:
        if name in ("theme", "tab_layout"):
            QTimer.singleShot(0, self, self.apply_theme)
        if name == "theme" and any(t.page for t in self.tabs):
            when = "when you reload them" if self.app().pages_follow_theme else "after a restart of BeBrow"
            QTimer.singleShot(
                0, self, lambda: self.area.toast.say(f"Sites with a dark look of their own follow {when}")
            )
        elif name == "bookmarks_bar":
            self.marks.refresh()
        elif name == "own_keys":
            self._set_keys()
            QTimer.singleShot(0, self, self.apply_theme)  # the tips name the keys
        elif name == "show_tab_cost":
            self.strip.show_cost = self.context.settings[name]
            self.strip.refresh()
        elif name == "less_motion":
            self.strip.still = self.context.settings[name]
            self.strip.refresh()
        elif name in ("blocking", "javascript"):
            self._sync()

    # -- window ----------------------------------------------------------------------------------

    def place(self, x: int | None = None, y: int = 0, width: int = 1240, height: int = 820) -> None:
        """Make the window fit the screen, title bar included, and put it where it was if that is still visible."""
        frame = 40  # title bar and edges, not known before the window is shown
        before = QApplication.screenAt(QPoint(x + 40, y + 10)) if x is not None else None
        area = (before or self.screen()).availableGeometry()
        width, height = (max(520, min(width, area.width())), max(380, min(height, area.height() - frame)))
        if before and x is not None:
            x = max(area.x(), min(x, area.right() + 1 - width))
            y = max(area.y() + frame - 8, min(y, area.bottom() + 1 - height))
            self.setGeometry(x, y, width, height)  # the inner area, which is also what to_dict saves
        else:
            self.resize(width, height)

    def to_dict(self) -> dict[str, Any]:
        tabs = [t for t in self.tabs if not t.blank]
        current = tabs.index(self.current) if self.current in tabs else max(0, len(tabs) - 1)
        g = self.normalGeometry()
        return {
            "tabs": [
                t.to_dict() | ({"pair": t.share} if t.partner and tabs[i + 1 : i + 2] == [t.partner] else {})
                for i, t in enumerate(tabs)
            ],
            "current": current,
            "geometry": [g.x(), g.y(), g.width(), g.height()],
            "maximized": self._was_maximized if self.isFullScreen() else self.isMaximized(),
        }

    def dragEnterEvent(self, event: Any) -> None:
        if event.mimeData().hasUrls():
            event.acceptProposedAction()

    def dropEvent(self, event: Any) -> None:
        for url in event.mimeData().urls()[:20]:
            if url.isLocalFile() and url.path().lower().endswith(".crx") and self.context.extensions.possible:
                QTimer.singleShot(0, self, lambda u=url: add_with_question(self, Path(u.toLocalFile())))
            else:
                self.new_tab(url)

    def closeEvent(self, event: QCloseEvent) -> None:
        if self._closing:
            event.accept()
            return
        if not self._may_close and any(t.page and t.level is Level.LIVE for t in self.tabs):
            event.ignore()
            self._look_for_unsent(self.tabs, self._close_now)
            return
        self._may_close = False
        if len(self.context.windows) == 1 and not self._downloads_may_stop():
            event.ignore()
            return
        self._closing = True
        self.app().window_closing(self)
        event.accept()

    def ask_quit(self) -> None:
        def go() -> None:
            if self._downloads_may_stop():
                self.app().quit()

        self._look_for_unsent(self.context.tabs(), go)

    def _close_now(self) -> None:
        self._may_close = True
        self.close()

    def _downloads_may_stop(self) -> bool:
        n = len(self.context.downloads.active())
        return not n or (
            QMessageBox.question(
                self,
                "Downloads are not finished",
                f"{n} download{'s' if n > 1 else ''} will stop if you close BeBrow. Close anyway?",
            )
            == QMessageBox.StandardButton.Yes
        )

    def _look_for_unsent(self, tabs: list[Tab], go: Any) -> None:
        """Ask the live pages about typed text, then carry on closing or let the person decide."""
        live = [t for t in tabs if t.page and t.level is Level.LIVE and not t.problem]
        left = [len(live)]

        def done() -> None:
            unsent = [t for t in live if t.form and t.page and t.level is Level.LIVE]
            if unsent:
                self.go_to_tab(unsent[0])
                box = QMessageBox(self)
                box.setIcon(QMessageBox.Icon.Question)
                box.setWindowTitle("Text not sent")
                n = len(unsent)
                box.setText(
                    "You typed something on this page that has not been sent."
                    if n == 1
                    else f"You typed something on {n} pages that has not been sent."
                )
                box.setInformativeText("Your tabs come back next time. What you typed does not.")
                close = box.addButton("Close anyway", QMessageBox.ButtonRole.DestructiveRole)
                box.setDefaultButton(box.addButton("Keep open", QMessageBox.ButtonRole.RejectRole))
                box.exec()
                if box.clickedButton() is not close:
                    return
            go()

        def one(_may_sleep: bool) -> None:
            left[0] -= 1
            if left[0] == 0:
                done()

        if not live:
            done()
        for t in live:
            t.check_unsaved(one)

    def dispose(self) -> None:
        QApplication.instance().focusChanged.disconnect(self._focus_moved)  # type: ignore[union-attr]
        for t in self.tabs:
            t.partner = None
            if t.view:
                self.area.removeWidget(t.view)
            t.dispose()
            t.deleteLater()
        self.tabs = []
        self.current = None
