"""Small pieces of the window: find bar, question bar, toast, notices, new tab page, tab search."""

from __future__ import annotations

from collections.abc import Callable
from typing import TYPE_CHECKING

from PySide6.QtCore import QEvent, QObject, QPointF, QSize, Qt, QTimer, QUrl, Signal
from PySide6.QtGui import (
    QColor,
    QFont,
    QIcon,
    QKeyEvent,
    QKeySequence,
    QPainter,
    QPaintEvent,
    QPalette,
    QPen,
    QPolygonF,
)
from PySide6.QtWidgets import (
    QCheckBox,
    QComboBox,
    QDialogButtonBox,
    QDoubleSpinBox,
    QFrame,
    QHBoxLayout,
    QLabel,
    QLayout,
    QLineEdit,
    QListWidget,
    QListWidgetItem,
    QMessageBox,
    QPushButton,
    QSpinBox,
    QStyle,
    QStyleOptionButton,
    QToolButton,
    QVBoxLayout,
    QWidget,
)

from bebrow import shortcuts
from bebrow.settings import FITS_HERE, Settings
from bebrow.tab import Problem, Tab
from bebrow.ui import theme
from bebrow.urls import display_url, human_bytes

if TYPE_CHECKING:
    from bebrow.ui.window import Window


def tip(text: str, keys: str = "") -> str:
    """The keys as this computer writes them: a Mac shows its own signs, not "Ctrl"."""
    if shortcuts.current:
        keys = shortcuts.current.shown(keys)
    return f"{text} ({shortcuts.sequence(keys).toString(QKeySequence.SequenceFormat.NativeText)})" if keys else text


def tool(
    parent: QWidget, icon: str, name: str, colour: str, action: Callable[[], object], keys: str = ""
) -> QToolButton:
    b = QToolButton(parent)
    b.setIcon(theme.icon(icon, colour))
    b.setIconSize(QSize(16, 16))
    b.setToolTip(tip(name, keys))
    b.setAccessibleName(name)
    b.setFocusPolicy(Qt.FocusPolicy.TabFocus)
    b.clicked.connect(lambda _=False: action())
    return b


def label(text: str = "", name: str = "", wrap: bool = False) -> QLabel:
    out = QLabel(text)
    out.setTextFormat(Qt.TextFormat.PlainText)
    if name:
        out.setObjectName(name)
    out.setWordWrap(wrap)
    return out


def _chevron(widget: QWidget, x: float, y: float, up: bool) -> None:
    p = QPainter(widget)
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    p.setPen(QPen(widget.palette().color(widget.foregroundRole()), 1.4, c=Qt.PenCapStyle.RoundCap))
    d = -2.2 if up else 2.2
    p.drawPolyline(QPolygonF([QPointF(x - 3.6, y - d / 2), QPointF(x, y + d), QPointF(x + 3.6, y - d / 2)]))
    p.end()


class Combo(QComboBox):
    """Style sheets take the arrow away, so these three draw their own."""

    def paintEvent(self, event: QPaintEvent) -> None:
        super().paintEvent(event)
        _chevron(self, self.width() - 15, self.height() / 2, False)


class Check(QCheckBox):
    """The style sheet draws the box, this draws the tick."""

    def paintEvent(self, event: QPaintEvent) -> None:
        super().paintEvent(event)
        if self.isChecked():
            option = QStyleOptionButton()
            self.initStyleOption(option)
            r = self.style().subElementRect(QStyle.SubElement.SE_CheckBoxIndicator, option, self)
            p = QPainter(self)
            p.setRenderHint(QPainter.RenderHint.Antialiasing)
            ink = self.palette().color(QPalette.ColorRole.HighlightedText)
            p.setPen(QPen(ink, 2, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin))
            x, y = r.center().x() + 1, r.center().y() + 1
            p.drawPolyline(QPolygonF([QPointF(x - 4, y), QPointF(x - 1.2, y + 2.8), QPointF(x + 4, y - 3)]))
            p.end()


class _Arrows:
    def paintEvent(self, event: QPaintEvent) -> None:
        super().paintEvent(event)  # type: ignore[misc]
        w, h = self.width(), self.height()  # type: ignore[attr-defined]
        _chevron(self, w - 13, h * 0.32, True)  # type: ignore[arg-type]
        _chevron(self, w - 13, h * 0.68, False)  # type: ignore[arg-type]


