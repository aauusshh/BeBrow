import time

from bebrow.storage import Library


def test_history_counts_and_titles():
    lib = Library()
    lib.add_visit("https://a.example/")
    lib.set_title("https://a.example/", "A page")
    lib.add_visit("https://a.example/")
    (e,) = lib.history()
    assert (e.title, e.visits) == ("A page", 2)


def test_search_treats_wildcards_as_text():
    lib = Library()
    lib.add_visit("https://a.example/100%25", "100% wool")
    lib.add_visit("https://b.example/", "cotton")
    assert [e.title for e in lib.history("100%")] == ["100% wool"]
    assert lib.history("%") == lib.history("100%")
    assert lib.history("' OR 1=1 --") == []


def test_suggestions_prefer_frequent():
    lib = Library()
    for _ in range(5):
        lib.add_visit("https://often.example/", "news")
    lib.add_visit("https://once.example/", "news")
    assert [e.url for e in lib.suggest("news")] == ["https://often.example/", "https://once.example/"]


def test_clear_range():
    lib = Library()
    now = time.time()
    lib.add_visit("https://old.example/", when=now - 9999)
    lib.add_visit("https://new.example/", when=now)
    lib.clear_history(now - 100)
    assert [e.url for e in lib.history()] == ["https://old.example/"]


def test_cleared_history_is_gone_from_disk(tmp_path):
    lib = Library(tmp_path / "l.db")
    lib.add_visit("https://very-secret-name.example/")
    lib.clear_history()
    lib.close()
    left = b"".join(p.read_bytes() for p in tmp_path.iterdir())
    assert b"very-secret-name" not in left


def test_bookmarks():
    lib = Library()
    lib.add_bookmark("https://a.example/", "A")
    assert lib.is_bookmarked("https://a.example/")
    assert [b.title for b in lib.bookmarks("a")] == ["A"]
    lib.remove_bookmark("https://a.example/")
    assert not lib.bookmarks()


def test_damaged_file_is_set_aside(tmp_path):
    f = tmp_path / "l.db"
    f.write_bytes(b"this is not a database" * 100)
    lib = Library(f)
    lib.add_visit("https://a.example/")
    assert len(lib.history()) == 1 and (tmp_path / "l.damaged").exists()


def test_a_file_that_another_program_holds_is_not_taken_for_damaged(tmp_path):
    import sqlite3

    f = tmp_path / "l.db"
    lib = Library(f)
    lib.add_visit("https://kept.example/")
    lib.close()
    other = sqlite3.connect(f, isolation_level=None)
    other.execute("PRAGMA locking_mode=EXCLUSIVE")
    other.execute("BEGIN EXCLUSIVE")
    errors = []
    lib = Library(f, errors.append)
    assert lib.only_in_memory and len(errors) == 1
    lib.add_visit("https://a.example/")
    assert len(lib.history()) == 1
    assert not lib.clear_history()  # the real one is still there
    other.close()
    assert not (tmp_path / "l.damaged").exists()
    assert [e.url for e in Library(f).history()] == ["https://kept.example/"]


def test_a_file_held_for_a_moment_is_still_written(tmp_path, monkeypatch):
    """Virus scanners on Windows do this."""
    import os

    from bebrow.paths import read_json, write_json

    real, tries = os.replace, []

    def held(a, b):
        tries.append(b)
        if len(tries) < 3:
            raise PermissionError(13, "held by another program")
        real(a, b)

    monkeypatch.setattr("os.replace", held)
    write_json(tmp_path / "x.json", {"a": 1})
    assert read_json(tmp_path / "x.json") == {"a": 1} and len(tries) == 3
    assert [f.name for f in tmp_path.iterdir()] == ["x.json"]


def test_a_page_that_reports_while_quitting_does_no_harm(tmp_path):
    lib = Library(tmp_path / "l.db")
    lib.close()
    lib.add_visit("https://a.example/")
    lib.set_title("https://a.example/", "A")
    assert not Library(tmp_path / "l.db").history()


def test_bookmarks_keep_their_place_when_they_are_edited():
    lib = Library()
    for name in ("one", "two", "three"):
        lib.add_bookmark(f"https://{name}.example/", name)
    assert lib.edit_bookmark("https://one.example/", "First", "Work / Now")
    assert [(b.title, b.folder) for b in lib.bookmarks_in_order()] == [
        ("First", "Work / Now"),
        ("two", ""),
        ("three", ""),
    ]
    assert lib.bookmark("https://one.example/").title == "First"
    assert lib.bookmark("https://nowhere.example/") is None
    assert lib.order_bookmarks(["https://three.example/", "https://gone.example/", "https://one.example/"])
    assert [b.title for b in lib.bookmarks_in_order()] == ["three", "First", "two"]
    lib.add_bookmark("https://four.example/", "four", "Work")
    assert lib.rename_folder("Work", "Job")
    assert [b.folder for b in lib.bookmarks_in_order()] == ["", "Job / Now", "", "Job"]
    assert lib.folders() == ["Job", "Job / Now"]
    assert lib.edit_bookmark("https://three.example/", "three", "Job")
    assert [b.title for b in lib.bookmarks_in_order()] == ["First", "two", "four", "three"], "the folder stays put"


def test_pictures_of_sites_go_with_the_last_trace_of_the_site():
    lib = Library()
    for n, url in enumerate(("https://a.example/1", "https://a.example/2", "https://b.example/")):
        lib.add_visit(url, "x", 10.0 * (n + 1))
    lib.add_bookmark("https://b.example/x", "B")
    for host in ("a.example", "b.example", "c.example"):
        assert lib.keep_icon(host, "picture of " + host)
    lib.delete_visit("https://a.example/1")
    assert lib.icon("a.example") == "picture of a.example"
    assert lib.icon("c.example") == ""
    lib.clear_history()
    assert (lib.icon("a.example"), lib.icon("b.example")) == ("", "picture of b.example")
