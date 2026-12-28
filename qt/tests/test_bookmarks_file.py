from bebrow import bookmarks_file
from bebrow.storage import Entry, Library

CHROME = """<!DOCTYPE NETSCAPE-Bookmark-file-1>
<META HTTP-EQUIV="Content-Type" CONTENT="text/html; charset=UTF-8">
<TITLE>Bookmarks</TITLE>
<H1>Bookmarks</H1>
<DL><p>
    <DT><H3 ADD_DATE="1700000000" PERSONAL_TOOLBAR_FOLDER="true">Bookmarks bar</H3>
    <DL><p>
        <DT><A HREF="https://a.example/?x=1&amp;y=2" ADD_DATE="1700000001" ICON="data:image/png;base64,AAAA">Tea &amp; cake</A>
        <DT><H3>Recipes</H3>
        <DL><p>
            <DT><A HREF="http://b.example/" ADD_DATE="junk">Soup
              for two</A>
            <DT><H3>Bread</H3>
            <DL><p><DT><A HREF="https://c.example/">Rye</A></DL><p>
        </DL><p>
        <DT><A HREF="javascript:alert(1)">A script</A>
        <DT><A HREF="chrome://settings/">Settings</A>
    </DL><p>
    <DT><A HREF="https://d.example/">Loose</A>
</DL><p>
"""


def test_reads_what_chrome_writes():
    found = bookmarks_file.read(CHROME)
    assert [(e.url, e.title, e.folder) for e in found] == [
        ("https://a.example/?x=1&y=2", "Tea & cake", ""),
        ("http://b.example/", "Soup for two", "Recipes"),
        ("https://c.example/", "Rye", "Recipes / Bread"),
        ("https://d.example/", "Loose", "Other bookmarks"),  # not on the bar there, so not on the bar here
    ]
    assert found[0].when == 1700000001


def test_scripts_and_internal_pages_are_left_out():
    assert not any(e.url.startswith(("javascript:", "chrome:")) for e in bookmarks_file.read(CHROME))


def test_nonsense_gives_nothing():
    for text in ("", "<dl>", "</dl></dl><a>", "<a href='https://x.example/'>never closed", "\x00\xff<<<>>>"):
        assert bookmarks_file.read(text) == []


def test_out_and_in_again_is_the_same():
    entries = [
        Entry("https://a.example/?a=1&b=<2>", 'Quotes " and <tags>', 1700000000.0),
        Entry("https://b.example/", "In a folder", 1700000001.0, folder="One & two"),
    ]
    again = bookmarks_file.read(bookmarks_file.write(entries))
    assert [(e.url, e.title, e.when, e.folder) for e in again] == [(e.url, e.title, e.when, e.folder) for e in entries]


def test_import_adds_only_new_ones_and_keeps_yours(tmp_path):
    lib = Library(tmp_path / "library.sqlite")
    lib.add_bookmark("https://a.example/?x=1&y=2", "My own name")
    assert lib.import_bookmarks(bookmarks_file.read(CHROME)) == 3
    assert lib.import_bookmarks(bookmarks_file.read(CHROME)) == 0
    assert {e.url: e.title for e in lib.bookmarks()}["https://a.example/?x=1&y=2"] == "My own name"
    assert {e.title for e in lib.bookmarks("recipes")} == {"Rye", "Soup for two"}
    lib.close()


def test_library_from_before_folders_still_opens(tmp_path):
    import sqlite3

    path = tmp_path / "library.sqlite"
    db = sqlite3.connect(path)
    db.execute("CREATE TABLE bookmarks(url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', added REAL NOT NULL)")
    db.execute("INSERT INTO bookmarks VALUES('https://old.example/','Old',5)")
    db.commit()
    db.close()
    lib = Library(path)
    assert [(e.url, e.folder) for e in lib.bookmarks()] == [("https://old.example/", "")]
    lib.add_bookmark("https://new.example/", "New")
    assert len(lib.bookmarks()) == 2
    lib.close()
