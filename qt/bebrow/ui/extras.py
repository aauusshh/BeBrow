"""Smaller things of the window: finding commands, reading later, codes for the phone, profiles, sites with a window of
their own, hiding things on pages."""

from __future__ import annotations

import sys
from pathlib import Path
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QSize, Qt, QUrl
from PySide6.QtGui import QAction, QColor, QGuiApplication, QImage, QPainter, QPalette, QPixmap
from PySide6.QtWidgets import (
    QDialog,
    QDialogButtonBox,
    QLabel,
    QLineEdit,
    QListWidgetItem,
    QMenu,
    QMessageBox,
    QStyledItemDelegate,
    QStyleOptionViewItem,
    QVBoxLayout,
)

from bebrow import profiles, qr
from bebrow.links import clean
from bebrow.settings import site_key
from bebrow.shortcuts import sequence
from bebrow.tab import APP_WORLD
from bebrow.ui.parts import TabSearch, label, plain_buttons
from bebrow.urls import display_url, shown_host

if TYPE_CHECKING:
    from bebrow.ui.window import Window

    Base = Window
else:
    Base = object

LATER = "Read later"
SPEEDS = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4]
ROLE = Qt.ItemDataRole.UserRole
KEYS = Qt.ItemDataRole.UserRole + 1


class Keys(QStyledItemDelegate):
    """Draws the shortcut at the right end of a command."""

    def paint(self, p: QPainter, option: QStyleOptionViewItem, index: Any) -> None:
        super().paint(p, option, index)
        keys = index.data(KEYS)
        if keys:
            p.save()
            p.setPen(option.palette.color(QPalette.ColorRole.PlaceholderText))
            p.drawText(
                option.rect.adjusted(0, 0, -12, 0), Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter, keys
            )
            p.restore()


class CommandSearch(TabSearch):
    """Type a few letters to find any command and see its shortcut."""

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.field.setPlaceholderText("Find a command or a shortcut")
        self.field.setAccessibleName("Find a command")
        self.list.setItemDelegate(Keys(self.list))
        self._all: list[QAction] = []

    def open(self) -> None:
        self._all = self._window.commands()
        super().open()

    def _fill(self, text: str) -> None:
        self.list.clear()
        words = text.lower().split()
        for a in self._all:
            keys = a.shortcut().toString(a.shortcut().SequenceFormat.NativeText)
            name = a.text().replace("&&", "&")
            if all(w in f"{name} {keys}".lower() for w in words):
                item = QListWidgetItem(name)
                item.setData(KEYS, keys)
                item.setData(Qt.ItemDataRole.AccessibleTextRole, f"{name}, {keys}" if keys else name)
                item.setData(ROLE, a)
                item.setSizeHint(QSize(100, 34))
                self.list.addItem(item)
        self.list.setCurrentRow(0)
        rows = max(1, self.list.count())
        self.resize(self.width(), min(66 + min(rows, 11) * 34, max(120, self._window.height() - 140)))

    def _pick(self, item: QListWidgetItem | None) -> None:
        self.hide()
        self._window.focus_page()
        if item:
            item.data(ROLE).trigger()


class Ask(QDialog):
    """A name, and whatever else belongs to the question."""

    def __init__(self, window: Window, title: str, text: str, name: str, yes: str) -> None:
        super().__init__(window)
        self.setWindowTitle(title)
        box = QVBoxLayout(self)
        box.setSpacing(10)
        note = label(text, "", True)
        note.setMinimumWidth(380)
        box.addWidget(note)
        self.name = QLineEdit(name)
        self.name.setAccessibleName("Name")
        self.name.setPlaceholderText("Name")
        box.addWidget(self.name)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Cancel)
        go = buttons.addButton(yes, QDialogButtonBox.ButtonRole.AcceptRole)
        go.setProperty("primary", True)
        go.setDefault(True)
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        plain_buttons(buttons)
        box.addWidget(buttons)


def picture(text: str, size: int = 7) -> QPixmap | None:
    rows = qr.draw(text)
    if rows is None:
        return None
    n = len(rows)
    image = QImage(n + 8, n + 8, QImage.Format.Format_RGB32)  # four squares of white around it belong to the code
    image.fill(QColor("white"))
    for y, row in enumerate(rows):
        for x, on in enumerate(row):
            if on:
                image.setPixelColor(x + 4, y + 4, QColor("black"))
    return QPixmap.fromImage(image.scaled((n + 8) * size, (n + 8) * size))


