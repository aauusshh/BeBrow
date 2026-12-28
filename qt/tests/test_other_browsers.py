import json
import sqlite3
import sys
import time
from pathlib import Path

import pytest

from bebrow import other_browsers, tidy
from bebrow.urls import site_of

NOW = 1_790_000_000.0


def chrome_time(t: float) -> int:
    return int((t + other_browsers.SINCE_1601) * 1e6)


def test_a_page_opens_in_another_browser(tmp_path, monkeypatch):
    note, stand = tmp_path / "given", tmp_path / "bin" / "firefox"
    stand.parent.mkdir()
    stand.write_text(f'#!/bin/sh\nprintf "[%s]" "$@" > "{note}.new"; mv "{note}.new" "{note}"\n')
    stand.chmod(0o755)
    monkeypatch.setenv("PATH", f"{stand.parent}:/usr/bin:/bin")
    monkeypatch.setattr(sys, "platform", "linux")
    assert ("Firefox", [str(stand)]) in other_browsers.installed()
    assert other_browsers.open_in([str(stand)], "https://a.test/one%20two?x=1&y=$(id)")
    for _ in range(100):
        if note.exists():
            break
        time.sleep(0.05)
    assert note.read_text() == "[https://a.test/one%20two?x=1&y=$(id)]"
    for bad in ("file:///etc/passwd", "javascript:alert(1)", "--version", ""):
        assert not other_browsers.open_in([str(stand)], bad)
    monkeypatch.setattr(sys, "platform", "darwin")
    (tmp_path / "Safari.app").mkdir()
    assert other_browsers.installed((str(tmp_path),)) == [("Safari", ["/usr/bin/open", "-a", "Safari"])]


def chrome(folder: Path) -> None:
    folder.mkdir(parents=True)
    leaf = {"type": "url"}
    cakes = {
        "type": "folder",
        "name": "Cakes",
        "children": [leaf | {"name": "Plum", "url": "https://cake.test/", "date_added": "x"}],
    }
    cooking = {
        "type": "folder",
        "name": "Cooking",
        "children": [leaf | {"name": "Bread", "url": "https://bread.test/a"}, cakes],
    }
    bar = [
        leaf | {"name": "News", "url": "https://news.test/", "date_added": str(chrome_time(NOW - 100))},
        cooking,
        leaf | {"name": "A script", "url": "javascript:alert(1)"},
        leaf | {"name": "Settings", "url": "chrome://settings"},
    ]
    roots = {
        "bookmark_bar": {"children": bar},
        "other": {"children": [leaf | {"name": "Shop", "url": "http://shop.test/"}]},
        "x": "1",
    }
    (folder / "Bookmarks").write_text(json.dumps({"roots": roots}))
    db = sqlite3.connect(folder / "History")
    db.execute("CREATE TABLE urls(url,title,visit_count INTEGER,last_visit_time INTEGER,hidden INTEGER)")
    for url, when, hidden in (
        ("https://seen.test/", 60, 0),
        ("https://frame.test/", 60, 1),
        ("https://old.test/", 200 * 86400, 0),
        ("chrome://version", 60, 0),
    ):
        db.execute("INSERT INTO urls VALUES(?,?,3,?,?)", (url, "t", chrome_time(NOW - when), hidden))
    db.commit()
    db.close()


@pytest.mark.parametrize(
    "system, place", [("linux", ".config/google-chrome"), ("darwin", "Library/Application Support/Google/Chrome")]
)
def test_bookmarks_and_history_of_chrome(tmp_path, system, place):
    assert other_browsers.find(tmp_path, system) == []
    chrome(tmp_path / place / "Default")
    (source,) = other_browsers.find(tmp_path, system)
    assert source.name == "Google Chrome"
    marks, pages = other_browsers.read(source, tmp_path / "room", NOW, True, True)
    assert [(m.title, m.url, m.folder) for m in marks] == [
        ("News", "https://news.test/", ""),
        ("Bread", "https://bread.test/a", "Cooking"),
        ("Plum", "https://cake.test/", "Cooking / Cakes"),
        ("Shop", "http://shop.test/", "Other bookmarks"),
    ]
    assert marks[0].when == pytest.approx(NOW - 100) and marks[1].when == NOW
    assert [(p.url, p.visits) for p in pages] == [("https://seen.test/", 3)]
    assert pages[0].when == pytest.approx(NOW - 60)
    assert list((tmp_path / "room").iterdir()) == [], "no copy stays"


