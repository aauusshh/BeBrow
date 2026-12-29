"""The real browser, with the real engine and its sandbox, against a local test site."""

from __future__ import annotations

import http.server
import json
import os
import random
import shutil
import signal
import ssl
import subprocess
import sys
import threading
import time
from pathlib import Path

import pytest
from conftest import ROOT, SITE, Browser, spin, wait_until
from PySide6.QtCore import QEvent, QPoint, Qt, QTimer, QUrl
from PySide6.QtGui import QKeySequence
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication

from bebrow.sleep import Level, Why
from bebrow.ui.addressbar import ROLE

APP_WORLD = 1


def page(name: str, body: str, ctype: str = "text/html; charset=utf-8") -> None:
    SITE.pages[name] = (ctype, body.encode() if isinstance(body, str) else body)


def sleep(b: Browser, tab) -> None:
    b.manager.sleep_now(tab)
    wait_until(lambda: not tab.awake, 6, "tab to sleep")


# -- sleeping ---------------------------------------------------------------------


def test_freeze_stops_scripts_and_keeps_the_page(browser):
    page("/tick", "<title>tick</title><script>n=0;setInterval(()=>n++,50)</script>")
    browser.start()
    tab = browser.open("http://a.test/tick")
    wait_until(lambda: browser.js(tab, "n") > 2)
    browser.open("http://docs03.test/")
    assert tab.freeze("test")
    assert tab.level is Level.FROZEN
    pid = tab.page.renderProcessPid()
    spin(1500)
    browser.window.show_tab(tab)
    assert tab.level is Level.LIVE
    n = browser.js(tab, "n")
    assert n < 1500 / 50 * 0.8, "timers kept running while frozen"
    assert tab.page.renderProcessPid() == pid, "waking a frozen tab must not reload it"


def test_discard_frees_the_process_and_coming_back_restores_address_and_place(browser):
    page("/long", "<title>long</title><div style='height:9000px'>tall</div>")
    browser.start()
    tab = browser.open("http://a.test/long")
    browser.js(tab, "scrollTo(0,4321)")
    wait_until(lambda: abs(tab.page.scrollPosition().y() - 4321) < 5)
    pid = tab.pid()
    browser.open("http://docs03.test/")
    sleep(browser, tab)
    wait_until(lambda: not Path(f"/proc/{pid}").exists() if sys.platform == "linux" else True, 8, "process to end")
    assert tab.pid() == 0 and tab.title == "long"
    browser.window.show_tab(tab)
    browser.loaded(tab)
    assert tab.awake
    wait_until(lambda: abs(browser.js(tab, "scrollY") - 4321) < 5, 6, "scroll position")


def test_live_limit_sleeps_least_recently_used(browser):
    browser.start()
    browser.context.settings["live_tab_limit"] = 3
    tabs = [browser.open(f"http://docs{i:02d}.test/") for i in (3, 9, 15, 21, 27)]
    for i, t in enumerate(tabs[:-1]):
        t.last_active = time.monotonic() - 100 + i
    browser.manager.apply_plan()
    wait_until(lambda: [t.awake for t in tabs] == [False, False, True, True, True], 8, "the two oldest to sleep")
    assert browser.manager.awake_count() == 3


def test_address_field_forgets_a_page_and_completes_a_name(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    w, lib = browser.window, browser.context.library
    wait_until(lambda: lib.history("docs03"), 5, "the visit")
    browser.open("http://docs09.test/")
    w.close_tab(tab)  # or the list offers the tab instead
    w.address.setFocus()
    w.address.clear()
    QTest.keyClicks(w.address, "ocs03")
    items = w.address.list
    wait_until(lambda: any(items.item(i).data(ROLE + 1) for i in range(items.count())), 5, "the page in the list")
    row = next(i for i in range(items.count()) if "docs03" in str(items.item(i).data(ROLE + 1)))
    items.setCurrentRow(row)
    QTest.keyClick(w.address, Qt.Key.Key_Delete, Qt.KeyboardModifier.ShiftModifier)
    assert not lib.history("docs03") and w.address.text() == "ocs03"
    went = []
    w.address.go.disconnect()
    w.address.go.connect(lambda text, new: went.append(text))
    w.address.setText("example")
    QTest.keyClick(w.address, Qt.Key.Key_Return, Qt.KeyboardModifier.ControlModifier)
    assert went == ["www.example.com"]


def test_page_that_never_finishes_sleeps_all_the_same(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    browser.open("http://docs09.test/")
    tab.loading, tab._loading_since = True, time.monotonic()
    assert Why.LOADING in tab.keep_reasons() and tab.moving, "at first it may go on loading"
    tab._loading_since -= 61
    assert Why.LOADING not in tab.keep_reasons()


def test_many_tabs_opened_at_once_respect_the_limit(browser):
    browser.start()
    browser.context.settings["live_tab_limit"] = 5
    browser.open("http://docs03.test/")
    tabs = [browser.open(f"http://docs{n:02d}.test/", wait=False, background=True) for n in range(10, 30)]
    loading = [t for t in tabs if t.page]
    assert len(loading) == 4, "one is in front, four more may load"
    waiting = tabs[-1]
    assert not waiting.awake and "docs29.test" in waiting.label
    browser.window.show_tab(waiting)
    browser.loaded(waiting)
    assert waiting.title


def test_new_background_tab_replaces_an_old_one(browser):
    browser.start()
    browser.context.settings["live_tab_limit"] = 2
    old = browser.open("http://docs03.test/")
    browser.open("http://docs09.test/")
    old.last_active -= 60
    new = browser.open("http://docs15.test/", background=True)
    assert new.awake
    wait_until(lambda: not old.awake, 6, "the old tab to make room")


def test_timers_freeze_then_discard(browser):
    browser.start()
    s = browser.context.settings
    s["freeze_minutes"], s["discard_minutes"] = 1.0, 5.0
    tab = browser.open("http://docs03.test/")
    browser.open("http://docs09.test/")
    tab.last_active = time.monotonic() - 61
    browser.manager.apply_plan()
    wait_until(lambda: tab.level is Level.FROZEN, 5)
    tab.last_active = time.monotonic() - 301
    browser.manager.apply_plan()
    assert tab.level is Level.ASLEEP


def test_unsaved_text_keeps_a_tab_awake(browser):
    page("/form", "<title>form</title><textarea id=t></textarea><input id=q name=q>")
    browser.start()
    tab = browser.open("http://a.test/form")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "a long letter")
    wait_until(lambda: browser.js(tab, "t.value") == "a long letter")
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(700)
    assert tab.level is Level.LIVE and Why.FORM in tab.keep_reasons()
    # Once the text is gone the tab may sleep again.
    browser.js(tab, "t.value=''")
    browser.manager.apply_plan()
    wait_until(lambda: not tab.form, 5)
    sleep(browser, tab)


def test_text_in_an_embedded_frame_counts_too(browser):
    page("/outer", "<title>outer</title><iframe src='http://b.test/inner' id=f width=400 height=200></iframe>")
    page("/inner", "<body style='margin:0'><textarea id=t style='width:300px;height:150px'></textarea>")
    browser.start()
    tab = browser.open("http://a.test/outer")
    wait_until(lambda: tab.page.mainFrame().children(), 5)
    frame = tab.page.mainFrame().children()[0]
    browser.activate()
    browser.click(tab, "f")
    tab.view.focusProxy().setFocus()
    browser.js(tab, "f.focus();1")
    frame.runJavaScript("t.focus()", 0)
    ready: list = []

    def focused():
        frame.runJavaScript("document.hasFocus()&&document.activeElement===t", 0, ready.append)
        return bool(ready and ready[-1])

    wait_until(focused, 8, "the keyboard to reach the frame")
    spin(400)
    QTest.keyClicks(tab.view.focusProxy(), "draft")
    box = [""]

    def arrived():
        frame.runJavaScript("t.value", 0, box.append)
        return box[-1] == "draft"

    wait_until(arrived, 8, "the text to reach the frame")
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(700)
    assert tab.awake and tab.form


def test_search_boxes_are_not_unsaved_work(browser):
    page("/search", "<title>s</title><input id=t name=q>")
    browser.start()
    tab = browser.open("http://a.test/search")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "shoes")
    wait_until(lambda: browser.js(tab, "t.value") == "shoes")
    browser.open("http://docs03.test/")
    sleep(browser, tab)


def test_audio_keeps_a_tab_awake(browser):
    page(
        "/sound",
        "<title>s</title><button id=b onclick='c=new AudioContext();o=c.createOscillator();o.connect(c.destination);o.start()'>play</button>",
    )
    browser.start()
    tab = browser.open("http://a.test/sound")
    browser.click(tab, "b")
    try:
        wait_until(lambda: tab.audible, 5)
    except AssertionError:
        pytest.skip("this machine has no working sound output")
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(600)
    assert tab.level is Level.LIVE and Why.AUDIO in tab.keep_reasons()


def tone() -> bytes:
    import io
    import math
    import struct
    import wave

    out = io.BytesIO()
    with wave.open(out, "wb") as w:
        w.setparams((1, 2, 8000, 0, "NONE", ""))
        w.writeframes(b"".join(struct.pack("<h", int(9000 * math.sin(i / 3))) for i in range(8000 * 4)))
    return out.getvalue()