def menu_entry(name: str, url: str) -> str:
    """The text of an entry in the menu of programs on Linux."""

    def quoted(part: str) -> str:
        for c in '\\"`$':
            part = part.replace(c, "\\" + c)
        return '"' + part.replace("%", "%%") + '"'

    own = [f"--profile={profiles.mine}"] if profiles.mine else []
    # Quoting is undone twice: once for the file, once for the command.
    start = " ".join(quoted(p) for p in profiles.command(*own, f"--app={url}")).replace("\\", "\\\\")
    plain = " ".join(name.split()).replace("\\", "\\\\")
    return "\n".join(
        [
            "[Desktop Entry]", "Type=Application", f"Name={plain}", f"Exec={start}", f"Path={Path(profiles.__file__).resolve().parent.parent}",
            "Icon=bebrow", "Categories=Network;", "Terminal=false", "",
        ]
    )  # fmt: skip


class Extras(Base):
    """A part of Window."""

    # -- commands ----------------------------------------------------------------------------

    def commands(self) -> list[QAction]:
        """All commands in one list, those with a menu of their own written out."""
        self._commands_menu = menu = self.build_menu()  # kept, or its commands go with it
        found: dict[str, QAction] = {}

        def add(text: str, keys: str, do: Any, on: bool = True) -> None:
            a = QAction(text, menu)
            if keys := self.context.keys.shown(keys):
                a.setShortcut(sequence(keys))
            a.triggered.connect(lambda _=False: do())
            if on:
                found.setdefault(text, a)

        def walk(m: QMenu, before: str = "") -> None:
            for a in m.actions():
                sub = a.menu()
                if sub is not None:
                    if not sub.property("changing") and a.isEnabled():
                        walk(sub, {"Show": "Show ", "Profiles": "Profile: "}.get(a.text(), ""))
                elif not a.isSeparator() and a.isEnabled() and a.text() != "Find a command…":
                    text = a.text()
                    if before == "Show ":
                        text = before + text[0].lower() + text[1:]
                    elif before == "Profile: " and a.isCheckable():
                        text = before + text
                    a.setText(text)
                    found.setdefault(text, a)

        walk(menu)
        t = self.current
        page = bool(t and t.page)
        add("Go to the address field", "Ctrl+L", self.focus_address)
        add("Next tab", "Ctrl+Tab", lambda: self._step(1))
        add("Previous tab", "Ctrl+Shift+Tab", lambda: self._step(-1))
        add("Close tab", "Ctrl+W", lambda: self.current and self.ask_close(self.current))
        add("Reopen closed tab", "Ctrl+Shift+T", self.reopen, bool(self.closed))
        add("Close window", "Ctrl+Shift+W", self.close)
        add("Back", "Alt+Left", self.b_back.click, self.b_back.isEnabled())
        add("Forward", "Alt+Right", self.b_forward.click, self.b_forward.isEnabled())
        add("Reload", "Ctrl+R", lambda: t and t.reload(), page)
        add("Bookmark this page", "Ctrl+D", self.toggle_bookmark, self.b_star.isEnabled())
        add("Mute or unmute this tab", "Ctrl+M", self.toggle_mute, page)
        add("Open file", "Ctrl+O", self.open_file)
        add("Save page", "Ctrl+S", self.save_page, page)
        add("Clear browsing data", "", self.clear_data)
        for part in (
            "Tabs and memory",
            "Reading and seeing",
            "Blocking and privacy",
            "Extensions",
            "Sites",
            "Several computers",
            "Keyboard",
            "About",
        ):
            add(f"Settings: {part}", "", lambda p=part: self.open_settings(p))
        return sorted(found.values(), key=lambda a: a.text().lower())

    # -- reading later ------------------------------------------------------------------------

    def read_later(self, url: QUrl | None = None, title: str = "") -> None:
        """A folder of the bookmarks, so it is saved, searched and exported like them."""
        t = self.current
        if url is None:
            if not t or not self.can_bookmark(t):
                return
            url, title = t.url, t.label
        lib, address = self.context.library, url.toString()
        if lib.is_bookmarked(address):
            self.area.toast.say("This page is bookmarked already")
            return
        lib.add_bookmark(address, title or display_url(url), LATER)
        self.app().marks_changed()
        self.area.toast.say("Kept under “Read later”", "Undo", lambda: self.remove_bookmark(address))

    def fill_later(self, menu: QMenu) -> None:
        t = self.current
        menu.addAction("Keep this page for later", self.read_later).setEnabled(bool(t and self.can_bookmark(t)))
        menu.addSeparator()
        lib = self.context.library
        kept = [e for e in lib.bookmarks_in_order() if e.folder == LATER][::-1][:20]

        def read(e: Any) -> None:
            self.open_url(QUrl(e.url), new_tab=bool(self.current and not self.current.blank))
            lib.remove_bookmark(e.url)  # read is read. A way back stays for a moment

            def keep() -> None:
                lib.add_bookmark(e.url, e.title, LATER)
                self.app().marks_changed()

            self.app().marks_changed()
            self.area.toast.say("Taken off the list", "Keep it", keep, 8)

        for e in kept:
            menu.addAction((e.title or e.url)[:60].replace("&", "&&"), lambda e=e: read(e))
        if not kept:
            menu.addAction("Nothing kept for later").setEnabled(False)

    # -- other computers -----------------------------------------------------------------------

    def fill_computers(self, menu: QMenu) -> None:
        """The tabs of the other computers, what they sent here, and sending this page to one of them."""
        every = self.context.sharing

        def pages(target: QMenu, all_: list[tuple[str, str]]) -> None:
            for url, title in all_:
                target.addAction((title or url)[:60].replace("&", "&&"), lambda u=url: self.new_tab(QUrl(u)))

        for o in every.others:
            name = o.name.replace("&", "&&")
            if o.tabs:
                pages(menu.addMenu(f"Tabs on {name}"), [(t.url, t.title) for t in o.tabs[:40]])
            else:
                menu.addAction(f"No tabs on {name}").setEnabled(False)
        if sent := every.received():
            pages(menu.addMenu("Sent to this computer"), [(s.url, s.title) for _o, s in sent[:20]])
        t = self.current
        if t and t.url.scheme() in ("http", "https") and every.others:
            menu.addSeparator()
            for o in every.others:
                menu.addAction(f"Send this page to {o.name}".replace("&", "&&"), lambda o=o, t=t: self._send(o, t))
        if not every.others:
            menu.addAction("None in the folder yet").setEnabled(False)
        menu.addSeparator()
        menu.addAction("Settings for several computers", lambda: self.open_settings("Several computers"))

    def _send(self, to: Any, tab: Any) -> None:
        if self.context.sharing.send(to, tab.url.toString(), tab.label):
            self.area.toast.say(f"On its way to {to.name}. It shows there once the folder has been copied.")

    # -- the speed of a video --------------------------------------------------------------------

    def video_speed(self, by: int) -> None:
        """One step faster or slower."""
        find = "find(s=>s>v.playbackRate+.01)??4" if by > 0 else "findLast(s=>s<v.playbackRate-.01)??.25"
        self.set_speed(f"({SPEEDS}.{find})")

    def set_speed(self, to: str) -> None:
        def told(now: Any) -> None:
            if not now:
                text = "No video was found on this page"
            elif now < 0:
                text = "The video here belongs to another site. Open it there to change its speed."
            else:
                text = f"The video plays at {now:g} times its speed"
            self.area.toast.say(text)

        # The video that plays, or else the largest one. A site that sets the speed again by itself wins.
        code = (
            "(()=>{const v=[...document.querySelectorAll('video,audio')].sort((a,b)=>a.paused-b.paused||"
            "b.offsetWidth*b.offsetHeight-a.offsetWidth*a.offsetHeight)[0];if(!v)return document.querySelector('iframe')?-1:0;"
            f"return v.defaultPlaybackRate=v.playbackRate={to}}})()"
        )
        if self.current and self.current.page:
            self.current.page.runJavaScript(code, APP_WORLD, told)

    # -- addresses ----------------------------------------------------------------------------

    def copy_clean(self, url: str) -> None:
        plain = clean(url)
        QGuiApplication.clipboard().setText(plain)
        same = "Copied. There was nothing in it that follows you."
        self.area.toast.say(same if plain == url else "Copied without the parts that follow you")

    def show_qr(self) -> None:
        t = self.current
        pm = picture(clean(t.url.toString())) if t and t.host else None
        if not t or pm is None:
            self.area.toast.say("This address is too long for a code")
            return
        d = QDialog(self)
        d.setWindowTitle("Open on a phone")
        box = QVBoxLayout(d)
        code = QLabel()
        code.setPixmap(pm)
        code.setAccessibleName("QR code of this page's address")
        box.addWidget(code, 0, Qt.AlignmentFlag.AlignHCenter)
        note = label(
            f"Point the phone's camera at it. It holds the address of this page at {shown_host(t.url)}.", "soft", True
        )
        box.addWidget(note)
        d.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        d.open()

    # -- things on a page that nobody wants to see ---------------------------------------------

    def hide_something(self) -> None:
        t = self.current
        if not t or not t.page or not t.host:
            return
        s, host, toast = self.context.settings, site_key(t.host), self.area.toast
        toast.say("Click what should be hidden. Arrow up takes more, Escape ends.", seconds=8)

        def picked(selector: str) -> None:
            toast.hide()
            if not selector or not t.page:
                return
            rule = f"{host}##{selector}"
            s["own_rules"] = "\n".join([*filter(None, s["own_rules"].split("\n")), rule])
            t.hide_now(selector)

            def undo() -> None:
                s["own_rules"] = "\n".join(r for r in s["own_rules"].split("\n") if r != rule)
                t.show_again()

            toast.say(f"Hidden on {host} from now on", "Undo", undo, 10)

        t.pick(picked)

    # -- sound --------------------------------------------------------------------------------

    def fill_playing(self, menu: QMenu) -> None:
        for t in self.context.tabs():
            if t.audible or t.muted:
                sub = menu.addMenu(t.label[:50].replace("&", "&&"))
                sub.addAction("Go to it", lambda t=t: self.go_to_tab(t))
                sub.addAction("Unmute" if t.muted else "Mute", lambda t=t: t.set_muted(not t.muted))

    # -- profiles -------------------------------------------------------------------------------

    def fill_profiles(self, menu: QMenu) -> None:
        names = ["", *profiles.every()]
        for n in names:
            a = menu.addAction(
                profiles.shown(n).replace("&", "&&"), lambda n=n: None if n == profiles.mine else self._start(n)
            )
            a.setCheckable(True)
            a.setChecked(n == profiles.mine)
        menu.addSeparator()
        menu.addAction("New profile…", self.new_profile)
        others = [n for n in names if n and n != profiles.mine]
        if others:
            sub = menu.addMenu("Delete a profile")
            sub.setProperty("changing", True)
            for n in others:
                sub.addAction(n.replace("&", "&&") + "…", lambda n=n: self.delete_profile(n))

    def _start(self, name: str) -> None:
        if not profiles.start(name):
            self.area.toast.say("It did not start")

    def new_profile(self) -> None:
        text = (
            "A profile has its own tabs, bookmarks, history, cookies, extensions and settings, and a window of its own."
        )
        d = Ask(self, "New profile", text, "", "Make it")
        if not d.exec():
            return
        name = profiles.clean(d.name.text())
        if not name or name.lower() in map(str.lower, profiles.every()):
            self.area.toast.say("There is a profile with this name" if name else "A profile needs a name")
            return
        profiles.data_of(name).mkdir(parents=True, exist_ok=True)
        self._start(name)

    def delete_profile(self, name: str) -> None:
        box = QMessageBox(self)
        box.setWindowTitle("Delete this profile?")
        box.setText(
            f"The tabs, bookmarks, history, cookies and settings of “{name}” will be deleted from this computer."
        )
        box.setInformativeText("This cannot be undone. Files that were downloaded stay.")
        yes = box.addButton("Delete", QMessageBox.ButtonRole.DestructiveRole)
        box.setDefaultButton(box.addButton("Cancel", QMessageBox.ButtonRole.RejectRole))
        box.exec()
        if box.clickedButton() is not yes:
            return
        if profiles.running(name):
            self.area.toast.say(f"Close the windows of “{name}” first")
        elif profiles.delete(name):
            self.area.toast.say(f"“{name}” was deleted")
        else:
            self.area.toast.say("Some of its files could not be deleted")

    # -- a site with a window of its own ------------------------------------------------------------

    def make_app(self) -> None:
        t = self.current
        if not t or not t.host or self.private:
            return
        url = bytes(t.url.toEncoded().data()).decode()
        if sys.platform.startswith("linux"):
            text = f"{shown_host(t.url)} gets an entry in the menu of programs and opens in a window without tabs."
            d = Ask(self, "A window of its own", text, t.label[:60], "Make it")
            if not d.exec():
                return
            name = d.name.text().strip() or shown_host(t.url)
            try:
                self.write_entry(name, url)
            except OSError:
                self.area.toast.say("The entry could not be written")
                return
        self.app().open_app(t.url)

    @staticmethod
    def write_entry(name: str, url: str, folder: Path | None = None) -> Path:
        import hashlib
        import os

        share = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
        folder = folder or share / "applications"
        folder.mkdir(parents=True, exist_ok=True)
        key = hashlib.sha256(f"{profiles.mine}\n{url}".encode()).hexdigest()[:12]
        file = folder / f"bebrow-site-{key}.desktop"
        file.write_text(menu_entry(name, url), "utf-8")
        return file
