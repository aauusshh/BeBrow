"""Bookmarks in a row under the address, for those who switch it on, and the window to edit one."""

from __future__ import annotations

from collections.abc import Iterator
from typing import TYPE_CHECKING

from PySide6.QtCore import QEvent, QPoint, QRect, QSize, Qt, QUrl
from PySide6.QtGui import (
    QAction,
    QColor,
    QContextMenuEvent,
    QGuiApplication,
    QKeyEvent,
    QMouseEvent,
    QPainter,
    QResizeEvent,
)
from PySide6.QtWidgets import (
    QComboBox,
    QDialog,
    QDialogButtonBox,
    QFormLayout,
    QHBoxLayout,
    QLineEdit,
    QMenu,
    QMessageBox,
    QPushButton,
    QToolButton,
    QWidget,
)

from bebrow.storage import Entry
from bebrow.ui import theme
from bebrow.ui.parts import Combo, label, plain_buttons, tool
from bebrow.urls import display_url

if TYPE_CHECKING:
    from bebrow.ui.window import Window

HIGH, WIDEST, MOST = 34, 172, 80
BETWEEN = " / "


def called(e: Entry) -> str:
    return e.title or display_url(QUrl(e.url))


def tidy(folder: str) -> str:
    """A slash between spaces makes a folder in a folder, and nothing is left empty around it."""
    return BETWEEN.join(part for p in f" {folder} ".split(BETWEEN) if (part := p.strip()))


def under(e: Entry, folder: str) -> bool:
    return e.folder == folder or e.folder.startswith(folder + BETWEEN)


class Mark(QToolButton):
    """One bookmark, or a folder."""

    def __init__(self, bar: BookmarkBar, page: Entry | None, folder: str) -> None:
        super().__init__(bar)
        self._bar, self.page, self.folder = bar, page, folder
        self.name = called(page) if page else folder
        self.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
        self.setIconSize(QSize(16, 16))
        self.setFocusPolicy(Qt.FocusPolicy.TabFocus)
        self.setAccessibleName(self.name)
        self.setToolTip(f"{self.name}\n{display_url(QUrl(page.url))}" if page else "")
        self.show_icon()
        room = WIDEST - 38
        self.setText(
            " " + self.fontMetrics().elidedText(self.name, Qt.TextElideMode.ElideRight, room).replace("&", "&&")
        )
        self.clicked.connect(self._go)
        self._from: QPoint | None = None
        self._moving = False

    def show_icon(self) -> None:
        icon = self._bar.window_.context.icons.of(self.page.url) if self.page else None
        colour = self._bar.window_.palette_.soft
        self.setIcon(icon if icon and not icon.isNull() else theme.icon("globe" if self.page else "folder", colour))

    @property
    def urls(self) -> list[str]:
        return [self.page.url] if self.page else [e.url for e in self._bar.all if under(e, self.folder)]

    def _go(self) -> None:
        if self.page:
            behind = bool(QGuiApplication.keyboardModifiers() & Qt.KeyboardModifier.ControlModifier)
            self._bar.open(self.page.url, behind)
        else:
            menu = QMenu(self)
            self._bar.fill(menu, self.folder)
            menu.exec(self.mapToGlobal(QPoint(0, self.height() + 2)))

    # -- moving it about ---------------------------------------------------------------------

    def mousePressEvent(self, e: QMouseEvent) -> None:
        if e.button() == Qt.MouseButton.LeftButton:
            self._from, self._moving = e.position().toPoint(), False
        super().mousePressEvent(e)

    def mouseMoveEvent(self, e: QMouseEvent) -> None:
        if self._from is None:
            return super().mouseMoveEvent(e)
        at = e.position().toPoint()
        if self._moving or (at - self._from).manhattanLength() > 8:
            self._moving = True
            self.setDown(False)
            self._bar.drag(self, self.mapToParent(at))

    def mouseReleaseEvent(self, e: QMouseEvent) -> None:
        moving, self._from, self._moving = self._moving, None, False
        if moving:
            self._bar.drop()
            return
        if e.button() == Qt.MouseButton.MiddleButton and self.page and self.rect().contains(e.position().toPoint()):
            self._bar.open(self.page.url, True)
            return
        super().mouseReleaseEvent(e)

    def keyPressEvent(self, e: QKeyEvent) -> None:
        both = Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier
        by = {Qt.Key.Key_Left: -1, Qt.Key.Key_Right: 1}.get(Qt.Key(e.key()), 0)
        if e.key() == Qt.Key.Key_Delete and self.page:
            self._bar.window_.remove_bookmark(self.page.url)
        elif by and e.modifiers() & both == both:
            at = self._bar.marks.index(self)
            self._bar.move_to(self, at - 1 if by < 0 else at + 2)
        elif by:
            self.focusNextPrevChild(by > 0)
        else:
            super().keyPressEvent(e)

    def contextMenuEvent(self, e: QContextMenuEvent) -> None:
        self._bar.menu_for(self, e.globalPos())


