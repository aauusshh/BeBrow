"""Settings, per-site choices and clearing data."""

from __future__ import annotations

import sqlite3
import subprocess
import sys
import time
from collections.abc import Callable
from datetime import datetime
from pathlib import Path
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QEvent, Qt, QTimer, qVersion
from PySide6.QtGui import QFocusEvent, QGuiApplication, QKeyEvent, QKeySequence
from PySide6.QtWebEngineCore import qWebEngineChromiumSecurityPatchVersion, qWebEngineChromiumVersion
from PySide6.QtWidgets import (
    QAbstractButton,
    QDialog,
    QDialogButtonBox,
    QFileDialog,
    QFormLayout,
    QFrame,
    QGridLayout,
    QHBoxLayout,
    QLabel,
    QLineEdit,
    QListWidget,
    QListWidgetItem,
    QPlainTextEdit,
    QPushButton,
    QRadioButton,
    QScrollArea,
    QTabWidget,
    QVBoxLayout,
    QWidget,
)
from shiboken6 import isValid

from bebrow import APP_NAME, TAGLINE, __version__, other_browsers, spelling
from bebrow.blocking import LISTS, list_version
from bebrow.extensions import add_with_question
from bebrow.makers import MAKERS
from bebrow.reading import FONTS
from bebrow.settings import SEARCH_ENGINES
from bebrow.shortcuts import Shortcuts, pressed, sequence
from bebrow.ui import theme
from bebrow.ui.parts import Check, Combo, DoubleSpin, LiveTabs, Spin, clear, label, plain_buttons

if TYPE_CHECKING:
    from bebrow.ui.window import Window


class KeyButton(QPushButton):
    """Shows the keys of a command. Pressed, it waits for others."""

    def __init__(self, name: str, chosen: Callable[[str], None]) -> None:
        super().__init__()
        self._name, self._chosen, self._keys, self._waits = name, chosen, "", False
        self.setMinimumWidth(150)
        self.clicked.connect(lambda _=False: self._wait(not self._waits))

    def show_keys(self, keys: str) -> None:
        self._keys = keys
        self._wait(False)

    def _wait(self, on: bool) -> None:
        self._waits = on
        shown = sequence(self._keys).toString(QKeySequence.SequenceFormat.NativeText) if self._keys else "None"
        self.setText("Press the keys…" if on else shown.replace("&", "&&"))
        self.setAccessibleName("Press the keys" if on else f"{self._name}: {shown}. Change")

    def event(self, event: QEvent) -> bool:
        # Before the dialog takes keys such as Tab for itself.
        if self._waits and event.type() in (QEvent.Type.ShortcutOverride, QEvent.Type.KeyPress):
            keys = pressed(event)
            event.accept()
            if event.type() == QEvent.Type.KeyPress and keys:
                self._wait(False)
                if keys not in ("Esc", "Tab", "Shift+Tab"):
                    self._chosen(keys)
            return True
        return super().event(event)

    def focusOutEvent(self, event: QFocusEvent) -> None:
        self._wait(False)
        super().focusOutEvent(event)


