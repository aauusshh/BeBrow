"""The address bar and its suggestions. Suggestions come only from this computer."""

from __future__ import annotations

import re
from typing import TYPE_CHECKING

from PySide6.QtCore import QEvent, QObject, QPoint, Qt, QTimer, QUrl, Signal
from PySide6.QtGui import QFocusEvent, QGuiApplication, QKeyEvent, QMouseEvent, QResizeEvent
from PySide6.QtNetwork import QNetworkAccessManager, QNetworkReply, QNetworkRequest
from PySide6.QtWidgets import QLineEdit, QListWidget, QListWidgetItem, QWidget

from bebrow import typed
from bebrow.settings import suggested
from bebrow.tab import Tab
from bebrow.ui import theme
from bebrow.urls import display_url, looks_like_address, shown_host

if TYPE_CHECKING:
    from bebrow.ui.window import Window

ROLE = Qt.ItemDataRole.UserRole


class AddressBar(QLineEdit):
    go = Signal(str, bool)  # text, open in a new tab
    switch_to = Signal(object)

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setObjectName("address")
        self.setAccessibleName("Address and search")
        self.setPlaceholderText("Search or enter an address")
        self._window = window
        self._url = QUrl()
        self._typed = ""
        self._asked = 0
        self._net: QNetworkAccessManager | None = None
        self._select_on_release = False
        self._left: QWidget | None = None
        self._right: tuple[QWidget, ...] = ()
        self.list = QListWidget(window)
        self.list.setObjectName("suggest")
        self.list.setFocusPolicy(Qt.FocusPolicy.NoFocus)
        self.list.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.list.setAccessibleName("Suggestions")
        self.list.hide()
        self.list.itemClicked.connect(lambda item: self._use(item, False))
        self.textEdited.connect(self._edited)

    # -- the buttons inside the field ----------------------------------------------

    def hold(self, left: QWidget, *right: QWidget) -> None:
        """The site's choices stand before the address, blocking and the bookmark star after it."""
        self._left, self._right = left, right
        for w in (left, *right):
            w.setParent(self)
            w.setCursor(Qt.CursorShape.ArrowCursor)
            w.show()
        self.arrange()

    def arrange(self) -> None:
        if not self._left:
            return
        h = self.height() - 4
        self._left.setGeometry(2, 2, 30, h)
        x = self.width() - 2
        for w in reversed(self._right):
            wide = max(28, w.sizeHint().width()) if w.isVisibleTo(self) else 0
            x -= wide
            w.setGeometry(x, 2, wide, h)
        self.setTextMargins(28, 0, self.width() - x - 2, 0)

    def resizeEvent(self, event: QResizeEvent) -> None:
        super().resizeEvent(event)
        self.arrange()

    # -- what it shows -------------------------------------------------------------

    def show_url(self, url: QUrl) -> None:
        self._url = url
        if not self.hasFocus() or not self.isModified():
            self._reset()

    def _reset(self) -> None:
        self.setText(self._url.toString() if self.hasFocus() else display_url(self._url))
        self.setModified(False)
        if not self.hasFocus():
            self.setCursorPosition(0)

    def focusInEvent(self, event: QFocusEvent) -> None:
        super().focusInEvent(event)
        if not self.isModified():
            self.setText(self._url.toString())
            self.setModified(False)
            self._typed = self.text()
        self._select_on_release = event.reason() == Qt.FocusReason.MouseFocusReason
        if not self._select_on_release:
            self.selectAll()

    def mouseReleaseEvent(self, event: QMouseEvent) -> None:
        super().mouseReleaseEvent(event)
        if self._select_on_release and not self.hasSelectedText():
            self.selectAll()
        self._select_on_release = False

    def focusOutEvent(self, event: QFocusEvent) -> None:
        super().focusOutEvent(event)
        if event.reason() != Qt.FocusReason.PopupFocusReason:
            self.list.hide()
            if not self.text().strip() or not self.isModified():
                self._reset()

    # -- suggestions ------------------------------------------------------------------

    def _edited(self, text: str) -> None:
        extends = len(text) > len(self._typed) and text.startswith(self._typed) and self.cursorPosition() == len(text)
        self._typed = text
        self.setModified(True)
        text = text.strip()
        self.list.clear()
        if not text:
            self.list.hide()
            return
        c = self._window.palette_
        engine = self._window.search_name()
        address = looks_like_address(text)
        site = self._window.context.library.site_starting(text) if extends else None
        if site:
            name, url = site
            if len(name) > len(text):  # the rest of the name is marked, so the next key replaces it
                self.setText(text + name[len(text) :])
                self.setModified(True)
                self.setSelection(len(text), len(name) - len(text))
            self._add("globe", name, ("go", url))
        # "yt music" searches YouTube. The ordinary search stays one step below, for those who meant the words as they are.
        word, where = typed.search(text, self._window.context.settings["search_words"])
        if word:
            self._add("search", f"{text[len(word) :].strip()}    Search on {shown_host(QUrl(where))}", ("go", where))
        if not (address and site):
            first = QListWidgetItem(
                theme.icon("globe" if address else "search", c.soft),
                text if address else f"{text}    Search with {engine}",
            )
            first.setData(ROLE, ("go", text))
            self.list.addItem(first)
        if answer := typed.sum_of(text):
            self._add("copy", f"= {answer}    Copy the answer", ("copy", answer))
        seen: set[str] = set()
        needle = text.lower()
        for tab in self._window.context.tabs():
            if tab is not self._window.current and not tab.blank and tab.private == self._window.private:
                if needle in tab.label.lower() or needle in tab.url.toString().lower():
                    seen.add(tab.url.toString())
                    self._add("open", f"{tab.label}    Switch to this tab", ("tab", tab))
                    if len(seen) >= 3:
                        break
        lib = self._window.context.library
        for name, entries in (("bookmarks", lib.bookmarks(text)[:3]), ("history", lib.suggest(text, 6))):
            for e in entries:
                if e.url not in seen:
                    seen.add(e.url)
                    short = display_url(QUrl(e.url))
                    self._add(name, f"{e.title}    {short}" if e.title else short, ("go", e.url))
        self.list.setCurrentRow(0)
        self._place()
        self._asked += 1
        if not address and not self._window.private and 1 < len(text) < 100:
            mine = self._asked
            QTimer.singleShot(180, self, lambda: self._ask_search(text, mine))

    def _ask_search(self, text: str, mine: int) -> None:
        """What the search engine suggests, for those who switched that on. It is asked when the typing pauses."""
        url = self._window.context.settings.suggest_url(text)
        if not url or mine != self._asked or not self.list.isVisible():
            return
        if self._net is None:
            self._net = QNetworkAccessManager(self)
            self._net.setAutoDeleteReplies(True)
            self._net.setTransferTimeout(4000)
        request = QNetworkRequest(QUrl.fromEncoded(url.encode()))
        request.setRawHeader(b"User-Agent", b"Mozilla/5.0")
        reply = self._net.get(request)

        def got() -> None:
            # Nothing moves once the person has begun to choose.
            if mine != self._asked or not self.list.isVisible() or self.list.currentRow() != 0:
                return
            if reply.error() != QNetworkReply.NetworkError.NoError:
                return
            more = [
                s
                for s in suggested(bytes(reply.read(100_000).data()).decode("utf-8", "replace"))
                if s.lower() != text.lower()
            ]
            while more and self.list.count() > 5:
                self.list.takeItem(self.list.count() - 1)
            for s in more:
                item = QListWidgetItem(theme.icon("search", self._window.palette_.soft), s)
                item.setData(ROLE, ("go", s))
                self.list.addItem(item)
            if more:
                self._place()

        reply.finished.connect(got)

    def _add(self, icon: str, text: str, data: tuple[str, object]) -> None:
        if self.list.count() < 9:
            item = QListWidgetItem(theme.icon(icon, self._window.palette_.soft), text)
            item.setData(ROLE, data)
            item.setData(ROLE + 1, data[1] if icon == "history" else "")  # what Shift+Delete forgets
            self.list.addItem(item)

    def _place(self) -> None:
        at = self.mapTo(self._window, QPoint(0, self.height() + 4))
        rows = self.list.count()
        self.list.setGeometry(at.x(), at.y(), self.width(), rows * max(35, self.list.sizeHintForRow(0)) + 14)
        self.list.show()
        self.list.raise_()

    def _use(self, item: QListWidgetItem | None, new_tab: bool) -> None:
        data = item.data(ROLE) if item else ("go", self.text())
        self.list.hide()
        self.setModified(False)
        if data[0] == "copy":
            QGuiApplication.clipboard().setText(data[1])
            self._reset()
            self._window.area.toast.say(f"Copied {data[1]}")
        elif data[0] == "tab" and isinstance(data[1], Tab):
            self._reset()
            self.switch_to.emit(data[1])
        else:
            self.go.emit(str(data[1]), new_tab)

    def keyPressEvent(self, event: QKeyEvent) -> None:
        key = event.key()
        if key in (Qt.Key.Key_Down, Qt.Key.Key_Up) and self.list.isVisible():
            step = 1 if key == Qt.Key.Key_Down else -1
            self.list.setCurrentRow((self.list.currentRow() + step) % self.list.count())
            return
        if key in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
            new_tab = bool(event.modifiers() & Qt.KeyboardModifier.AltModifier)
            name = self.text().strip()
            if event.modifiers() & Qt.KeyboardModifier.ControlModifier and re.fullmatch(r"[^\W_]([^\W_]|-)*", name):
                self.list.hide()
                self.setModified(False)
                self.go.emit(f"www.{name}.com", False)
                return
            if self.list.isVisible():
                self._use(self.list.currentItem(), new_tab)
            elif self.text().strip():
                self.setModified(False)
                self.go.emit(self.text(), new_tab)
            return
        if key == Qt.Key.Key_Delete and event.modifiers() & Qt.KeyboardModifier.ShiftModifier and self.list.isVisible():
            item = self.list.currentItem()
            if item is not None and item.data(ROLE + 1):
                self._window.context.library.delete_visit(item.data(ROLE + 1))
                self._edited(self.text())
                return
        if key == Qt.Key.Key_Escape:
            if self.list.isVisible():
                self.list.hide()
            else:
                self.setModified(False)
                self._window.focus_page()
            return
        super().keyPressEvent(event)

    def eventFilter(self, watched: QObject, event: QEvent) -> bool:
        if event.type() == QEvent.Type.Resize and self.list.isVisible():
            self._place()
        return super().eventFilter(watched, event)
