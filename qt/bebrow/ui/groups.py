"""Tab groups in the window: making them, opening and closing them, moving them, and keeping their tabs together."""

from __future__ import annotations

from collections.abc import Callable, Iterable
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QPoint
from PySide6.QtGui import QColor, QIcon, QPixmap
from PySide6.QtWidgets import QDialog, QDialogButtonBox, QFormLayout, QLineEdit, QMenu, QVBoxLayout

from bebrow import grouping
from bebrow.grouping import COLOURS, TabGroup
from bebrow.tab import Tab
from bebrow.ui.parts import Combo, plain_buttons
from bebrow.urls import site_of

if TYPE_CHECKING:
    from bebrow.ui.window import Window

    Base = Window
else:
    Base = object


def swatch(colour: str) -> QIcon:
    pm = QPixmap(12, 12)
    pm.fill(QColor(colour))
    return QIcon(pm)


class EditGroup(QDialog):
    def __init__(self, window: Window, group: TabGroup) -> None:
        super().__init__(window)
        self.setWindowTitle("Tab group")
        box = QVBoxLayout(self)
        form = QFormLayout()
        self.name = QLineEdit(group.name)
        self.name.setPlaceholderText("Without a name it is called by its colour")
        self.name.setMinimumWidth(300)
        self.colour = Combo()
        for name, fill in COLOURS:
            self.colour.addItem(swatch(fill), name)
        self.colour.setCurrentIndex(group.colour)
        form.addRow("Name", self.name)
        form.addRow("Colour", self.colour)
        box.addLayout(form)
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Cancel)
        save = buttons.addButton("Save", QDialogButtonBox.ButtonRole.AcceptRole)
        save.setProperty("primary", True)
        save.setDefault(True)
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        plain_buttons(buttons)
        box.addWidget(buttons)


