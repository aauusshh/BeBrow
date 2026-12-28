"""Saving and bringing back tabs. The browser-level crash test is in test_browser.py."""

import json

from bebrow.session import BACKUPS, SessionStore, tab_count, valid


def data(*urls):
    return {"windows": [{"tabs": [{"url": u} for u in urls], "current": 0}]}


def test_round_trip(tmp_path):
    s = SessionStore(tmp_path)
    assert s.begin() is False
    s.save(data("https://a.example/", "https://b.example/"))
    s.end()
    t = SessionStore(tmp_path)
    assert t.begin() is False
    assert [x["url"] for x in t.load()["windows"][0]["tabs"]] == ["https://a.example/", "https://b.example/"]


def test_crash_is_noticed(tmp_path):
    s = SessionStore(tmp_path)
    s.begin()
    s.save(data("https://a.example/"))
    # no end(): the process died
    t = SessionStore(tmp_path)
    assert t.begin() is True
    assert tab_count(t.load()) == 1


def test_damaged_file_falls_back_to_copy(tmp_path):
    s = SessionStore(tmp_path)
    s.begin()
    s.save(data("https://a.example/", "https://b.example/"))
    s.end()
    SessionStore(tmp_path).begin()  # makes the copy
    for junk in ("", "{", '{"version": 1}', "[]", '{"version":1,"windows":[{"tabs":3}]}'):
        (tmp_path / "session.json").write_text(junk)
        assert tab_count(SessionStore(tmp_path).load()) == 2


def test_empty_session_does_not_push_out_good_copies(tmp_path):
    s = SessionStore(tmp_path)
    s.begin()
    s.save(data("https://keep.example/"))
    for _ in range(12):
        s = SessionStore(tmp_path)
        s.begin()
        s.save({"windows": []})
    assert any("keep.example" in p.read_text() for p in s.backups())


def test_old_copies_are_limited(tmp_path):
    for i in range(BACKUPS + 5):
        (tmp_path / f"backup-20260101-0000{i:02d}.json").write_text(
            json.dumps({"version": 1, **data(f"https://{i}.example/")})
        )
    s = SessionStore(tmp_path)
    s.save(data("https://new.example/"))
    s.begin()
    assert len(s.backups()) == BACKUPS


def test_forget_removes_everything(tmp_path):
    s = SessionStore(tmp_path)
    s.save(data("https://a.example/"))
    s.begin()
    s.forget()
    assert s.load() is None and s.backups() == []


def test_valid():
    assert valid({"version": 1, "windows": []})
    for bad in (None, [], {}, {"version": 2, "windows": []}, {"version": 1, "windows": [3]}):
        assert not valid(bad)
