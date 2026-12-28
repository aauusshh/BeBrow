"""Help with reading, and answers that are kept."""

from __future__ import annotations

from conftest import SITE, spin, wait_until
from PySide6.QtCore import Qt
from PySide6.QtTest import QTest

from bebrow import reading
from bebrow.settings import Settings, may_keep
from bebrow.tab import STEER


def page(name: str, body: str) -> None:
    SITE.pages[name] = ("text/html; charset=utf-8", body.encode())


def test_nothing_unless_asked():
    s = Settings()
    assert reading.css(s) == ""
    s["underline_links"] = True
    assert "underline" in reading.css(s)


def test_answers_are_kept_for_safe_sites_only():
    assert may_keep("https://a.example") and may_keep("http://localhost:80") and may_keep("http://127.0.0.1:5")
    assert not may_keep("http://a.example") and not may_keep("https://") and not may_keep("file://")
    s = Settings()
    s.set_right("http://a.example", "camera", True)
    s.set_right("https://a.example", "camera", False)
    s.set_right("https://a.example", "everything", True)
    assert s.rights() == {"https://a.example": {"camera": False}}
    s.set_right("https://a.example", "camera", None)
    assert s.rights() == {}


def test_wishes_reach_open_and_new_pages(browser):
    page("/read", "<title>read</title><p id=p>Some <a id=a href=/x style='text-decoration:none'>words</a></p>")
    browser.start()
    tab = browser.open("http://a.test/read")
    line = "getComputedStyle(a).textDecorationLine"
    assert browser.js(tab, line) == "none"
    browser.context.settings["underline_links"] = True
    wait_until(lambda: browser.js(tab, line) == "underline", 5, "the line under links")
    other = browser.open("http://b.test/read")
    wait_until(lambda: browser.js(other, line) == "underline", 5, "the same in a new page")
    browser.context.settings["page_zoom"] = 150
    assert abs(other.page.zoomFactor() - 1.5) < 0.01
    browser.window.zoom(1)
    browser.window.zoom(0)
    assert abs(other.page.zoomFactor() - 1.5) < 0.01, "the usual size is the one that was chosen"
    assert "zoom" not in browser.context.settings.sites().get("b.test", {})


def test_dark_pages_and_a_site_without(browser):
    page("/white", "<title>white</title><body style='background:#fff;color:#000'>text")
    browser.start()
    browser.context.settings["dark_pages"] = True
    tab = browser.open("http://a.test/white")
    spin(500)
    shot = tab.view.grab().toImage()
    assert shot.pixelColor(shot.width() // 2, shot.height() // 2).lightness() < 90
    browser.context.settings.set_site("a.test", "dark", False)
    tab.reload()
    browser.loaded(tab)
    spin(500)
    shot = tab.view.grab().toImage()
    assert shot.pixelColor(shot.width() // 2, shot.height() // 2).lightness() > 200


def test_letters_open_a_link(browser):
    page("/links", "<title>links</title><a href='/target'>only link</a>")
    page("/target", "<title>target</title>there")
    browser.start()
    tab = browser.open("http://a.test/links")
    browser.activate()
    browser.window.show_hints()
    spin(500)
    QTest.keyClick(tab.view.focusProxy(), Qt.Key.Key_F)
    wait_until(lambda: tab.title == "target", 6, "the link to be followed")


def test_headings(browser):
    page("/heads", "<title>heads</title><h1>One</h1><div style='height:5000px'></div><h2 id=b>Two</h2>")
    browser.start()
    tab = browser.open("http://a.test/heads")
    got: list = []
    tab.headings(got.append)
    wait_until(lambda: got, 5)
    assert got[0] == [(1, "One"), (2, "Two")]
    tab.go_to_heading(1)
    wait_until(lambda: browser.js(tab, "scrollY") > 1000, 5, "the page to move there")


def test_reading_aloud_ends_well_and_tells_pages_nothing(browser):
    page("/talk", "<title>talk</title><p>Some words to read out.</p>")
    browser.start()
    tab = browser.open("http://a.test/talk")
    browser.window.read_aloud()
    assert tab.aloud
    spin(300)
    browser.window.read_aloud()  # stops, or it has ended already for want of a voice
    wait_until(lambda: not tab.aloud, 12, "the end")
    assert not browser.window.infobar.isVisible()
    assert STEER not in browser.js(tab, "document.documentElement.outerHTML")


def test_kept_answer_is_not_asked_again(browser):
    page(
        "/cam",
        "<title>x</title><script>navigator.mediaDevices.getUserMedia({video:true}).then(()=>document.title='yes',()=>document.title='no')</script>",
    )
    local = f"http://127.0.0.1:{SITE.port}"
    browser.start()
    tab = browser.open(local + "/cam")
    wait_until(browser.window.infobar.isVisible, 8, "the question")
    [b for b in browser.window.infobar._buttons if b.text() == "Always allow"][0].click()
    wait_until(lambda: tab.title == "yes", 8, "the camera")
    tab = browser.open(local + "/cam")
    wait_until(lambda: tab.title == "yes", 8, "the camera without a question")
    browser.context.settings.set_right(local, "camera", False)
    tab = browser.open(local + "/cam")
    wait_until(lambda: tab.title == "no", 8, "the refusal without a question")


def test_minimised_window_stops_drawing(browser):
    browser.start()
    tab = browser.open("http://docs03.test/")
    browser.window.showMinimized()
    wait_until(lambda: not tab.page.isVisible(), 5, "the page to rest")
    browser.window.showNormal()
    wait_until(tab.page.isVisible, 5, "the page to be back")