class BookmarkBar(QWidget):
    """Folders open as menus, and what does not fit is behind the arrow at the end."""

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.window_ = window
        self.setObjectName("marks")
        self.setAttribute(Qt.WidgetAttribute.WA_StyledBackground)
        self.setFixedHeight(HIGH)
        self.setAccessibleName("Bookmarks")
        self.all: list[Entry] = []
        self.marks: list[Mark] = []
        self.more = tool(self, "chevrons-right", "More bookmarks", window.palette_.ink, self._rest)
        self.empty = label("The star in the address bar puts a page here.", "soft")
        self.empty.setParent(self)
        self.bring = QPushButton("Bring over bookmarks…", self)
        self.bring.setProperty("flat", True)
        self.bring.clicked.connect(window.bring_over)
        self._dragged: Mark | None = None
        self._into: Mark | None = None
        self._to, self._line = 0, -1
        self.refresh()

    @property
    def wanted(self) -> bool:
        return bool(self.window_.context.settings["bookmarks_bar"])

    def refresh(self) -> None:
        self.setVisible(self.wanted)
        toolbar = self.window_.bar
        if toolbar.property("joined") != self.wanted:  # one sheet with the toolbar, so no line between them
            toolbar.setProperty("joined", self.wanted)
            toolbar.style().unpolish(toolbar)
            toolbar.style().polish(toolbar)
        old, self.marks = self.marks, []
        for m in old:
            m.hide()
            m.deleteLater()
        self.all = self.window_.context.library.bookmarks_in_order() if self.wanted else []
        self.marks = [Mark(self, *x) for x in list(self._tops())[:MOST]]
        self._place()

    def _tops(self) -> Iterator[tuple[Entry | None, str]]:
        folders: set[str] = set()
        for e in self.all:
            top = e.folder.split(BETWEEN)[0]
            if not top:
                yield e, ""
            elif top not in folders:
                folders.add(top)
                yield None, top

    def show_icons(self) -> None:
        for m in self.marks:
            m.show_icon()

    def resizeEvent(self, _event: QResizeEvent) -> None:
        self._place()

    def _place(self) -> None:
        wide = [min(WIDEST, m.sizeHint().width()) for m in self.marks]
        x, end, h, y = 6, self.width() - 6, 28, 2
        fits = sum(wide) + 2 * len(wide) <= end - x and len(self.marks) < MOST
        end -= 0 if fits else 32
        over = False
        for m, w in zip(self.marks, wide, strict=True):
            over = over or x + w > end
            m.setVisible(not over)
            m.setGeometry(x, y, w, h)
            x += 0 if over else w + 2
        self.more.setVisible(over or not fits)
        self.more.setGeometry(end + 4, y, 28, h)
        nothing = self.wanted and not self.marks
        self.empty.setVisible(nothing)
        self.bring.setVisible(nothing)
        self.empty.setGeometry(12, 0, self.empty.sizeHint().width(), HIGH - 2)
        self.bring.setGeometry(self.empty.geometry().right() + 10, y, self.bring.sizeHint().width(), h)

    def shown(self) -> list[Mark]:
        return [m for m in self.marks if not m.isHidden()]

    def open(self, url: str, behind: bool = False) -> None:
        if behind:
            self.window_.new_tab(QUrl(url), background=True)
        else:
            self.window_.open_url(QUrl(url))

    # -- menus -------------------------------------------------------------------------------

    def _page(self, menu: QMenu, e: Entry) -> QAction:
        icon = self.window_.context.icons.of(e.url)
        text = menu.fontMetrics().elidedText(called(e), Qt.TextElideMode.ElideRight, 360).replace("&", "&&")
        a = menu.addAction(theme.icon("globe", self.window_.palette_.soft) if icon.isNull() else icon, text)
        a.setToolTip(display_url(QUrl(e.url)))
        a.triggered.connect(
            lambda _=False, u=e.url: self.open(
                u, bool(QGuiApplication.keyboardModifiers() & Qt.KeyboardModifier.ControlModifier)
            )
        )
        return a

    def _folder(self, menu: QMenu, name: str, folder: str) -> None:
        sub = menu.addMenu(theme.icon("folder", self.window_.palette_.soft), name.replace("&", "&&"))
        sub.aboutToShow.connect(lambda: sub.isEmpty() and self.fill(sub, folder))

    def fill(self, menu: QMenu, folder: str) -> None:
        below: set[str] = set()
        pages = []
        for e in self.all:
            if e.folder == folder:
                self._page(menu, e)
                pages.append(e.url)
            elif e.folder.startswith(folder + BETWEEN):
                name = e.folder[len(folder + BETWEEN) :].split(BETWEEN)[0]
                if name not in below:
                    below.add(name)
                    self._folder(menu, name, folder + BETWEEN + name)
        if len(pages) > 1:
            menu.addSeparator()
            menu.addAction(f"Open all {len(pages)} in new tabs", lambda: self.open_all(pages))

    def _rest(self) -> None:
        menu = QMenu(self)
        for page, folder in list(self._tops())[len(self.shown()) :]:
            self._page(menu, page) if page else self._folder(menu, folder, folder)
        menu.exec(self.more.mapToGlobal(QPoint(self.more.width() - menu.sizeHint().width(), HIGH)))

    def open_all(self, urls: list[str]) -> None:
        if len(urls) >= 15:
            ask = QMessageBox(self.window_)
            ask.setWindowTitle("Open all")
            ask.setText(f"Open {len(urls)} tabs?")
            ask.setInformativeText("Tabs that wait behind the one in front are put to sleep as usual.")
            yes = ask.addButton("Open them", QMessageBox.ButtonRole.AcceptRole)
            ask.addButton("Cancel", QMessageBox.ButtonRole.RejectRole)
            plain_buttons(ask)
            ask.exec()
            if ask.clickedButton() is not yes:
                return
        for u in urls:
            self.open(u, True)

    def _end(self, menu: QMenu) -> None:
        w = self.window_
        t = w.current
        page = menu.addAction("Bookmark this page", w.toggle_bookmark)
        page.setEnabled(bool(t and w.can_bookmark(t) and not w.context.library.is_bookmarked(t.url.toString())))
        menu.addAction("Show all bookmarks", lambda: w.toggle_panel("bookmarks", True))
        menu.addSeparator()
        menu.addAction("Hide the bookmarks bar", lambda: w.context.settings.__setitem__("bookmarks_bar", False))

    def contextMenuEvent(self, e: QContextMenuEvent) -> None:
        menu = QMenu(self)
        self._end(menu)
        menu.exec(e.globalPos())

    def menu_for(self, m: Mark, at: QPoint) -> None:
        w, app = self.window_, self.window_.app()
        menu = QMenu(self)
        if m.page:
            url = m.page.url
            menu.addAction("Open in new tab", lambda: self.open(url, True))
            menu.addAction("Open in new window", lambda: app.new_window(urls=[QUrl(url)]))
            menu.addAction("Open in private window", lambda: app.new_window(private=True, urls=[QUrl(url)]))
            menu.addSeparator()
            menu.addAction("Edit…", lambda: EditBookmark(w, url).open())
            menu.addAction("Remove", lambda: w.remove_bookmark(url))
        else:
            n = len(m.urls)
            menu.addAction("Open in new tab" if n == 1 else f"Open all {n} in new tabs", lambda: self.open_all(m.urls))
            menu.addSeparator()
            menu.addAction("Rename folder…", lambda: RenameFolder(w, m.folder).open())
        menu.addSeparator()
        self._end(menu)
        menu.exec(at)

    # -- dragging ----------------------------------------------------------------------------

    def drag(self, m: Mark, at: QPoint) -> None:
        self._dragged, self._into, self._line = m, None, -1
        if -HIGH < at.y() < 2 * HIGH:
            row = self.shown()
            self._to = len(row)
            for i, other in enumerate(row):
                r = other.geometry()
                if m.page and other.folder and r.left() + r.width() // 4 < at.x() < r.right() - r.width() // 4:
                    self._into = other
                    break
                if at.x() < r.center().x():
                    self._to = i
                    break
            self._line = row[self._to].x() - 1 if self._to < len(row) else row[-1].geometry().right() + 1
        for other in self.marks:
            other.setDown(other is self._into)
        self.update()

    def drop(self) -> None:
        m, into, line = self._dragged, self._into, self._line
        self._dragged, self._into, self._line = None, None, -1
        self.update()
        lib, w = self.window_.context.library, self.window_
        if not m:
            return
        if into and m.page:
            page, folder, order = m.page, into.folder, [e.url for e in self.all]

            def back() -> None:
                lib.edit_bookmark(page.url, page.title, "")
                lib.order_bookmarks(order)
                w.app().marks_changed()

            if lib.edit_bookmark(page.url, page.title, folder):
                w.area.toast.say(f"Moved to {folder}", "Undo", back)
            w.app().marks_changed()
        elif line >= 0:
            self.move_to(m, self._to)

    def move_to(self, m: Mark, to: int) -> None:
        at = self.marks.index(m)
        if not 0 <= to <= len(self.marks) or to in (at, at + 1):
            return
        row = [*self.marks]
        row.insert(to, m)
        del row[at if at < to else at + 1]
        if self.window_.context.library.order_bookmarks([u for k in row for u in k.urls]):
            self.window_.app().marks_changed()

    def paintEvent(self, event: QEvent) -> None:
        super().paintEvent(event)
        if self._dragged and not self._into and self._line >= 0:
            p = QPainter(self)
            p.fillRect(QRect(self._line - 1, 4, 2, HIGH - 9), QColor(self.window_.palette_.accent))


