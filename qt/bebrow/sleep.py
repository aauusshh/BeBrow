"""Deciding which tabs sleep.

This file only decides.  It knows nothing about Qt, so every rule can be tested
without opening a browser.  ``manager.py`` carries the decisions out.

Three levels, matching QWebEnginePage.LifecycleState:

* live    the page is loaded and may run
* frozen  the page is loaded but its scripts and timers are stopped; coming back is instant
* asleep  the page is discarded and its memory freed; coming back reloads it
"""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from enum import Enum

BUSY = "kept the processor busy in the background"


class Level(Enum):
    LIVE = "live"
    FROZEN = "frozen"
    ASLEEP = "asleep"


class Why(Enum):
    """Reasons a tab must be left alone, in words the interface can show."""

    VISIBLE = "you are looking at it"
    AUDIO = "playing audio"
    CALL = "in a call"
    DOWNLOAD = "downloading"
    PINNED = "pinned"
    FORM = "unsaved text in a form"
    FILES = "you gave it files, perhaps for an upload"
    NOTIFY = "you let it show notifications"
    OPENER = "a small window it opened is still there"
    POSTED = "result of a sent form"
    LOADING = "still loading"
    SITE = "you chose to keep this site awake"
    DEVTOOLS = "developer tools are open"


@dataclass(frozen=True)
class TabInfo:
    id: int
    level: Level
    last_active: float
    keep: frozenset[Why] = frozenset()
    memory: int = 0  # bytes, 0 when not measured
    busy_since: float | None = None  # background tab that has kept the CPU busy since then


@dataclass(frozen=True)
class SleepConfig:
    enabled: bool = True
    freeze_after: float = 120.0
    discard_after: float = 900.0
    live_limit: int = 5
    limit_grace: float = 15.0  # over the limit: leave this long so a quick glance back is free
    busy_after: float | None = 20.0  # stop a background tab that is busy for this long
    memory_budget: int = 0  # bytes for all tabs, 0 for none

    def on_battery(self) -> SleepConfig:
        """Tighter rules while running on battery."""
        return replace(
            self,
            freeze_after=min(self.freeze_after, 30.0),
            discard_after=min(self.discard_after, 300.0),
            live_limit=min(self.live_limit, 3),
            busy_after=None if self.busy_after is None else min(self.busy_after, 10.0),
        )


@dataclass(frozen=True)
class Action:
    tab: int
    to: Level
    reason: str = field(compare=False, default="")


def plan(tabs: list[TabInfo], now: float, cfg: SleepConfig) -> list[Action]:
    """What to do now. At most one action per tab, least recently used first."""
    if not cfg.enabled:
        return []
    target: dict[int, Action] = {}
    free = sorted((t for t in tabs if t.level is not Level.ASLEEP and not t.keep), key=lambda t: t.last_active)

    for t in free:
        idle = now - t.last_active
        if idle >= cfg.discard_after:
            target[t.id] = Action(t.id, Level.ASLEEP, "not used for a while")
        elif idle >= cfg.freeze_after and t.level is Level.LIVE:
            target[t.id] = Action(t.id, Level.FROZEN, "not used for a while")
        elif cfg.busy_after and t.busy_since is not None and now - t.busy_since >= cfg.busy_after:
            if t.level is Level.LIVE:
                target[t.id] = Action(t.id, Level.FROZEN, BUSY)

    def staying() -> list[TabInfo]:
        return [t for t in tabs if t.level is not Level.ASLEEP and target.get(t.id, _NONE).to is not Level.ASLEEP]

    # Tabs that must stay awake count towards the limit but cannot be used to meet it.
    over = len(staying()) - cfg.live_limit
    for t in free:
        if over <= 0:
            break
        if target.get(t.id, _NONE).to is Level.ASLEEP:
            continue
        over -= 1
        if now - t.last_active >= cfg.limit_grace:
            target[t.id] = Action(t.id, Level.ASLEEP, "over the live tab limit")
        elif t.level is Level.LIVE:
            target[t.id] = Action(t.id, Level.FROZEN, "over the live tab limit")

    if cfg.memory_budget:
        used = sum(t.memory for t in staying())
        for t in free:
            if used <= cfg.memory_budget:
                break
            if t.memory and target.get(t.id, _NONE).to is not Level.ASLEEP and now - t.last_active >= cfg.limit_grace:
                target[t.id] = Action(t.id, Level.ASLEEP, "over the memory budget")
                used -= t.memory

    return [target[t.id] for t in free if t.id in target]


_NONE = Action(-1, Level.LIVE)