class SettingsDialog(QDialog):
    """Every change applies at once. There is nothing to save or forget to save."""

    def __init__(self, window: Window, part: str = "") -> None:
        super().__init__(window)
        self.setWindowTitle("Settings")
        self.resize(760, 620)
        self._window = window
        self._ctx = window.context
        self._s = window.context.settings
        box = QVBoxLayout(self)
        self.find = QLineEdit()
        self.find.setPlaceholderText("Find a setting, Enter for the next")
        self.find.setAccessibleName("Find a setting")
        self.find.setClearButtonEnabled(True)
        self.find.textChanged.connect(lambda _t: self._find(0))
        self.find.returnPressed.connect(lambda: self._find(1))
        self._found: QWidget | None = None
        box.addWidget(self.find)
        self.tabs = tabs = QTabWidget()
        tabs.setDocumentMode(True)
        box.addWidget(tabs)
        for name, build in (
            ("General", self._general),
            ("Tabs and memory", self._sleeping),
            ("Reading and seeing", self._reading),
            ("Blocking and privacy", self._privacy),
            ("Extensions", self._extensions),
            ("Sites", self._sites),
            ("Several computers", self._computers),
            ("Keyboard", self._keyboard),
            ("About", self._about),
        ):
            scroll = QScrollArea()
            scroll.setWidgetResizable(True)
            scroll.setFrameShape(QFrame.Shape.NoFrame)
            inner = QWidget()
            lay = QVBoxLayout(inner)
            lay.setSpacing(9)
            lay.setContentsMargins(14, 16, 14, 14)
            build(lay)
            lay.addStretch()
            scroll.setWidget(inner)
            tabs.addTab(scroll, name)
            if name == part:
                tabs.setCurrentWidget(scroll)
        close = QDialogButtonBox(QDialogButtonBox.StandardButton.Close)
        close.rejected.connect(self.reject)
        plain_buttons(close)
        box.addWidget(close)

    def keyPressEvent(self, event: QKeyEvent) -> None:
        if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter) and self.find.hasFocus():
            return  # it went to the next place already, and must not press a button as well
        super().keyPressEvent(event)

    def _find(self, step: int) -> None:
        """Goes to the first or next place that has all the words, and marks it."""
        words = self.find.text().lower().split()
        hits: list[tuple[int, QWidget]] = []
        for i in range(self.tabs.count()):
            for w in self.tabs.widget(i).findChildren(QWidget) if words else ():
                text = w.text() if isinstance(w, (QLabel, QAbstractButton)) else ""
                if not w.isHidden() and text and all(x in text.lower() for x in words):
                    hits.append((i, w))
        places = [w for _i, w in hits]
        at = places.index(self._found) + step if self._found in places else 0
        self._mark(self._found, False)
        self._found = None
        if hits:
            i, self._found = hits[at % len(hits)]
            self.tabs.setCurrentIndex(i)
            self._mark(self._found, True)
            QTimer.singleShot(
                0, self._found, lambda i=i, w=self._found: self.tabs.widget(i).ensureWidgetVisible(w, 0, 90)
            )
        self.find.setProperty("wrong", bool(words) and not hits)
        self.find.style().polish(self.find)

    def _mark(self, w: QWidget | None, on: bool) -> None:
        if w and isValid(w):
            w.setStyleSheet(f"background: {self._window.palette_.accent_wash}" if on else "")

    # -- builders -----------------------------------------------------------------

    def _check(self, lay: QVBoxLayout, name: str, text: str, note: str = "") -> Check:
        b = Check(text)
        b.setChecked(self._s[name])
        b.toggled.connect(lambda on: self._s.__setitem__(name, on))
        lay.addWidget(b)
        if note:
            self._note(lay, note, 27)
        return b

    @staticmethod
    def _note(lay: QVBoxLayout, text: str, indent: int = 0) -> None:
        n = label(text, "soft", True)
        n.setContentsMargins(indent, 0, 0, 4)
        lay.addWidget(n)

    def _choice(self, name: str, options: list[tuple[str, str]]) -> Combo:
        b = Combo()
        for key, text in options:
            b.addItem(text, key)
        b.setCurrentIndex(b.findData(self._s[name]))
        b.currentIndexChanged.connect(lambda _i: self._s.__setitem__(name, b.currentData()))
        return b

    def _number(self, name: str, low: float, high: float, suffix: str, decimals: int = 0) -> QWidget:
        b: Any = DoubleSpin() if decimals else Spin()
        if decimals:
            b.setDecimals(decimals)
        b.setRange(low, high)
        b.setValue(self._s[name])
        b.setSuffix(suffix)
        b.valueChanged.connect(lambda v: self._s.__setitem__(name, v))
        return b

    @staticmethod
    def _form(lay: QVBoxLayout) -> QFormLayout:
        f = QFormLayout()
        f.setHorizontalSpacing(18)
        f.setVerticalSpacing(10)
        f.setLabelAlignment(Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter)
        f.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.FieldsStayAtSizeHint)
        lay.addLayout(f)
        return f

    # -- pages ----------------------------------------------------------------------

    def _general(self, lay: QVBoxLayout) -> None:
        f = self._form(lay)
        f.addRow(
            "Appearance",
            self._choice("theme", [("system", "Same as this computer"), ("light", "Light"), ("dark", "Dark")]),
        )
        f.addRow("Tabs", self._choice("tab_layout", [("top", "Along the top"), ("side", "Down the side")]))
        f.addRow(
            "When Bebrow starts",
            self._choice("startup", [("restore", "Bring back the tabs from last time"), ("new_tab", "Open a new tab")]),
        )
        engine = self._choice("search_engine", [(k, v[0]) for k, v in SEARCH_ENGINES.items()])
        f.addRow("Search with", engine)
        custom = QLineEdit(self._s["custom_search_url"])
        custom.setPlaceholderText("https://example.org/search?q=%s")
        custom.setMinimumWidth(300)
        custom.textChanged.connect(lambda t: self._s.__setitem__("custom_search_url", t.strip()))
        f.addRow("Custom address", custom)
        engine.currentIndexChanged.connect(lambda _i: f.setRowVisible(custom, engine.currentData() == "custom"))
        f.setRowVisible(custom, engine.currentData() == "custom")
        lay.addWidget(label("Short words for searches"))
        short = QPlainTextEdit(self._s["search_words"])
        short.setAccessibleName("Short words for searches")
        short.setTabChangesFocus(True)
        short.setFixedHeight(84)
        short.textChanged.connect(lambda: self._s.__setitem__("search_words", short.toPlainText()))
        lay.addWidget(short)
        self._note(
            lay,
            "“yt music” in the address field searches YouTube for music. One to a line: the word, then the address of the search "
            "with %s for what you type.",
        )
        self._check(lay, "bookmarks_bar", "Show bookmarks in a bar under the address")
        self._check(lay, "show_tab_cost", "Show memory use on each tab")
        self._check(
            lay, "search_suggestions", "Suggest searches while you type",
            "Sends what you type in the address field to the search engine you chose, before you press Enter. Not in private "
            "windows. Startpage and an address of your own are not asked.",
        )  # fmt: skip
        self._check(lay, "ask_download_location", "Ask where to save each download")
        words = ", ".join(spelling.found)
        check = self._check(
            lay,
            "spellcheck",
            "Check spelling while you type",
            f"Languages: {words}" if words else "There are no spelling dictionaries for Qt WebEngine on this computer.",
        )
        check.setEnabled(bool(words))
        row = QHBoxLayout()
        folder = label(self._ctx.downloads.folder(), "soft")
        change = QPushButton("Change folder…")

        def pick() -> None:
            chosen = QFileDialog.getExistingDirectory(self, "Download folder", self._ctx.downloads.folder())
            if chosen:
                self._s["download_dir"] = chosen
                folder.setText(chosen)

        change.clicked.connect(pick)
        row.addWidget(label("Downloads go to"))
        row.addWidget(folder, 1)
        row.addWidget(change)
        lay.addLayout(row)

    def _sleeping(self, lay: QVBoxLayout) -> None:
        self._check(
            lay, "sleep_enabled", "Put unused tabs to sleep",
            "First a tab is paused, which stops its scripts and costs nothing to undo. Later its memory is freed, "
            "and it reloads when you come back.",
        )  # fmt: skip
        f = self._form(lay)
        f.addRow("Tabs kept live", LiveTabs(self._s))
        f.addRow("Pause after", self._number("freeze_minutes", 0.1, 1440, " min", 1))
        f.addRow("Free memory after", self._number("discard_minutes", 0.1, 1440, " min", 1))
        f.addRow("Memory budget for tabs", self._number("memory_budget_mb", 0, 262144, " MB (0 for none)"))
        self._note(
            lay,
            "You can open as many tabs as you like. Beyond the number kept live, the ones used longest ago go to sleep. "
            "A higher number means less reloading and more memory. The times count beside it: a tab that nobody uses "
            "goes to sleep after its time, also when there is no limit.",
        )
        self._check(
            lay, "quiet_busy_tabs", "Pause background tabs that keep the processor busy",
            "A hidden tab that uses more than 15% of a core for 20 seconds is paused.",
        )  # fmt: skip
        f2 = self._form(lay)
        f2.addRow(
            "Battery mode",
            self._choice("battery_mode", [("auto", "On when running on battery"), ("on", "Always on"), ("off", "Off")]),
        )
        self._note(
            lay, "Battery mode pauses tabs after 30 seconds, frees them after 5 minutes and keeps at most 3 live."
        )
        self._note(
            lay,
            "These never sleep: the tab you are looking at, pinned tabs, and tabs that are playing sound, in a call, "
            "downloading, holding text you have not sent or files you gave them, or allowed to notify you.",
        )

    def _reading(self, lay: QVBoxLayout) -> None:
        f = self._form(lay)
        f.addRow("Size of pages", self._number("page_zoom", 50, 300, " %"))
        f.addRow("Size of everything, after a restart", self._number("interface_size", 75, 250, " %"))
        f.addRow("Smallest text on pages", self._number("minimum_text", 0, 32, " pixels (0 as the site has it)"))
        f.addRow("Font on pages", self._choice("page_font", [("", "As the site has it"), *((x, x) for x in FONTS)]))
        self._check(
            lay, "text_spacing", "More space between letters, words and lines",
            "In the measure the accessibility guidelines ask every site to bear.",
        )  # fmt: skip
        self._check(lay, "underline_links", "Underline links")
        self._check(
            lay, "dark_pages", "Dark pages everywhere",
            "Also for sites that have no dark look of their own. The button left of the address switches it off for one site.",
        )  # fmt: skip
        self._check(lay, "focus_highlight", "Show clearly where the keyboard is on a page")
        self._check(lay, "less_motion", "Less movement", "Stops animation on pages. Moving pictures play once.")
        self._check(
            lay, "captions", "Show subtitles whenever a video has them",
            "Bebrow cannot make subtitles for a video that comes without. Applies to pages you open from now on.",
        )  # fmt: skip
        f2 = self._form(lay)
        f2.addRow(
            "Messages at the bottom",
            self._choice(
                "message_time",
                [
                    ("normal", "Go away by themselves"),
                    ("long", "Stay three times as long"),
                    ("stay", "Stay until closed"),
                ],
            ),
        )
        f2.addRow("Speed of reading aloud", self._number("reading_speed", 0.5, 3, " times", 2))
        keys = "Cmd" if sys.platform == "darwin" else "Ctrl"
        self._note(
            lay,
            f"{keys}+Shift+U reads the page or the marked text aloud. {keys}+Shift+L puts letters on everything that can be "
            f"pressed. {keys}+Shift+H lists the headings. F7 puts a text cursor on the page. F1 finds any command.",
        )

    def _extensions(self, lay: QVBoxLayout) -> None:
        all_ = self._ctx.extensions
        if not all_.possible:
            self._note(lay, "The engine on this computer was built without extensions.")
            return
        rows = QVBoxLayout()
        lay.addLayout(rows)

        def fill() -> None:
            clear(rows)
            if not all_.all:
                rows.addWidget(label("No extensions yet.", "soft"))
            for x in all_.all:
                part = QWidget()
                line = QHBoxLayout(part)
                line.setContentsMargins(0, 0, 0, 8)
                words = QVBoxLayout()
                words.setSpacing(2)
                on = Check(f"{x.name} {x.version}".strip())
                on.setChecked(x.on)
                on.toggled.connect(lambda now, x=x: all_.switch(x, now))
                words.addWidget(on)
                able = f"May {', '.join(x.rights)}." if x.rights else "Asks for no special rights."
                for text in filter(None, (x.about, able, f"It does not run: {x.trouble}" if x.trouble else "")):
                    self._note(words, text, 27)
                line.addLayout(words, 1)
                for caption, url, options in (("Open", x.popup, False), ("Options", x.options, True)):
                    if x.on and not url.isEmpty():
                        b = QPushButton(caption)
                        b.clicked.connect(
                            lambda _=False, x=x, o=options: (self.accept(), self._window.open_extension(x, o))
                        )
                        line.addWidget(b, 0, Qt.AlignmentFlag.AlignTop)
                b = QPushButton("Remove")
                b.clicked.connect(lambda _=False, x=x: all_.remove(x))
                line.addWidget(b, 0, Qt.AlignmentFlag.AlignTop)
                rows.addWidget(part)

        from_makers = QVBoxLayout()
        makers = self._ctx.makers
        look = QPushButton("Look for newer versions")
        look.clicked.connect(lambda: makers.look_for_newer(self._window))

        def offer() -> None:
            clear(from_makers)
            have = makers.have()
            look.setVisible(bool(have))
            missing = [m for m in MAKERS if m.key not in have]
            if missing:
                title = label("From their makers")
                title.setContentsMargins(0, 8, 0, 0)
                from_makers.addWidget(title)
            for m in missing:
                part = QWidget()
                line = QHBoxLayout(part)
                line.setContentsMargins(0, 0, 0, 4)
                line.addWidget(label(f"{m.name}. {m.about}", "soft", True), 1)
                b = QPushButton("Getting it…" if m.key in makers.busy else "Add")
                b.setEnabled(m.key not in makers.busy)
                b.setAccessibleName(f"Add {m.name}")
                b.clicked.connect(lambda _=False, m=m: makers.get(m, self._window))
                line.addWidget(b)
                from_makers.addWidget(part)

        def later() -> None:
            QTimer.singleShot(0, self, lambda: (fill(), offer()))

        for source in (all_, makers):
            source.changed.connect(later)
            self.finished.connect(lambda _r, s=source: s.changed.disconnect(later))
        fill()
        offer()
        row = QHBoxLayout()
        file, folder = QPushButton("Add from a file…"), QPushButton("Add from a folder…")

        def pick_file() -> None:
            path = QFileDialog.getOpenFileName(self, "Add an extension", "", "Extension (*.crx *.zip)")[0]
            if path:
                add_with_question(self._window, Path(path))

        def pick_folder() -> None:
            path = QFileDialog.getExistingDirectory(self, "Folder of the extension")
            if path:
                add_with_question(self._window, Path(path))

        file.clicked.connect(pick_file)
        folder.clicked.connect(pick_folder)
        row.addWidget(file)
        row.addWidget(folder)
        row.addWidget(look)
        row.addStretch()
        lay.addLayout(row)
        lay.addLayout(from_makers)
        self._note(
            lay,
            "Many makers put a finished file on their own page, often on GitHub. The stores of Chrome and Firefox cannot install into "
            "this version of Bebrow. An extension can see what its rights allow, often every page you visit, so add only ones you "
            "trust. They do not run in private windows. What lies behind an extension's button opens in a tab.",
        )

    def _privacy(self, lay: QVBoxLayout) -> None:
        self._check(lay, "blocking", "Block ads and trackers", f"{self._ctx.blocker.rules:,} rules in use.")
        f = self._form(lay)
        f.addRow(
            "Cookie notices",
            self._choice("cookie_notices", [("", "Leave them"), ("no", "Say no to them"), ("hide", "Hide them")]),
        )
        self._note(
            lay,
            "Saying no presses the button that refuses, or switches off all that can be, and never a yes: a notice "
            "without a choice is left alone, closed or hidden. "
            "Hiding downloads one more list, answers nothing, and a few sites stop scrolling with it.",
        )
        self._check(
            lay,
            "block_third_party_cookies",
            "Block cookies from other sites",
            "Stops most cross-site tracking. Some embedded log-ins need it off for that site.",
        )
        self._check(
            lay, "https_only", "Open sites only with encryption",
            "Where a site has none, Bebrow asks first. Computers in your own network are left out.",
        )  # fmt: skip
        lay.addWidget(label("Rules of your own"))
        own = QPlainTextEdit(self._s["own_rules"])
        own.setPlaceholderText("example.org##.banner")
        own.setAccessibleName("Rules of your own")
        own.setTabChangesFocus(True)
        own.setFixedHeight(72)
        rest = QTimer(own, singleShot=True, interval=900)
        rest.timeout.connect(lambda: self._s.__setitem__("own_rules", own.toPlainText()))
        own.textChanged.connect(rest.start)
        self.finished.connect(lambda _r: self._s.__setitem__("own_rules", own.toPlainText()))
        lay.addWidget(own)
        self._note(
            lay,
            "One to a line, in the form EasyList uses. “Hide something on this page” in the menu adds one for you.",
        )
        self._check(
            lay, "javascript", "Allow JavaScript", "Turning this off breaks many sites. You can allow it per site."
        )
        self._check(
            lay,
            "sound_needs_click",
            "No sound before you click or type on a page",
            "Stops videos that start talking by themselves. Applies to pages you open from now on.",
        )
        self._check(
            lay,
            "lite_mode",
            "Lite mode everywhere",
            "No autoplay, no web fonts, and large pictures load only when you click them.",
        )
        f = self._form(lay)
        f.addRow("Large picture means over", self._number("lite_image_kb", 10, 10000, " KB"))
        self._check(
            lay, "auto_update_lists", "Keep the ad blocker's lists fresh",
            "Every four days, straight from the list makers. This is the only thing Bebrow downloads on its own.",
        )  # fmt: skip
        row = QHBoxLayout()
        update = QPushButton("Refresh lists")
        when = self._ctx.updater.last_update()
        state = label(
            "Last update: "
            + (
                datetime.fromtimestamp(when).strftime("%d %b %Y, %H:%M")
                if when
                else "using the lists that came with Bebrow"
            ),
            "soft",
            True,
        )
        self._ctx.updater.status.connect(state.setText)
        update.clicked.connect(self._ctx.updater.update_now)
        row.addWidget(update)
        row.addWidget(state, 1)
        lay.addLayout(row)
        clear = QPushButton("Clear browsing data…")
        clear.clicked.connect(self._window.clear_data)
        lay.addWidget(clear, 0, Qt.AlignmentFlag.AlignLeft)

    def _sites(self, lay: QVBoxLayout) -> None:
        self._note(
            lay, "Choices you made for single sites. Pick one and press Forget to go back to the normal settings."
        )
        listing = QListWidget()
        listing.setMinimumHeight(260)
        listing.setWordWrap(True)
        words = {
            "javascript": "JavaScript",
            "blocking": "blocking",
            "lite": "lite mode",
            "never_sleep": "stays awake",
            "zoom": "zoom",
            "dark": "dark page",
        }

        def fill() -> None:
            listing.clear()
            for host, choices in sorted(self._s.sites().items()):
                bits = []
                for k, v in choices.items():
                    bits.append(
                        f"zoom {v:.0%}"
                        if k == "zoom"
                        else words[k]
                        if k == "never_sleep" and v
                        else f"{words[k]} {'on' if v else 'off'}"
                    )
                listing.addItem(f"{host}:  {', '.join(bits)}")
            for origin, answers in sorted(self._s.rights().items()):
                for name, yes in answers.items():
                    item = QListWidgetItem(f"{origin}  {'always' if yes else 'never'} allowed: {name}")
                    item.setData(Qt.ItemDataRole.UserRole, (origin, name))
                    listing.addItem(item)
            button.setEnabled(listing.count() > 0)
            if not listing.count():
                listing.addItem("None yet. The button left of the address bar has the choices for the site you are on.")
                listing.item(0).setFlags(Qt.ItemFlag.NoItemFlags)

        def forget() -> None:
            item = listing.currentItem()
            kept = item.data(Qt.ItemDataRole.UserRole) if item else None
            if kept:
                self._window._forget_kept(*kept)
                fill()
            elif item:
                host = item.text().split(":")[0]
                for key in list(self._s.sites().get(host, {})):
                    self._s.set_site(host, key, None)
                fill()

        button = QPushButton("Forget")
        fill()
        button.clicked.connect(forget)
        lay.addWidget(listing, 1)
        lay.addWidget(button, 0, Qt.AlignmentFlag.AlignLeft)

    def _computers(self, lay: QVBoxLayout) -> None:
        every = self._ctx.sharing
        self._note(
            lay,
            "The same bookmarks and pages kept for later on all your computers, their open tabs in the menu, and a way to send a "
            "page from one to the other. Without an account: you choose a folder that all of them see, such as one in Dropbox, "
            "OneDrive or Syncthing, a network drive, or a USB stick.",
        )
        rows = QVBoxLayout()
        lay.addLayout(rows)

        def pick() -> None:
            path = QFileDialog.getExistingDirectory(
                self, "A folder that all your computers see", self._s["share_folder"]
            )
            if path:
                self._s["share_folder"] = path

        def fill() -> None:
            clear(rows)
            top = QWidget()
            line = QHBoxLayout(top)
            line.setContentsMargins(0, 0, 0, 0)
            line.addWidget(label(every.folder or "No folder chosen, so nothing is shared.", "soft", True), 1)
            choose = QPushButton("Change…" if every.on else "Choose a folder…")
            choose.clicked.connect(pick)
            line.addWidget(choose)
            rows.addWidget(top)
            if not every.on:
                return
            stop = QPushButton("Stop")
            stop.clicked.connect(lambda: self._s.__setitem__("share_folder", ""))
            line.addWidget(stop)
            name = QLineEdit(self._s["share_name"])
            name.setPlaceholderText(every.name)
            name.setMaxLength(40)
            name.editingFinished.connect(lambda: self._s.__setitem__("share_name", name.text().strip()))
            self._form(rows).addRow("Name of this computer", name)
            self._check(
                rows, "share_tabs", "Show the tabs open here to your other computers", "Never those of private windows."
            )
            state = QWidget()
            line = QHBoxLayout(state)
            line.setContentsMargins(0, 0, 0, 8)
            line.addWidget(label(every.status, "soft", True), 1)
            look = QPushButton("Look now")
            look.clicked.connect(every.look)
            line.addWidget(look)
            rows.addWidget(state)
            rows.addWidget(label("Your other computers"))
            if not every.others:
                self._note(rows, "None yet. Choose the same folder in Bebrow on another computer.")
            for o in every.others:
                part = QWidget()
                line = QHBoxLayout(part)
                line.setContentsMargins(0, 0, 0, 4)
                marks = sum(not m.gone for m in o.marks.values())
                when = datetime.fromtimestamp(min(max(o.when, 0), 4e9)).strftime("%d %b %Y, %H:%M")
                about = f"{o.name or 'A computer'}. Bookmarks: {marks}, open tabs: {len(o.tabs)}, last change {when}"
                line.addWidget(label(about, "soft", True), 1)
                gone = QPushButton("Remove")
                gone.setAccessibleName(f"Remove {o.name}")
                gone.setToolTip("Takes a computer you no longer use out of the list. Its bookmarks stay.")
                gone.clicked.connect(lambda _=False, i=o.ident: every.forget(i))
                line.addWidget(gone)
                rows.addWidget(part)

        def later() -> None:
            # Not while somebody writes the name.
            if not isinstance(self.focusWidget(), QLineEdit) or self.focusWidget() is self.find:
                QTimer.singleShot(0, self, fill)

        every.changed.connect(later)
        self.finished.connect(lambda _r: every.changed.disconnect(later))
        fill()
        self._note(
            lay,
            "Bebrow writes one file for each computer into it. The files are not encrypted, so whoever can open the folder can "
            "read your bookmarks and, if you leave that on, your open tabs. History, passwords, cookies and settings are never in it.",
        )

    def _keyboard(self, lay: QVBoxLayout) -> None:
        keys, mine = self._ctx.keys, self._window.key_commands()
        self._note(lay, "Press the button beside a command, then the keys you want for it. Esc leaves it as it was.")
        said = label("", "strong", True)
        lay.addWidget(said)
        rows: dict[str, tuple[KeyButton, QPushButton]] = {}

        def show() -> None:
            for ident, (button, usual) in rows.items():
                button.show_keys(keys.first(ident))
                usual.setText("Usual" if keys.changed(ident) else "None")
                usual.setVisible(keys.changed(ident) or bool(keys.first(ident)))

        def chosen(ident: str, wanted: str | None) -> None:
            had = keys.of(wanted) if wanted else None
            trouble = Shortcuts.problem(wanted) if wanted else ""
            if not trouble:
                self._s["own_keys"] = keys.changed_to(ident, wanted)
                name = next((c.name for c in keys.all if c.id == had), "")
                trouble = f"{wanted} did “{name}” before." if had and had != ident else ""
            said.setText(trouble)
            show()

        grid = QGridLayout()
        grid.setColumnStretch(0, 1)
        lay.addLayout(grid)
        for n, c in enumerate(c for c in keys.all if c.id in mine):
            button, usual = KeyButton(c.name, lambda k, i=c.id: chosen(i, k)), QPushButton()
            usual.clicked.connect(lambda _=False, i=c.id: chosen(i, None if keys.changed(i) else ""))
            usual.setAccessibleName(f"Usual keys or none for {c.name}")
            rows[c.id] = button, usual
            for at, w in enumerate((label(c.name), usual, button)):
                grid.addWidget(w, n, at)
        show()
        every = QPushButton("All as they were")
        every.clicked.connect(lambda: (self._s.__setitem__("own_keys", ""), said.setText(""), show()))
        lay.addWidget(every, 0, Qt.AlignmentFlag.AlignLeft)
        self._note(
            lay, "Ctrl and a number from 1 to 9 goes to a tab. Keys that text needs, such as Ctrl+C, stay as they are."
        )

    def _about(self, lay: QVBoxLayout) -> None:
        top = QHBoxLayout()
        mark = QLabel()
        mark.setPixmap(theme.app_icon().pixmap(48, 48))
        names = QVBoxLayout()
        names.setSpacing(2)
        names.addWidget(label(APP_NAME, "big"))
        names.addWidget(label(TAGLINE))
        top.addWidget(mark)
        top.addSpacing(8)
        top.addLayout(names, 1)
        lay.addLayout(top)
        self._note(
            lay,
            "Experimental software. Please do not use it for banking or anything you cannot afford to have go wrong.",
        )
        versions = [
            f"Version {__version__}",
            f"Engine: Qt WebEngine, based on Chromium {qWebEngineChromiumVersion()} with security fixes up to {qWebEngineChromiumSecurityPatchVersion()}",
            f"Qt {qVersion()}",
        ]
        for item in LISTS:
            text = self._ctx.blocker.list_text(item.key)
            if text:
                versions.append(f"{item.title}: {list_version(text)}")
        versions.append(f"Your data: {self._ctx.folder}")
        n = label("\n".join(versions), "soft", True)
        n.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        lay.addWidget(n)
        self._note(
            lay,
            "Bebrow has no accounts and sends no usage data. Its own code is under the MIT licence. Qt and PySide6 are used under the LGPL.",
        )
        self._note(
            lay,
            "Bebrow does not update itself. Newer versions carry fixes for the engine: "
            + ("download the latest build." if getattr(sys, "frozen", False) else "run python run.py --update."),
        )
        f = self._form(lay)
        f.addRow(
            "Graphics acceleration",
            self._choice("hardware_acceleration", [("auto", "Automatic"), ("on", "On"), ("off", "Off")]),
        )
        self._note(lay, "Takes effect after a restart.")
        lay.addSpacing(8)
        gone = QPushButton("Remove Bebrow completely…")
        gone.clicked.connect(start_remover)
        lay.addWidget(gone, 0, Qt.AlignmentFlag.AlignLeft)
        self._note(lay, "Shows everything Bebrow keeps on this computer, and deletes it if you agree.")