class Groups(Base):
    """A part of Window."""

    def groups(self) -> list[TabGroup]:
        return list(dict.fromkeys(t.group for t in self.tabs if t.group))

    def tabs_of(self, group: TabGroup) -> list[Tab]:
        return [t for t in self.tabs if t.group is group]

    def seen_tabs(self) -> list[Tab]:
        """Those that stand in the row. The tabs of a closed group do not."""
        return [t for t in self.tabs if not (t.group and t.group.closed)]

    def group_from(self, data: dict[str, Any]) -> TabGroup:
        """The group a saved tab belonged to: the one that is here already, or a new one like it."""
        new = TabGroup.from_dict(data)
        return next((g for g in self.groups() if g.key == new.key), new)

    def settle(self, tab: Tab) -> None:
        """After a tab was put somewhere: does it belong to a group there?"""
        tab.group = None if tab.pinned else grouping.at([t.group for t in self.tabs], self.tabs.index(tab))

    def gather(self, stays: Tab | None = None) -> None:
        """Brings the tabs of each group side by side, and of each pair."""
        for tab in [t for t in self.tabs if t.partner]:
            other = tab.partner
            if other not in self.tabs:
                tab.partner = None
                continue
            i, j = self.tabs.index(tab), self.tabs.index(other)
            if i < j and j != i + 1:
                if stays is other:
                    self.tabs.insert(j - 1, self.tabs.pop(i))
                else:
                    self.tabs.insert(i + 1, self.tabs.pop(j))
        self.tabs[:] = [self.tabs[i] for i in grouping.together([t.group for t in self.tabs])]

    def groups_changed(self, stays: Tab | None = None) -> None:
        self.gather(stays)
        self._sync()
        self.app().save_soon()

    def new_group(self, tabs: Iterable[Tab], name: str = "") -> TabGroup:
        used = [g.colour for g in self.groups()]
        g = TabGroup(name, min(range(1, len(COLOURS)), key=used.count))
        for t in tabs:
            if not t.pinned:
                t.group = g
        self.groups_changed()
        return g

    def put_into(self, tab: Tab, group: TabGroup | None) -> None:
        if tab.pinned or tab.group is group:
            return
        both = [t for t in self.tabs if t is tab or t is tab.partner]
        # Out at the end of the group, not from its middle.
        near = [t for t in self.tabs if t.group is (group or tab.group) and t not in both]
        for t in both:
            t.group = group
            self.tabs.remove(t)
        at = self.tabs.index(near[-1]) + 1 if near else len(self.tabs)
        self.tabs[at:at] = both
        if group and group.closed and self.current in both:
            group.closed = False
        self.groups_changed()

    def toggle_group(self, group: TabGroup) -> None:
        """Opens or closes a group. The pages of a closed one sleep; the tab in front has to be one that can be seen."""
        mine = self.tabs_of(group)
        if not group.closed and self.current in mine:
            at = self.tabs.index(self.current)
            others = [t for t in self.tabs[at:] + self.tabs[:at][::-1] if t.group is not group]
            near = next((t for t in others if not (t.group and t.group.closed)), None)
            group.closed = True
            self.show_tab(near) if near else self.new_tab()
        else:
            group.closed = not group.closed
        if group.closed:
            for t in mine:
                if t.page and t.awake and not t.visible and not self.context.manager.why_awake(t):
                    self.context.manager.sleep_now(t)
        self.groups_changed()

    def group_sites(self) -> None:
        before = [(t, t.group) for t in self.tabs]
        sites: dict[str, list[Tab]] = {}
        for t in self.tabs:
            if not t.pinned and not t.group and not t.blank and t.host:
                sites.setdefault(site_of(t.host) or t.host, []).append(t)
        many = {k: v for k, v in sites.items() if len(v) > 1}
        if not many:
            self.area.toast.say("No site has several tabs outside a group")
            return
        for site, tabs in many.items():
            self.new_group(tabs, site)

        def undo() -> None:
            for t, g in before:
                t.group = g
            was = [t for t, _g in before if t in self.tabs]
            self.tabs[:] = was + [t for t in self.tabs if t not in was]
            self.groups_changed()

        self.area.toast.say("One group was made" if len(many) == 1 else f"{len(many)} groups were made", "Undo", undo)

    def move_group(self, group: TabGroup, by: int) -> None:
        """Moves a whole group past its neighbour, which may be a group too."""
        mine = self.tabs_of(group)
        first, last = self.tabs.index(mine[0]), self.tabs.index(mine[-1])
        edge = first - 1 if by < 0 else last + 1
        if not 0 <= edge < len(self.tabs) or self.tabs[edge].pinned:
            return
        beside = self.tabs[edge]
        next_ = self.tabs_of(beside.group) if beside.group else [beside]
        if beside.partner and beside.partner not in next_:
            next_ = [t for t in self.tabs if t in (beside, beside.partner)]
        rest = [t for t in self.tabs if t not in mine]
        at = rest.index(next_[0]) if by < 0 else rest.index(next_[-1]) + 1
        self.tabs[:] = [*rest[:at], *mine, *rest[at:]]
        self.groups_changed()

    def edit_group(self, group: TabGroup) -> None:
        d = EditGroup(self, group)
        if d.exec():
            group.name, group.colour = d.name.text().strip(), d.colour.currentIndex()
            self.groups_changed()

    def dissolve(self, group: TabGroup) -> None:
        for t in self.tabs_of(group):
            t.group = None
        self.groups_changed()

    def group_menu(self, group: TabGroup, at: QPoint) -> None:
        tabs = self.tabs_of(group)
        menu = QMenu(self)

        def add(text: str, do: Callable[[], Any], on: bool = True) -> None:
            menu.addAction(text, do).setEnabled(on)

        def tab_here() -> None:
            group.closed = False
            self.new_tab(after=tabs[-1])

        awake = [t for t in tabs if t.page and t.awake and not t.visible]
        add("Open group" if group.closed else "Close up group", lambda: self.toggle_group(group))
        add("Name and colour…", lambda: self.edit_group(group))
        menu.addSeparator()
        add("New tab in this group", tab_here)
        add("Put to sleep now", lambda: [self.context.manager.sleep_now(t) for t in awake], bool(awake))
        menu.addSeparator()
        add("Move left", lambda: self.move_group(group, -1), self.tabs[0] is not tabs[0])
        add("Move right", lambda: self.move_group(group, 1), self.tabs[-1] is not tabs[-1])
        menu.addSeparator()
        add("Dissolve group", lambda: self.dissolve(group))
        add(f"Close all {len(tabs)} tabs", lambda: self.close_these(tabs))
        menu.exec(at)

    def fill_group_menu(self, menu: QMenu, tab: Tab) -> None:
        menu.addAction("New group", lambda: self.edit_group(self.new_group([t for t in (tab, tab.partner) if t])))
        others = [g for g in self.groups() if g is not tab.group]
        if others:
            menu.addSeparator()
        for g in others:
            menu.addAction(swatch(g.fill), g.label[:40].replace("&", "&&"), lambda g=g: self.put_into(tab, g))
        if tab.group:
            menu.addSeparator()
            menu.addAction("Take out of the group", lambda: self.put_into(tab, None))