def test_no_sound_before_a_click(browser):
    page("/tone.wav", tone(), "audio/wav")
    page(
        "/loud",
        "<title>loud</title><button id=b style='width:200px;height:80px'>x</button>"
        "<audio id=one autoplay src=/tone.wav></audio><audio id=two src=/tone.wav></audio>"
        "<audio id=still autoplay muted src=/tone.wav></audio>"
        "<script>said='';two.play().then(()=>said='played',e=>said=e.name)</script>",
    )
    browser.start()
    tab = browser.open("http://a.test/loud")
    wait_until(lambda: browser.js(tab, "said"), 8)
    assert browser.js(tab, "said") == "NotAllowedError", "sites wait for this very name to fall back to silence"
    spin(700)
    assert browser.js(tab, "one.paused") is True
    assert browser.js(tab, "still.paused") is False, "silent playback is left alone"
    browser.click(tab, "b")
    wait_until(lambda: browser.js(tab, "navigator.userActivation.hasBeenActive"), 5)
    browser.js(tab, "one.play();1")
    wait_until(lambda: browser.js(tab, "one.paused") is False, 5, "sound after a click")


def test_sound_rule_can_be_switched_off(browser):
    page("/tone.wav", tone(), "audio/wav")
    page("/loud2", "<title>loud</title><audio id=one autoplay src=/tone.wav></audio>")
    browser.start()
    browser.context.settings["sound_needs_click"] = False
    tab = browser.open("http://a.test/loud2")
    wait_until(lambda: browser.js(tab, "one.paused") is False, 5, "the sound")


def test_page_that_was_given_files_stays_awake(browser, monkeypatch, tmp_path):
    from bebrow.tab import WebPage

    file = tmp_path / "holiday.txt"
    file.write_text("x")
    monkeypatch.setattr(WebPage, "chooseFiles", lambda *_a: [str(file)], raising=False)
    page("/upload", "<title>up</title><input type=file id=i style='width:300px;height:80px'>")
    browser.start()
    tab = browser.open("http://a.test/upload")
    browser.click(tab, "i")
    wait_until(lambda: browser.js(tab, "i.files.length") == 1, 8, "the file")
    browser.js(tab, "i.value='';1")  # many sites empty the field while they send
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(600)
    assert tab.level is Level.LIVE and Why.FILES in tab.keep_reasons()
    browser.window.ask_close(tab)  # nothing typed, so no question
    wait_until(lambda: tab not in browser.window.tabs, 5)


def test_site_that_may_notify_stays_awake(browser):
    page("/chat", "<title>chat</title><button id=b style='width:300px;height:200px' "
         "onclick='Notification.requestPermission()'>ask</button>")  # fmt: skip
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/chat")
    browser.click(tab, "b")
    bar = browser.window.infobar
    wait_until(lambda: bar.isVisible(), 8, "the question")
    next(b for b in bar._buttons if b.text().startswith("Allow")).click()
    browser.open("http://docs03.test/")
    assert Why.NOTIFY in tab.keep_reasons()


def test_stepping_over_sleeping_tabs_does_not_wake_them(browser):
    browser.start()
    tabs = [browser.open(f"http://docs{n:02d}.test/") for n in (3, 9, 15, 21)]
    for t in tabs[:3]:
        sleep(browser, t)
    w = browser.window
    for _ in range(3):
        w._step(1)  # to 3, 9, 15
    assert w.current is tabs[2]
    wait_until(lambda: tabs[2].awake, 5, "the tab where the person stopped")
    assert not tabs[0].awake and not tabs[1].awake
    assert not tabs[0].visible and not tabs[1].visible


CALL = """<title>call</title><script>
a=new RTCPeerConnection();b=new RTCPeerConnection();
a.onicecandidate=e=>e.candidate&&b.addIceCandidate(e.candidate);b.onicecandidate=e=>e.candidate&&a.addIceCandidate(e.candidate);
a.createDataChannel('x');
a.createOffer().then(o=>a.setLocalDescription(o)).then(()=>b.setRemoteDescription(a.localDescription)).then(()=>b.createAnswer())
 .then(o=>b.setLocalDescription(o)).then(()=>a.setRemoteDescription(b.localDescription));
</script>"""


def test_open_call_keeps_a_tab_awake_until_it_ends(browser):
    page("/call", CALL)
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/call")
    try:
        wait_until(lambda: browser.js(tab, "a.connectionState") == "connected", 8)
    except AssertionError:
        pytest.skip("no peer connection possible in this environment")
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(600)
    assert tab.awake and Why.CALL in tab.keep_reasons()
    browser.js(tab, "a.close();b.close();1")
    browser.manager.apply_plan()
    wait_until(lambda: not tab.call, 5)
    sleep(browser, tab)


def test_camera_in_use_keeps_a_tab_awake(browser):
    page(
        "/cam",
        "<title>cam</title><script>navigator.mediaDevices.getUserMedia({audio:true,video:true}).then(s=>{window.s=s;document.title='on'})</script>",
    )
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/cam")
    wait_until(lambda: tab.permissions, 8, "the question")
    tab.permissions.pop(0).grant()
    wait_until(lambda: tab.title == "on", 8, "camera")
    browser.open("http://docs03.test/")
    spin(300)
    assert Why.CALL in tab.keep_reasons()
    browser.manager.sleep_now(tab)
    spin(600)
    assert tab.level is Level.LIVE


def test_pinned_download_and_chosen_sites_stay_awake(browser):
    browser.start()
    a, b, c = (browser.open(f"http://docs{i}.test/") for i in ("03", "09", "15"))
    browser.open("http://docs21.test/")
    a.pinned = True
    b.downloads = 1
    browser.context.settings.set_site("docs15.test", "never_sleep", True)
    for t in (a, b, c):
        t.last_active = -1e9
        browser.manager.sleep_now(t)
    browser.context.settings["live_tab_limit"] = 1
    browser.manager.apply_plan()
    spin(700)
    assert [t.level for t in (a, b, c)] == [Level.LIVE] * 3


def test_result_of_a_sent_form_is_not_reloaded(browser):
    page(
        "/ask",
        "<title>ask</title><form method=post action='/thanks'><input name=a value=1><button id=b>send</button></form>",
    )
    page("/thanks", "<title>thanks</title>done")
    browser.start()
    tab = browser.open("http://a.test/ask")
    browser.js(tab, "b.click()")
    wait_until(lambda: tab.title == "thanks")
    browser.open("http://docs03.test/")
    browser.manager.sleep_now(tab)
    spin(500)
    assert tab.awake and Why.POSTED in tab.keep_reasons()


def test_sleeping_lowers_memory(browser):
    """The central promise, measured. The full benchmark is in bench/."""
    browser.start()
    spin(500)
    browser.manager.measure()
    # What the tests before this one left in the process does not belong to these pages.
    empty = browser.manager.snapshot.total
    tabs = [browser.open(f"http://{h}.test/") for h in ("dash02", "app05", "feed04", "dash08", "app11", "docs03")]
    spin(500)
    browser.manager.measure()
    before = browser.manager.snapshot.total - empty
    for t in tabs[:-1]:
        sleep(browser, t)
    spin(1200)
    browser.manager.measure()
    after = browser.manager.snapshot.total - empty
    assert after < before * 0.6, f"{before >> 20} MB before, {after >> 20} MB after, {empty >> 20} MB without pages"
    assert browser.manager.given_back() > 0


def test_closing_and_sleeping_hand_memory_back(browser):
    from bebrow import memory

    calls = []
    browser.manager._tidy.timeout.disconnect()
    browser.manager._tidy.timeout.connect(lambda: calls.append(1))
    browser.start()
    tab = browser.open("http://docs03.test/")
    browser.open("http://docs09.test/")
    sleep(browser, tab)
    wait_until(lambda: len(calls) == 1, 4, "memory to be handed back after sleeping")
    browser.window.close_tab(tab)
    wait_until(lambda: len(calls) == 2, 4, "memory to be handed back after closing")
    memory.give_back()  # must be harmless on every system


# -- blocking and site choices --------------------------------------------------------


def asked_for(host_part: str) -> list[str]:
    with SITE.log.lock:
        return [h + p for h, p in SITE.log.requests if host_part in h]


def test_ads_are_not_requested_and_are_counted(browser):
    browser.start()
    tab = browser.open("http://news00.test/")
    spin(500)
    assert tab.blocked >= 3
    assert not any(
        asked_for(h)
        for h in (
            "doubleclick",
            "googlesyndication",
            "google-analytics",
            "facebook",
            "hotjar",
            "taboola",
            "amazon-adsystem",
        )
    )
    assert asked_for("news00.test")


def test_one_click_turns_blocking_off_for_this_site_only(browser):
    browser.start()
    tab = browser.open("http://news00.test/")
    assert not browser.js(tab, "!!window.__adKeep")
    browser.window.b_shield.click()
    wait_until(lambda: tab.loading, 3)
    browser.loaded(tab)
    wait_until(lambda: browser.js(tab, "!!window.__adKeep"), 5, "the ad script to run")
    assert tab.blocked == 0
    other = browser.open("http://news06.test/")
    spin(300)
    assert other.blocked > 0
    browser.window.show_tab(tab)
    browser.window.b_shield.click()
    wait_until(lambda: tab.loading, 3)
    browser.loaded(tab)
    assert not browser.js(tab, "!!window.__adKeep")