def test_every_person_has_a_line(tmp_path):
    at = tmp_path / ".config/google-chrome"
    chrome(at / "Default")
    chrome(at / "Profile 2")
    (at / "Local State").write_text(
        json.dumps({"profile": {"info_cache": {"Default": {"name": "Ann"}, "Profile 2": {}}}})
    )
    assert [b.name for b in other_browsers.find(tmp_path, "linux")] == [
        "Google Chrome, Ann",
        "Google Chrome, Profile 2",
    ]


def test_bookmarks_and_history_of_firefox(tmp_path):
    folder = tmp_path / ".mozilla/firefox/x1.default-release"
    folder.mkdir(parents=True)
    db = sqlite3.connect(folder / "places.sqlite")
    db.execute(
        "CREATE TABLE moz_places(id INTEGER PRIMARY KEY,url,title,visit_count INTEGER,hidden INTEGER,last_visit_date INTEGER)"
    )
    db.execute(
        "CREATE TABLE moz_bookmarks(id INTEGER PRIMARY KEY,type INTEGER,fk INTEGER,parent INTEGER,title,dateAdded INTEGER,guid,position INTEGER)"
    )
    for i, url in enumerate(("https://one.test/", "https://two.test/", "place:sort=8"), 1):
        db.execute("INSERT INTO moz_places VALUES(?,?,'p',2,0,?)", (i, url, int((NOW - 50) * 1e6)))
    for row in (
        (1, 2, None, 0, "", "root________"), (2, 2, None, 1, "menu", "menu________"), (3, 2, None, 1, "tags", "tags________"),
        (4, 1, 1, 2, "One", "a" * 12), (5, 2, None, 2, "Work", "b" * 12), (6, 1, 2, 5, "Two", "c" * 12), (7, 1, 3, 2, "Often", "d" * 12),
        (8, 2, None, 3, "a tag", "e" * 12), (9, 1, 1, 8, "", "f" * 12),
    ):  # fmt: skip
        db.execute(
            "INSERT INTO moz_bookmarks VALUES(?,?,?,?,?,?,?,?)", (*row[:5], int((NOW - 9) * 1e6), row[5], row[0])
        )
    db.commit()
    db.close()
    (source,) = other_browsers.find(tmp_path, "linux")
    assert source.name == "Firefox"
    marks, pages = other_browsers.read(source, tmp_path / "room", NOW, True, True)
    assert [(m.title, m.url, m.folder) for m in marks] == [
        ("One", "https://one.test/", "Bookmarks menu"),
        ("Two", "https://two.test/", "Bookmarks menu / Work"),
    ]
    assert sorted(p.url for p in pages) == ["https://one.test/", "https://two.test/"]


def test_damaged_files_do_no_harm(tmp_path):
    at = tmp_path / ".config/chromium/Default"
    at.mkdir(parents=True)
    (at / "Bookmarks").write_text("{ not json")
    (at / "History").write_text("not a database, and long enough to be looked at as if it were one")
    (source,) = other_browsers.find(tmp_path, "linux")
    assert other_browsers.read(source, tmp_path / "room", NOW, True, True) == (None, None)
    assert list((tmp_path / "room").iterdir()) == []


def test_tabs_in_order():
    assert tidy.by_site(["a", "b", "A", "c", "b", "a"]) == [0, 2, 5, 1, 4, 3]
    tabs = [
        "https://a.test/",
        "https://a.test/#part",
        "https://b.test/",
        "https://a.test/",
        "",
        "",
        "https://c.test/#/one",
        "https://c.test/#/two",
    ]
    assert tidy.twice(tabs) == [1, 3]
    assert tidy.twice(tabs, 3) == [0, 1]


def test_sites():
    for host, site in (
        ("www.a.example", "a.example"),
        ("news.bbc.co.uk", "bbc.co.uk"),
        ("me.github.io", "me.github.io"),
        ("10.0.0.1", "10.0.0.1"),
        ("localhost", "localhost"),
    ):
        assert site_of(host) == site
