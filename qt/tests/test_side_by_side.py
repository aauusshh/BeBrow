"""Tab groups, two pages side by side, windows for one site, and other things that need a real window."""

from __future__ import annotations

from conftest import SITE, Browser, spin, wait_until
from PySide6.QtCore import QEvent, QPoint, Qt, QUrl
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication, QLabel

from bebrow.grouping import TabGroup


def page(name: str, body: str) -> str:
    SITE.pages[name] = ("text/html; charset=utf-8", body.encode())
    return f"http://a.test{name}"


def some(browser, n: int = 4) -> list:
    browser.start()
    for i in range(n):
        browser.open(page(f"/g{i}", f"<title>g{i}</title><p>page {i}"), background=i > 0)
    return browser.window.tabs


def titles(w) -> list[str]:
    return [t.title for t in w.tabs]


# -- groups ------------------------------------------------------------------------------------------------------------


def test_group_brings_its_tabs_together_and_closes_up(browser):
    tabs = some(browser)
    w = browser.window
    g = w.new_group([tabs[0], tabs[2]], "Work")
    assert titles(w) == ["g0", "g2", "g1", "g3"]
    w.toggle_group(g)
    assert g.closed and w.current.title == "g1", "the tab in front has to be one that can be seen"
    assert [t.title for t in w.seen_tabs()] == ["g1", "g3"]
    w._step(1)
    w._step(1)
    assert w.current.title == "g1", "stepping passes over a closed group"
    asleep = w.tabs[1]
    wait_until(lambda: not asleep.awake, 8, "the closed group to sleep")
    w.show_tab(asleep)
    assert not g.closed and w.current is asleep
    w.dissolve(g)
    assert not w.groups()


def test_group_with_every_tab_closes_up_to_a_new_tab(browser):
    tabs = some(browser, 2)
    w = browser.window
    g = w.new_group(tabs[:])
    w.toggle_group(g)
    assert g.closed and w.current.blank and w.current.group is None and len(w.tabs) == 3


def test_group_moves_as_a_whole_and_past_another(browser):
    tabs = some(browser)
    w = browser.window
    a, b = w.new_group(tabs[:2], "a"), None
    b = w.new_group([w.tabs[2], w.tabs[3]], "b")
    w.move_group(a, 1)
    assert titles(w) == ["g2", "g3", "g0", "g1"]
    w.move_group(a, 1)  # there is nothing to the right
    assert titles(w) == ["g2", "g3", "g0", "g1"]
    w.move_group(b, 1)
    assert titles(w) == ["g0", "g1", "g2", "g3"]
    w._move_tab(w.tabs[0], 3)  # one tab, dragged out of its group into the middle of the other
    assert titles(w) == ["g1", "g2", "g3", "g0"] or w.tabs[2].group is b


def test_link_from_a_group_opens_in_it_and_pinning_leaves_it(browser):
    tabs = some(browser, 2)
    w = browser.window
    g = w.new_group([tabs[0]])
    new = w.new_tab(QUrl(page("/g9", "<title>g9</title>")), background=True, after=tabs[0])
    assert new.group is g and w.tabs.index(new) == 1
    assert w.new_tab(background=True).group is None
    w._pin(new)
    assert new.group is None and w.tabs[0] is new


def test_groups_of_the_same_sites_and_undo(browser):
    browser.start()
    w = browser.window
    for name, host in (("/s1", "a.test"), ("/s2", "b.test"), ("/s3", "a.test")):
        page(name, f"<title>{name[1:]}</title>")
        browser.open(f"http://{host}{name}", background=True)
    before = titles(w)
    w.group_sites()
    assert [g.name for g in w.groups()] == ["a.test"] and len(w.tabs_of(w.groups()[0])) == 2
    w.area.toast._press()
    assert not w.groups() and titles(w) == before


def test_strip_speaks_draws_and_opens_a_group(browser):
    tabs = some(browser)
    w = browser.window
    w.resize(1100, 700)
    g = w.new_group(tabs[:2], "Work")
    spin(400)
    strip = w.strip
    where = head(strip, g).center()
    assert strip.group_at(where) is g
    assert "Work" in strip.spoken_group(g) and "2 tabs" in strip.spoken_group(g)
    QTest.mouseClick(strip, Qt.MouseButton.LeftButton, pos=QPoint(where))
    spin(400)
    assert g.closed and w.current.title == "g2"
    strip.grab()
    w.context.settings["tab_layout"] = "side"
    spin(300)
    strip = w.strip  # it was made anew
    strip.grab()
    QTest.mouseClick(strip, Qt.MouseButton.LeftButton, pos=head(strip, g).center())
    assert not g.closed