class EditBookmark(QDialog):
    """The name and the folder of a bookmark."""

    def __init__(self, window: Window, url: str) -> None:
        super().__init__(window)
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        self.setWindowTitle("Edit bookmark")
        lib = window.context.library
        self._window, self._url = window, url
        was = lib.bookmark(url) or Entry(url, "", 0)
        self.name = QLineEdit(was.title)
        self.folder: QComboBox = Combo()
        self.folder.setEditable(True)
        self.folder.addItems(["", *lib.folders()])
        self.folder.setCurrentText(was.folder)
        if edit := self.folder.lineEdit():
            edit.setPlaceholderText("No folder")
        form = QFormLayout(self)
        form.addRow("Name", self.name)
        form.addRow("Folder", self.folder)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Save | QDialogButtonBox.StandardButton.Cancel)
        buttons.button(QDialogButtonBox.StandardButton.Save).setProperty("primary", True)
        plain_buttons(buttons)
        buttons.accepted.connect(self.save)
        buttons.rejected.connect(self.reject)
        form.addRow(buttons)
        self.setMinimumWidth(420)

    def save(self) -> None:
        self.accept()
        lib = self._window.context.library
        if lib.edit_bookmark(self._url, self.name.text().strip(), tidy(self.folder.currentText())):
            self._window.app().marks_changed()


class RenameFolder(QDialog):
    def __init__(self, window: Window, folder: str) -> None:
        super().__init__(window)
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        self.setWindowTitle("Rename folder")
        self._window, self._was = window, folder
        self.name = QLineEdit(folder)
        row = QHBoxLayout()
        row.addWidget(self.name)
        form = QFormLayout(self)
        form.addRow("Name", row)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Cancel)
        go = buttons.addButton("Rename", QDialogButtonBox.ButtonRole.AcceptRole)
        go.setProperty("primary", True)
        plain_buttons(buttons)
        buttons.accepted.connect(self.save)
        buttons.rejected.connect(self.reject)
        form.addRow(buttons)
        self.setMinimumWidth(420)

    def save(self) -> None:
        to = tidy(self.name.text())
        if not to:
            return
        self.accept()
        if to != self._was and self._window.context.library.rename_folder(self._was, to):
            self._window.app().marks_changed()
