"""Extensions from files and folders, and what they say they may do."""

from __future__ import annotations

import json
import zipfile
from pathlib import Path

import pytest

from bebrow import extensions

ROOT = Path(__file__).resolve().parent.parent


def make(at: Path, name: str = "Probe", **more) -> Path:
    at.mkdir(parents=True)
    m = {
        "manifest_version": 3, "name": name, "version": "1.2", "permissions": ["tabs", "storage"], "host_permissions": ["https://*.example.org/*"],
        "action": {"default_popup": "p.html"}, "options_page": "p.html",
        "content_scripts": [{"matches": ["http://a.test/*"], "js": ["c.js"], "run_at": "document_start"}],
    }  # fmt: skip
    (at / "manifest.json").write_text(json.dumps({**m, **more}))
    (at / "p.html").write_text("<title>behind the button</title>hello")
    (at / "c.js").write_text("document.documentElement.dataset.probe='1'")
    return at


def pack(folder: Path, to: Path, head: bytes = b"", inside: str = "") -> Path:
    with zipfile.ZipFile(to, "w") as z:
        for f in folder.iterdir():
            z.write(f, inside + f.name)
    to.write_bytes(head + to.read_bytes())
    return to


def test_out_of_a_zip_and_a_crx(tmp_path):
    at = make(tmp_path / "x")
    crx = b"Cr24" + (3).to_bytes(4, "little") + (5).to_bytes(4, "little") + b"proof"
    for i, file in enumerate((pack(at, tmp_path / "a.zip", inside="dist/"), pack(at, tmp_path / "a.crx", crx))):
        extensions.unpack(file, tmp_path / f"out{i}")
        assert sorted(p.name for p in (tmp_path / f"out{i}").iterdir()) == ["c.js", "manifest.json", "p.html"]


@pytest.mark.parametrize("name", ["../out.txt", "a/../../out.txt", "/out.txt", "C:\\out.txt"])
def test_nothing_lands_outside(tmp_path, name):
    with zipfile.ZipFile(tmp_path / "bad.zip", "w") as z:
        z.writestr("manifest.json", "{}")
        z.writestr(name, "x")
    with pytest.raises(extensions.Bad):
        extensions.unpack(tmp_path / "bad.zip", tmp_path / "to" / "deep")
    assert not list(tmp_path.rglob("out.txt"))


@pytest.mark.parametrize("data", [b"", b"nothing", b"Cr24" + bytes(20)])
def test_other_files_are_refused(tmp_path, data):
    (tmp_path / "x.crx").write_bytes(data)
    with pytest.raises(extensions.Bad):
        extensions.unpack(tmp_path / "x.crx", tmp_path / "to")


def test_rights_in_words(tmp_path):
    m = extensions.manifest(make(tmp_path / "x"))
    assert extensions.rights(m) == [
        "read and change pages on example.org, a.test",
        "see the addresses and titles of your tabs",
    ]
    assert extensions.rights({"host_permissions": ["<all_urls>"]}) == [
        "read and change everything on every page you visit"
    ]
    assert extensions.rights({"permissions": "x", "content_scripts": [5]}) == []


def test_name_from_the_word_list(tmp_path):
    at = make(tmp_path / "x", "__MSG_appName__", default_locale="en")
    (at / "_locales/en").mkdir(parents=True)
    (at / "_locales/en/messages.json").write_text('{"appname":{"message":"Real name"}}')
    assert extensions.name_of(extensions.manifest(at), at) == "Real name"


def test_scripts_are_the_same_in_both_versions():
    shared = ROOT.parent / "shared/scripts"
    for name in ("captions.js", "hints.js", "caret.js", "aloud.js", "outline.js"):
        assert (ROOT / "bebrow/scripts" / name).read_bytes() == (shared / name).read_bytes(), name


def test_runs_stays_and_goes(browser, tmp_path, site):
    from conftest import wait_until

    site.pages["/with"] = ("text/html", b"<title>with</title><p>x")
    browser.start()
    all_ = browser.context.extensions
    assert all_.possible
    extensions.add_with_question(
        browser.window, pack(make(tmp_path / "x"), tmp_path / "a.zip"), lambda x: x.name == "Probe"
    )
    x = all_.all[0]
    wait_until(lambda: x.info, 8, "the engine to take it")
    tab = browser.open("http://a.test/with")
    assert browser.js(tab, "document.documentElement.dataset.probe") == "1"
    browser.window.open_extension(x)
    browser.loaded(browser.window.current)
    assert browser.window.current.title == "behind the button"
    all_.switch(x, False)
    tab = browser.open("http://a.test/with")
    assert browser.js(tab, "document.documentElement.dataset.probe") in ("", None)
    browser.stop()

    from conftest import Browser

    again = Browser(browser.folder).start()
    try:
        all_ = again.context.extensions
        assert [(e.name, e.on) for e in all_.all] == [("Probe", False)], "switched off stays switched off"
        x = all_.all[0]
        all_.switch(x, True)
        wait_until(lambda: x.info, 8, "the engine to take it")
        tab = again.open("http://a.test/with")
        assert again.js(tab, "document.documentElement.dataset.probe") == "1"
        all_.remove(x)
        assert not (all_.folder / "Probe").exists()
        tab = again.open("http://a.test/with")
        assert again.js(tab, "document.documentElement.dataset.probe") in ("", None)
    finally:
        again.stop()


def test_old_kind_is_refused_and_a_no_leaves_nothing(browser, tmp_path):
    browser.start()
    all_ = browser.context.extensions
    extensions.add_with_question(browser.window, make(tmp_path / "old", manifest_version=2), lambda _x: True)
    extensions.add_with_question(browser.window, make(tmp_path / "no"), lambda _x: False)
    assert not all_.all
    assert not list(all_.folder.iterdir())
