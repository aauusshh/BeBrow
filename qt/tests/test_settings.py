import json

import pytest

from bebrow.settings import FITS_HERE, SCHEMA, Settings, clean, fitting, site_key


def test_defaults_match_the_promise():
    s = Settings()
    assert s["live_tabs"] == "auto" and s.live_limit == FITS_HERE
    assert s["sleep_enabled"] and s["blocking"] and s["javascript"]
    assert not s["lite_mode"]


def test_saved_and_read_back(tmp_path):
    f = tmp_path / "s.json"
    s = Settings(f)
    s["live_tab_limit"] = 9
    s["theme"] = "dark"
    s.set_site("www.news.example", "javascript", False)
    s.save()
    t = Settings(f)
    assert (t["live_tab_limit"], t["theme"]) == (9, "dark")
    assert t.javascript_on("news.example") is False


@pytest.mark.parametrize(
    "name,given,kept",
    [
        ("live_tab_limit", 0, 1), ("live_tab_limit", 10**9, 500), ("live_tab_limit", "7", 5), ("live_tab_limit", True, 5),
        ("live_tab_limit", 7.9, 7), ("freeze_minutes", 0, 0.1), ("freeze_minutes", float("nan"), 2.0),
        ("theme", "purple", "system"), ("blocking", "yes", True), ("search_engine", "nope", "duckduckgo"), ("download_dir", 3, ""),
    ],
)  # fmt: skip
def test_bad_values_are_corrected(name, given, kept):
    assert clean(name, given) == kept


def test_every_default_is_allowed():
    for name, (default, _) in SCHEMA.items():
        assert clean(name, default) == default


@pytest.mark.parametrize("junk", ["", "{", "[]", "null", '{"live_tab_limit": [], "sites": 5, "unknown": 1}'])
def test_damaged_file_gives_working_settings(tmp_path, junk):
    f = tmp_path / "s.json"
    f.write_text(junk)
    s = Settings(f)
    assert s["live_tab_limit"] == 5
    s["live_tab_limit"] = 3
    s.save()
    assert json.loads(f.read_text())["live_tab_limit"] == 3


def test_change_signal_only_on_change():
    s, seen = Settings(), []
    s.changed.connect(seen.append)
    s["lite_image_kb"] = 150
    s["lite_image_kb"] = 160
    assert seen == ["lite_image_kb"]
    s["live_tab_limit"] = 5  # the number that is there already, picked on purpose
    assert seen[1:] == ["live_tabs"] and s.live_limit == 5
    s["live_tab_limit"] = 9
    s.reset()
    assert (s["live_tabs"], s["live_tab_limit"], s["lite_image_kb"]) == ("auto", 5, 150)


@pytest.mark.parametrize("gb,tabs", [(1.9, 5), (7.4, 8), (8, 8), (15.4, 16), (16.02, 16), (31.7, 32), (127.8, 50)])
def test_live_tabs_follow_the_memory_of_the_computer(gb, tabs):
    assert fitting(gb * 2**30) == tabs


@pytest.mark.parametrize(
    "stored,mode",
    [  # files written before there was a choice held 5 for everybody who had never touched it
        ({"live_tab_limit": 9}, "number"), ({"live_tab_limit": 5}, "auto"), ({}, "auto"),
        ({"live_tab_limit": 5, "live_tabs": "number"}, "number"), ({"live_tab_limit": 9, "live_tabs": "all"}, "all"),
    ],
)  # fmt: skip
def test_a_chosen_number_of_live_tabs_is_kept(tmp_path, stored, mode):
    f = tmp_path / "s.json"
    f.write_text(json.dumps(stored))
    assert Settings(f)["live_tabs"] == mode


def test_site_choice_reaches_subdomains_but_not_other_sites():
    s = Settings()
    s.set_site("news.example", "blocking", False)
    assert not s.blocking_on("news.example") and not s.blocking_on("m.news.example")
    assert s.blocking_on("example") and s.blocking_on("othernews.example")
    s.set_site("news.example", "blocking", None)
    assert s.blocking_on("news.example") and s.sites() == {}


def test_a_site_cannot_turn_blocking_on_when_the_main_switch_is_off():
    s = Settings()
    s["blocking"] = False
    s.set_site("a.example", "blocking", True)
    assert not s.blocking_on("a.example")


def test_custom_search_must_be_usable():
    s = Settings()
    s["search_engine"] = "custom"
    for bad in ("", "ftp://x/%s", "https://x.example/", "javascript:%s"):
        s["custom_search_url"] = bad
        assert s.search_url().startswith("https://duckduckgo.com")
    s["custom_search_url"] = "https://x.example/?q=%s"
    assert s.search_url() == "https://x.example/?q=%s"


def test_site_key():
    assert site_key("WWW.Example.org") == "example.org"


def test_spelling_finds_the_dictionaries_of_the_system(tmp_path, monkeypatch):
    from bebrow import spelling

    monkeypatch.setattr("sys.platform", "linux")
    monkeypatch.setenv("LANG", "de_DE.UTF-8")
    monkeypatch.delenv("LC_ALL", raising=False)
    monkeypatch.delenv("LC_MESSAGES", raising=False)
    monkeypatch.setenv("QTWEBENGINE_DICTIONARIES_PATH", "")
    monkeypatch.setattr(spelling, "READY", (str(tmp_path / "none"), str(tmp_path / "here")))
    monkeypatch.setattr(spelling, "TOOLS", ())
    monkeypatch.setattr(spelling, "BUNDLED", tmp_path / "bundled")
    assert spelling.prepare(tmp_path) == []
    (tmp_path / "here").mkdir()
    for n in ("de_DE.bdic", "en-US.bdic", "fr-FR.bdic"):
        (tmp_path / "here" / n).write_bytes(b"")
    assert spelling.prepare(tmp_path) == ["de_DE", "en-US"]
    import os

    assert os.environ["QTWEBENGINE_DICTIONARIES_PATH"] == str(tmp_path / "here")