def start_remover() -> None:
    """In a program of its own, so that it can delete this one."""
    me = [sys.executable] if getattr(sys, "frozen", False) else [sys.executable, "-m", "bebrow"]
    if sys.platform == "win32":
        return
    subprocess.Popen([*me, "--remove"], cwd=Path(__file__).resolve().parents[2], start_new_session=True)


class PageDialog(QDialog):
    """What a page wants to say or ask, clearly marked as coming from the page."""

    def __init__(self, window: Window, kind: str, host: str, text: str, default: str, again: bool) -> None:
        super().__init__(window)
        self.setWindowTitle(f"Message from {host}")
        box = QVBoxLayout(self)
        box.setSpacing(10)
        box.addWidget(label(f"{host} says:", "soft"))
        words = label(text[:1500] + ("…" if len(text) > 1500 else ""), wrap=True)
        words.setMinimumWidth(360)
        box.addWidget(words)
        self.answer = QLineEdit(default)
        self.answer.setAccessibleName("Answer")
        self.answer.setVisible(kind == "prompt")
        box.addWidget(self.answer)
        self.silence = Check("No more messages from this page")
        self.silence.setVisible(again)
        box.addWidget(self.silence)
        buttons = QDialogButtonBox()
        ok = buttons.addButton("OK", QDialogButtonBox.ButtonRole.AcceptRole)
        ok.setProperty("primary", True)
        ok.setDefault(True)
        if kind != "alert":
            buttons.addButton("Cancel", QDialogButtonBox.ButtonRole.RejectRole)
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        box.addWidget(buttons)
        self.setMaximumWidth(620)


