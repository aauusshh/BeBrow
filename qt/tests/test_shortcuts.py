import json
from pathlib import Path

import pytest
from bebrow import shortcuts
from bebrow.shortcuts import Shortcuts, pressed, sequence
from PySide6.QtCore import QEvent, Qt
from PySide6.QtGui import QKeyEvent, QKeySequence

ROOT = Path(__file__).resolve().parents[2]


def test_the_table_is_the_shared_one():
    ours = Path(shortcuts.__file__).parent / "data" / "keys.json"
    assert ours.read_bytes() == (ROOT / "shared" / "rules" / "keys.json").read_bytes()


def test_own_keys_take_the_place_of_the_usual_ones():
    s = Shortcuts(mac=False)
    s.use(s.changed_to("reader", "Ctrl+Shift+Y"))
    assert (s.of("Ctrl+Shift+Y"), s.of("F9"), s.shown("F9")) == ("reader", None, "Ctrl+Shift+Y")
    s.use(s.changed_to("save_pdf", "Ctrl+R"))
    assert (s.of("Ctrl+R"), s.first("reload")) == ("save_pdf", "F5")
    s.use(s.changed_to("lite", "Ctrl+J"))
    assert s.first("downloads") == ""
    s.use(s.changed_to("qr", "Ctrl+J"))
    assert (s.of("Ctrl+J"), s.first("lite")) == ("qr", "")
    s.use(s.changed_to("print", ""))
    assert s.of("Ctrl+P") is None
    s.use(s.changed_to("reader", None))
    assert s.of("F9") == "reader" and not s.changed("reader")
    assert s.changed_to("new_tab", "Ctrl+T") == json.dumps({"save_pdf": "Ctrl+R", "qr": "Ctrl+J", "print": ""})


@pytest.mark.parametrize("own", ["", "x", "[]", '{"nothing":"Ctrl+T"}', '{"reader":5}', '{"reader":"K"}'])
def test_nonsense_in_the_settings_changes_nothing(own):
    assert Shortcuts(own).of("F9") == "reader"


@pytest.mark.parametrize("keys", ["Ctrl+C", "K", "Shift+K", "Ctrl+Alt+K", "Alt+F4", "Ctrl+3", "Ctrl+", "Win+K", "Fn"])
def test_some_keys_cannot_be_used(keys):
    assert Shortcuts.problem(keys)


def test_a_mac_keeps_its_own_keys():
    s = Shortcuts(mac=True)
    assert (s.first("history"), s.first("quit"), s.of("Ctrl+M"), s.shown("Ctrl+H")) == ("Ctrl+Y", "Ctrl+Q", None, "Ctrl+Y")  # fmt: skip


def test_qt_understands_every_key():
    seen = set()
    for c in Shortcuts(mac=False).all:
        for k in c.usual:
            q = sequence(k)
            assert q.count() == 1 and q[0].key() != Qt.Key.Key_unknown, k
            assert q.toString() not in seen
            seen.add(q.toString())


@pytest.mark.parametrize(
    "key, mods, name",
    [
        (Qt.Key.Key_K, "Ctrl Shift", "Ctrl+Shift+K"), (Qt.Key.Key_F8, "", "F8"), (Qt.Key.Key_Control, "Ctrl", ""), (Qt.Key.Key_PageDown, "Ctrl", "Ctrl+PageDown"),
        (Qt.Key.Key_Plus, "Ctrl", "Ctrl++"), (Qt.Key.Key_Backslash, "Ctrl", "Ctrl+\\"), (Qt.Key.Key_Escape, "", "Esc"), (Qt.Key.Key_Backtab, "Shift", "Shift+Tab"),
    ],
)  # fmt: skip
def test_names_of_pressed_keys(key, mods, name):
    M = Qt.KeyboardModifier
    m = M.NoModifier
    for one in mods.split():
        m |= {"Ctrl": M.ControlModifier, "Shift": M.ShiftModifier}[one]
    assert pressed(QKeyEvent(QEvent.Type.KeyPress, key, m)) == name
    if name:
        assert sequence(name) == QKeySequence(m.value | key.value if hasattr(m, "value") else m | key)