def head(strip, g):
    heads = strip._heads()
    return next(r for x, r in (heads.items() if isinstance(heads, dict) else heads) if x is g)


# -- side by side ------------------------------------------------------------------------------------------------------


def test_two_pages_side_by_side(browser):
    tabs = some(browser)
    w = browser.window
    w.resize(1200, 700)
    a, c = tabs[0], tabs[2]
    w.show_beside(c)
    spin(300)
    assert w.beside is c and w.tabs[1] is c and a.visible and c.visible and w.area.currentWidget() is w.pair
    assert a.view.isVisible() and c.view.isVisible() and abs(a.view.width() - c.view.width()) < 12
    assert a.view.mapTo(w, QPoint()).x() < c.view.mapTo(w, QPoint()).x()
    w.other_half()
    assert w.current is c and w.beside is a and a.view.mapTo(w, QPoint()).x() < c.view.mapTo(w, QPoint()).x()
    w.swap_sides()
    assert c.view.mapTo(w, QPoint()).x() < a.view.mapTo(w, QPoint()).x() and w.tabs[0] is c
    other = w.tabs[2]
    w.show_tab(other)
    assert not a.visible and not c.visible and w.area.currentWidget() is other.view
    w.show_tab(a)
    spin(100)
    assert w.beside is c and c.view.isVisible()
    w.end_split()
    assert w.beside is None and a.visible and not c.visible and w.area.currentWidget() is a.view
    assert not a.partner and not c.partner


def test_a_click_into_the_other_page_brings_the_toolbar_to_it(browser):
    tabs = some(browser)
    w = browser.window
    w.resize(1200, 700)
    a, b = tabs[0], tabs[1]
    w.show_beside(b)
    spin(500)
    browser.activate()
    QTest.mouseClick(b.view.focusProxy(), Qt.MouseButton.LeftButton, pos=QPoint(60, 60))
    wait_until(lambda: w.current is b, 5, "the other page to be in front")
    assert w.beside is a and "g1" in w.address.text()


def test_closing_or_moving_one_of_two_pages(browser):
    tabs = some(browser)
    w = browser.window
    a, b, c = tabs[0], tabs[1], tabs[2]
    w.show_beside(b)
    w.close_tab(a)
    assert w.current is b and w.beside is None and w.area.currentWidget() is b.view
    w.show_beside(c)
    w.close_tab(c)
    assert w.current is b and w.beside is None and b.view.isVisible()
    w.show_beside(w.tabs[1])
    away = w.beside
    w.move_out(away)
    spin(200)
    assert w.beside is None and away in browser.context.windows[1].tabs and away.partner is None


def test_a_page_that_fails_and_one_that_loads_new_beside_each_other(browser):
    some(browser, 1)
    w = browser.window
    bad = w.new_tab(QUrl("http://127.0.0.1:9/"), background=True)
    w.show_beside(bad)
    wait_until(lambda: bad.problem, 10, "the page to fail")
    spin(100)
    assert isinstance(w.pair.halves[1].held, QLabel)
    w.other_half()
    assert w.current is bad and w.pair.halves[1].held is w.notice and w.notice.isVisible()
    w.other_half()
    bad.load(QUrl("http://a.test/g0"))
    wait_until(lambda: bad.view and w.pair.halves[1].held is bad.view, 10, "the page in its half")
    w.end_split()
    assert w.area.currentWidget() is w.current.view


def test_full_screen_takes_the_whole_window(browser):
    page(
        "/full",
        "<title>full</title><body><button id=b onclick='document.documentElement.requestFullscreen()'>x</button>",
    )
    some(browser, 1)
    w = browser.window
    w.resize(1200, 700)
    other = browser.open("http://a.test/full")
    w.show_beside(w.tabs[0])
    spin(400)
    browser.activate()
    browser.click(other, "b")
    wait_until(lambda: not w.beside.view.isVisible(), 6, "the other page to make room")
    other.page.runJavaScript("document.exitFullscreen()")
    wait_until(lambda: w.beside.view.isVisible(), 6, "both pages again")