def test_ad_boxes_are_hidden(browser):
    page("/box", "<title>box</title><div class='ad-slot' id=a>ad</div><div id=c>content</div>")
    browser.start()
    tab = browser.open("http://a.test/box")
    wait_until(lambda: browser.js(tab, "getComputedStyle(a).display") == "none", 5)
    assert browser.js(tab, "getComputedStyle(c).display") == "block"


def test_javascript_switch_per_site(browser):
    page("/js", "<title>js</title><p id=p>off</p><script>p.textContent='on'</script>")
    browser.start()
    browser.context.settings.set_site("a.test", "javascript", False)
    tab = browser.open("http://a.test/js")
    assert browser.js(tab, "document.getElementById('p').textContent", APP_WORLD) == "off"
    other = browser.open("http://b.test/js")
    assert browser.js(other, "document.getElementById('p').textContent", APP_WORLD) == "on"


def test_third_party_cookies_are_refused(browser):
    page("/frame", "<title>f</title><iframe src='http://b.test/setcookie'></iframe>")
    page("/setcookie", "<script>document.cookie='x=1;path=/';parent.postMessage(document.cookie,'*')</script>")
    page(
        "/listen",
        "<title>l</title><script>got=null;onmessage=e=>got=e.data</script><iframe src='http://b.test/setcookie'></iframe>",
    )
    browser.start()
    tab = browser.open("http://a.test/listen")
    wait_until(lambda: browser.js(tab, "got") is not None, 5)
    assert browser.js(tab, "got") == ""


def test_lite_mode_holds_back_large_pictures_fonts_and_autoplay(browser):
    base = f"http://127.0.0.1:{SITE.port}"
    page(
        "/lite",
        f"<title>lite</title><style>@font-face{{font-family:x;src:url({base}/f.woff2)}}body{{font-family:x}}</style>"
        f"<img id=big src='{base}/img/1.png?w=800&h=600' width=400 height=300><img id=small src='{base}/img/2.png?w=20&h=20'>text",
    )
    browser.start()
    browser.context.settings["lite_mode"] = True
    tab = browser.open(base + "/lite")
    wait_until(lambda: browser.js(tab, "small.naturalWidth") == 20, 8, "the small picture")
    wait_until(lambda: browser.js(tab, "!!document.querySelector('.bebrow-picture')"), 8, "the button")
    assert browser.js(tab, "big.naturalWidth") == 0
    with SITE.log.lock:
        assert not any("/f.woff2" in p for _h, p in SITE.log.requests)
    label = browser.js(tab, "document.querySelector('.bebrow-picture').textContent")
    assert "KB" in label or "MB" in label
    browser.click(tab, "document.querySelector('.bebrow-picture')")
    wait_until(lambda: browser.js(tab, "big.naturalWidth") == 800, 8, "the large picture after asking for it")


# -- session --------------------------------------------------------------------------


def test_window_fits_the_screen_and_stays_where_it_was(browser):
    browser.start()
    browser.open("http://docs03.test/")
    w = browser.window
    area = w.screen().availableGeometry()
    assert w.width() <= area.width() and w.height() <= area.height()
    w.place(area.x() + 90, area.y() + 80, 800, 500)
    wait_until(lambda: w.to_dict()["geometry"][2:] == [800, 500], what="the new size")
    spin(200)
    before = w.to_dict()["geometry"]
    browser.stop()
    again = Browser(browser.folder).start()
    try:
        spin(300)
        assert again.window.to_dict()["geometry"] == before, "the window moves a little with every start"
        again.window.place(area.right() - 50, area.bottom() - 50, 5000, 5000)
        spin(300)
        assert area.contains(again.window.geometry())
    finally:
        again.stop()


def test_tabs_come_back_without_loading(browser, tmp_path):
    browser.start()
    browser.open("http://docs03.test/")
    t = browser.open("http://docs09.test/")
    t.load(QUrl("http://docs15.test/"))
    wait_until(lambda: "15" in t.title)
    browser.open("http://docs21.test/")
    browser.stop()
    SITE.log.reset()
    again = Browser(browser.folder).start()
    try:
        tabs = again.window.tabs
        assert [x.url.host() for x in tabs] == ["docs03.test", "docs15.test", "docs21.test"]
        assert again.window.current is tabs[2]
        again.loaded(tabs[2])
        assert tabs[0].page is None and tabs[1].page is None, "tabs in the back must not load"
        assert not asked_for("docs03") and not asked_for("docs15")
        again.window.show_tab(tabs[1])
        again.loaded(tabs[1])
        wait_until(lambda: tabs[1].page.history().canGoBack(), 5, "history of the tab")
    finally:
        again.stop()


def start_program(folder: Path, *args: str, **env: str) -> subprocess.Popen:
    code = "import sys;from bebrow.app import main;sys.exit(main())"
    return subprocess.Popen(
        [sys.executable, "-c", code, "--data-dir", str(folder), *args],
        cwd=ROOT,
        env={**os.environ, "QTWEBENGINE_CHROMIUM_FLAGS": f'--host-resolver-rules="{SITE.resolver_rules}"', **env},
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
    )


def session_urls(folder: Path) -> list[str]:
    try:
        data = json.loads((folder / "session" / "session.json").read_text())
        return [t["url"] for w in data["windows"] for t in w["tabs"]]
    except (OSError, ValueError, KeyError):
        return []


@pytest.mark.skipif(sys.platform == "win32", reason="uses kill -9")
def test_tabs_survive_a_killed_program(browser, tmp_path):
    folder = tmp_path / "crash"
    folder.mkdir()
    (folder / "settings.json").write_text(
        '{"startup":"new_tab","auto_update_lists":false}'
    )  # even when set not to restore
    urls = ["http://docs03.test/", "http://docs09.test/", "http://docs15.test/"]
    p = start_program(folder, *urls)
    try:
        wait_until(lambda: len(session_urls(folder)) == 3, 25, "the session file")
        spin(300)
    finally:
        p.send_signal(signal.SIGKILL)
        p.wait(10)
    from bebrow.settings import Settings

    assert Settings(folder / "settings.json")["startup"] == "new_tab"
    again = Browser(folder).start()
    try:
        assert [t.url.toString() for t in again.window.tabs] == urls
        assert again.window.infobar.isVisible() and "3 tabs are back" in again.window.infobar.text.text()
    finally:
        again.stop()


@pytest.mark.skipif(sys.platform == "win32", reason="POSIX signals")
def test_second_start_hands_over_and_a_polite_stop_is_clean(browser, tmp_path):
    folder = tmp_path / "one"
    p = start_program(folder, "http://docs03.test/")
    try:
        wait_until(lambda: len(session_urls(folder)) == 1, 25)
        q = start_program(folder, "http://docs09.test/")
        assert q.wait(15) == 0
        wait_until(lambda: len(session_urls(folder)) == 2, 10, "the second address to arrive")
    finally:
        p.send_signal(signal.SIGTERM)
        assert p.wait(15) == 0
    assert not (folder / "session" / "running").exists()
    assert session_urls(folder) == ["http://docs03.test/", "http://docs09.test/"], (
        "the tabs are there for the next start"
    )


# -- privacy and safety -------------------------------------------------------------------