class Spin(_Arrows, QSpinBox):
    pass


class LiveTabs(QWidget):
    """The choice of how many tabs may be live at once, the same in the list of costs and in the settings."""

    def __init__(self, settings: Settings) -> None:
        super().__init__()
        self._s = settings
        self.setToolTip(
            "How many tabs may stay in memory at once. You can open as many as you like: beyond this number, "
            "the ones used longest ago go to sleep."
        )
        box = QHBoxLayout(self)
        box.setContentsMargins(0, 0, 0, 0)
        self.mode = Combo()
        self.mode.setAccessibleName("Tabs kept live")
        for key, text in (
            ("auto", f"Fits this computer: {FITS_HERE}"), ("number", "Own number"), ("all", "No limit"),
        ):  # fmt: skip
            self.mode.addItem(text, key)
        self.number = Spin()
        self.number.setRange(1, 500)
        self.number.setFixedWidth(66)
        self.number.setAccessibleName("My own number of tabs kept live")
        box.addWidget(self.mode)
        box.addWidget(self.number)
        self.show_chosen()
        self.mode.currentIndexChanged.connect(lambda _i: settings.__setitem__("live_tabs", self.mode.currentData()))
        self.number.valueChanged.connect(lambda n: settings.__setitem__("live_tab_limit", n))
        settings.changed.connect(self.show_chosen)

    def show_chosen(self, name: str = "live_tabs") -> None:
        if name not in ("live_tabs", "live_tab_limit"):
            return
        for w in (self.mode, self.number):
            w.blockSignals(True)
        self.mode.setCurrentIndex(self.mode.findData(self._s["live_tabs"]))
        self.number.setValue(self._s["live_tab_limit"])
        self.number.setVisible(self._s["live_tabs"] == "number")
        for w in (self.mode, self.number):
            w.blockSignals(False)


class DoubleSpin(_Arrows, QDoubleSpinBox):
    pass


def plain_buttons(box: QDialogButtonBox | QMessageBox) -> None:
    """No pictures on dialog buttons. The words are enough."""
    for b in box.buttons():
        b.setIcon(QIcon())


def clear(rows: QLayout) -> None:
    """Takes everything out of a list that is about to be written anew."""
    while rows.count():
        old = rows.takeAt(0).widget()
        if old:
            old.setParent(None)
            old.deleteLater()


class FindBar(QFrame):
    def __init__(self, window: Window) -> None:
        super().__init__(window.area)
        self.setObjectName("findbar")
        self._window = window
        self.field = QLineEdit(self)
        self.field.setPlaceholderText("Find on this page")
        self.field.setAccessibleName("Find on this page")
        self.field.setFixedWidth(178)
        self.count = label("", "soft")
        self.count.setMinimumWidth(66)
        self.count.setAlignment(Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter)
        soft = window.palette_.soft
        row = QHBoxLayout(self)
        row.setContentsMargins(6, 5, 6, 5)
        row.setSpacing(2)
        row.addWidget(self.field)
        row.addWidget(self.count)
        row.addStretch()
        row.addWidget(tool(self, "chevron-up", "Previous match (Shift+Enter)", soft, lambda: self.search(True)))
        row.addWidget(tool(self, "chevron-down", "Next match (Enter)", soft, lambda: self.search(False)))
        row.addWidget(tool(self, "close", "Close (Esc)", soft, self.close_bar))
        self.field.textChanged.connect(lambda: self.search(False))
        self.field.installEventFilter(self)
        self.setFixedWidth(360)
        self.hide()

    def place(self) -> None:
        """Over the top right corner of the page."""
        if area := self.parentWidget():
            self.adjustSize()
            self.move(area.width() - self.width() - 18, 6)

    def open(self) -> None:
        self.place()
        self.show()
        self.raise_()
        self.field.setFocus()
        self.field.selectAll()
        if self.field.text():
            self.search(False)

    def close_bar(self) -> None:
        if self.isVisible():
            self.hide()
            self._window.find_text("", False)
            self._window.focus_page()

    def search(self, back: bool) -> None:
        self._window.find_text(self.field.text(), back)
        if not self.field.text():
            self.count.clear()

    def show_result(self, active: int, total: int) -> None:
        if not self.field.text():
            self.count.clear()
        else:
            self.count.setText(f"{active} of {total}" if total else "No match")

    def eventFilter(self, watched: QObject, event: QEvent) -> bool:
        if watched is self.field and event.type() == QEvent.Type.KeyPress and isinstance(event, QKeyEvent):
            if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
                self.search(bool(event.modifiers() & Qt.KeyboardModifier.ShiftModifier))
                return True
            if event.key() == Qt.Key.Key_Escape:
                self.close_bar()
                return True
        return super().eventFilter(watched, event)


