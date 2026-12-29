"""The side panel: tab costs, downloads, history and bookmarks. Built when first opened."""

from __future__ import annotations

import os
import time
from datetime import datetime
from pathlib import Path
from typing import TYPE_CHECKING

from PySide6.QtCore import QModelIndex, QRect, QSize, Qt, QUrl
from PySide6.QtGui import QColor, QDesktopServices, QFont, QFontMetrics, QPainter
from PySide6.QtWidgets import (
    QFileDialog,
    QFrame,
    QHBoxLayout,
    QLineEdit,
    QListWidget,
    QListWidgetItem,
    QMenu,
    QMessageBox,
    QProgressBar,
    QPushButton,
    QScrollArea,
    QStackedWidget,
    QStyle,
    QStyledItemDelegate,
    QStyleOptionViewItem,
    QVBoxLayout,
    QWidget,
)

from bebrow import bookmarks_file
from bebrow.downloads import Download, runs_code
from bebrow.meter import TOTAL_NOTE, Cost
from bebrow.sleep import Level
from bebrow.storage import Entry
from bebrow.tab import Tab
from bebrow.ui import theme
from bebrow.ui.bookmarks import EditBookmark
from bebrow.ui.parts import LiveTabs, label, tool
from bebrow.urls import display_url, human_bytes

if TYPE_CHECKING:
    from bebrow.ui.window import Window

ROW = 56