@pytest.mark.skipif(sys.platform != "linux", reason="reads /proc")
def test_page_processes_are_sandboxed(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    status = Path(f"/proc/{tab.pid()}/status").read_text()
    assert "Seccomp:\t2" in status, "system call filter is not active"
    assert "NoNewPrivs:\t1" in status
    args = Path(f"/proc/{tab.pid()}/cmdline").read_bytes()
    assert b"--no-sandbox" not in args


def test_private_window_leaves_nothing(browser):
    browser.start()
    w = browser.app.new_window(private=True)
    w.current.load(QUrl("http://docs09.test/"))
    t = w.current
    browser.loaded(t)
    assert t.profile.isOffTheRecord() and t.profile is not browser.context.profile
    browser.js(t, "document.cookie='secret=1';localStorage.k='v';1")
    w.close()
    spin(300)
    assert browser.context.library.history() == []
    browser.context.save_session()
    assert "docs09" not in (browser.folder / "session" / "session.json").read_text()
    tab = browser.open("http://docs09.test/")
    assert browser.js(tab, "document.cookie+(localStorage.k||'')") == ""


def test_history_is_recorded(browser):
    browser.start()
    tab = browser.open("http://docs09.test/")
    (e,) = browser.context.library.history()
    assert e.url == "http://docs09.test/" and e.title == tab.title


def test_camera_needs_a_yes(browser):
    page(
        "/ask-cam",
        "<title>x</title><script>navigator.mediaDevices.getUserMedia({video:true}).then(()=>document.title='yes',()=>document.title='no')</script>",
    )
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/ask-cam")
    wait_until(lambda: browser.window.infobar.isVisible(), 8, "the question")
    spin(300)
    assert tab.title == "x", "nothing may happen before the answer"
    block, *allow = browser.window.infobar._buttons
    assert [b.text() for b in (block, *allow)] == ["Block", "Allow this time", "Always allow"]
    block.click()
    wait_until(lambda: tab.title == "no", 5)


@pytest.mark.parametrize(
    "what", ["navigator.geolocation.getCurrentPosition(()=>0,()=>0)", "Notification.requestPermission()"]
)
def test_location_and_notifications_ask(browser, what):
    page("/ask2", f"<title>x</title><button id=b style='width:300px;height:200px' onclick='{what}'>ask</button>")
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/ask2")
    browser.click(tab, "b")
    wait_until(lambda: browser.window.infobar.isVisible(), 8, "the question")
    # The question goes with the page.
    tab.load(QUrl("http://docs03.test/"))
    wait_until(lambda: tab.title == "Travel Simple Letter 03", 8, "the next page")
    wait_until(lambda: not browser.window.infobar.isVisible(), 2, "the question to go")
    assert not tab.permissions


def test_bad_certificate_cannot_be_passed(browser, tmp_path):
    if not shutil.which("openssl"):
        pytest.skip("needs the openssl program to make a certificate")
    key, crt = tmp_path / "k.pem", tmp_path / "c.pem"
    subprocess.run(
        ["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", key, "-out", crt, "-days", "2", "-subj", "/CN=wrong.example"],
        check=True, capture_output=True,
    )  # fmt: skip
    hits = []

    class H(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            hits.append(self.path)

    srv = http.server.HTTPServer(("127.0.0.1", 0), H)
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(crt, key)
    srv.socket = ctx.wrap_socket(srv.socket, server_side=True)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    browser.start()
    tab = browser.open(f"https://127.0.0.1:{srv.server_address[1]}/", wait=False)
    wait_until(lambda: tab.problem, 10, "the warning")
    assert tab.problem.kind == "certificate"
    n = browser.window.notice
    assert n.isVisible() and not n.http.isVisible()
    assert hits == []
    srv.shutdown()


@pytest.mark.parametrize("look", ["dark", "light"])
def test_sites_learn_which_look_was_chosen(browser, tmp_path, look):
    page("/look", "<title>look</title><script>fetch('/saw-'+(matchMedia('(prefers-color-scheme: dark)').matches"
         "?'dark':'light'))</script>")  # fmt: skip
    folder = tmp_path / "one"
    folder.mkdir()
    (folder / "settings.json").write_text(json.dumps({"theme": look, "auto_update_lists": False}))
    p = start_program(folder, "http://a.test/look")
    try:
        saw = wait_until(lambda: [r for r in list(SITE.log.requests) if "/saw-" in r[1]], 25, "the page's report")
        assert saw[0][1].endswith(look)
    finally:
        p.terminate()
        p.wait(15)


# -- everyday features -----------------------------------------------------------------------


LOCAL = """<title>local</title><img id=p src=pic.svg><iframe id=f src=secret.txt></iframe><script>
out='waiting';x=new XMLHttpRequest();x.onload=()=>out='read '+x.responseText;x.onerror=()=>out='refused';
x.open('GET','secret.txt');x.send();
frame=()=>{try{return f.contentDocument.body.innerText}catch(e){return ''}}</script>"""


def test_page_from_this_computer_cannot_read_other_files(browser, tmp_path):
    (tmp_path / "a.html").write_text(LOCAL)
    (tmp_path / "secret.txt").write_text("SECRET")
    (tmp_path / "pic.svg").write_text('<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"/>')
    browser.start()
    w = browser.window
    address = QUrl.fromLocalFile(str(tmp_path / "a.html"))
    tab = browser.open(address.toString())
    wait_until(lambda: browser.js(tab, "out") != "waiting", 8)
    assert browser.js(tab, "out") == "refused"
    assert "SECRET" not in browser.js(tab, "frame()")
    # Its pictures are held back too, so there is a choice, for this page only.
    wait_until(lambda: w.infobar.isVisible(), 5, "the choice")
    next(b for b in w.infobar._buttons if b.text().startswith("Allow")).click()
    wait_until(lambda: not tab.loading and browser.js(tab, "p.naturalWidth") == 10, 8, "the picture")
    tab.load(address)
    wait_until(lambda: not tab.loading and browser.js(tab, "out") == "refused", 8, "the page to be locked in again")


def test_links_to_other_programs_ask_first(browser, monkeypatch):
    from bebrow.ui import window as window_module

    opened = []
    monkeypatch.setattr(window_module.QDesktopServices, "openUrl", lambda url: opened.append(url.toString()))
    page(
        "/mail",
        "<title>mail</title><a id=a href='mailto:ann@x.test' style='display:block;width:300px;height:80px'>write</a>",
    )
    browser.start()
    tab = browser.open("http://a.test/mail")
    w = browser.window
    browser.click(tab, "a")
    wait_until(lambda: w.infobar.isVisible(), 5, "the question")
    assert "mail program" in w.infobar.text.text() and not opened
    next(b for b in w.infobar._buttons if b.text() == "Cancel").click()
    assert not opened
    browser.click(tab, "a")
    wait_until(lambda: w.infobar.isVisible(), 5, "the question")
    next(b for b in w.infobar._buttons if b.text() == "Open").click()
    assert opened == ["mailto:ann@x.test"]


def test_copy_buttons_work_but_reading_the_clipboard_asks(browser):
    from PySide6.QtGui import QGuiApplication

    page("/copy", "<title>copy</title><button id=b style='width:300px;height:80px'>x</button>"
         "<button id=c style='width:300px;height:80px;display:block'>y</button><script>said='';"
         "b.onclick=()=>navigator.clipboard.writeText('from the page').then(()=>said='wrote',e=>said=e.name);"
         "c.onclick=()=>navigator.clipboard.readText().then(t=>said='read '+t,e=>said=e.name)</script>")  # fmt: skip
    browser.start()
    tab = browser.open(f"http://127.0.0.1:{SITE.port}/copy")
    browser.activate()
    browser.click(tab, "b")
    wait_until(lambda: browser.js(tab, "said"), 5)
    assert browser.js(tab, "said") == "wrote" and not browser.window.infobar.isVisible()
    assert QGuiApplication.clipboard().text() == "from the page"
    browser.js(tab, "said='';1")
    browser.click(tab, "c")
    wait_until(lambda: browser.window.infobar.isVisible(), 5, "the question")
    assert browser.js(tab, "said") == ""


def test_find_in_page(browser):
    page("/find", "<title>f</title>apple pear apple plum apple")
    browser.start()
    browser.open("http://a.test/find")
    w = browser.window
    w.findbar_open()
    w.findbar.field.setText("apple")
    wait_until(lambda: "of 3" in w.findbar.count.text(), 5)
    w.findbar.field.setText("melon")
    wait_until(lambda: w.findbar.count.text() == "No match", 5)


def test_back_forward_reload_and_bookmark(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    first = tab.title
    tab.load(QUrl("http://docs09.test/"))
    wait_until(lambda: tab.title != first and not tab.loading)
    w = browser.window
    assert w.b_back.isEnabled() and not w.b_forward.isEnabled()
    w.b_back.click()
    wait_until(lambda: tab.title == first, 8)
    assert w.b_forward.isEnabled()
    w.toggle_bookmark()
    assert browser.context.library.is_bookmarked("http://docs03.test/")


def test_zoom_is_remembered_per_site(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    browser.window.zoom(1)
    assert abs(tab.page.zoomFactor() - 1.1) < 0.01
    other = browser.open("http://docs09.test/")
    assert abs(other.page.zoomFactor() - 1.0) < 0.01
    again = browser.open("http://docs03.test/")
    assert abs(again.page.zoomFactor() - 1.1) < 0.01


def test_download(browser, tmp_path):
    page("/file.bin", b"x" * 300_000, "application/octet-stream")
    page("/dl", "<title>d</title><a id=a href='/file.bin' download>get</a>")
    browser.start()
    browser.context.settings["download_dir"] = str(tmp_path)
    tab = browser.open("http://a.test/dl")
    browser.js(tab, "a.click()")
    d = wait_until(lambda: browser.context.downloads.items and browser.context.downloads.items[0], 8)
    wait_until(lambda: d.state == "done", 10)
    assert (tmp_path / "file.bin").stat().st_size == 300_000
    assert tab.downloads == 0


def test_file_opened_in_a_new_tab_leaves_no_empty_tab(browser, tmp_path):
    page("/file.bin", b"x" * 3000, "application/octet-stream")
    page(
        "/dl2",
        "<title>d</title><a id=a href='/file.bin' target=_blank style='display:block;width:300px;height:80px'>get</a>",
    )
    browser.start()
    browser.context.settings["download_dir"] = str(tmp_path)
    tab = browser.open("http://a.test/dl2")
    browser.click(tab, "a")
    wait_until(lambda: browser.context.downloads.items and browser.context.downloads.items[0].state == "done", 10)
    spin(300)
    assert browser.window.tabs == [tab] and browser.window.current is tab
    # The same with the address typed into the only tab.
    browser.window.close_tab(tab)
    only = browser.window.current
    only.load(QUrl("http://a.test/file.bin"))
    wait_until(lambda: len(browser.context.downloads.items) == 2, 10)
    wait_until(lambda: browser.window.current.blank, 5, "the new tab page")
    assert len(browser.window.tabs) == 1


def test_closed_tab_can_be_reopened(browser):
    browser.start()
    browser.open("http://docs03.test/")
    t = browser.open("http://docs09.test/")
    w = browser.window
    w.close_tab(t)
    assert [x.host for x in w.tabs] == ["docs03.test"]
    w.reopen()
    assert [x.host for x in w.tabs] == ["docs03.test", "docs09.test"]

    # Any of the last ones, from a list, and it comes back where it was.
    from PySide6.QtWidgets import QMenu

    browser.open("http://docs15.test/")
    first = w.tabs[0].title
    w.close_tab(w.tabs[0])
    w.close_tab(w.tabs[-1])
    menu = QMenu()
    w.fill_closed(menu)
    assert len(menu.actions()) == 2 and menu.actions()[1].text() == first
    menu.actions()[1].trigger()
    assert [x.host for x in w.tabs] == ["docs03.test", "docs09.test"] and len(w.closed) == 1


def test_closing_a_tab_with_unsent_text_asks_first(browser):
    page("/letter", "<title>letter</title><textarea id=t></textarea>")
    browser.start()
    other = browser.open("http://docs03.test/")
    tab = browser.open("http://a.test/letter")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "dear")
    wait_until(lambda: browser.js(tab, "t.value") == "dear")
    w = browser.window
    w.show_tab(other)
    w.ask_close(tab)
    wait_until(lambda: w.infobar.isVisible(), 5, "the question")
    assert tab in w.tabs and w.current is tab, "the tab it is about comes to the front"
    w._escape()
    assert not w.infobar.isVisible() and tab in w.tabs
    w.ask_close(tab)
    wait_until(lambda: w.infobar.isVisible(), 5, "the question")
    w.ask_close(tab)  # asking to close it a second time is an answer
    assert tab not in w.tabs
    assert not w.infobar.isVisible()


def test_closing_other_tabs_spares_unsent_text(browser):
    page("/letter", "<title>letter</title><textarea id=t></textarea>")
    browser.start()
    tab = browser.open("http://a.test/letter")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "dear")
    wait_until(lambda: browser.js(tab, "t.value") == "dear")
    keep, gone = browser.open("http://docs03.test/"), browser.open("http://docs09.test/")
    w = browser.window
    w.show_tab(keep)
    w.close_others(keep)
    wait_until(lambda: gone not in w.tabs, 5, "the other tab to close")
    spin(200)
    assert w.tabs == [tab, keep]


def test_closing_the_window_with_unsent_text_asks_first(browser, monkeypatch):
    from PySide6.QtWidgets import QMessageBox

    page("/letter", "<title>letter</title><textarea id=t></textarea>")
    browser.start()
    tab = browser.open("http://a.test/letter")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "dear")
    wait_until(lambda: browser.js(tab, "t.value") == "dear")
    asked = []

    def keep_open(box):
        asked.append(box.text())
        next(b for b in box.buttons() if b.text() == "Keep open").click()

    monkeypatch.setattr(QMessageBox, "exec", keep_open)
    browser.window.close()
    wait_until(lambda: asked, 5, "the question")
    spin(200)
    assert browser.window.isVisible() and tab.page
    browser.js(tab, "t.value='';1")
    quits = []
    monkeypatch.setattr(browser.app, "quit", lambda: quits.append(1))
    browser.window.close()
    wait_until(lambda: quits, 5, "the window to close")
    assert len(asked) == 1


def test_figures_appear_right_after_the_start(browser):
    browser.start()
    wait_until(lambda: browser.manager.snapshot.total, 1.5, "the first figures")


def test_server_that_asks_for_a_name_and_password(browser, monkeypatch):
    import base64

    from bebrow.ui import dialogs

    right = "Basic " + base64.b64encode(b"ann:tea time").decode()
    seen = []

    class Handler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            seen.append(self.headers.get("Authorization"))
            ok = seen[-1] == right
            body = b"<title>kitchen</title>welcome" if ok else b"no"
            self.send_response(200 if ok else 401)
            if not ok:
                self.send_header("WWW-Authenticate", 'Basic realm="Kitchen"')
            self.send_header("Content-Type", "text/html")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def log_message(self, *args):
            pass

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    asked = []

    def answer(dialog):
        asked.append(dialog)
        dialog.name.setText("ann")
        dialog.password.setText("tea time")
        assert "tea" not in dialog.password.displayText(), "a password is hidden while it is typed"
        return len(asked) > 1  # cancel the first time

    monkeypatch.setattr(dialogs.SignInDialog, "exec", answer)
    browser.start()
    address = f"http://127.0.0.1:{server.server_port}/"
    tab = browser.open(address, wait=False)
    wait_until(lambda: asked, 8, "the question")
    spin(500)
    assert right not in seen, "nothing may be sent after Cancel"
    assert len(asked) == 1, "Cancel must not lead straight to the next question"
    tab.load(QUrl(address))
    wait_until(lambda: tab.title == "kitchen", 8, "the page behind the log-in")
    server.shutdown()
    kept = b"".join(
        f.read_bytes() for f in browser.folder.rglob("*") if f.is_file() and f.suffix in (".json", ".sqlite")
    )
    assert b"tea time" not in kept


def test_tab_moves_to_a_window_of_its_own_without_reloading(browser):
    browser.start()
    first = browser.open("http://docs03.test/")
    tab = browser.open("http://docs09.test/")
    browser.js(tab, "window.mark=7;1")
    old = browser.window
    old.move_out(tab)
    new = browser.context.windows[1]
    spin(300)
    assert old.tabs == [first] and new.tabs == [tab]
    assert new.current is tab and tab.visible and tab.view.window() is new
    assert browser.js(tab, "window.mark") == 7
    assert old.current is first


def test_failed_page_does_not_keep_the_old_name(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    old = tab.title
    tab.load(QUrl("http://127.0.0.1:9/"))
    wait_until(lambda: tab.problem, 8, "the notice")
    assert old not in tab.label and "127.0.0.1" in tab.label


@pytest.mark.parametrize("count", (1, 6, 14, 40))
def test_tab_strip_fits_any_number_of_tabs(browser, count):
    browser.start()
    w = browser.window
    for n in range(count - 1):
        w.new_tab(QUrl(f"http://docs{n:02d}.test/"), background=True)
    strip = w.strip
    w.show_tab(w.tabs[count // 2])
    rects = strip._rects()
    assert len(rects) == count
    seen = [r for r in rects if not r.isEmpty()]
    assert all(a.right() < b.left() for a, b in zip(seen, seen[1:], strict=False)), "tabs must not overlap"
    front = rects[count // 2]
    assert not front.isEmpty() and front.right() <= strip.width(), "the tab in front must be in view"
    assert min(r.width() for r in seen) >= 34, "and wide enough for an icon"
    every = strip.all_rect(rects)
    assert every.isEmpty() == (len(seen) == count) and every.right() <= strip.width()
    strip.grab()  # paints every variant
    if not every.isEmpty():
        asked = []
        strip.all_asked.connect(lambda: asked.append(1))
        QTest.mouseClick(strip, Qt.MouseButton.LeftButton, pos=every.center())
        assert asked, "the button at the end lists all tabs"


@pytest.mark.parametrize("layout", ("top", "side"))
def test_edges_belong_to_the_tabs(browser, layout):
    """The mouse thrown against the edge of the screen must find the tab, not the few pixels beside it."""
    browser.context.settings["tab_layout"] = layout
    browser.start("http://docs03.test/")
    w = browser.window
    tabs = [w.current, *(w.new_tab(QUrl(f"http://docs0{n}.test/"), background=True) for n in (5, 7))]
    strip, left, side = w.strip, Qt.MouseButton.LeftButton, layout == "side"

    def at_edge(rect, along=None):
        return QPoint(0, rect.center().y()) if side else QPoint(rect.center().x() if along is None else along, 0)

    for t in (tabs[2], tabs[0], tabs[1]):
        QTest.mouseClick(strip, left, pos=at_edge(strip.rect_of(t)))
        assert w.current is t
    QTest.mouseClick(strip, left, pos=QPoint(0, 18) if side else QPoint(1, 0))
    assert w.current is tabs[0], "the corner is the first tab"
    if not side:  # above the close mark is the tab, so aiming at the edge closes nothing
        w.show_tab(tabs[1])
        QTest.mouseClick(strip, left, pos=at_edge(None, strip._close_rect(strip.rect_of(tabs[1])).center().x()))
        assert len(w.tabs) == 3
    QTest.mouseClick(strip, Qt.MouseButton.MiddleButton, pos=at_edge(strip.rect_of(tabs[2])))
    wait_until(lambda: len(w.tabs) == 2, 5, "the tab to close")
    QTest.mouseClick(strip, left, pos=at_edge(strip._new_rect(strip._rects())))
    assert len(w.tabs) == 3 and w.current.blank


def test_live_tabs_are_chosen_in_the_panel_and_the_settings(browser):
    from bebrow.settings import FITS_HERE
    from bebrow.ui.dialogs import SettingsDialog
    from bebrow.ui.parts import LiveTabs

    s = browser.context.settings
    s["live_tabs"] = "auto"
    browser.start("http://docs03.test/")
    assert browser.context.manager.config().live_limit == FITS_HERE
    dialog = SettingsDialog(browser.window)
    chooser = dialog.findChild(LiveTabs)
    dialog.show()
    assert chooser.mode.currentText() == f"Fits this computer: {FITS_HERE}" and chooser.number.isHidden()
    chooser.mode.setCurrentIndex(chooser.mode.findData("all"))
    assert s["live_tabs"] == "all" and browser.context.manager.config().live_limit > 10**6
    chooser.mode.setCurrentIndex(chooser.mode.findData("number"))
    chooser.number.setValue(7)
    assert not chooser.number.isHidden() and browser.context.manager.config().live_limit == 7
    dialog.close()
    browser.window.toggle_panel("costs")
    in_panel = browser.window.panel.findChild(LiveTabs)
    assert (in_panel.mode.currentData(), in_panel.number.value()) == ("number", 7)
    s["live_tabs"] = "all"
    assert in_panel.mode.currentData() == "all" and in_panel.number.isHidden()


@pytest.fixture
def dialogs(monkeypatch):
    """Page messages, answered by the test instead of a person."""
    from bebrow.ui.dialogs import PageDialog

    class Seen(list):
        answer = staticmethod(lambda _d: True)

    seen = Seen()

    def run(dialog):
        seen.append((dialog.windowTitle(), not dialog.silence.isHidden()))
        return seen.answer(dialog)

    monkeypatch.setattr(PageDialog, "exec", run)
    return seen


def test_page_messages_name_the_site_and_can_be_silenced(browser, dialogs):
    browser.start()
    tab = browser.open("http://docs03.test/")
    dialogs.answer = lambda d: d.answer.setText("Ann") or True
    said = browser.js(tab, "alert('one'); confirm('two') + '|' + prompt('name?', 'you')")
    assert said == "true|Ann"
    title = "Message from docs03.test"
    assert dialogs == [(title, False), (title, True), (title, True)], "silence is offered from the second one on"
    dialogs.answer = lambda d: d.silence.setChecked(True) or True
    browser.js(tab, "alert('four');1")
    assert browser.js(tab, "for(let i=0;i<50;i++)alert(i);String(confirm('more?'))") == "false"
    assert len(dialogs) == 4, "silent from then on"


def test_background_tabs_cannot_interrupt(browser, dialogs):
    browser.start()
    tab = browser.open("http://docs03.test/")
    front = browser.open("http://docs09.test/")
    assert browser.js(tab, "alert('look at me');String(confirm('sure?'))") == "false"
    assert not dialogs and browser.window.current is front


def test_page_may_object_to_being_closed(browser, dialogs):
    page("/editor", "<title>editor</title><button id=b style='width:300px;height:200px'>x</button>"
         "<script>addEventListener('beforeunload',e=>{e.preventDefault();e.returnValue='x'})</script>")  # fmt: skip
    browser.start()
    browser.open("http://docs03.test/")
    tab = browser.open("http://a.test/editor")
    browser.click(tab, "b")
    wait_until(lambda: browser.js(tab, "navigator.userActivation.hasBeenActive"), 5)
    w = browser.window
    dialogs.answer = lambda _d: False
    w.ask_close(tab)
    wait_until(lambda: dialogs, 5, "the objection")
    spin(1700)
    assert tab in w.tabs, "the person chose to stay"
    dialogs.answer = lambda _d: True
    w.ask_close(tab)
    wait_until(lambda: tab not in w.tabs, 5, "the tab to close")


def test_silenced_page_can_still_be_left(browser, dialogs):
    page("/editor", "<title>editor</title><button id=b style='width:300px;height:200px'>x</button>"
         "<script>addEventListener('beforeunload',e=>{e.preventDefault();e.returnValue='x'})</script>")  # fmt: skip
    browser.start()
    tab = browser.open("http://a.test/editor")
    browser.click(tab, "b")
    wait_until(lambda: browser.js(tab, "navigator.userActivation.hasBeenActive"), 5)
    tab.silenced = True
    tab.load(QUrl("http://docs03.test/"))
    wait_until(lambda: tab.host == "docs03.test" and not tab.loading, 8)
    assert not dialogs


def test_page_that_opened_a_log_in_window_waits_for_it(browser):
    page("/login", "<title>shop</title><button id=b style='width:300px;height:200px' "
         "onclick=\"open('http://docs09.test/','x','width=400,height=300')\">log in</button>")  # fmt: skip
    browser.start()
    tab = browser.open("http://a.test/login")
    browser.click(tab, "b")
    w = browser.window
    wait_until(lambda: len(w.tabs) == 2, 8, "the small window")
    assert Why.OPENER in tab.keep_reasons()
    w.close_tab(w.tabs[1])
    assert Why.OPENER not in tab.keep_reasons()


def test_pausing_a_busy_tab_is_said_and_can_be_undone(browser):
    # A worker, because the engine already slows down the timers of hidden pages.
    page("/busy", "<title>busy</title><script>new Worker(URL.createObjectURL(new Blob(['for(;;);'])))</script>")
    browser.start()
    browser.context.settings["quiet_busy_tabs"] = True
    tab = browser.open("http://a.test/busy")
    browser.open("http://docs03.test/")
    browser.manager.measure()
    spin(1200)
    browser.manager.measure()
    assert tab.busy_since, "the meter sees that it is busy"
    tab.busy_since -= 60
    browser.manager.apply_plan()
    wait_until(lambda: tab.level is Level.FROZEN, 6, "the busy tab to be paused")
    toast = browser.window.area.toast
    assert toast.isVisible() and "busy" in toast._text.text()
    toast._press()
    assert tab.level is Level.LIVE and Why.SITE in tab.keep_reasons()


def test_history_and_bookmark_lists_can_be_drawn(browser):
    from bebrow.storage import Entry

    browser.start()
    lib = browser.context.library
    lib.add_visit("https://a.example/", "A page")
    lib.import_bookmarks([Entry("https://b.example/", "Soup", 5.0, folder="Recipes")])
    for kind in ("history", "bookmarks"):
        browser.window.toggle_panel(kind, True)
        listing = browser.window.panel.pages[kind].list
        assert listing.count() == 2, "a heading and an entry"
        assert not listing.grab().isNull()


def pictured(name: str, title: str, colour: str) -> None:
    """A page with a round picture of its own in this colour."""
    circle = f"%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Ccircle cx='8' cy='8' r='8' fill='{colour}'/%3E%3C/svg%3E"
    page(name, f'<title>{title}</title><link rel=icon href="data:image/svg+xml,{circle}"><h1>{title}</h1>')


def drag(mark, x: int) -> None:
    """From the middle of a bookmark to this place on the bar."""
    middle = mark.rect().center()
    QTest.mousePress(mark, Qt.MouseButton.LeftButton, pos=middle)
    for to in (middle + QPoint(12, 1), mark.mapFromParent(QPoint(x, 16))):
        QTest.mouseMove(mark, to)
        spin(20)
    QTest.mouseRelease(mark, Qt.MouseButton.LeftButton, pos=mark.mapFromParent(QPoint(x, 16)))
    spin(50)


def test_everything_in_the_main_menu(browser):
    """The menu can be opened, and each thing in it that changes only BeBrow's look does so."""
    browser.start()
    browser.open("http://docs03.test/")
    w, s = browser.window, browser.context.settings

    def press(*names: str) -> None:
        def look() -> None:
            top = menu = QApplication.activePopupWidget()
            for name in names[:-1]:
                menu = next(a.menu() for a in menu.actions() if a.text() == name)
            action = next(a for a in menu.actions() if a.text() == names[-1])
            top.close()
            action.trigger()

        QTimer.singleShot(100, look)
        w._main_menu()
        spin(50)

    assert w.b_reload.toolTip().startswith("Reload (") and w.b_reload.accessibleName() == "Reload"
    assert ("⌘" in w.b_star.toolTip()) == (sys.platform == "darwin"), "keys as this computer writes them"
    press("Show", "Bookmarks bar")
    assert s["bookmarks_bar"] and w.marks.isVisible()
    press("Show", "What each tab costs")
    assert not s["show_tab_cost"] and not w.strip.show_cost
    press("Show", "Tabs down the side")
    assert s["tab_layout"] == "side"
    press("Show", "Tabs down the side")
    assert s["tab_layout"] == "top"
    press("Lite mode")
    assert s["lite_mode"]
    press("New tab")
    assert len(w.tabs) == 2

    from PySide6.QtWidgets import QMenu

    others = QMenu()
    w._fill_others(others)
    assert others.actions() and not others.isEnabled(), "an empty tab has nothing to open elsewhere"


def test_bookmarks_in_a_bar(browser):
    from bebrow.storage import Entry
    from bebrow.ui.bookmarks import EditBookmark

    pictured("/red", "Red bread", "red")
    browser.start()
    w, lib = browser.window, browser.context.library
    browser.open("http://a.test/red")
    assert not w.marks.isVisible()
    browser.context.settings["bookmarks_bar"] = True
    assert w.marks.isVisible() and w.marks.empty.isVisible()
    w.toggle_bookmark()

    def row() -> list[str]:
        return [m.name for m in w.marks.shown()]

    def of(name: str):
        return next(m for m in w.marks.marks if m.name == name)

    assert row() == ["Red bread"] and not w.marks.empty.isVisible()
    lib.add_bookmark("http://docs03.test/", "Third", "Work")
    lib.add_bookmark("http://docs09.test/", "Ninth", "Work / Deep")
    lib.add_bookmark("http://b.test/", "Fish & chips")
    w.app().marks_changed()
    assert row() == ["Red bread", "Work", "Fish & chips"]
    of("Fish & chips").click()
    wait_until(lambda: w.current.url.host() == "b.test", 8)
    from PySide6.QtWidgets import QMenu

    menu = QMenu()
    w.marks.fill(menu, "Work")
    assert [a.text() for a in menu.actions()] == ["Third", "Deep"]
    menu.actions()[0].trigger()
    wait_until(lambda: w.current.url.host() == "docs03.test", 8)

    # Moving with the mouse: the last one to the front, then into the folder.
    drag(of("Fish & chips"), 8)
    assert row() == ["Fish & chips", "Red bread", "Work"]
    drag(of("Fish & chips"), of("Work").geometry().center().x())
    assert row() == ["Red bread", "Work"] and lib.bookmark("http://b.test/").folder == "Work"
    w.area.toast._press()
    assert row() == ["Fish & chips", "Red bread", "Work"]
    assert w.current.url.host() == "docs03.test", "dragging opens nothing"

    # With the keyboard: move, remove, undo.
    both = Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier
    QTest.keyClick(of("Fish & chips"), Qt.Key.Key_Right, both)
    assert row() == ["Red bread", "Fish & chips", "Work"]
    QTest.keyClick(of("Fish & chips"), Qt.Key.Key_Delete)
    assert row() == ["Red bread", "Work"]
    w.area.toast._press()
    assert row() == ["Red bread", "Fish & chips", "Work"]

    d = EditBookmark(w, "http://b.test/")
    d.name.setText("Butter")
    d.folder.setCurrentText("Work / Deep")
    d.save()
    assert row() == ["Red bread", "Work"]
    e = lib.bookmark("http://b.test/")
    assert (e.title, e.folder) == ("Butter", "Work / Deep")

    lib.import_bookmarks([Entry(f"http://c.test/{i}", f"Number {i}", 5.0) for i in range(120)])
    w.app().marks_changed()
    spin(50)
    assert w.marks.more.isVisible() and "Number 119" not in row()
    assert not w.marks.grab().isNull()
    browser.context.settings["bookmarks_bar"] = False
    assert not w.marks.isVisible()


def test_pictures_of_sites_are_there_after_a_restart(browser):
    pictured("/red", "Red bread", "red")
    browser.start()
    browser.context.settings["startup"] = "restore"
    tab = browser.open("http://a.test/red")
    wait_until(lambda: browser.context.library.icon("a.test"), 10, "the picture")
    browser.open("http://docs03.test/")
    assert not tab.icon.isNull()
    browser.stop()
    again = Browser(browser.folder)
    try:
        again.start()
        wait_until(lambda: len(again.window.tabs) >= 2, 10)
        back = next(t for t in again.window.tabs if t.url.host() == "a.test")
        assert not back.awake and not back.icon.isNull(), "a sleeping tab has its picture"
        hidden = again.app.new_window(private=True, urls=[QUrl("http://b.test/")])
        spin(1500)
        assert again.context.library.icon("b.test") == "", "a private window leaves no picture"
        hidden.close()
        again.context.library.clear_history()
        again.context.icons.forget()
        assert back.icon.isNull(), "it goes with the history"
    finally:
        again.stop()


def test_unreachable_site_gives_a_clear_notice(browser):
    browser.start()
    tab = browser.open("http://127.0.0.1:1/", wait=False)
    wait_until(lambda: tab.problem, 10)
    assert tab.problem.kind == "load" and browser.window.notice.isVisible()


def test_crashed_page_does_not_take_the_browser_down(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    other = browser.open("http://docs09.test/")
    browser.window.show_tab(tab)
    os.kill(tab.pid(), getattr(signal, "SIGKILL", signal.SIGTERM))
    wait_until(lambda: tab.problem, 8)
    assert tab.problem.kind == "crash"
    browser.window.notice.again.click()
    wait_until(lambda: not tab.problem and tab.page and not tab.loading and tab.pid(), 10, "the tab to come back")
    assert not other.problem


@pytest.mark.parametrize("seed", [28, 5])
def test_hundreds_of_random_steps_do_no_harm(browser, seed):
    """Somebody who presses everything in any order. The steps are the same in every run, so a fault can be found again."""
    dice = random.Random(seed)
    browser.context.settings["live_tab_limit"] = 4
    browser.start("http://docs03.test/")
    c = browser.context
    keys = "Ctrl+T Ctrl+W Ctrl+Shift+T Ctrl+Tab Ctrl+Shift+Tab Ctrl+1 Ctrl+9 Ctrl+L Esc Tab Shift+Tab F6 F5 Ctrl+F A B Ctrl+A Down Up Alt+Left "
    keys += "Alt+Right Ctrl+D Ctrl+J Ctrl+Shift+A Shift+Esc F9 F11 Ctrl+M Ctrl+0 Ctrl+B Ctrl+H Ctrl+, Ctrl+Shift+S PgDown Home Space Left "
    keys += "Ctrl+Shift+B Ctrl+Shift+B Ctrl+Shift+D Return Delete"
    keys = keys.split()
    # A menu waits for an answer and stops everything else meanwhile. Nobody chooses here, so it closes.
    shut = QTimer(interval=150)
    shut.timeout.connect(lambda: (m := QApplication.activePopupWidget()) and m.close())
    shut.start()
    end = time.monotonic() + 25
    for _ in range(300):
        if time.monotonic() > end:
            break
        assert c.windows
        w = dice.choice(c.windows)
        some = dice.choice(w.tabs) if w.tabs else None
        do = dice.randrange(20)
        if do < 2 and len(w.tabs) < 15:
            kind = dice.choice(["docs", "news", "shop", "dash", "app"])
            w.new_tab(QUrl(f"http://{kind}{dice.randrange(30):02}.test/"), background=dice.random() < 0.5)
        elif do == 2 and some:
            w.show_tab(some)
        elif do == 3 and some:
            browser.manager.sleep_now(some)
        elif do == 4 and some and len(w.tabs) > 1:
            w.close_tab(some)
        elif do == 5:
            c.settings["tab_layout"] = dice.choice(["side", "top"])
        elif do == 6:
            c.settings["theme"] = dice.choice(["dark", "light"])
        elif do == 7:
            w.resize(420 + dice.randrange(700), 320 + dice.randrange(460))
        elif do == 8:
            if len(c.windows) < 3:
                browser.app.new_window(dice.random() < 0.3)
            else:
                c.windows[1].close()
        elif do == 9 and some and len(w.tabs) > 2 and len(c.windows) < 3:
            w.move_out(some)
        else:
            to = QApplication.focusWidget() or w
            k = QKeySequence(dice.choice(keys))[0]
            QTest.keyClick(to, k.key(), k.keyboardModifiers())
        spin(dice.randrange(60))
    spin(500)
    w = c.windows[0]
    tab = w.new_tab(QUrl("http://docs09.test/"))
    wait_until(lambda: tab.title and not tab.loading, 10, "a page that still opens")


def test_many_tabs_can_be_put_in_order(browser):
    browser.start("http://docs03.test/")
    w = browser.window
    for u in ("a.shop.test/x", "docs09.test/", "b.shop.test/y", "docs03.test/#part", "docs09.test/", "docs03.test/"):
        w.new_tab(QUrl("http://" + u), background=True)

    def now() -> str:
        return " ".join(t.url.toString().replace("http://", "").replace(".test/", "") for t in w.tabs)

    w.same_sites_together()
    assert now() == "docs03 docs03#part docs03 a.shopx b.shopy docs09 docs09"
    w.area.toast._button.click()
    assert now() == "docs03 a.shopx docs09 b.shopy docs03#part docs09 docs03"
    w.show_tab(w.tabs[-1])
    w.close_doubles()
    wait_until(lambda: "3 tabs closed" in w.area.toast._text.text(), 5, "word of it")
    assert now() == "a.shopx docs09 b.shopy docs03"
    w.area.toast._button.click()
    assert len(w.tabs) == 7

    lib = browser.context.library
    lib.add_bookmark("http://docs09.test/", "Mine", "Work")
    w.bookmark_all()
    folder = next(f for f in lib.folders() if f.startswith("Tabs of "))
    assert sum(b.folder == folder for b in lib.bookmarks()) == 4, "docs03 twice, once with a part, and the two shops"
    assert lib.bookmark("http://docs09.test/").folder == "Work", "this one stays where it was"
    w.area.toast._button.click()
    assert lib.folders() == ["Work"]
    assert not w.can_translate()  # a name on this network says nothing to Google


def test_translation_is_asked_of_google_by_address_only(browser, monkeypatch):
    browser.start("http://docs03.test/")
    asked = []
    monkeypatch.setattr(browser.window, "can_translate", lambda: True)
    monkeypatch.setattr(browser.window, "new_tab", lambda url, after=None: asked.append(url))
    browser.window.translate()
    assert asked[0].host() == "translate.google.com"
    assert "u=http%3A%2F%2Fdocs03.test%2F" in asked[0].toString(QUrl.ComponentFormattingOption.FullyEncoded)


def test_bookmarks_come_over_from_another_browser(browser, tmp_path):
    from test_other_browsers import chrome

    from bebrow.ui.dialogs import BringOverDialog

    browser.start("http://docs03.test/")
    empty = BringOverDialog(browser.window, lambda: None, tmp_path)
    assert not empty.found
    chrome(
        tmp_path
        / ("Library/Application Support/Google/Chrome" if sys.platform == "darwin" else ".config/google-chrome")
        / "Default"
    )
    d = BringOverDialog(browser.window, lambda: None, tmp_path)
    assert [c.text() for c in d.choices] == ["Google Chrome"]
    d.go.click()
    assert "4 bookmarks" in browser.window.area.toast._text.text()
    assert {b.title for b in browser.context.library.bookmarks()} == {"News", "Bread", "Plum", "Shop"}


def test_reader_view(browser):
    text = "".join(f"<p>{'A sentence with enough words to count as an article. ' * 6}</p>" for _ in range(8))
    wide = f"<canvas width=700></canvas><table><tr>{'<td>a_long_word_in_a_wide_table</td>' * 12}</tr></table>"
    page(
        "/article",
        f"<title>Story</title><nav>menu</nav><article><h1>Story</h1>{text}{wide}</article><aside>junk</aside><script>window.x=1</script>",
    )
    browser.start()
    tab = browser.open("http://a.test/article")
    browser.window.toggle_reader()
    wait_until(lambda: tab.reader, 5)
    assert browser.js(tab, "!!document.querySelector('nav')") is False
    assert "A sentence" in browser.js(tab, "document.body.innerText")
    assert browser.js(tab, "document.documentElement.scrollWidth<=innerWidth&&!document.querySelector('canvas')")
    browser.window.toggle_reader()
    wait_until(lambda: not tab.reader and not tab.loading and browser.js(tab, "!!document.querySelector('nav')"), 8)


def test_popups_need_a_click(browser):
    page("/pop", "<title>pop</title><script>setTimeout(()=>open('http://b.test/x'),200)</script>")
    browser.start()
    browser.open("http://a.test/pop")
    spin(900)
    assert len(browser.window.tabs) == 1


def test_tab_search_finds_sleeping_tabs(browser):
    browser.start()
    a = browser.open("http://docs03.test/")
    browser.open("http://docs09.test/")
    sleep(browser, a)
    w = browser.window
    w.search.open()
    w.search.field.setText(a.title)
    assert w.search.list.count() == 1
    QTest.keyClick(w.search.field, Qt.Key.Key_Return)
    wait_until(lambda: w.current is a and a.awake, 5)


def test_dark_and_light_and_side_tabs_keep_pages(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    pid = tab.pid()
    s = browser.context.settings
    for name, value in (("theme", "dark"), ("tab_layout", "side"), ("theme", "light"), ("tab_layout", "top")):
        s[name] = value
        spin(200)
        assert tab.pid() == pid and tab.view.isVisible()


def test_tabs_by_keyboard_and_for_screen_readers(browser):
    from PySide6.QtGui import QAccessible

    browser.start()
    first = browser.open("http://docs03.test/")
    w = browser.window
    second = browser.open("http://docs09.test/")
    browser.activate()
    w.strip.setFocus()
    wait_until(w.strip.has_keyboard, 5, "the keyboard to reach the tabs")
    bar = w.strip.spoken_bar
    told = QAccessible.queryAccessibleInterface(bar)
    assert told.role() == QAccessible.Role.PageTabList
    # One child for each tab, one for the button for a new tab. Qt adds its own scroll buttons after them.
    names = [told.child(i).text(QAccessible.Text.Name) for i in range(3)]
    assert names[0].startswith(first.label) and names[1].startswith(second.label) and names[2] == "New tab"
    assert "showing" in names[1] and "showing" not in names[0]
    QTest.keyClick(bar, Qt.Key.Key_Left)
    assert bar.currentIndex() == 0 and w.current is second, "moving along does not open a tab"
    QTest.keyClick(bar, Qt.Key.Key_Return)
    wait_until(lambda: w.current is first, 5, "Enter to show the tab")
    w.strip.setFocus()
    QTest.keyClick(bar, Qt.Key.Key_Right, Qt.KeyboardModifier.ControlModifier | Qt.KeyboardModifier.ShiftModifier)
    assert w.tabs == [second, first], "Ctrl+Shift+Right moves the tab"
    QTest.keyClick(bar, Qt.Key.Key_Delete)
    wait_until(lambda: w.tabs == [second], 5, "Delete to close the tab")


def test_misspelled_word_gets_suggestions(browser):

    from bebrow import spelling

    assert spelling.found, "American English comes with BeBrow"
    page(
        "/spell",
        "<title>s</title><textarea id=t lang=en-US spellcheck=true style='width:300px;height:100px'></textarea>",
    )
    browser.start()
    tab = browser.open("http://a.test/spell")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "recieve ")
    said: list[str] = []

    def read() -> None:  # the menu runs a loop of its own
        if menu := QApplication.activePopupWidget():
            said[:] = [a.text() for a in menu.actions()]
            menu.close()

    def look() -> bool:
        QTimer.singleShot(400, read)
        QTest.mouseClick(tab.view.focusProxy(), Qt.MouseButton.RightButton, pos=QPoint(30, 20))
        spin(500)
        return "receive" in said

    wait_until(look, 12, "the right spelling in the menu")


def test_link_from_the_mac_opens_in_a_tab(browser):
    from PySide6.QtGui import QFileOpenEvent

    from bebrow.app import _Links

    browser.start()
    links = _Links(browser.app)
    page("/linked", "<title>linked</title>")
    assert links.take(QFileOpenEvent(QUrl("http://a.test/linked")))
    wait_until(lambda: browser.window.current.title == "linked", 10, "the page")
    assert links.take(QFileOpenEvent(QUrl("bebrow://settings"))) and len(browser.window.tabs) <= 2
    assert not links.take(QEvent(QEvent.Type.User))


def test_addresses_of_the_command_line_open_only_once_on_a_mac(browser):
    """AppKit sends them again as files: "http://a.test/one" comes as <folder>/http:/a.test/one."""
    from PySide6.QtGui import QFileOpenEvent

    from bebrow.app import _Links

    urls = ["http://docs03.test/", "http://docs09.test/"]
    browser.start(*urls)
    links = _Links(browser.app, urls)
    assert links.take(QFileOpenEvent(os.path.abspath(urls[0]))) and links.take(QFileOpenEvent(urls[1]))
    assert [t.url.toString() for t in browser.window.tabs] == urls
    assert links.take(QFileOpenEvent(QUrl(urls[1]))) and len(browser.window.tabs) == 3, "a real link does open"


def test_a_late_question_does_not_empty_the_session(browser):
    """A Mac asks the program to save after its windows are gone."""
    browser.start("http://docs03.test/")
    c, folder = browser.context, browser.folder
    browser.stop()
    c.save_session()
    assert session_urls(folder) == ["http://docs03.test/"]


def test_log_out_on_a_mac_waits_only_for_unsent_text(browser, monkeypatch):

    from bebrow.app import _Links

    monkeypatch.setattr("sys.platform", "darwin")
    page("/text", "<title>text</title><textarea id=t></textarea>")
    browser.start()
    links = _Links(browser.app)
    tab = browser.open("http://a.test/text")
    browser.focus(tab, "t")
    QTest.keyClicks(tab.view.focusProxy(), "draft")
    spin(300)
    links.take(QEvent(QEvent.Type.Quit))
    assert not browser.window._may_close, "text that was not sent still gets its question"
    browser.js(tab, "t.value='';1")
    links.take(QEvent(QEvent.Type.Quit))
    assert browser.window._may_close


def test_a_full_disk_is_said_and_stops_nothing(browser, monkeypatch):
    import errno

    from bebrow import paths, session, settings

    b = browser.start()
    b.open("http://docs03.test/")
    real = paths.write_json

    def full(path, value):
        raise OSError(errno.ENOSPC, "No space left on device")

    monkeypatch.setattr(session, "write_json", full)
    monkeypatch.setattr(settings, "write_json", full)
    monkeypatch.setattr(type(b.folder), "write_bytes", lambda self, data: full(self, data))
    b.open("http://docs09.test/")
    bar = b.window.infobar
    wait_until(bar.isVisible, 8, "the message")
    assert "cannot save" in bar.text.text()
    b.context.settings["freeze_minutes"] = 7
    spin(600)
    assert not b.context.save_again() and bar.isVisible()

    monkeypatch.undo()
    assert real is session.write_json and b.context.save_again()
    assert not bar.isVisible() and len(session_urls(b.folder)) == 2
    assert settings.read_json(b.folder / "settings.json")["freeze_minutes"] == 7

    monkeypatch.setattr(session, "write_json", full)
    monkeypatch.setattr(settings, "write_json", full)
    b.window.new_tab()
    b.window.close()  # closes all the same
    wait_until(lambda: not b.context.windows, 8, "the end")
