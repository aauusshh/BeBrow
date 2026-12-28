"""Removing Bebrow from a Mac or a Linux computer: everything of Bebrow, and nothing else."""

from __future__ import annotations

import os
import subprocess
import sys
from pathlib import Path

import pytest

from bebrow import remove
from bebrow.remove import Refused, Removal

pytestmark = pytest.mark.skipif(os.name == "nt", reason="Windows has a program of its own for this")


def put(path: Path, text: str = "x") -> Path:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, "utf-8")
    return path


def tree(folder: Path) -> set[str]:
    return {str(Path(d, n).relative_to(folder)) for d, dirs, files in os.walk(folder) for n in dirs + files}


@pytest.fixture(params=["linux", "darwin"])
def home(request, tmp_path, monkeypatch):
    """A home folder with the usual things in it, and a Bebrow that has been used."""
    h = tmp_path / "home ü x"
    monkeypatch.setattr("tempfile.tempdir", str(tmp_path / "temp"))
    (tmp_path / "temp").mkdir()
    for f in ("Documents/letter.txt", "Downloads/film.mp4", ".cache/pip/x", "Library/Caches/com.other/x"):
        put(h / f)
    put(
        h / ".config/mimeapps.list",
        "[Default Applications]\nx-scheme-handler/http=bebrow.desktop\ntext/html=firefox.desktop;bebrow.desktop;\n",
    )
    before = tree(h)
    r = Removal(h, request.param)
    for f in (
        "settings.json",
        "library.db",
        "library.db-wal",
        "session/session.json",
        "filters/easylist.txt",
        "profile/Cookies",
        "cache/a/b",
    ):
        put(r.data / f, "bebrow" * 50)
    for path, _within, _group in r.others:
        if not (path.exists() and path.samefile(r.data)):  # a Mac makes no difference between Bebrow and bebrow
            put(path if path.suffix else path / "x")
    put(tmp_path / "temp/bebrow-error.txt")
    r.before = before
    return r


def program(folder: Path) -> Path:
    for f in ("run.py", "bebrow/app.py", "README.md", ".venv/pyvenv.cfg", ".venv/lib/x.so"):
        put(folder / f)
    return folder


def test_everything_goes_and_nothing_else(home):
    home.program = program(home.home / "Bebrow program")
    items = home.find()
    assert {i.group for i in items} >= {"Your data", "The program", "Temporary files"}
    assert sum(i.size for i in items) > 1000
    done = home.run(items)
    assert not done.left
    left = tree(home.home) - home.before
    # Folders that others use too, such as .local/share, may have been made on the way.
    assert not {n for n in left if (home.home / n).is_file()}
    assert not {n for n in left if "bebrow" in n.lower()}
    assert home.before <= tree(home.home)
    if not home.mac:
        text = (home.config / "mimeapps.list").read_text("utf-8")
        assert "bebrow" not in text and "text/html=firefox.desktop;" in text


def test_looking_changes_nothing(home):
    home.program = program(home.home / "p")
    was = tree(home.home)
    home.find()
    assert tree(home.home) == was


def test_files_of_others_stay_and_are_named(home):
    home.program = program(home.home / "p")
    mine = [put(home.data / "diary.txt"), put(home.program / "photos/cat.jpg"), put(home.program / "notes.txt")]
    done = home.run(home.find())
    assert all(p.exists() for p in mine)
    assert {p for p, _ in done.left} == {mine[0], mine[1].parent, mine[2]}
    assert not (home.program / "run.py").exists()


def test_links_are_not_followed(home):
    outside = put(home.home / "Documents/album/1.jpg").parent
    (home.data / "cache/album").symlink_to(outside)
    (home.data / "filters/one.jpg").symlink_to(outside / "1.jpg")
    home.run(home.find())
    assert (outside / "1.jpg").exists()
    assert not home.data.exists()


def test_data_folder_that_is_a_link(home):
    far = home.home / "Documents/moved"
    home.data.rename(far)
    home.data.symlink_to(far)
    done = home.run(home.find())
    assert (far / "library.db").exists()
    assert not home.data.is_symlink()
    assert any(str(far) in n for n in done.notes)


@pytest.mark.parametrize("where", ["code", "code/inside/qt"])
def test_a_repository_stays(home, where):
    home.program = program(home.home / where)
    put(home.home / "code/.git/HEAD")
    home.run(home.find())
    assert (home.program / "run.py").exists() and not (home.program / ".venv").exists()


def test_dangerous_paths_are_refused(home):
    h = home.home
    for path, within in (
        (Path(""), h), (Path("/"), Path("/")), (h, h), (h / "Documents", h / "Documents"), (h / "Library", h), (h.parent, h.parent), (Path("/usr"), Path("/usr")),
        (h / "Documents/letter.txt", home.data), (home.data / "../x", home.data), (Path("x"), home.data),
    ):  # fmt: skip
        with pytest.raises(Refused):
            home.check(path, within)
    assert home.check(home.data / "cache", home.data)


@pytest.mark.skipif(not hasattr(os, "geteuid") or os.geteuid() == 0, reason="root may delete anything")
def test_what_cannot_be_deleted_is_reported(home):
    shut = put(home.data / "cache/shut/file").parent
    shut.chmod(0o500)
    try:
        done = home.run(home.find())
    finally:
        shut.chmod(0o700)
    assert [p.name for p, _ in done.left] == ["cache"]
    assert not (home.data / "library.db").exists()


def test_by_itself_without_qt(home, tmp_path):
    """The file alone, with any Python, and only after the word was typed."""
    copy = put(tmp_path / "elsewhere/remove.py", Path(remove.__file__).read_text("utf-8"))
    env = {"HOME": str(home.home), "PATH": os.environ["PATH"], "TMPDIR": str(tmp_path / "temp")}
    data = Removal(home.home, sys.platform).data
    put(data / "settings.json")

    def go(answer: str) -> str:
        return subprocess.run(
            [sys.executable, "-S", str(copy)],
            input=answer,
            env=env,
            capture_output=True,
            text=True,
            timeout=30,
            check=True,
        ).stdout

    assert "Nothing was changed" in go("no\n") and data.exists()
    assert "Removed" in go("remove\n") and not data.exists()
    assert "Nothing of Bebrow was found" in go("")


def test_window(home):
    from conftest import wait_until
    from PySide6.QtWidgets import QPushButton, QTreeWidget

    from bebrow.ui.remove import RemoveDialog

    d = RemoveDialog(home)
    d.show()
    assert home.data.exists()

    shown = d.findChild(QTreeWidget)
    assert sum(shown.topLevelItem(i).childCount() for i in range(shown.topLevelItemCount())) == len(d.items)
    next(b for b in d.findChildren(QPushButton) if b.text() == "Remove everything").click()
    wait_until(lambda: d.report is not None, 8)
    assert not d.report.left and not home.data.exists()
