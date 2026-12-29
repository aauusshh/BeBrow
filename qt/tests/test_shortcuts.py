import json
from pathlib import Path

import pytest
from conftest import wait_until
from PySide6.QtCore import QEvent, Qt
from PySide6.QtGui import QKeyEvent, QKeySequence
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QLabel, QMenu, QPushButton

from bebrow import shortcuts
from bebrow.shortcuts import Shortcuts, pressed, sequence
from bebrow.storage import Entry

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
    if name and key != Qt.Key.Key_Backtab:
        assert sequence(name) == QKeySequence(m.value | key.value)


def test_keys_of_ones_own_in_the_window(browser):
    b = browser
    b.start()
    w = b.window
    b.context.settings["own_keys"] = json.dumps({"new_tab": "F8", "reader": ""})
    wait_until(lambda: [k.toString() for k in w._key_actions["new_tab"].shortcuts()] == ["F8"])
    assert not w._key_actions["reader"].shortcuts()
    menu = w.build_menu()
    assert next(a for a in menu.actions() if a.text() == "New tab").shortcut().toString() == "F8"
    n = len(w.tabs)
    w._key_actions["new_tab"].trigger()
    assert len(w.tabs) == n + 1


def test_the_settings_wait_for_keys(browser):
    from bebrow.ui.dialogs import KeyButton, SettingsDialog

    b = browser
    b.start()
    d = SettingsDialog(b.window, "Keyboard")
    d.show()
    one = next(x for x in d.findChildren(KeyButton) if x._name == "Print")
    usual = QKeySequence("Ctrl+P").toString(QKeySequence.SequenceFormat.NativeText)  # ⌘P on a Mac
    assert one.text() == usual
    one.click()
    assert one.text() == "Press the keys…"
    QTest.keyClick(one, Qt.Key.Key_K)  # alone it would type a letter everywhere
    assert one.text() == usual
    one.click()
    QTest.keyClick(one, Qt.Key.Key_F7)
    assert (one.text(), b.context.keys.of("F7")) == ("F7", "print")
    assert any("F7 did “Text cursor on the page” before." in x.text() for x in d.findChildren(QLabel))
    one.click()
    QTest.keyClick(one, Qt.Key.Key_Escape)
    assert one.text() == "F7" and d.isVisible()
    d.close()


def test_every_command_exists_here_or_is_known_to_be_missing(browser):
    b = browser
    b.start()
    ids = {c.id for c in b.context.keys.all}
    mine = set(b.window.key_commands())
    assert mine <= ids
    assert ids - mine == {"tab_left", "tab_right", "small_video", "save_picture", "previous_part", "sidebar"}


def test_speed_of_a_video(browser, site):
    b = browser
    b.start()
    site.pages["/video"] = ("text/html", b"<title>video</title><video id=v width=320 height=200></video>")
    tab = b.open("http://a.test/video")
    b.window.video_speed(1)
    wait_until(lambda: b.js(tab, "v.playbackRate") == 1.25)
    b.window.set_speed("1")
    wait_until(lambda: b.js(tab, "v.playbackRate") == 1)


def test_settings_for_several_computers(browser, tmp_path):
    from bebrow.share import Computer, Mark
    from bebrow.ui.dialogs import SettingsDialog

    shared = tmp_path / "shared"
    shared.mkdir()
    lap = Computer(
        "0123456789ab", "Lap", 5, {"https://one.example/": Mark("One", "", 5, 5)}, [Entry("https://t.example/", "T", 5)]
    )
    (shared / "Bebrow on Lap (0123456789ab).json").write_text(json.dumps(lap.to_json()))
    b = browser
    b.start()
    d = SettingsDialog(b.window, "Several computers")
    d.show()
    b.context.settings["share_folder"] = str(shared)
    wait_until(lambda: any("Lap. Bookmarks: 1, open tabs: 1" in x.text() for x in d.findChildren(QLabel)))
    assert b.context.library.is_bookmarked("https://one.example/")
    menu = QMenu()
    b.window.fill_computers(menu)
    assert [a.text() for a in menu.actions()][:1] == ["Tabs on Lap"]
    next(x for x in d.findChildren(QPushButton) if x.accessibleName() == "Remove Lap").click()
    assert not list(shared.glob("Bebrow on Lap*"))
    d.close()