class CostList(QWidget):
    """One row per tab, dearest first, then what cannot be pinned on a single tab."""

    def __init__(self, window: Window) -> None:
        super().__init__()
        self._window = window
        self._rows: list[tuple[Tab | None, str, str, Cost]] = []
        self._hover = -1
        self.setMouseTracking(True)
        self.setAccessibleName("Memory and processor use per tab")

    def refresh(self) -> None:
        ctx = self._window.context
        snap = ctx.manager.snapshot
        tabs = [t for t in ctx.tabs() if not t.blank]
        tabs.sort(key=lambda t: (t.awake, t.cost.memory, t.last_active), reverse=True)
        rows: list[tuple[Tab | None, str, str, Cost]] = []
        for t in tabs:
            if not t.awake:
                freed = f", gave back about {human_bytes(t.freed)}" if t.freed else ""
                detail = f"Asleep{freed}"
            else:
                bits = []
                if t.cost.shared_by > 1:
                    bits.append(f"process shared by {t.cost.shared_by} tabs")
                bits.append(f"CPU {t.cost.cpu:.0f}%")
                why = ctx.manager.why_awake(t)
                if t.level is Level.FROZEN:
                    bits.append("paused")
                elif why:
                    bits.append(f"kept awake: {why}")
                detail = ", ".join(bits)
            rows.append((t, t.label, detail, t.cost))
        if snap.helper_count:
            n = snap.helper_count
            rows.append(
                (
                    None,
                    "Embedded frames and helpers",
                    f"{n} process{'es' if n > 1 else ''} not tied to one tab, CPU {snap.helpers.cpu:.0f}%",
                    snap.helpers,
                )
            )
        if snap.core.memory:
            rows.append(
                (None, "BeBrow itself", f"Window, network and filter lists, CPU {snap.core.cpu:.0f}%", snap.core)
            )
        self._rows = rows
        self.setFixedHeight(max(1, len(rows)) * ROW)
        self.update()

    def paintEvent(self, event: object) -> None:
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        c = self._window.palette_
        top = max((r[3].memory for r in self._rows), default=1) or 1
        w = self.width()
        for i, (tab, title, detail, cost) in enumerate(self._rows):
            y = i * ROW
            if not event.rect().intersects(self.rect().adjusted(0, y, 0, y + ROW - self.height())):  # type: ignore[attr-defined]
                continue
            if i == self._hover and tab:
                p.setPen(Qt.PenStyle.NoPen)
                p.setBrush(QColor(c.raised))
                p.drawRoundedRect(6, y + 2, w - 12, ROW - 4, 4, 4)
            x = 16
            if tab and not tab.icon.isNull():
                tab.icon.paint(p, x, y + 11, 16, 16)
            else:
                name = "globe" if tab else ("window" if "frames" in title else "gauge")
                p.drawPixmap(x, y + 11, theme.pixmap(name, c.soft, 16, self.devicePixelRatioF()))
            x += 27
            font = self.font()
            font.setPixelSize(13)
            font.setBold(tab is self._window.current and tab is not None)
            p.setFont(font)
            number = human_bytes(cost.memory) if cost.memory else ("" if tab and not tab.awake else "…")
            nw = 0
            if number:
                nw = QFontMetrics(font).horizontalAdvance(number) + 8
                p.setPen(QColor(c.ink))
                p.drawText(
                    w - 16 - nw, y + 8, nw, 20, Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter, number
                )
            asleep = tab is not None and not tab.awake
            p.setPen(QColor(c.soft if asleep else c.ink))
            room = w - x - 20 - nw
            p.drawText(
                x,
                y + 8,
                room,
                20,
                Qt.AlignmentFlag.AlignVCenter,
                QFontMetrics(font).elidedText(title, Qt.TextElideMode.ElideRight, room),
            )
            font.setPixelSize(11)
            font.setBold(False)
            p.setFont(font)
            p.setPen(QColor(c.soft))
            p.drawText(
                x,
                y + 27,
                w - x - 16,
                15,
                Qt.AlignmentFlag.AlignVCenter,
                QFontMetrics(font).elidedText(detail, Qt.TextElideMode.ElideRight, w - x - 16),
            )
            if cost.memory:
                p.setPen(Qt.PenStyle.NoPen)
                p.setBrush(QColor(c.line))
                p.drawRoundedRect(x, y + 46, w - x - 16, 2, 1, 1)
                p.setBrush(
                    QColor(
                        c.accent
                        if tab is self._window.current and tab
                        else c.warn
                        if tab and tab.busy_since
                        else c.meter
                    )
                )
                p.drawRoundedRect(x, y + 46, max(3, int((w - x - 16) * cost.memory / top)), 2, 1, 1)

    def _row_at(self, y: float) -> int:
        i = int(y // ROW)
        return i if 0 <= i < len(self._rows) else -1

    def mouseMoveEvent(self, event: object) -> None:
        i = self._row_at(event.position().y())  # type: ignore[attr-defined]
        if i != self._hover:
            self._hover = i
            self.setCursor(
                Qt.CursorShape.PointingHandCursor if i >= 0 and self._rows[i][0] else Qt.CursorShape.ArrowCursor
            )
            self.update()

    def leaveEvent(self, _event: object) -> None:
        self._hover = -1
        self.update()

    def mouseReleaseEvent(self, event: object) -> None:
        i = self._row_at(event.position().y())  # type: ignore[attr-defined]
        if i >= 0 and self._rows[i][0] and event.button() == Qt.MouseButton.LeftButton:  # type: ignore[attr-defined]
            self._window.go_to_tab(self._rows[i][0])

    def contextMenuEvent(self, event: object) -> None:
        i = self._row_at(event.pos().y())  # type: ignore[attr-defined]
        if i >= 0 and self._rows[i][0]:
            self._window.tab_menu(self._rows[i][0], event.globalPos())  # type: ignore[attr-defined]


class CostPage(QWidget):
    def __init__(self, window: Window) -> None:
        super().__init__()
        self._window = window
        box = QVBoxLayout(self)
        box.setContentsMargins(0, 4, 0, 10)
        self.total = label("", "figure")
        self.sub = label("", "soft", True)
        head = QVBoxLayout()
        head.setContentsMargins(16, 0, 16, 6)
        head.setSpacing(2)
        head.addWidget(self.total)
        head.addWidget(self.sub)
        limit = QHBoxLayout()
        limit.addWidget(label("Tabs kept live"))
        self.limit = LiveTabs(window.context.settings)
        limit.addStretch()
        limit.addWidget(self.limit)
        others = QHBoxLayout()
        sleep_all = QPushButton("Sleep all others")
        sleep_all.setToolTip(
            "Put every other tab to sleep now. Tabs with unsaved text, sound, calls, downloads or a pin stay awake."
        )
        sleep_all.clicked.connect(window.sleep_others)
        others.addWidget(sleep_all)
        others.addStretch()
        head.addSpacing(6)
        head.addLayout(limit)
        head.addSpacing(4)
        head.addLayout(others)
        box.addLayout(head)
        self.list = CostList(window)
        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setFrameShape(QFrame.Shape.NoFrame)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        inner = QWidget()
        lay = QVBoxLayout(inner)
        lay.setContentsMargins(0, 0, 0, 0)
        lay.addWidget(self.list)
        lay.addStretch()
        scroll.setWidget(inner)
        scroll.viewport().setAutoFillBackground(False)
        inner.setAutoFillBackground(False)
        box.addWidget(scroll, 1)
        note = label(
            "Tab figures are private memory of the process that draws the page. Tabs of one site can share a process; "
            f"they then show the same figure. 100% CPU is one processor core. {TOTAL_NOTE}",
            "soft",
            True,
        )
        font = note.font()
        font.setPixelSize(11)
        note.setFont(font)
        note.setStyleSheet("font-size:11px")
        foot = QVBoxLayout()
        foot.setContentsMargins(16, 4, 16, 0)
        foot.addWidget(note)
        box.addLayout(foot)

    def refresh(self) -> None:
        m = self._window.context.manager
        snap = m.snapshot
        self.total.setText(f"{human_bytes(snap.total)}, CPU {snap.cpu:.0f}%" if snap.total else "Measuring…")
        awake, limit = m.awake_count(), m.config().live_limit
        asleep = sum(1 for t in self._window.context.tabs() if not t.awake and not t.blank)
        paused = sum(1 for t in self._window.context.tabs() if t.level is Level.FROZEN)
        text = f"{awake - paused} live, " + (f"{paused} paused, " if paused else "") + f"{asleep} asleep"
        if m.given_back():
            text += f", about {human_bytes(m.given_back())} given back"
        if m.saving_battery():
            text += f". On battery: limit {limit}"
        self.sub.setText(text)
        self.list.refresh()


class DownloadRow(QFrame):
    def __init__(self, window: Window, d: Download) -> None:
        super().__init__()
        self._window, self._d = window, d
        self.setObjectName("downloadRow")
        c = window.palette_
        box = QVBoxLayout(self)
        box.setContentsMargins(12, 8, 8, 8)
        box.setSpacing(4)
        top = QHBoxLayout()
        self.name = label(d.name)
        self.name.setToolTip(d.path)
        top.addWidget(self.name, 1)
        self.open = tool(self, "document", "Open", c.soft, self._open)
        self.show_ = tool(self, "folder", "Show in folder", c.soft, self._show)
        self.pause = tool(self, "pause", "Pause", c.soft, d.toggle_pause)
        self.cancel = tool(self, "close", "Cancel", c.soft, self._cancel)
        for b in (self.open, self.show_, self.pause, self.cancel):
            top.addWidget(b)
        self.bar = QProgressBar()
        self.bar.setTextVisible(False)
        self.info = label("", "soft")
        box.addLayout(top)
        box.addWidget(self.bar)
        box.addWidget(self.info)
        d.changed.connect(self.refresh)
        self.refresh()

    def refresh(self) -> None:
        d = self._d
        self.name.setText(QFontMetrics(self.name.font()).elidedText(d.name, Qt.TextElideMode.ElideMiddle, 190))
        self.bar.setVisible(d.active)
        if d.active:
            self.bar.setRange(0, 1000 if d.size else 0)
            self.bar.setValue(int(1000 * d.received / d.size) if d.size else 0)
        words = {
            "active": f"{human_bytes(d.received)} of {human_bytes(d.size)}" if d.size else human_bytes(d.received),
            "paused": f"Paused at {human_bytes(d.received)}",
            "done": human_bytes(d.size) if d.exists else "Moved or deleted",
            "cancelled": "Cancelled",
            "failed": f"Did not finish. {d.reason}".strip(),
        }
        self.info.setText(words[d.state])
        self.open.setVisible(d.exists)
        self.show_.setVisible(d.exists)
        self.pause.setVisible(d.active)
        self.pause.setIcon(theme.icon("play" if d.state == "paused" else "pause", self._window.palette_.soft))
        self.pause.setToolTip("Resume" if d.state == "paused" else "Pause")
        self.cancel.setToolTip("Cancel" if d.active else "Remove from list")

    def _cancel(self) -> None:
        if self._d.active:
            self._d.cancel()
        else:
            self._window.context.downloads.forget(self._d)

    def _open(self) -> None:
        if runs_code(self._d.path):
            answer = QMessageBox.warning(
                self._window,
                "This file can run programs",
                f"{self._d.name} can change this computer when opened. BeBrow does not scan downloads for "
                "malware. Open it only if you trust where it came from.",
                QMessageBox.StandardButton.Open | QMessageBox.StandardButton.Cancel,
                QMessageBox.StandardButton.Cancel,
            )
            if answer != QMessageBox.StandardButton.Open:
                return
        QDesktopServices.openUrl(QUrl.fromLocalFile(self._d.path))

    def _show(self) -> None:
        QDesktopServices.openUrl(QUrl.fromLocalFile(os.path.dirname(self._d.path)))


class DownloadPage(QWidget):
    def __init__(self, window: Window) -> None:
        super().__init__()
        self._window = window
        box = QVBoxLayout(self)
        box.setContentsMargins(4, 4, 4, 10)
        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setFrameShape(QFrame.Shape.NoFrame)
        inner = QWidget()
        self.rows = QVBoxLayout(inner)
        self.rows.setContentsMargins(0, 0, 0, 0)
        scroll.setWidget(inner)
        box.addWidget(scroll, 1)
        foot = QHBoxLayout()
        foot.setContentsMargins(12, 0, 12, 0)
        folder = QPushButton("Open folder")
        folder.clicked.connect(lambda: QDesktopServices.openUrl(QUrl.fromLocalFile(window.context.downloads.folder())))
        clear = QPushButton("Clear list")
        clear.clicked.connect(window.context.downloads.clear)
        foot.addWidget(folder)
        foot.addWidget(clear)
        foot.addStretch()
        box.addLayout(foot)
        self._shown: list[Download] = []
        window.context.downloads.changed.connect(self.refresh)

    def refresh(self) -> None:
        items = list(self._window.context.downloads.items)
        if items == self._shown and self.rows.count():
            return
        self._shown = items
        while self.rows.count():
            w = self.rows.takeAt(0).widget()
            if w:
                w.deleteLater()
        for d in items:
            self.rows.addWidget(DownloadRow(self._window, d))
        if not items:
            empty = label("Files you download show up here.", "soft", True)
            empty.setContentsMargins(12, 8, 12, 0)
            self.rows.addWidget(empty)
        self.rows.addStretch()


HEAD, SECOND = Qt.ItemDataRole.UserRole + 1, Qt.ItemDataRole.UserRole + 2


class EntryLines(QStyledItemDelegate):
    """Title over address, the address quieter. Days and folders as small headings."""

    def __init__(self, window: Window, parent: QWidget) -> None:
        super().__init__(parent)
        self._window = window

    def paint(self, p: QPainter, option: QStyleOptionViewItem, index: QModelIndex) -> None:
        c, r = self._window.palette_, option.rect
        p.save()
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        font = QFont(option.font)
        lines = [
            (index.data(), c.ink, 13, r.adjusted(34, 5, -9, -23)),
            (index.data(SECOND), c.soft, 11, r.adjusted(34, 24, -9, -4)),
        ]
        if index.data(HEAD):
            font.setWeight(QFont.Weight.DemiBold)
            lines = [(index.data(), c.soft, 11, r.adjusted(9, 8, -9, 0))]
        elif option.state & (QStyle.StateFlag.State_MouseOver | QStyle.StateFlag.State_Selected):
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(QColor(c.raised))
            p.drawRoundedRect(r.adjusted(1, 1, -1, -1), 4, 4)
        if not index.data(HEAD):
            icon = index.data(Qt.ItemDataRole.DecorationRole)
            place = QRect(r.left() + 9, r.top() + 15, 16, 16)
            (theme.icon("globe", c.soft) if icon is None or icon.isNull() else icon).paint(p, place)
        for text, colour, size, box in lines:
            font.setPixelSize(size)
            p.setFont(font)
            p.setPen(QColor(colour))
            short = QFontMetrics(font).elidedText(text or "", Qt.TextElideMode.ElideRight, box.width())
            p.drawText(box, Qt.AlignmentFlag.AlignVCenter, short)
        p.restore()


class EntryPage(QWidget):
    """History or bookmarks: a search field over a list."""

    def __init__(self, window: Window, kind: str) -> None:
        super().__init__()
        self._window, self._kind = window, kind
        box = QVBoxLayout(self)
        box.setContentsMargins(10, 4, 10, 10)
        self.field = QLineEdit()
        self.field.setPlaceholderText("Search history" if kind == "history" else "Search bookmarks")
        self.field.setClearButtonEnabled(True)
        self.field.textChanged.connect(lambda _t: self.refresh())
        self.list = QListWidget()
        self.list.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.list.setItemDelegate(EntryLines(window, self.list))
        self.list.setMouseTracking(True)
        self.list.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.list.customContextMenuRequested.connect(self._menu)
        self.list.itemActivated.connect(lambda i: self._open(i, False))
        self.list.itemClicked.connect(lambda i: self._open(i, False))
        box.addWidget(self.field)
        box.addWidget(self.list, 1)
        self.empty = label("", "soft", True)
        self.empty.setContentsMargins(6, 0, 6, 0)
        box.addWidget(self.empty)
        if kind == "history":
            clear = QPushButton("Clear browsing data…")
            clear.clicked.connect(window.clear_data)
            box.addWidget(clear, 0, Qt.AlignmentFlag.AlignLeft)
        else:
            foot = QHBoxLayout()
            take, give = QPushButton("Import…"), QPushButton("Export…")
            take.setToolTip("From another browser on this computer, or from a file")
            take.clicked.connect(self._window.bring_over)
            give.clicked.connect(self._export)
            foot.addWidget(take)
            foot.addWidget(give)
            foot.addStretch()
            box.addLayout(foot)

    def _export(self) -> None:
        path, _ = QFileDialog.getSaveFileName(self._window, "Export bookmarks", "bookmarks.html", "Bookmarks (*.html)")
        if path:
            entries = self._window.context.library.bookmarks()
            Path(path).write_text(bookmarks_file.write(entries), encoding="utf-8")
            self._window.area.toast.say(f"Saved {len(entries)} bookmarks")

    def refresh(self) -> None:
        lib = self._window.context.library
        text = self.field.text()
        entries: list[Entry] = lib.history(text) if self._kind == "history" else lib.bookmarks(text)
        self.list.clear()
        group = ""
        for e in entries:
            if (g := _day(e.when) if self._kind == "history" else e.folder) != group:
                group = g
                head = QListWidgetItem(g)
                head.setFlags(Qt.ItemFlag.NoItemFlags)
                head.setData(HEAD, True)
                head.setSizeHint(QSize(10, 32))
                self.list.addItem(head)
            when = datetime.fromtimestamp(e.when).strftime("%H:%M  ") if self._kind == "history" else ""
            short = display_url(QUrl(e.url))
            item = QListWidgetItem(e.title or short)
            item.setData(SECOND, f"{when}{short}")
            item.setToolTip(e.url)
            item.setData(Qt.ItemDataRole.UserRole, e.url)
            item.setData(Qt.ItemDataRole.DecorationRole, self._window.context.icons.of(e.url))
            item.setSizeHint(QSize(10, 46))
            self.list.addItem(item)
        nothing = (
            "Nothing matches."
            if text
            else (
                "Pages you visit show up here."
                if self._kind == "history"
                else "Press the star in the address bar to keep a page here."
            )
        )
        self.empty.setText(nothing)
        self.empty.setVisible(not entries)

    def _open(self, item: QListWidgetItem, new_tab: bool) -> None:
        url = item.data(Qt.ItemDataRole.UserRole)
        if url:
            self._window.open_url(QUrl(url), new_tab=new_tab)

    def _menu(self, pos: object) -> None:
        item = self.list.itemAt(pos)
        url = item.data(Qt.ItemDataRole.UserRole) if item else None
        if not url:
            return
        menu = QMenu(self)
        menu.addAction("Open in new tab", lambda: self._open(item, True))
        lib = self._window.context.library
        if self._kind == "bookmarks":
            menu.addAction("Edit…", lambda: EditBookmark(self._window, url).open())
            menu.addAction("Remove", lambda: self._window.remove_bookmark(url))
        else:
            menu.addAction("Remove", lambda: (lib.delete_visit(url), self.refresh()))
        menu.exec(self.list.mapToGlobal(pos))


def _day(when: float) -> str:
    d = datetime.fromtimestamp(when).date()
    today = datetime.fromtimestamp(time.time()).date()
    delta = (today - d).days
    return "Today" if delta == 0 else "Yesterday" if delta == 1 else f"{d.strftime('%A')} {d.day} {d.strftime('%B %Y')}"


class Panel(QFrame):
    TITLES = {"costs": "What tabs cost", "downloads": "Downloads", "history": "History", "bookmarks": "Bookmarks"}

    def __init__(self, window: Window) -> None:
        super().__init__(window)
        self.setObjectName("panel")
        self._window = window
        self.setFixedWidth(350)
        box = QVBoxLayout(self)
        box.setContentsMargins(0, 10, 0, 0)
        box.setSpacing(4)
        head = QHBoxLayout()
        head.setContentsMargins(16, 0, 10, 0)
        self.title = label("", "panelTitle")
        head.addWidget(self.title, 1)
        head.addWidget(tool(self, "close", "Close panel", window.palette_.soft, window.close_panel))
        box.addLayout(head)
        self.stack = QStackedWidget()
        box.addWidget(self.stack, 1)
        self.pages: dict[str, QWidget] = {}
        self.kind = ""

    def open(self, kind: str) -> None:
        if kind not in self.pages:
            page: QWidget = (
                CostPage(self._window) if kind == "costs"
                else DownloadPage(self._window) if kind == "downloads"
                else EntryPage(self._window, kind)
            )  # fmt: skip
            self.pages[kind] = page
            self.stack.addWidget(page)
        self.kind = kind
        self.title.setText(self.TITLES[kind])
        self.stack.setCurrentWidget(self.pages[kind])
        self.refresh()
        self.show()

    def refresh(self) -> None:
        if self.kind:
            self.pages[self.kind].refresh()  # type: ignore[attr-defined]