class SignInDialog(QDialog):
    """For servers that ask for a name and password themselves, such as routers and test sites.
    What is typed goes to the engine for this request and is kept nowhere."""

    def __init__(self, window: Window, who: str, realm: str, encrypted: bool) -> None:
        super().__init__(window)
        self.setWindowTitle("Log in")
        box = QVBoxLayout(self)
        box.setSpacing(10)
        box.addWidget(label(f"{who} asks for a name and password.", wrap=True))
        if realm:
            box.addWidget(label(f'It calls this area "{realm[:80]}".', "soft", True))
        if not encrypted:
            box.addWidget(
                label(
                    "This connection is not encrypted. Others on the network could read what you type.", "danger", True
                )
            )
        self.name, self.password = QLineEdit(), QLineEdit()
        self.password.setEchoMode(QLineEdit.EchoMode.Password)
        form = QFormLayout()
        form.addRow("Name", self.name)
        form.addRow("Password", self.password)
        box.addLayout(form)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Cancel)
        go = buttons.addButton("Log in", QDialogButtonBox.ButtonRole.AcceptRole)
        go.setProperty("primary", True)
        go.setDefault(True)
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        plain_buttons(buttons)
        box.addWidget(buttons)
        self.setMinimumWidth(380)


class BringOverDialog(QDialog):
    """Bookmarks and history of another browser on this computer."""

    def __init__(self, window: Window, from_file: Callable[[], None], home: Path | None = None) -> None:
        super().__init__(window)
        self._window = window
        self.setWindowTitle("Bring over bookmarks")
        box = QVBoxLayout(self)
        box.setSpacing(8)
        self.found = other_browsers.find(home or Path.home())[:8]
        self.choices: list[QRadioButton] = []
        buttons = QDialogButtonBox()
        file = buttons.addButton("From a file…", QDialogButtonBox.ButtonRole.ResetRole)
        file.clicked.connect(lambda: (self.reject(), from_file()))
        self.bookmarks, self.history = Check("Bookmarks"), Check("History of the last 90 days")
        self.bar = Check("Show them in a bar under the address")
        if self.found:
            box.addWidget(label("Bring over from", "strong"))
            for b in self.found:
                choice = QRadioButton(b.name)
                choice.setChecked(not self.choices)
                self.choices.append(choice)
                box.addWidget(choice)
            box.addSpacing(6)
            for c in (self.bookmarks, self.bar, self.history):
                c.setChecked(True)
                box.addWidget(c)
            self.bookmarks.toggled.connect(self.bar.setEnabled)
            for c in (self.bookmarks, self.history):
                c.toggled.connect(
                    lambda _on: self.go.setEnabled(self.bookmarks.isChecked() or self.history.isChecked())
                )
            about = (
                "Nothing changes there. Passwords and cookies stay where they are, and Bebrow does not look at them."
            )
            buttons.addButton("Cancel", QDialogButtonBox.ButtonRole.RejectRole)
            self.go = buttons.addButton("Bring over", QDialogButtonBox.ButtonRole.AcceptRole)
            self.go.setProperty("primary", True)
            self.go.setDefault(True)
        else:
            box.addWidget(label("No other browser found", "strong"))
            about = "Bebrow looks for Chrome, Edge, Firefox, Brave, Opera, Vivaldi and Chromium. Bookmarks also come from a file that any browser can export."
            buttons.addButton("Close", QDialogButtonBox.ButtonRole.RejectRole)
        note = label(about, "soft", True)
        note.setMinimumWidth(400)
        box.addWidget(note)
        buttons.accepted.connect(self._bring)
        buttons.rejected.connect(self.reject)
        plain_buttons(buttons)
        box.addWidget(buttons)

    def _bring(self) -> None:
        source = next(b for b, c in zip(self.found, self.choices, strict=True) if c.isChecked())
        self.accept()
        marks, pages = self.bookmarks.isChecked(), self.history.isChecked()
        context, toast = self._window.context, self._window.area.toast
        QGuiApplication.setOverrideCursor(Qt.CursorShape.WaitCursor)
        try:
            found, seen = other_browsers.read(source, context.folder, time.time(), marks, pages)
        finally:
            QGuiApplication.restoreOverrideCursor()
        try:
            m = context.library.import_bookmarks(found or [])
            h = context.library.import_history(seen or [])
        except sqlite3.Error:
            toast.say("They could not be saved. The disk may be full.")
            return
        failed = [
            w for w, asked, got in (("bookmarks", marks, found), ("history", pages, seen)) if asked and got is None
        ]
        came = [
            f"{n:,} {one if n == 1 else many}"
            for n, one, many in ((m, "bookmark", "bookmarks"), (h, "page of history", "pages of history"))
            if n
        ]
        trouble = f"The {' and the '.join(failed)} could not be read" if failed else ""
        if came:
            toast.say(
                f"{' and '.join(came)} came over from {source.name}" + (f". {trouble}." if trouble else ""), seconds=8
            )
        else:
            toast.say(f"{trouble}. Close {source.name} and try again." if trouble else f"Nothing new in {source.name}")
        if m and self.bar.isChecked():
            context.settings["bookmarks_bar"] = True
        for w in context.windows:
            w.marks_changed()
            if w.panel:
                w.panel.refresh()