class InfoBar(QFrame):
    """One question or message at a time, above the page."""

    def __init__(self, parent: QWidget) -> None:
        super().__init__(parent)
        self.setObjectName("infobar")
        self._row = QHBoxLayout(self)
        self._row.setContentsMargins(16, 8, 12, 8)
        self.text = label("", wrap=True)
        self._row.addWidget(self.text, 1)
        self._buttons: list[QPushButton] = []
        self.hide()

    def ask(self, text: str, buttons: list[tuple[str, Callable[[], None], bool]]) -> None:
        for b in self._buttons:
            self._row.removeWidget(b)
            b.deleteLater()
        self._buttons = []
        self.text.setText(text)
        for caption, action, primary in buttons:
            b = QPushButton(caption, self)
            b.setProperty("primary", primary)
            b.clicked.connect(lambda _=False, a=action: a())
            self._row.addWidget(b)
            self._buttons.append(b)
        self.show()


class Toast(QFrame):
    """A short message over the page that goes away by itself."""

    def __init__(self, parent: QWidget) -> None:
        super().__init__(parent)
        self.setObjectName("toast")
        row = QHBoxLayout(self)
        row.setContentsMargins(14, 8, 10, 8)
        self._text = label()
        self._button = QPushButton()
        self._action: Callable[[], None] | None = None
        self._button.clicked.connect(self._press)
        row.addWidget(self._text)
        row.addWidget(self._button)
        self._close = QPushButton("Close message")
        self._close.clicked.connect(self.hide)
        row.addWidget(self._close)
        self.time: Callable[[], str] = lambda: "normal"  # some people need longer to read, or to reach the button
        self._timer = QTimer(self, singleShot=True)
        self._timer.timeout.connect(self.hide)
        self.hide()

    def say(self, text: str, button: str = "", action: Callable[[], None] | None = None, seconds: int = 5) -> None:
        self._text.setText(text)
        self._button.setText(button)
        self._button.setVisible(bool(button))
        time = self.time()
        self._close.setVisible(time == "stay")
        self._action = action
        self.adjustSize()
        self.place()
        self.show()
        self.raise_()
        self._timer.stop() if time == "stay" else self._timer.start(seconds * (3000 if time == "long" else 1000))

    def place(self) -> None:
        parent = self.parentWidget()
        if parent:
            self.move((parent.width() - self.width()) // 2, parent.height() - self.height() - 24)

    def _press(self) -> None:
        self.hide()
        if self._action:
            self._action()


class Notice(QWidget):
    """Shown in place of a page that could not be opened."""

    retry = Signal()
    leave = Signal()
    insecure = Signal()

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setObjectName("notice")
        self.setAttribute(Qt.WidgetAttribute.WA_StyledBackground)
        self._window = window
        outer = QVBoxLayout(self)
        outer.addStretch(2)
        box = QVBoxLayout()
        box.setSpacing(12)
        self.title = label("", "big", True)
        self.text = label("", "", True)
        self.detail = label("", "soft", True)
        self.detail.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        buttons = QHBoxLayout()
        self.again = QPushButton("Try again")
        self.again.setProperty("primary", True)
        self.back = QPushButton("Go back")
        self.http = QPushButton("Try without encryption")
        self.again.clicked.connect(lambda: self.retry.emit())
        self.back.clicked.connect(lambda: self.leave.emit())
        self.http.clicked.connect(lambda: self.insecure.emit())
        for b in (self.again, self.back, self.http):
            buttons.addWidget(b)
        buttons.addStretch()
        for w in (self.title, self.text):
            box.addWidget(w)
        box.addSpacing(6)
        box.addLayout(buttons)
        box.addWidget(self.detail)
        row = QHBoxLayout()
        row.addStretch(1)
        holder = QWidget()
        holder.setLayout(box)
        holder.setMaximumWidth(560)
        holder.setMinimumWidth(320)
        row.addWidget(holder, 6)
        row.addStretch(1)
        outer.addLayout(row)
        outer.addStretch(3)

    def show_problem(self, tab: Tab, problem: Problem) -> None:
        bad = problem.kind == "certificate"
        self.title.setText(problem.title)
        self.text.setText(problem.text)
        self.detail.setText(problem.detail)
        self.detail.setVisible(bool(problem.detail))
        self.back.setVisible(bool(tab.page and tab.page.history().canGoBack()) or bad)
        self.again.setVisible(problem.kind != "open")
        self.http.setText("Open without encryption" if problem.kind == "open" else "Try without encryption")
        self.http.setVisible(
            problem.kind == "open"
            or problem.kind == "load"
            and tab.typed_without_scheme
            and problem.url.scheme() == "https"
        )


class _Site(QPushButton):
    """A site you visit often: its picture or first letter, the page and its address. Nothing is fetched for it."""

    def __init__(self, title: str, host: str, palette: theme.Palette, icon: QIcon) -> None:
        super().__init__()
        self._icon = icon
        self._title, self._host, self._c = title or host, host, palette
        self.setFixedHeight(40)
        self.setAccessibleName(f"{title}, {host}" if title else host)

    def paintEvent(self, _event: object) -> None:
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        c, w, h, r = self._c, self.width(), self.height(), theme.S["radius"]
        p.setPen(Qt.PenStyle.NoPen)
        if self.underMouse() or self.isDown():
            p.setBrush(QColor(c.press if self.isDown() else c.raised))
            p.drawRoundedRect(0, 0, w, h, r, r)
        if not self._icon.isNull():
            self._icon.paint(p, 12, (h - 16) // 2, 16, 16)
        else:
            p.setBrush(QColor(c.frame))
            p.drawRoundedRect(10, (h - 20) // 2, 20, 20, r, r)
            font = self.font()
            font.setWeight(QFont.Weight.DemiBold)
            p.setFont(font)
            p.setPen(QColor(c.soft))
            p.drawText(10, (h - 20) // 2, 20, 20, Qt.AlignmentFlag.AlignCenter, (self._host[:1] or "?").upper())
        p.setPen(QColor(c.soft))
        p.setFont(self.font())
        m = p.fontMetrics()
        host = m.horizontalAdvance(self._host)
        middle = Qt.AlignmentFlag.AlignVCenter
        p.drawText(w - host - 12, 0, host + 2, h, middle, self._host)
        p.setPen(QColor(c.ink))
        room = max(80, w - 42 - host - 28)
        p.drawText(42, 0, room, h, middle, m.elidedText(self._title, Qt.TextElideMode.ElideRight, room))
        if self.hasFocus():
            p.setBrush(Qt.BrushStyle.NoBrush)
            p.setPen(QPen(QColor(c.ink), 2))
            p.drawRoundedRect(1, 1, w - 2, h - 2, r, r)


class NewTab(QWidget):
    """The new tab page is part of the window, not a web page, so an empty tab costs almost nothing."""

    go = Signal(str)

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setObjectName("newtab")
        self.setAttribute(Qt.WidgetAttribute.WA_StyledBackground)
        self._window = window
        self.head = label("Private window" if window.private else "Often visited", "big")
        self.sites = QVBoxLayout()
        self.sites.setSpacing(0)
        self.note = label("", "soft", True)
        self.cost = label("", "soft", True)
        column = QVBoxLayout()
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(12)
        column.addWidget(self.head)
        column.addLayout(self.sites)
        column.addWidget(self.note)
        column.addWidget(self.cost)
        column.addStretch()
        holder = QWidget()
        holder.setLayout(column)
        holder.setMaximumWidth(640)
        outer = QHBoxLayout(self)
        outer.setContentsMargins(24, 56, 24, 24)
        outer.addStretch(1)
        outer.addWidget(holder, 8)
        outer.addStretch(1)

    def refresh(self, sites: bool = True) -> None:
        ctx = self._window.context
        if sites:
            while self.sites.count():
                w = self.sites.takeAt(0).widget()
                if w:
                    w.deleteLater()
            for e in [] if self._window.private else ctx.library.top_sites(8):
                host = display_url(QUrl(e.url)).split("/")[0]
                s = _Site(e.title, host, self._window.palette_, ctx.icons.of(e.url))
                s.clicked.connect(lambda _=False, u=e.url: self.go.emit(u))
                self.sites.addWidget(s)
            empty = not self.sites.count()
            self.head.setVisible(self._window.private or not empty)
            self.note.setText(
                "Pages you open here leave no history, cookies or passwords on this computer once the last private "
                "window is closed. Files you download stay. The sites you visit and your network can still see you."
                if self._window.private
                else "Sites you open often will be listed here. The list stays on this computer."
            )
            self.note.setVisible(self._window.private or empty)
        tabs = [t for t in ctx.tabs() if not t.blank]
        asleep = sum(1 for t in tabs if not t.awake)
        total, back = ctx.manager.snapshot.total, ctx.manager.given_back()
        text = "No other tabs open" if not tabs else f"{len(tabs)} {'tab' if len(tabs) == 1 else 'tabs'} open"
        text += f", {asleep} asleep" if asleep else ""
        text += f". BeBrow uses {human_bytes(total)} in all"
        text += f"; sleeping tabs gave back about {human_bytes(back)}." if back else "."
        self.cost.setText(text if total else "")


class TabSearch(QFrame):
    """Type a few letters to find an open tab, awake or asleep, in any window."""

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setObjectName("suggest")
        self._window = window
        box = QVBoxLayout(self)
        box.setContentsMargins(10, 10, 10, 10)
        self.field = QLineEdit(self)
        self.field.setPlaceholderText("Search open tabs")
        self.field.setAccessibleName("Search open tabs")
        self.list = QListWidget(self)
        self.list.setIconSize(QSize(16, 16))
        self.list.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.list.setFocusPolicy(Qt.FocusPolicy.NoFocus)
        box.addWidget(self.field)
        box.addWidget(self.list)
        self.field.textChanged.connect(self._fill)
        self.field.installEventFilter(self)
        self.list.itemClicked.connect(self._pick)
        self.hide()

    def open(self) -> None:
        w = min(620, self._window.width() - 60)
        self.setGeometry((self._window.width() - w) // 2, 78, w, 120)
        self.field.clear()
        self._fill("")
        self.show()
        self.raise_()
        self.field.setFocus()

    def _fill(self, text: str) -> None:
        self.list.clear()
        words = text.lower().split()
        tabs = [t for t in self._window.context.tabs() if t.private == self._window.private and not t.blank]
        tabs.sort(key=lambda t: t.last_active, reverse=True)
        c = self._window.palette_
        for t in tabs:
            hay = f"{t.label} {t.url.toString()}".lower()
            if all(w in hay for w in words):
                cost = "asleep" if not t.awake else human_bytes(t.cost.memory) if t.cost.memory else ""
                line = f"{t.label}\n{display_url(t.url)}{', ' + cost if cost else ''}"
                item = QListWidgetItem(t.icon if not t.icon.isNull() else theme.icon("globe", c.faint), line)
                item.setData(Qt.ItemDataRole.UserRole, t)
                item.setSizeHint(QSize(100, 48))
                self.list.addItem(item)
        self.list.setCurrentRow(0)
        rows = max(1, self.list.count())
        self.resize(self.width(), min(66 + rows * 48, 460, max(120, self._window.height() - 140)))

    def _pick(self, item: QListWidgetItem | None) -> None:
        self.hide()
        if item:
            self._window.go_to_tab(item.data(Qt.ItemDataRole.UserRole))
        else:
            self._window.focus_page()

    def eventFilter(self, watched: QObject, event: QEvent) -> bool:
        if watched is self.field:
            if event.type() == QEvent.Type.KeyPress and isinstance(event, QKeyEvent):
                key = event.key()
                if key in (Qt.Key.Key_Down, Qt.Key.Key_Up) and self.list.count():
                    step = 1 if key == Qt.Key.Key_Down else -1
                    self.list.setCurrentRow((self.list.currentRow() + step) % self.list.count())
                    return True
                if key in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
                    self._pick(self.list.currentItem())
                    return True
                if key == Qt.Key.Key_Escape:
                    self._pick(None)
                    return True
            elif event.type() == QEvent.Type.FocusOut:
                QTimer.singleShot(
                    0,
                    self,
                    lambda: None if self.isAncestorOf(self._window.focusWidget() or self._window) else self.hide(),
                )
        return super().eventFilter(watched, event)
