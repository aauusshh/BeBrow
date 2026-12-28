"""Carries out the sleep plan and keeps the cost figures fresh."""

from __future__ import annotations

import time
from typing import TYPE_CHECKING

import psutil
from PySide6.QtCore import QObject, QTimer, Signal

from bebrow import memory
from bebrow.meter import Cost, ResourceMeter, Snapshot
from bebrow.sleep import BUSY, Action, Level, SleepConfig, TabInfo, Why, plan

if TYPE_CHECKING:
    from bebrow.context import Context
    from bebrow.tab import Tab

BUSY_PERCENT = 15.0  # of one core, in the background
TICK_MS = 5000


class TabManager(QObject):
    measured = Signal()  # new figures are ready
    slept = Signal(object)
    quieted = Signal(object)  # a tab was paused because it kept the processor busy

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self._context = context
        self.meter = ResourceMeter()
        self.snapshot = Snapshot()
        self.on_battery = False
        self._battery_checked = float("-inf")
        self._asking: set[int] = set()
        self._timer = QTimer(self, interval=TICK_MS)
        self._timer.timeout.connect(self.tick)
        self._soon = QTimer(self, singleShot=True, interval=250)
        self._soon.timeout.connect(self.apply_plan)
        # After tabs slept or closed: a moment later, once the engine has cleaned up.
        self._tidy = QTimer(self, singleShot=True, interval=1500)
        self._tidy.timeout.connect(memory.give_back)
        # The first figures should not take a whole tick to appear.
        self._first = [QTimer(self, singleShot=True, interval=ms) for ms in (150, 1500)]
        for t in self._first:
            t.timeout.connect(self.measure)

    def start(self) -> None:
        self._timer.start()
        for t in self._first:
            t.start()

    def stop(self) -> None:
        for t in (self._timer, self._soon, self._tidy, *self._first):
            t.stop()

    def nudge(self) -> None:
        """Something changed that may put a tab over the limit. Look again shortly."""
        self._soon.start()

    def room_for_one(self) -> bool:
        """May a background tab load now? Yes below the limit, or when an older tab can sleep in its place.
        Otherwise it waits, so opening thirty links does not load thirty pages at once."""
        cfg = self.config()
        if not cfg.enabled:
            return True
        now = time.monotonic()
        live = [t for t in self._context.tabs() if t.page and t.awake]
        idle = sum(1 for t in live if now - t.last_active >= cfg.limit_grace and not t.keep_reasons())
        return len(live) - idle < cfg.live_limit

    def tidy_up(self) -> None:
        """Pages went away. Hand their memory back to the system shortly."""
        self._tidy.start()

    # -- rules ------------------------------------------------------------------

    def config(self) -> SleepConfig:
        s = self._context.settings
        cfg = SleepConfig(
            enabled=s["sleep_enabled"],
            freeze_after=s["freeze_minutes"] * 60,
            discard_after=max(s["discard_minutes"], s["freeze_minutes"]) * 60,
            live_limit=s.live_limit,
            busy_after=20.0 if s["quiet_busy_tabs"] else None,
            memory_budget=s["memory_budget_mb"] * 1024 * 1024,
        )
        return cfg.on_battery() if self.saving_battery() else cfg

    def saving_battery(self) -> bool:
        mode = self._context.settings["battery_mode"]
        return mode == "on" or (mode == "auto" and self.on_battery)

    def _check_battery(self) -> None:
        now = time.monotonic()
        if now - self._battery_checked < 30:
            return
        self._battery_checked = now
        try:
            b = psutil.sensors_battery()
        except (AttributeError, OSError, psutil.Error, RuntimeError):
            b = None
        self.on_battery = bool(b and b.power_plugged is False)

    # -- work -------------------------------------------------------------------

    def tick(self) -> None:
        self._check_battery()
        tabs = self._context.tabs()
        if self._context.figures_wanted():
            self.measure(tabs)
        self.apply_plan()

    def measure(self, tabs: list[Tab] | None = None) -> None:
        tabs = self._context.tabs() if tabs is None else tabs
        snap = self.meter.sample({t.uid: t.pid() for t in tabs if t.awake})
        self.snapshot = snap
        now = time.monotonic()
        by_pid_visible = {c.pid for t in tabs if t.visible and (c := snap.tabs.get(t.uid))}
        for tab in tabs:
            new = snap.tabs.get(tab.uid, Cost())
            busy = new.cpu >= BUSY_PERCENT and not tab.visible and new.pid not in by_pid_visible
            tab.busy_since = (tab.busy_since or now) if busy else None
            shown_before = (tab.cost.memory >> 20, round(tab.cost.cpu), tab.cost.shared_by)
            tab.cost = new
            if shown_before != (new.memory >> 20, round(new.cpu), new.shared_by):
                tab.changed.emit(tab)
        self.measured.emit()

    def apply_plan(self) -> None:
        tabs = {t.uid: t for t in self._context.tabs() if t.page}
        # Tabs kept awake by unsaved text, files or a call: ask again, the reason may be gone.
        for tab in tabs.values():
            if (tab.form or tab.files or tab.call) and not tab.visible:
                self._ask(tab, None)
        infos = [
            TabInfo(t.uid, t.level, t.last_active, t.keep_reasons(), t.cost.memory, t.busy_since) for t in tabs.values()
        ]
        for action in plan(infos, time.monotonic(), self.config()):
            tab = tabs[action.tab]
            if tab.level is Level.LIVE:
                self._ask(tab, action)
            else:
                self._do(tab, action)

    def _ask(self, tab: Tab, action: Action | None) -> None:
        if tab.uid in self._asking:
            return
        self._asking.add(tab.uid)
        was = tab.last_active

        def answered(may_sleep: bool) -> None:
            self._asking.discard(tab.uid)
            # The person may have come back to the tab while it was being asked.
            if action and may_sleep and tab.last_active == was and not tab.keep_reasons():
                self._do(tab, action)
            elif action and not may_sleep:
                self.nudge()  # the next one in line has to go instead
            if tab.page:
                tab.changed.emit(tab)

        tab.check_unsaved(answered)

    def _do(self, tab: Tab, action: Action) -> None:
        done = tab.discard(action.reason) if action.to is Level.ASLEEP else tab.freeze(action.reason)
        if done:
            self.slept.emit(tab)
            if action.reason == BUSY:
                self.quieted.emit(tab)
            if action.to is Level.ASLEEP:
                self.tidy_up()

    def sleep_now(self, tab: Tab) -> None:
        """The person asked for it, so timers and limits do not matter. Unsaved text still does."""
        self._ask(tab, Action(tab.uid, Level.ASLEEP, "you put it to sleep"))

    # -- totals for the interface --------------------------------------------------

    def awake_count(self) -> int:
        return sum(1 for t in self._context.tabs() if t.page and t.awake)

    def given_back(self) -> int:
        return sum(t.freed for t in self._context.tabs() if not t.awake)

    @staticmethod
    def why_awake(tab: Tab) -> str:
        reasons = tab.keep_reasons() - {Why.VISIBLE, Why.LOADING}
        return ", ".join(sorted(w.value for w in reasons))
