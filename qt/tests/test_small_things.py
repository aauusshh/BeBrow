"""Rules without a window: groups, addresses, codes, profiles, entries in the menu of programs."""

from __future__ import annotations

import sys

import pytest

from bebrow import grouping, profiles, qr
from bebrow.app import main, site_argument
from bebrow.grouping import TabGroup
from bebrow.links import clean
from bebrow.settings import Settings, suggested
from bebrow.ui.extras import Extras, menu_entry


def test_where_a_moved_tab_belongs():
    a, b = TabGroup("a"), TabGroup("b")
    assert grouping.at([a, None, a], 1) is a
    assert grouping.at([a, a, None], 1) is a
    assert grouping.at([a, None, b], 1) is None
    assert grouping.at([a, None, b, a], 3) is None  # away from its own
    assert grouping.at([None, a, None], 1) is a  # the only one keeps its group


def test_tabs_of_a_group_come_together_and_a_closed_one_is_stepped_over():
    a, b = TabGroup("a"), TabGroup("b", closed=True)
    assert grouping.together([a, None, a, b, None, b]) == [0, 2, 1, 3, 5, 4]
    row = [None, b, b, None]
    assert grouping.over(row, lambda g: g.closed, 0, 1) == 2
    assert grouping.over(row, lambda g: g.closed, 3, 2) == 1


def test_a_group_survives_saving_and_nonsense():
    g = TabGroup("Work", 3, True)
    h = TabGroup.from_dict(g.to_dict())
    assert (h.key, h.name, h.colour, h.closed) == (g.key, "Work", 3, True)
    odd = TabGroup.from_dict({"colour": 99, "closed": "yes"})
    assert (odd.name, odd.colour, odd.closed) == ("", 0, False)


@pytest.mark.parametrize(
    "url,plain",
    [
        ("https://a.example/x?utm_source=n&id=5&fbclid=abc#part", "https://a.example/x?id=5#part"),
        ("https://a.example/?utm_medium=mail", "https://a.example/"),
        ("https://a.example/x?q=a%20b", "https://a.example/x?q=a%20b"),
        ("file:///home/x?utm_source=1", "file:///home/x?utm_source=1"),
    ],
)
def test_addresses_lose_only_what_follows_people(url, plain):
    assert clean(url) == plain


def test_a_code_has_its_three_corners_and_a_limit():
    rows = qr.draw("https://example.org/")
    n = len(rows)
    assert n == len(rows[0]) and (n - 17) % 4 == 0
    for x, y in ((0, 0), (n - 7, 0), (0, n - 7)):
        assert all(rows[y][x + i] and rows[y + 6][x + i] for i in range(7)) and not rows[y + 1][x + 1]
    assert qr.draw("x" * 5000) is None


def test_names_of_profiles_stay_in_their_folder(monkeypatch, tmp_path):
    monkeypatch.setattr(profiles, "default_data_dir", lambda: tmp_path)
    assert profiles.clean("  Work ") == "Work"
    assert profiles.clean("../../etc") == "etc"
    assert profiles.clean("..") == "" and profiles.clean("a/b\\c:d\n") == "abcd"
    assert profiles.every() == []
    (tmp_path / "Profiles" / "work").mkdir(parents=True)
    (tmp_path / "Profiles" / "Home").mkdir()
    (tmp_path / "keep").write_text("x")
    assert profiles.every() == ["Home", "work"]
    for bad in ("", "..", ".", "nobody"):
        assert not profiles.delete(bad)
    assert profiles.delete("work") and profiles.every() == ["Home"] and (tmp_path / "keep").exists()


def test_the_entry_of_a_site_cannot_be_used_to_run_something_else(tmp_path):
    text = menu_entry('Mail\nExec=evil "$(x)"', "https://a.example/?a=%u&b=`c`$d")
    lines = text.splitlines()
    assert [x for x in lines if x.startswith("Exec=")] == [lines[3]]
    assert "\\\\`c\\\\`\\\\$d" in lines[3] and "%%u" in lines[3] and "--app=" in lines[3]
    file = Extras.write_entry("Mail", "https://a.example/", tmp_path)
    assert file == Extras.write_entry("Post", "https://a.example/", tmp_path)  # one for each site
    assert "Name=Post" in file.read_text("utf-8") and len(list(tmp_path.iterdir())) == 1


def test_only_web_addresses_get_a_window_of_their_own():
    assert site_argument("https://a.example/x").host() == "a.example"
    assert site_argument("javascript:alert(1)") is None
    assert site_argument("file:///etc/passwd") is None and site_argument("") is None


def test_suggestions_only_when_asked_for_and_only_plain_words():
    s = Settings()
    s["search_engine"] = "duckduckgo"
    assert s.suggest_url("a b") == ""
    s["search_suggestions"] = True
    assert s.suggest_url("a b&c") == "https://duckduckgo.com/ac/?type=list&q=a%20b%26c"
    s["search_engine"] = "startpage"
    assert s.suggest_url("a") == ""
    assert suggested('["a",["one","", 5,"two\\n"," three "],[]]') == ["one", "three"]
    assert suggested("<html>") == suggested("{}") == suggested('["a"]') == []


def test_a_profile_has_data_of_its_own(monkeypatch, tmp_path):
    """The second start finds the first one by its folder, so two profiles never talk to each other."""
    from bebrow import app

    seen = []
    monkeypatch.setattr(profiles, "default_data_dir", lambda: tmp_path)
    monkeypatch.setattr(profiles, "mine", "")
    monkeypatch.setattr(app, "default_data_dir", lambda: tmp_path)
    monkeypatch.setattr(app, "hand_over", lambda name, *a: seen.append(name) or True)
    main([])
    main(["--profile", "Work"])
    main(["--profile", "Work"])
    assert seen[0] != seen[1] == seen[2] == app.server_name(tmp_path / "Profiles" / "Work")


if sys.platform == "linux":

    def test_removing_finds_the_entries_of_sites(monkeypatch, tmp_path):
        from bebrow import remove

        monkeypatch.setenv("XDG_DATA_HOME", str(tmp_path))
        file = Extras.write_entry("Mail", "https://a.example/")
        assert file.parent == tmp_path / "applications"
        assert "bebrow-site-*.desktop" in open(remove.__file__, encoding="utf-8").read()
