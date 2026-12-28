"""Which tabs belong together. A group is a name and a colour, and its tabs always lie side by side."""

from __future__ import annotations

import uuid
from collections.abc import Callable, Sequence
from dataclasses import dataclass, field
from typing import Any

# White is easy to read on each of them. They have names, because not everybody can tell them apart.
COLOURS = (
    ("Grey", "#5F6B6E"), ("Blue", "#1F6FB2"), ("Green", "#2E7D4F"), ("Orange", "#A85400"), ("Red", "#B3382C"), ("Brown", "#7A5C3E"),
)  # fmt: skip


@dataclass(eq=False)
class TabGroup:
    name: str = ""
    colour: int = 1
    closed: bool = False
    key: str = field(default_factory=lambda: uuid.uuid4().hex[:12])  # so that saved tabs of it find each other again

    @property
    def fill(self) -> str:
        return COLOURS[self.colour][1]

    @property
    def label(self) -> str:
        return self.name or f"{COLOURS[self.colour][0]} group"

    def to_dict(self) -> dict[str, Any]:
        return {"key": self.key, "name": self.name, "colour": self.colour, "closed": self.closed}

    @classmethod
    def from_dict(cls, m: dict[str, Any]) -> TabGroup:
        colour = m.get("colour")
        ok = isinstance(colour, (int, float)) and 0 <= colour < len(COLOURS)
        out = cls(str(m.get("name") or ""), int(colour) if ok else 0, m.get("closed") is True)
        if m.get("key"):
            out.key = str(m["key"])
        return out


def at(groups: Sequence[Any], place: int) -> Any:
    """The group of a tab that was just put in this place: between two tabs of a group it joins them, away from its own
    it leaves them, and at the edge of its own it stays."""
    own = groups[place]
    left = groups[place - 1] if place else None
    right = groups[place + 1] if place + 1 < len(groups) else None
    if left and left is right:
        return left
    if not own or own in (left, right):
        return own
    return None if any(g is own for i, g in enumerate(groups) if i != place) else own


def over(groups: Sequence[Any], closed: Callable[[Any], bool], start: int, to: int) -> int:
    """The next place for a tab that moves on by one: a closed group is stepped over as a whole."""
    if not 0 <= to < len(groups) or to == start:
        return to
    g = groups[to]
    if not g or g is groups[start] or not closed(g):
        return to
    step = 1 if to > start else -1
    while 0 <= to + step < len(groups) and groups[to + step] is g:
        to += step
    return to


def together(groups: Sequence[Any]) -> list[int]:
    """Brings the tabs of each group side by side, where its first one is. The old places in their new order."""
    order: list[int] = []
    for i, g in enumerate(groups):
        if i not in order:
            order += [k for k in range(i, len(groups)) if groups[k] is g] if g else [i]
    return order