class ClearDataDialog(QDialog):
    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setWindowTitle("Clear browsing data")
        self._window = window
        box = QVBoxLayout(self)
        box.setSpacing(10)
        self.since = Combo()
        for text, seconds in (("Everything", 0), ("Last hour", 3600), ("Last day", 86400), ("Last week", 604800)):
            self.since.addItem(text, seconds)
        self.history = Check("History, download list and saved sessions")
        self.cookies = Check("Cookies and log-ins")
        self.cache = Check("Cached files")
        self.history.setChecked(True)
        self.cache.setChecked(True)
        row = QHBoxLayout()
        row.addWidget(label("Time range for history"))
        row.addWidget(self.since)
        row.addStretch()
        box.addLayout(row)
        for b in (self.history, self.cookies, self.cache):
            box.addWidget(b)
        box.addWidget(
            label(
                "Cookies and cached files are always cleared completely. Clearing cookies signs you out of sites.",
                "soft",
                True,
            )
        )
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Cancel)
        go = buttons.addButton("Clear", QDialogButtonBox.ButtonRole.AcceptRole)
        go.setProperty("primary", True)
        buttons.accepted.connect(self._clear)
        buttons.rejected.connect(self.reject)
        plain_buttons(buttons)
        box.addWidget(buttons)

    def _clear(self) -> None:
        seconds = self.since.currentData()
        cleared = self._window.context.clear_data(
            self.history.isChecked(),
            self.cookies.isChecked(),
            self.cache.isChecked(),
            time.time() - seconds if seconds else 0,
        )
        self.accept()
        if not cleared:
            self._window.area.toast.say("The history could not be cleared. The disk may be full.", seconds=8)