def test_groups_and_pairs_come_back(tmp_path):
    b = Browser(tmp_path)
    b.start()
    tabs = [b.open(page(f"/g{i}", f"<title>g{i}</title>"), background=i > 0) for i in range(4)]
    w = b.window
    g = w.new_group(tabs[2:], "Later")
    w.show_beside(tabs[1])
    tabs[0].share = tabs[1].share = 0.3
    w.toggle_group(g)
    b.stop()
    again = Browser(tmp_path).start()
    try:
        w = again.window
        assert titles(w) == ["g0", "g1", "g2", "g3"]
        assert w.beside is w.tabs[1] and w.current.share == 0.3
        assert w.tabs[2].group is w.tabs[3].group and w.tabs[2].group.closed and w.tabs[2].group.name == "Later"
        assert w.tabs[0].group is None
    finally:
        again.stop()


# -- a site with a window of its own -----------------------------------------------------------------------------------


def test_a_site_in_a_window_of_its_own(browser):
    home = page("/app", "<title>Mail</title><a id=a href='http://b.test/g0' target=_blank>x</a>")
    page("/g0", "<title>g0</title>")
    some(browser, 1)
    w = browser.app.open_app(QUrl(home))
    browser.loaded(w.current)
    assert not w.strip.isVisible() and not w.address.isVisible() and w.site_name.text() == "Mail"
    assert browser.app.open_app(QUrl(home)) is w, "the same site twice is one window"
    link = w.current
    browser.click(link, "a")
    ordinary = browser.context.windows[0]
    wait_until(
        lambda: any(t.title == "g0" and t.host == "b.test" for t in ordinary.tabs), 8, "the link in a window with tabs"
    )
    assert len(w.tabs) == 1
    browser.context.save_session()
    kept = browser.context.session.load()["windows"]
    assert len(kept) == 1 and all("/app" not in t["url"] for t in kept[0]["tabs"])
    w.current.load(QUrl("http://b.test/g0"))
    wait_until(lambda: "b.test" in w.site_name.text(), 8, "the name of the other site")


def test_tabs_from_last_time_stay_when_only_a_site_was_open(tmp_path):
    b = Browser(tmp_path)
    b.start()
    b.open(page("/g0", "<title>g0</title>"))
    b.open(page("/g1", "<title>g1</title>"))
    b.stop()
    alone = Browser(tmp_path)
    alone.app.start([], False, page("/app", "<title>Mail</title>"))
    alone.running = True
    try:
        assert len(alone.context.windows) == 1 and alone.window.site
        alone.context.save_session()
        alone.app.open_from_outside([], False)
        w = alone.context.windows[1]
        assert titles(w) == ["g0", "g1"]
    finally:
        alone.stop()


# -- the rest ----------------------------------------------------------------------------------------------------------


def test_only_with_encryption(browser, monkeypatch):
    monkeypatch.setattr("bebrow.tab.is_local", lambda _host: False)  # the test server counts as a computer at home
    browser.start()
    page("/plain", "<title>plain</title>")
    browser.context.settings["https_only"] = True
    w = browser.window
    t = w.current
    t.load(QUrl("http://a.test/plain"))
    w._show_current()
    wait_until(lambda: t.problem, 15, "the question")
    assert t.problem.kind == "open" and "a.test" in t.problem.text and w.notice.http.isVisible()
    w.notice.http.click()
    browser.loaded(t)
    assert t.title == "plain" and not t.problem
    browser.context.settings["https_only"] = False
    u = browser.open("http://b.test/plain")
    assert u.title == "plain"


def test_hide_something_and_undo(browser):
    page("/ad", "<title>ad</title><div id=keep>text</div><div class=junk style='height:80px;background:#ccc'>buy</div>")
    browser.start()
    w = browser.window
    tab = browser.open("http://a.test/ad")
    w.show()
    browser.activate()
    seen = "getComputedStyle(document.querySelector('.junk')).display"
    w.hide_something()
    spin(400)
    box = browser.js(tab, "(r=>r.x+' '+r.y)(document.querySelector('.junk').getBoundingClientRect())")
    x, y = (int(float(v)) for v in box.split())
    at = QPoint(x + 30, y + 30)
    QTest.mouseMove(tab.view.focusProxy(), at)
    spin(100)
    QTest.mouseClick(tab.view.focusProxy(), Qt.MouseButton.LeftButton, pos=at)
    s = browser.context.settings
    wait_until(lambda: s["own_rules"], 5, "the rule")
    assert s["own_rules"].startswith("a.test##") and "junk" in s["own_rules"]
    wait_until(lambda: browser.js(tab, seen) == "none", 5, "it to go")
    wait_until(lambda: "own" in browser.context.blocker.keys, 10, "the rule to be in use") if hasattr(
        browser.context.blocker, "keys"
    ) else spin(1500)
    tab.reload()
    spin(300)
    browser.loaded(tab)
    wait_until(lambda: browser.js(tab, seen) == "none", 5, "it to stay away")
    w.area.toast._press()
    assert not s["own_rules"]


