"""Two pages side by side in one window."""

from __future__ import annotations

from typing import TYPE_CHECKING

from PySide6.QtCore import QPoint, Qt, QTimer, QUrl
from PySide6.QtWidgets import QApplication, QFrame, QLabel, QMenu, QSplitter, QStackedWidget, QVBoxLayout, QWidget
from shiboken6 import isValid

from bebrow.tab import Tab
from bebrow.ui.parts import label

if TYPE_CHECKING:
    from bebrow.ui.window import Window

    Base = Window
else:
    Base = object


class Half(QFrame):
    """One of the two. The line above it is coloured for the page that the toolbar belongs to."""

    def __init__(self, parent: QWidget) -> None:
        super().__init__(parent)
        self.setMinimumWidth(200)
        box = QVBoxLayout(self)
        box.setContentsMargins(0, 0, 0, 0)
        box.setSpacing(0)
        self.line = QFrame(self)
        self.line.setFixedHeight(2)
        box.addWidget(self.line)
        self._box = box
        self.held: QWidget | None = None

    def hold(self, what: QWidget, area: QStackedWidget) -> None:
        if self.held is what and what.parent() is self:
            return
        self.let_go(area)
        self._box.addWidget(what, 1)
        what.show()
        self.held = what

    def let_go(self, area: QStackedWidget) -> None:
        """What was here goes back to the other pages of the window."""
        old, self.held = self.held, None
        if old and isValid(old) and old.parent() is self:
            self._box.removeWidget(old)
            old.deleteLater() if isinstance(old, QLabel) else area.addWidget(old)


class Pair(QSplitter):
    def __init__(self, window: Window) -> None:
        super().__init__(Qt.Orientation.Horizontal, window.area)
        self.setObjectName("pair")
        self.setHandleWidth(6)
        self.setChildrenCollapsible(False)
        self.halves = (Half(self), Half(self))
        for h in self.halves:
            self.addWidget(h)
        self.handle(1).setAccessibleName("Divider between the two pages")

    def arrange(self, share: float) -> None:
        width = max(2, self.width() - self.handleWidth())
        self.setSizes([round(width * share), width - round(width * share)])

    def clear_to(self, area: QStackedWidget) -> None:
        for h in self.halves:
            h.let_go(area)

    def holds(self, what: QWidget) -> bool:
        return any(h.held is what for h in self.halves)

    def share(self) -> float:
        a, b = self.sizes()
        return a / (a + b) if a + b else 0.5


class Split(Base):
    """A part of Window."""

    @property
    def beside(self) -> Tab | None:
        """The tab that shows beside the one in front."""
        p = self.current.partner if self.current else None
        return p if p in self.tabs else None

    def show_beside(self, other: Tab) -> None:
        """The tab goes to the right of the one in front."""
        t = self.current
        if not t or other is t or other not in self.tabs:
            return
        for x in (t, other):
            self._part(x)
        t.partner, other.partner = other, t
        t.share = other.share = 0.5
        other.pinned, other.group = t.pinned, t.group
        self.tabs.remove(other)
        self.tabs.insert(self.tabs.index(t) + 1, other)
        self.gather()
        self.show_tab(t)
        self.app().save_soon()

    def open_beside(self, url: QUrl) -> None:
        t = self.current
        if t:
            self.show_beside(self.new_tab(url, background=True, after=t))

    @staticmethod
    def _part(tab: Tab) -> None:
        if tab.partner:
            tab.partner.partner = None
            tab.partner = None

    def end_split(self) -> None:
        other = self.beside
        if self.current and other:
            self._part(self.current)
            other.set_visible(False) if other.page else setattr(other, "visible", False)
            self._show_current()
            self.app().save_soon()

    def toggle_split(self) -> None:
        if self.beside:
            self.end_split()
            return
        others = [t for t in self.tabs if t is not self.current and not t.blank]
        if not self.current or not others:
            self.area.toast.say("Open a second tab first")
            return
        menu = QMenu(self)
        title = menu.addAction("Show beside this tab")
        title.setEnabled(False)
        for t in sorted(others, key=lambda t: -t.last_active)[:15]:
            menu.addAction(t.icon, t.label[:60].replace("&", "&&"), lambda t=t: self.show_beside(t))
        menu.exec(self.area.mapToGlobal(QPoint(max(0, self.area.width() - menu.sizeHint().width() - 8), 8)))

    def swap_sides(self) -> None:
        t, other = self.current, self.beside
        if t and other:
            i, j = sorted((self.tabs.index(t), self.tabs.index(other)))
            self.tabs[i], self.tabs[j] = self.tabs[j], self.tabs[i]
            t.share = other.share = 1 - t.share
            self._show_current()
            self.app().save_soon()

    def other_half(self) -> None:
        if self.beside:
            self._front(self.beside)
            self.focus_page()

    def _front(self, tab: Tab) -> None:
        """The other of two pages is the one in front now. Both show already, so nothing loads or moves."""
        self.findbar.close_bar()
        self.current = tab
        self._show_current()

    def _focus_moved(self, _old: QWidget | None, new: QWidget | None) -> None:
        other = self.beside

        def there(what: QWidget | None) -> bool:
            view = other.view if other else None
            return bool(what and view and (what is view or view.isAncestorOf(what)))

        def then() -> None:
            # While pages move, a Mac hands the keyboard to one of them for a moment. That is no wish to go there.
            if other and self.beside is other and there(QApplication.focusWidget()):
                self._front(other)

        if there(new):
            QTimer.singleShot(0, self, then)

    def _show_pair(self, front: QWidget) -> None:
        """Puts the two pages into the window. ``front`` is what the tab in front has to show."""
        t, other = self.current, self.beside
        if not t or not other:
            return
        left = self.tabs.index(t) < self.tabs.index(other)
        mine, theirs = self.pair.halves if left else self.pair.halves[::-1]
        if other.problem or not other.view:
            face: QWidget = label(other.problem.title if other.problem else "A new tab", "soft", True)
            face.setAlignment(Qt.AlignmentFlag.AlignCenter)  # type: ignore[attr-defined]
        else:
            face = other.view
        for w in (front, face):
            if self.area.indexOf(w) >= 0:
                self.area.removeWidget(w)
        if theirs.held is front:
            theirs.held = None
        if mine.held is face:
            mine.held = None
        mine.hold(front, self.area)
        theirs.hold(face, self.area)
        c = self.palette_
        mine.line.setStyleSheet(f"background: {c.accent}")
        theirs.line.setStyleSheet(f"background: {c.line}")
        fresh = self.area.currentWidget() is not self.pair
        self.area.setCurrentWidget(self.pair)
        if fresh:
            self.pair.arrange(t.share)
            QTimer.singleShot(0, self, lambda: self.beside and self.pair.arrange(self.current.share))
        else:
            self.pair.arrange(t.share)

    def _divided(self, *_: int) -> None:
        if self.current and self.beside:
            self.current.share = self.beside.share = round(self.pair.share(), 3)
            self.app().save_soon()
