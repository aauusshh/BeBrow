"""The row (or column) of tabs. Under each title runs a thin line, as long as the tab's share of memory."""

from __future__ import annotations

from collections.abc import Callable

from PySide6.QtCore import QEvent, QPoint, QRect, QRectF, QSize, Qt, QTimer, Signal
from PySide6.QtGui import (
    QColor,
    QFocusEvent,
    QFont,
    QFontMetrics,
    QHelpEvent,
    QIcon,
    QKeyEvent,
    QMouseEvent,
    QPainter,
    QPainterPath,
    QPen,
    QWheelEvent,
)
from PySide6.QtWidgets import QSizePolicy, QTabBar, QToolTip, QWidget
from shiboken6 import isValid

from bebrow.sleep import Level
from bebrow.tab import Tab
from bebrow.ui import theme
from bebrow.ui.parts import tip
from bebrow.urls import human_bytes

S = theme.S
TOP_HEIGHT = S["strip"]
ROW = S["tab"]
PINNED = 40
WIDE, LEAST = 240, 34  # widest and narrowest tab
NARROW = 64  # below this only the icon is left
MB = theme.MB
RULER = 512 * MB  # memory that fills a whole line, unless a tab needs more


class TabStrip(QWidget):
    picked = Signal(object)
    close_asked = Signal(object)
    moved = Signal(object, int)
    new_asked = Signal()
    all_asked = Signal()
    menu_asked = Signal(object, object)

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.tabs: list[Tab] = []
        self.current: Tab | None = None
        self.side = False
        self.show_cost = True
        self.private = False
        self.palette_ = theme.LIGHT
        self.describe: Callable[[Tab], str] = lambda t: t.label
        self._hover: Tab | None = None
        self._hover_close = False
        self._hover_new = False
        self._press: QPoint | None = None
        self._pressed: Tab | None = None
        self._dragging = False
        self._offset = 0
        self._first = 0  # with more tabs than fit, the first unpinned one that shows
        self._at = -1  # where the keyboard is: a tab, or len(tabs) for "New tab"
        self._turn = 0
        self._spin = QTimer(self, interval=60)
        self._spin.timeout.connect(self._step_spinner)
        self.setMouseTracking(True)
        self.spoken_bar = _Spoken(self)
        self.setFocusProxy(self.spoken_bar)
        self.set_side(False)

    # -- layout -----------------------------------------------------------------

    def set_side(self, side: bool) -> None:
        self.side = side
        self._offset = 0
        if side:
            self.setMinimumSize(S["side"], 0)
            self.setMaximumSize(S["side"], 16777215)
            self.setSizePolicy(QSizePolicy.Policy.Fixed, QSizePolicy.Policy.Expanding)
        else:
            self.setMinimumSize(0, TOP_HEIGHT)
            self.setMaximumSize(16777215, TOP_HEIGHT)
            self.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Fixed)
        self.updateGeometry()
        self.update()

    def sizeHint(self) -> QSize:
        return QSize(S["side"], 300) if self.side else QSize(400, TOP_HEIGHT)

    def set_tabs(self, tabs: list[Tab], current: Tab | None) -> None:
        self.tabs, self.current = tabs, current
        if self._at > len(tabs) or not self.has_keyboard():
            self._at = tabs.index(current) if current in tabs else 0
        self._reveal()
        self.refresh()

    def refresh(self) -> None:
        busy = any(t.moving for t in self.tabs)
        if busy != self._spin.isActive():
            self._spin.start() if busy else self._spin.stop()
        self.spoken_bar.tell()
        self.update()

    def has_keyboard(self) -> bool:
        return self.spoken_bar.hasFocus()

    def keyboard_at(self) -> int:
        return max(0, min(self._at, len(self.tabs)))

    def keyboard_came(self) -> None:
        self._at = self.tabs.index(self.current) if self.current in self.tabs else 0
        self.refresh()

    def _step_spinner(self) -> None:
        self._turn = (self._turn + 24) % 360
        for t, r in zip(self.tabs, self._rects(), strict=False):
            if t.moving:
                self.update(r)

    def _rects(self) -> list[QRect]:
        out: list[QRect] = []
        if self.side:
            y = 8 - self._offset
            for _ in self.tabs:
                out.append(QRect(8, y, self.width() - 16, ROW))
                y += ROW + 2
            return out
        pinned = sum(1 for t in self.tabs if t.pinned)
        others = len(self.tabs) - pinned
        room = self._room(pinned, others)
        each = WIDE if others == 0 else max(LEAST, min(WIDE, room // others))
        fits = max(1, room // each)
        x, top = 8, TOP_HEIGHT - S["tab"]
        for i, t in enumerate(self.tabs):
            w = PINNED if t.pinned else each
            shown = i < pinned or self._first <= i - pinned < self._first + fits
            out.append(QRect(x, top, w, S["tab"]) if shown else QRect())
            x += w if shown else 0
        return out

    def _fits(self) -> int:
        pinned = sum(1 for t in self.tabs if t.pinned)
        others = max(1, len(self.tabs) - pinned)
        room = self._room(pinned, others)
        return max(1, room // max(LEAST, min(WIDE, room // others)))

    def _room(self, pinned: int, others: int) -> int:
        """What the ordinary tabs can use, beside the pinned ones and the buttons after them."""
        room = self.width() - 46 - pinned * PINNED
        return room - 34 if others * LEAST > room else room

    def all_rect(self, rects: list[QRect]) -> QRect:
        """The button that lists all tabs. It is there while some of them are out of view."""
        if self.side or not any(r.isEmpty() for r in rects):
            return QRect()
        n = self._new_rect(rects)
        return QRect(n.right() + 3, n.top(), 30, 28)

    def _new_rect(self, rects: list[QRect]) -> QRect:
        if self.side:
            return QRect(8, (rects[-1].bottom() + 3) if rects else 8, self.width() - 16, ROW)
        last = max((r.right() for r in rects if not r.isEmpty()), default=7)
        return QRect(last + 5, TOP_HEIGHT - S["tab"] + 3, 30, 28)

    def _span(self) -> int:
        """How far a side column reaches past the visible area."""
        return max(0, 8 + len(self.tabs) * (ROW + 2) + ROW + 8 - self.height()) if self.side else 0

    def _reveal(self) -> None:
        if self.current not in self.tabs:
            return
        at = self.tabs.index(self.current)
        if self.side:
            self._offset = min(self._offset, self._span())
            top = 8 + at * (ROW + 2)
            self._offset = max(0, min(max(self._offset, top + ROW + 8 - self.height()), top - 8))
            return
        pinned = sum(1 for t in self.tabs if t.pinned)
        others, fits = len(self.tabs) - pinned, self._fits()
        first = min(self._first, max(0, others - fits))
        if at >= pinned:
            first = max(min(first, at - pinned), at - pinned - fits + 1)
        self._first = max(0, first)

    def resizeEvent(self, _event: object) -> None:
        self._reveal()
        self.spoken_bar.tell()

    def _close_rect(self, r: QRect) -> QRect:
        return QRect(r.right() - 27, r.top() + (r.height() - 22) // 2, 22, 22)

    def _can_close(self, tab: Tab, r: QRect) -> bool:
        return not tab.pinned and r.width() >= NARROW

    # -- painting ------------------------------------------------------------------

    def paintEvent(self, _event: object) -> None:
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        c = self.palette_
        p.fillRect(self.rect(), QColor(c.private if self.private else c.frame))
        rects = self._rects()
        longest = max([RULER, *(t.cost.memory for t in self.tabs)])
        before: tuple[Tab, QRect] | None = None
        for tab, r in zip(self.tabs, rects, strict=False):
            if r.isEmpty() or not r.intersects(self.rect()):
                continue
            quiet = (self.current, self._hover)
            if before and not self.side and tab not in quiet and before[0] not in quiet:
                p.fillRect(QRect(r.left(), r.top() + 9, 1, r.height() - 18), QColor(c.line))
            self._paint_tab(p, tab, r, longest)
            before = (tab, r)
        n, every = self._new_rect(rects), self.all_rect(rects)
        p.setPen(Qt.PenStyle.NoPen)
        if not every.isEmpty():
            arrow = theme.pixmap("chevron-down", c.soft, 16, self.devicePixelRatioF())
            p.drawPixmap(every.center().x() - 7, every.center().y() - 7, arrow)
        if self._hover_new:
            p.setBrush(QColor(c.raised))
            p.drawRoundedRect(n, S["radius"], S["radius"])
        pm = theme.pixmap("add", c.soft, 16, self.devicePixelRatioF())
        if self.side:
            p.drawPixmap(n.left() + 10, n.center().y() - 7, pm)
            p.setPen(QColor(c.soft))
            p.drawText(n.adjusted(34, 0, 0, 0), Qt.AlignmentFlag.AlignVCenter, "New tab")
        else:
            p.drawPixmap(n.center().x() - 7, n.center().y() - 7, pm)
        if self.has_keyboard() and self._at == len(self.tabs):
            self._paint_focus(p, n)

    def _paint_focus(self, p: QPainter, r: QRect) -> None:
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.setPen(QPen(QColor(self.palette_.ink), 2))
        p.drawRoundedRect(QRectF(r).adjusted(2, 2, -2, -2), S["radius"], S["radius"])

    def _paint_tab(self, p: QPainter, tab: Tab, r: QRect, longest: int) -> None:
        c = self.palette_
        current = tab is self.current
        asleep = not tab.awake and not tab.blank and not tab.visible and not tab.problem
        ratio = self.devicePixelRatioF()
        p.save()
        p.setPen(Qt.PenStyle.NoPen)
        if current:
            p.setBrush(QColor(c.bar))
            if self.side:
                p.drawRoundedRect(QRectF(r), S["radius"], S["radius"])
            else:  # the current tab is one piece with the toolbar below it
                path = QPainterPath()
                path.addRoundedRect(QRectF(r.adjusted(0, 0, 0, 10)), 6, 6)
                p.setClipRect(r)
                p.fillPath(path, QColor(c.bar))
                p.setClipping(False)
        elif tab is self._hover:
            p.setBrush(QColor(c.raised))
            p.drawRoundedRect(QRectF(r if self.side else r.adjusted(1, 2, -1, -2)), S["radius"], S["radius"])

        narrow = r.width() < NARROW
        small = tab.pinned or narrow
        icon = QRect(r.left() + ((r.width() - 16) // 2 if small else 10), r.top() + (r.height() - 16) // 2, 16, 16)
        if tab.moving:
            self._paint_spinner(p, icon)
        elif tab.problem:
            p.drawPixmap(icon.topLeft(), theme.pixmap("warning", c.warn, 16, ratio))
        elif not tab.icon.isNull():
            if asleep:
                p.setOpacity(0.5)
            tab.icon.paint(p, icon, mode=QIcon.Mode.Disabled if asleep else QIcon.Mode.Normal)
            p.setOpacity(1)
        else:
            name = ("private" if tab.private else "add") if tab.blank else "globe"
            p.drawPixmap(icon.topLeft(), theme.pixmap(name, c.faint if asleep else c.soft, 16, ratio))

        if not small:
            self._paint_words(p, tab, r, icon, asleep)
        elif tab.audible or tab.muted:
            name = "mute" if tab.muted else "sound"
            p.drawPixmap(r.right() - 13, r.top() + 4, theme.pixmap(name, c.soft, 10, ratio))

        # The line. Every tab is measured with the same ruler, so the lines can be compared at a glance.
        if self.show_cost and tab.awake and tab.cost.memory and not tab.blank:
            room = r.width() - 20
            length = max(4, min(room, round(room * tab.cost.memory / longest)))
            y = r.bottom() - (2 if self.side else 4 if current else 3)
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(QColor(c.accent if current else c.warn if tab.busy_since else c.meter))
            p.drawRoundedRect(QRect(r.left() + 10, y, length, 2), 1, 1)
        if self.has_keyboard() and 0 <= self._at < len(self.tabs) and self.tabs[self._at] is tab:
            self._paint_focus(p, r)
        p.restore()

    def _paint_words(self, p: QPainter, tab: Tab, r: QRect, icon: QRect, asleep: bool) -> None:
        c, ratio = self.palette_, self.devicePixelRatioF()
        current = tab is self.current
        left, right = icon.right() + 9, r.right() - 9
        closing = self._can_close(tab, r) and (tab is self._hover or current)
        if closing:
            cr = self._close_rect(r)
            if tab is self._hover and self._hover_close:
                p.setBrush(QColor(c.press))
                p.drawRoundedRect(cr, S["radius"], S["radius"])
            p.drawPixmap(cr.left() + 5, cr.top() + 5, theme.pixmap("close", c.soft, 12, ratio))
            right -= 22
        if tab.audible or tab.muted:
            name = "mute" if tab.muted else "sound"
            p.drawPixmap(left, r.center().y() - 6, theme.pixmap(name, c.soft, 14, ratio))
            left += 22
        font = QFont(self.font())
        if asleep and not closing and r.width() >= 104:  # on a small tab the name matters more
            p.drawPixmap(right - 14, r.center().y() - 6, theme.pixmap("moon", c.soft, 14, ratio))
            right -= 20
        elif not asleep and self.show_cost and r.width() >= 104 and (current or not closing):
            text = figure(tab)
            if text:
                small = QFont(font)
                small.setPixelSize(12)
                w = QFontMetrics(small).horizontalAdvance(text)
                p.setFont(small)
                p.setPen(QColor(c.soft))
                p.drawText(QRect(right - w, r.top(), w + 1, r.height()), Qt.AlignmentFlag.AlignVCenter, text)
                right -= w + 8
        p.setFont(font)
        p.setPen(QColor(c.soft if asleep else c.ink))
        label = QFontMetrics(font).elidedText(tab.label.replace("\n", " "), Qt.TextElideMode.ElideRight, right - left)
        p.drawText(QRect(left, r.top(), max(0, right - left), r.height()), Qt.AlignmentFlag.AlignVCenter, label)

    def _paint_spinner(self, p: QPainter, box: QRect) -> None:
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.setPen(QPen(QColor(self.palette_.accent), 1.6, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap))
        p.drawArc(QRectF(box).adjusted(1.5, 1.5, -1.5, -1.5), -self._turn * 16, -270 * 16)
        p.setPen(Qt.PenStyle.NoPen)

    # -- mouse ----------------------------------------------------------------------

    def _reaches(self, r: QRect, pos: QPoint) -> bool:
        """A tab or button takes the space up to the edge too, so throwing the mouse against the edge finds it."""
        if r.isEmpty():
            return False
        at_side = self.side or r.left() == 8  # the corner beside the first tab is that tab
        return QRect(QPoint(0 if at_side else r.left(), r.top() if self.side else 0), r.bottomRight()).contains(pos)

    def tab_at(self, pos: QPoint) -> Tab | None:
        return next((t for t, r in zip(self.tabs, self._rects(), strict=False) if self._reaches(r, pos)), None)

    def _on_new(self, pos: QPoint) -> bool:
        return self._reaches(self._new_rect(self._rects()), pos)

    def _on_all(self, pos: QPoint) -> bool:
        return self._reaches(self.all_rect(self._rects()), pos)

    def rect_of(self, tab: Tab) -> QRect:
        return self._rects()[self.tabs.index(tab)]

    def _on_close(self, tab: Tab | None, pos: QPoint) -> bool:
        if tab is None:
            return False
        r = self.rect_of(tab)
        return self._can_close(tab, r) and self._close_rect(r).contains(pos)

    def mouseMoveEvent(self, event: QMouseEvent) -> None:
        pos = event.position().toPoint()
        if self._pressed and self._press and event.buttons() & Qt.MouseButton.LeftButton:
            if self._dragging or (pos - self._press).manhattanLength() > 12:
                self._dragging = True
                over = self.tab_at(
                    QPoint(self._press.x(), pos.y()) if self.side else QPoint(pos.x(), self.height() // 2)
                )
                if over and over is not self._pressed and over.pinned == self._pressed.pinned:
                    self.moved.emit(self._pressed, self.tabs.index(over))
                return
        tab = self.tab_at(pos)
        state = (tab, self._on_close(tab, pos), self._on_new(pos))
        if state != (self._hover, self._hover_close, self._hover_new):
            self._hover, self._hover_close, self._hover_new = state
            self.update()

    def leaveEvent(self, _event: object) -> None:
        self._hover, self._hover_close, self._hover_new = None, False, False
        self.update()

    def mousePressEvent(self, event: QMouseEvent) -> None:
        pos = event.position().toPoint()
        tab = self.tab_at(pos)
        if event.button() == Qt.MouseButton.LeftButton:
            self._press, self._pressed, self._dragging = pos, tab, False
            if tab and not self._on_close(tab, pos):
                self.picked.emit(tab)
            elif not tab and self._on_new(pos):
                self.new_asked.emit()
            elif not tab and self._on_all(pos):
                self.all_asked.emit()

    def mouseReleaseEvent(self, event: QMouseEvent) -> None:
        pos = event.position().toPoint()
        tab = self.tab_at(pos)
        if event.button() == Qt.MouseButton.MiddleButton and tab:
            self.close_asked.emit(tab)
        elif event.button() == Qt.MouseButton.LeftButton and not self._dragging and tab and tab is self._pressed:
            if self._press and self._on_close(tab, pos) and self._on_close(tab, self._press):
                self.close_asked.emit(tab)
        self._press = self._pressed = None
        self._dragging = False

    def mouseDoubleClickEvent(self, event: QMouseEvent) -> None:
        pos = event.position().toPoint()
        if not self.tab_at(pos) and not self._on_new(pos) and not self._on_all(pos):
            self.new_asked.emit()

    def contextMenuEvent(self, event: object) -> None:
        tab = self.tab_at(event.pos())  # type: ignore[attr-defined]
        if tab:
            self.menu_asked.emit(tab, event.globalPos())  # type: ignore[attr-defined]

    def wheelEvent(self, event: QWheelEvent) -> None:
        d = event.angleDelta().y() or event.angleDelta().x()
        if self.side:
            self._offset = max(0, min(self._span(), self._offset - d))
            self.update()
        elif self.current in self.tabs and d:
            at = self.tabs.index(self.current) + (-1 if d > 0 else 1)
            if 0 <= at < len(self.tabs):
                self.picked.emit(self.tabs[at])

    # -- keyboard ---------------------------------------------------------------------

    def keyPressEvent(self, event: QKeyEvent) -> None:
        key, mods = event.key(), event.modifiers()
        K = Qt.Key
        back, on = (K.Key_Up, K.Key_Down) if self.side else (K.Key_Left, K.Key_Right)
        tab = self.tabs[self._at] if 0 <= self._at < len(self.tabs) else None
        both = Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier
        if key in (back, on) and mods & both == both and tab:
            to = max(0, min(len(self.tabs) - 1, self._at + (-1 if key == back else 1)))
            if self.tabs[to].pinned == tab.pinned:
                self.moved.emit(tab, to)
                self._at = to
        elif key in (back, on, K.Key_Home, K.Key_End):
            n = len(self.tabs) + 1
            self._at = {back: (self._at - 1) % n, on: (self._at + 1) % n, K.Key_Home: 0, K.Key_End: n - 1}[key]
            self._show_at()
        elif key in (K.Key_Return, K.Key_Enter, K.Key_Space):
            self.picked.emit(tab) if tab else self.new_asked.emit()
        elif key == K.Key_Delete and tab:
            self.close_asked.emit(tab)
        elif (key == K.Key_Menu or (key == K.Key_F10 and mods & Qt.KeyboardModifier.ShiftModifier)) and tab:
            self.menu_asked.emit(tab, self.mapToGlobal(self.rect_of(tab).bottomLeft()))
        else:
            event.ignore()
            return
        self.refresh()

    def _show_at(self) -> None:
        pinned = sum(1 for t in self.tabs if t.pinned)
        if self.side:
            top = 8 + self._at * (ROW + 2)
            self._offset = max(0, min(max(self._offset, top + ROW + 8 - self.height()), top - 8))
        elif pinned <= self._at < len(self.tabs):
            at = self._at - pinned
            self._first = max(0, max(min(self._first, at), at - self._fits() + 1))

    def spoken(self, tab: Tab) -> str:
        """What a screen reader says for a tab."""
        parts = [tab.label]
        if tab is self.current:
            parts.append("showing")
        if tab.pinned:
            parts.append("pinned")
        if not tab.blank:
            if not tab.awake:
                parts.append("asleep")
            elif tab.cost.memory:
                parts.append(human_bytes(tab.cost.memory) + (", paused" if tab.level is Level.FROZEN else ""))
        return ", ".join(parts)

    def event(self, event: QEvent) -> bool:
        if event.type() == QEvent.Type.ToolTip and isinstance(event, QHelpEvent):
            tab = self.tab_at(event.pos())
            if tab:
                QToolTip.showText(event.globalPos(), self.describe(tab), self)
            elif self._on_all(event.pos()):
                QToolTip.showText(event.globalPos(), tip(f"All {len(self.tabs)} tabs", "Ctrl+Shift+A"), self)
            else:
                QToolTip.hideText()
            return True
        return super().event(event)


def figure(tab: Tab) -> str:
    """Megabytes without the unit, which the tooltip gives. From a thousand on, gigabytes."""
    n = tab.cost.memory
    return "" if not n or tab.blank else str(n // MB) if n < 1000 * MB else f"{n / 1024 / MB:.1f} GB"


class _Spoken(QTabBar):
    """The strip draws its tabs itself, so screen readers would find nothing in it. This empty tab bar of Qt's own lies
    over it, draws nothing, lets the mouse through and holds the keyboard. It carries each tab's name, state and place."""

    def __init__(self, strip: TabStrip) -> None:
        super().__init__(strip)
        self._strip = strip
        self.setAccessibleName("Tabs")
        self.setAttribute(Qt.WidgetAttribute.WA_TransparentForMouseEvents)
        self.setDrawBase(False)
        self.setExpanding(False)
        self.setUsesScrollButtons(False)
        self.setFocusPolicy(Qt.FocusPolicy.TabFocus)

    def tell(self) -> None:
        strip = self._strip
        self.setGeometry(strip.rect())
        shape = QTabBar.Shape.RoundedWest if strip.side else QTabBar.Shape.RoundedNorth
        if self.shape() != shape:
            self.setShape(shape)
        names = [strip.spoken(t) for t in strip.tabs] + ["New tab"]
        while self.count() > len(names):
            self.removeTab(self.count() - 1)
        for i, name in enumerate(names):
            if i >= self.count():
                self.addTab("")
            if self.accessibleTabName(i) != name:
                self.setAccessibleTabName(i, name)
        self.setCurrentIndex(strip.keyboard_at())

    def tabSizeHint(self, index: int) -> QSize:
        rects = self._strip._rects()
        r = rects[index] if index < len(rects) else self._strip._new_rect(rects)
        return r.size() if not r.isEmpty() else QSize(1, 1)

    minimumTabSizeHint = tabSizeHint

    def paintEvent(self, _event: object) -> None:
        pass

    def keyPressEvent(self, event: QKeyEvent) -> None:
        self._strip.keyPressEvent(event)

    def focusInEvent(self, event: QFocusEvent) -> None:
        self._strip.keyboard_came()
        super().focusInEvent(event)

    def focusOutEvent(self, event: QFocusEvent) -> None:
        super().focusOutEvent(event)
        if isValid(self._strip):  # a window that is going away takes the keyboard with it
            self._strip.refresh()