def test_every_command_can_be_found_and_run(browser):
    some(browser, 2)
    w = browser.window
    names = [a.text() for a in w.commands()]
    assert len(names) == len(set(names)) > 50
    for wanted in (
        "Next tab",
        "Settings: Extensions",
        "New private window",
        "Show another tab beside this one…",
        "Find",
    ):
        assert wanted in names, (wanted, names)
    w.command_search.open()
    w.command_search.field.setText("next ta")
    assert w.command_search.list.count() == 1 and "Next tab" in w.command_search.list.item(0).text()
    w.command_search._pick(w.command_search.list.item(0))
    assert w.current is w.tabs[1]


def test_read_later_and_back(browser):
    some(browser, 1)
    w = browser.window
    w.read_later()
    lib = browser.context.library
    kept = [e for e in lib.bookmarks_in_order() if e.folder == "Read later"]
    assert [e.url for e in kept] == ["http://a.test/g0"]
    menu = w.build_menu()
    later = next(a.menu() for a in menu.actions() if a.text() == "Read later")
    next(a for a in later.actions() if a.text() == "g0").trigger()
    assert not lib.is_bookmarked("http://a.test/g0") and len(w.tabs) == 2
    w.area.toast._press()
    assert lib.is_bookmarked("http://a.test/g0")


def test_a_code_for_the_phone_and_the_clean_address(browser):
    some(browser, 1)
    w = browser.window
    w.show_qr()
    d = QApplication.activeModalWidget() or w.findChildren(QLabel)[-1].window()
    assert any(x.accessibleName().startswith("QR code") and not x.pixmap().isNull() for x in d.findChildren(QLabel))
    d.close()
    w.copy_clean("https://a.example/?utm_source=x")
    assert QApplication.clipboard().text() == "https://a.example/"


def test_messages_stay_as_long_as_somebody_needs(browser):
    browser.start()
    toast, s = browser.window.area.toast, browser.context.settings
    toast.say("x", seconds=1)
    assert toast._timer.interval() == 1000 and toast._close.isHidden()
    s["message_time"] = "long"
    toast.say("x", seconds=1)
    assert toast._timer.interval() == 3000
    s["message_time"] = "stay"
    toast.say("x")
    assert not toast._timer.isActive() and toast._close.isVisible()


def test_finding_a_setting(browser):
    from bebrow.ui.dialogs import SettingsDialog

    browser.start()
    d = SettingsDialog(browser.window)
    d.show()
    d.find.setText("underline")
    assert d.tabs.tabText(d.tabs.currentIndex()) == "Reading and seeing" and "Underline" in d._found.text()
    d.find.setText("encryption")
    first = d._found
    d.find.setFocus()
    QTest.keyClick(d.find, Qt.Key.Key_Return)
    assert d.isVisible() and d.tabs.tabText(d.tabs.currentIndex()) == "Blocking and privacy" and first is not None
    d.find.setText("no such thing")
    assert d._found is None and d.find.property("wrong")
    d.close()


def test_suggestions_come_after_what_is_known_here(browser):
    browser.start()
    s, bar = browser.context.settings, browser.window.address
    browser.activate()
    SITE.pages["/suggest"] = ("application/json", b'["kat",["kathmandu","katana"]]')
    s["search_suggestions"] = True
    asked = []
    here = f"http://127.0.0.1:{SITE.port}/suggest"
    type(s).suggest_url, before = (lambda self, text: asked.append(text) or here), type(s).suggest_url
    try:
        bar.setFocus()
        QTest.keyClicks(bar, "kat")
        wait_until(lambda: asked, 5, "the engine to be asked")
        wait_until(lambda: any(bar.list.item(i).text() == "kathmandu" for i in range(bar.list.count())), 5, "the words")
        assert asked[-1] == "kat" and "k" not in asked and bar.list.currentRow() == 0
    finally:
        type(s).suggest_url = before


_ = (QEvent, TabGroup)
