"""Which keys do what: those that Bebrow comes with, from shared/rules/keys.json, and those a person chose instead.

The version for Windows has the same rules. On a Mac, Ctrl stands for Cmd, as Qt has it.
"""

from __future__ import annotations

import json
import sys
from typing import NamedTuple

from PySide6.QtCore import Qt
from PySide6.QtGui import QKeyEvent, QKeySequence

from bebrow.paths import resource

# Editing text needs these everywhere, and the system or the engine keeps the others to itself.
TAKEN = {
    "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+A", "Ctrl+Z", "Ctrl+Y", "Ctrl+Shift+V", "Ctrl+Shift+Z", "Alt+F4", "Alt+Tab", "Alt+Esc", "Alt+Space",
    "F10", "Shift+F10", "Ctrl+Left", "Ctrl+Right", "Ctrl+Backspace", "Ctrl+Delete", "Ctrl+Home", "Ctrl+End", "Ctrl+Enter", "Ctrl+Esc",
}  # fmt: skip
# On a Mac, Cmd+H hides the program, Cmd+M minimises it and Cmd+Q quits it.
ON_A_MAC = {"history": ["Ctrl+Y"], "mute_tab": ["Ctrl+Shift+M"], "quit": ["Ctrl+Q"]}
# What the keys are called here and in Qt.
NAMES = {
    "PageUp": Qt.Key.Key_PageUp, "PageDown": Qt.Key.Key_PageDown, "Delete": Qt.Key.Key_Delete, "Insert": Qt.Key.Key_Insert, "Esc": Qt.Key.Key_Escape,
    "Tab": Qt.Key.Key_Tab, "Enter": Qt.Key.Key_Return, "Backspace": Qt.Key.Key_Backspace, "Space": Qt.Key.Key_Space, "Home": Qt.Key.Key_Home, "End": Qt.Key.Key_End,
    "Left": Qt.Key.Key_Left, "Right": Qt.Key.Key_Right, "Up": Qt.Key.Key_Up, "Down": Qt.Key.Key_Down,
}  # fmt: skip


class Command(NamedTuple):
    id: str
    name: str
    usual: list[str]


class Shortcuts:
    def __init__(self, own: str = "", mac: bool = sys.platform == "darwin") -> None:
        rows = json.loads(resource("data", "keys.json").read_text("utf-8"))
        self.all = [Command(i, name, ON_A_MAC.get(i, keys) if mac else keys) for i, name, *keys in rows]
        self._mac = mac
        self._ids = {c.id: c for c in self.all}
        self._by_usual = {c.usual[0]: c.id for c in self.all if c.usual} | {r[2]: r[0] for r in rows if len(r) > 2}
        self.use(own)

    def use(self, own: str) -> None:
        """What is kept in the settings: {"new_tab": "Ctrl+Alt+T", "print": ""}. Empty means no keys at all."""
        try:
            wanted = json.loads(own) if own else {}
        except ValueError:
            wanted = {}
        self._own: dict[str, str] = {}
        for ident, keys in wanted.items() if isinstance(wanted, dict) else ():
            if ident not in self._ids or not isinstance(keys, str):
                continue
            if not keys or not self.problem(keys) and keys not in self._own.values():
                self._own[ident] = keys
        self._by_keys = {keys: ident for ident, keys in self._own.items() if keys}
        for c in self.all:
            for k in c.usual if c.id not in self._own else ():
                self._by_keys.setdefault(k, c.id)

    def changed_to(self, ident: str, keys: str | None) -> str:
        """The text for the settings once a command has got other keys. None brings back the usual ones."""
        own = {i: k for i, k in self._own.items() if i != ident and (not k or k != keys)}
        if keys is not None and (self._ids[ident].usual or [""])[0] != keys:
            own[ident] = keys
        return json.dumps(own) if own else ""

    def of(self, keys: str) -> str | None:
        """The command behind these keys."""
        return self._by_keys.get(keys)

    def every(self, ident: str) -> list[str]:
        """All keys of a command, the ones to show first."""
        return [
            k for k in ([self._own[ident]] if ident in self._own else self._ids[ident].usual) if self.of(k) == ident
        ]

    def first(self, ident: str) -> str:
        return next(iter(self.every(ident)), "")

    def changed(self, ident: str) -> bool:
        return ident in self._own

    def shown(self, usual: str) -> str:
        """Menus and tips name the usual keys. This says which ones it is really."""
        return self.first(self._by_usual[usual]) if usual in self._by_usual else usual

    @staticmethod
    def problem(keys: str) -> str:
        """Why these keys cannot be used, or an empty text when they can."""
        *with_, key = [*keys[:-2].split("+"), "+"] if keys.endswith("++") else keys.split("+")
        if not key or any(w not in ("Ctrl", "Alt", "Shift") for w in with_):
            return "These keys cannot be used."
        if "Ctrl" in with_ and "Alt" in with_:
            return "Ctrl and Alt together type characters on many keyboards. Take one of them."
        if keys in TAKEN:
            return f"{keys} is needed for text or by the system."
        if with_ == ["Ctrl"] and key in "123456789":
            return f"{keys} goes to a tab."
        plain = "Ctrl" not in with_ and "Alt" not in with_
        if plain and not (key[0] == "F" and key[1:].isdigit()) and keys != "Shift+Esc":
            return "Take Ctrl or Alt with it, or one of the keys F1 to F12."
        return ""


# The shortcuts of the Bebrow that runs here, for tips.
current: Shortcuts | None = None


def sequence(keys: str) -> QKeySequence:
    """The keys as Qt wants them."""
    *with_, key = [*keys[:-2].split("+"), "+"] if keys.endswith("++") else keys.split("+")
    if key in NAMES:
        key = QKeySequence(NAMES[key]).toString(QKeySequence.SequenceFormat.PortableText)
    return QKeySequence("+".join([*with_, key]), QKeySequence.SequenceFormat.PortableText)


def pressed(event: QKeyEvent) -> str:
    """The name of the keys in an event. Empty for those that only go with others."""
    key, mods = event.key(), event.modifiers()
    if key in (
        Qt.Key.Key_Control,
        Qt.Key.Key_Alt,
        Qt.Key.Key_Shift,
        Qt.Key.Key_Meta,
        Qt.Key.Key_AltGr,
        Qt.Key.Key_CapsLock,
        0,
    ):
        return ""
    name = next((n for n, k in NAMES.items() if k == key), "")
    if not name:
        name = {Qt.Key.Key_Equal: "+", Qt.Key.Key_Backtab: "Tab"}.get(Qt.Key(key)) or QKeySequence(key).toString(QKeySequence.SequenceFormat.PortableText)  # fmt: skip
    M = Qt.KeyboardModifier
    parts = [
        n for n, m in (("Ctrl", M.ControlModifier), ("Alt", M.AltModifier), ("Shift", M.ShiftModifier)) if mods & m
    ]
    return "+".join([*parts, name])
