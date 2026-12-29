"""Removes every trace of BeBrow from a Mac or a Linux computer.

    python3 remove.py            shows what is there, asks, and removes it
    python3 remove.py --list     only shows it

Needs nothing but Python, so it works even when BeBrow itself does not start. BeBrow's own window for this is in
ui/remove.py. On Windows, "Remove BeBrow completely.exe" does this job.

It deletes only what is on the lists below, after checking every path, and never follows a link to another place.
"""

from __future__ import annotations

import fnmatch
import hashlib
import json
import os
import shutil
import socket
import sys
import tempfile
import time
from dataclasses import dataclass, field
from pathlib import Path

# What BeBrow itself makes in its data folder. Anything else there is someone else's and stays.
DATA = (
    "settings.json", "settings.json.*", "library.db", "library.db-*", "library.db.*", "import.db*", "session", "filters", "profile", "cache", "extensions", "Profiles",
    "apparmor-profile", "QtWebEngine", "dictionaries", "*.damaged", ".DS_Store",
)  # fmt: skip
# The files of the program when it runs from its own folder.
PROGRAM = (
    ".venv", "bebrow", "bench", "docs", "licenses", "packaging", "tests", "shared", "run.py", "requirements.txt", "pyproject.toml",
    "Start Bebrow.bat", "LICENSE", "README.md", "SECURITY.md", "CHANGELOG.md", "DECISIONS.md", "THIRD_PARTY_LICENSES.md", ".DS_Store",
    "build", "dist", "__pycache__", ".gitignore", ".github", "bebrow.egg-info",
)  # fmt: skip
NOT_TOUCHED = "Not touched: files you downloaded or saved, Python and pip's cache, Qt and anything else that other programs may use, and any GitHub repository."


class Refused(Exception):
    """A path that must not be deleted."""


@dataclass
class Item:
    path: Path
    size: int
    group: str
    within: Path


@dataclass
class Report:
    gone: list[Path] = field(default_factory=list)
    size: int = 0
    left: list[tuple[Path, str]] = field(default_factory=list)
    notes: list[str] = field(default_factory=list)


def size_of(path: Path) -> int:
    """Without following links."""
    try:
        if path.is_symlink() or not path.is_dir():
            return path.lstat().st_size
        return sum(size_of(Path(e.path)) for e in os.scandir(path))
    except OSError:
        return 0


def readable(n: int) -> str:
    return f"{max(1, round(n / 1024)) if n else 0} KB" if n < 1 << 20 else f"{n / (1 << 20):.0f} MB"


class Removal:
    def __init__(
        self,
        home: Path | None = None,
        platform: str = sys.platform,
        program: Path | None = None,
        data: Path | None = None,
    ) -> None:
        self.home = (home or Path.home()).absolute()
        self.mac = platform == "darwin"
        env = os.environ if home is None else {}
        lib = self.home / "Library"
        share = Path(env.get("XDG_DATA_HOME") or self.home / ".local/share")
        cache = Path(env.get("XDG_CACHE_HOME") or self.home / ".cache")
        self.config = Path(env.get("XDG_CONFIG_HOME") or self.home / ".config")
        self.data = data or (lib / "Application Support/Bebrow" if self.mac else share / "bebrow")
        self.program = program
        # Things outside the two folders: the whole of each belongs to BeBrow.
        self.others: list[tuple[Path, Path, str]] = (
            [
                (lib / "Caches/Bebrow", lib / "Caches", "Files kept by the engine"),
                (lib / "Caches/org.bebrow.Bebrow", lib / "Caches", "Files kept by the engine"),
                (lib / "HTTPStorages/org.bebrow.Bebrow", lib / "HTTPStorages", "Files kept by the engine"),
                (lib / "WebKit/org.bebrow.Bebrow", lib / "WebKit", "Files kept by the engine"),
                (lib / "Preferences/org.bebrow.Bebrow.plist", lib / "Preferences", "Notes that macOS keeps"),
                (
                    lib / "Saved Application State/org.bebrow.Bebrow.savedState",
                    lib / "Saved Application State",
                    "Notes that macOS keeps",
                ),
            ]
            if self.mac
            else [
                (share / "Bebrow", share, "Files kept by the engine"),
                (cache / "Bebrow", cache, "Files kept by the engine"),
                (cache / "bebrow", cache, "Files kept by the engine"),
                (share / "applications/bebrow.desktop", share / "applications", "Menu entry"),
                *(
                    (p, share / "applications", "Menu entry of a site")
                    for p in sorted((share / "applications").glob("bebrow-site-*.desktop"))
                ),
                (share / "icons/hicolor/256x256/apps/bebrow.png", share / "icons/hicolor/256x256/apps", "Menu entry"),
            ]
        )
        self.foreign: list[Path] = []
        self.notes: list[str] = []

    # -- what is there -------------------------------------------------------------------------------------------------

    def check(self, path: Path, within: Path) -> Path:
        """The path in its plain form. Raises when it must not be touched."""
        if not str(path).strip() or not path.is_absolute() or not within.is_absolute() or ".." in path.parts:
            raise Refused("the path is empty or not complete")
        # The place it lies in may be reached through a link of the system, such as /tmp on a Mac, but not through one inside BeBrow's folder.
        plain = path.parent.resolve() / path.name
        root = within.parent.resolve() / within.name
        theirs = [
            self.home,
            *(
                self.home / n
                for n in (
                    "Desktop",
                    "Documents",
                    "Downloads",
                    "Library",
                    "Applications",
                    "Pictures",
                    "Music",
                    "Movies",
                    "Videos",
                    ".config",
                    ".local",
                    ".local/share",
                    ".cache",
                )
            ),
        ]
        theirs += [
            Path(p)
            for p in (
                "/",
                "/usr",
                "/etc",
                "/bin",
                "/opt",
                "/var",
                "/tmp",
                "/Applications",
                "/Library",
                "/System",
                "/home",
                "/Users",
                "/root",
                "/Volumes",
                "/mnt",
                "/media",
            )
        ]
        for p in theirs:
            if plain == p or plain == p.resolve() or plain in p.parents:
                raise Refused("the path is one of your own or the system's folders")
        if plain != root and root not in plain.parents:
            raise Refused("the path is outside of BeBrow's folder")
        return plain

    def _own(self, folder: Path, names: tuple[str, ...], group: str) -> list[Item]:
        """The known things in one of BeBrow's folders. The rest is remembered as someone else's."""
        got = []
        for e in sorted(folder.iterdir()):
            if any(fnmatch.fnmatchcase(e.name, n) for n in names):
                got.append(Item(e, size_of(e), group, folder))
            else:
                self.foreign.append(e)
        return got

    def find(self) -> list[Item]:
        self.foreign, self.notes, got = [], [], []
        if self.data.is_symlink():
            self.notes.append(
                f"{self.data} is a link. Only the link is removed. What it leads to stays: {self.data.resolve()}"
            )
            got.append(Item(self.data, 0, "Your data", self.data.parent))
        elif self.data.is_dir():
            got += self._own(self.data, DATA, "Your data")
        for path, within, group in self.others:
            if path.exists() and self.data.exists() and path.samefile(self.data):
                continue  # where upper and lower case make no difference, these two are one folder
            if path.exists() or path.is_symlink():
                got.append(Item(path, size_of(path), group, within))
        note = Path(tempfile.gettempdir()) / "bebrow-error.txt"
        if note.exists():
            got.append(Item(note, size_of(note), "Temporary files", note.parent))
        got += self._program()
        return got

    @staticmethod
    def _in_repository(folder: Path) -> bool:
        return any((p / ".git").exists() for p in (folder, *folder.resolve().parents))

    def _program(self) -> list[Item]:
        p = self.program
        if p is None or not p.exists():
            return []
        if self.mac and p.suffix == ".app":
            return [Item(p, size_of(p), "The program", p.parent)]
        if not os.access(p, os.W_OK):
            self.notes.append(
                f"The program in {p} was installed for the whole computer, so it needs your password: sudo rm -r '{p}'"
            )
            return []
        if self._in_repository(p):
            self.notes.append(
                f"{p} belongs to a git repository, so it stays. Only the libraries that BeBrow put there are removed."
            )
            return [Item(p / ".venv", size_of(p / ".venv"), "The program", p)] if (p / ".venv").exists() else []
        if (p / "_internal/bebrow").is_dir():
            names: tuple[str, ...] = ("Bebrow", "_internal", "bebrow.png", "bebrow.desktop", "README.md", "remove.py")
        elif (p / "run.py").exists() and (p / "bebrow/app.py").exists():
            names = PROGRAM
        else:
            return []
        return self._own(p, names, "The program")

    # -- closing it -------------------------------------------------------------------------------------------------------

    def _call(self, message: dict | None) -> bool:
        """Is BeBrow open? With a message, tell it something."""
        name = "bebrow-" + hashlib.sha256(str(self.data.resolve()).encode()).hexdigest()[:20]
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as s:
            s.settimeout(2)
            try:
                s.connect(str(Path(tempfile.gettempdir()) / name))
                if message is not None:
                    s.sendall(json.dumps(message).encode() + b"\n")
                    s.recv(1)
            except OSError:
                return False
        return True

    def open(self) -> bool:
        return self._call(None)

    def close(self, seconds: float = 15) -> bool:
        """Ask it to save its tabs and end. True once it has."""
        self._call({"quit": True})
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            if not self.open():
                time.sleep(1)  # the engine's processes end a little later
                return True
            time.sleep(0.2)
        return False

    # -- removing ------------------------------------------------------------------------------------------------------------

    def run(self, items: list[Item]) -> Report:
        r = Report(notes=list(self.notes))
        for i in sorted(items, key=lambda i: i.group == "The program"):  # the program last
            try:
                path = self.check(i.path, i.within)
                self._delete(path, r)
                r.gone.append(path)
                r.size += i.size
            except Refused as e:
                r.left.append((i.path, str(e)))
            except OSError as e:
                r.left.append((i.path, e.strerror or str(e)))
        if not self.mac:
            self._forget_as_browser(r)
        for folder in (self.data, self.program):
            if folder and folder.is_dir() and not folder.is_symlink() and not self._in_repository(folder):
                try:
                    if not any(folder.iterdir()):
                        folder.rmdir()
                except OSError:
                    pass
        r.left += [(p, "not one of BeBrow's files") for p in self.foreign if p.exists()]
        if not self.mac and Path("/etc/apparmor.d/bebrow").exists():
            r.notes.append("You once allowed BeBrow's sandbox. To take that back: sudo rm /etc/apparmor.d/bebrow")
        return r

    def _delete(self, path: Path, r: Report) -> None:
        if path.is_symlink() or not path.is_dir():
            path.unlink(missing_ok=True)
            return
        trouble: list[tuple[str, BaseException]] = []

        def note(_f, p, e) -> None:
            trouble.append((p, e if isinstance(e, BaseException) else e[1]))

        # rmtree never follows a link, and refuses when it is given one.
        shutil.rmtree(path, **({"onexc": note} if sys.version_info >= (3, 12) else {"onerror": note}))
        if trouble:
            p, e = trouble[0]
            raise OSError(0, f"{getattr(e, 'strerror', None) or e} ({p})")

    def _forget_as_browser(self, r: Report) -> None:
        """Take BeBrow out of the lists of programs for links and web pages."""
        for file in (self.config / "mimeapps.list", self.home / ".local/share/applications/mimeapps.list"):
            try:
                old = file.read_text("utf-8")
            except OSError:
                continue
            new = []
            for line in old.splitlines(keepends=True):
                key, eq, value = line.partition("=")
                if eq and "bebrow.desktop" in value:
                    rest = [v for v in value.strip().split(";") if v and v != "bebrow.desktop"]
                    if not rest:
                        continue
                    line = f"{key}={';'.join(rest)};\n"
                new.append(line)
            if "".join(new) != old:
                file.write_text("".join(new), "utf-8")
                r.notes.append("BeBrow is no longer in the list of web browsers.")


def program_folder() -> Path | None:
    """Where this BeBrow runs from."""
    if getattr(sys, "frozen", False):
        exe = Path(sys.executable).resolve()
        return next((p for p in exe.parents if p.suffix == ".app"), exe.parent)
    here = Path(__file__).resolve().parent
    return here.parent if (here.parent / "run.py").exists() else None


def main(argv: list[str]) -> int:
    if os.name == "nt":
        print('On Windows, use "Remove BeBrow completely" in the Start menu.')
        return 1
    r = Removal(program=program_folder())
    items = r.find()
    if not items:
        print("Nothing of BeBrow was found on this computer.")
        return 0
    group = ""
    for i in items:
        if i.group != group:
            group = i.group
            print(f"\n{group}")
        print(f"  {readable(i.size):>8}  {i.path}")
    print()
    for n in r.notes:
        print(n)
    if r.foreign:
        print("These are not BeBrow's files and stay:", *r.foreign, sep="\n  ")
    print(NOT_TOUCHED)
    if "--list" in argv:
        return 0
    print("\nThis cannot be undone. If you want to keep your bookmarks, export them in BeBrow first.")
    if input('Type "remove" to delete all of this: ').strip().lower() != "remove":
        print("Nothing was changed.")
        return 0
    if r.open() and not r.close():
        print("BeBrow is still open. Close it and try again. Nothing was changed.")
        return 1
    done = r.run(items)
    print(f"\nRemoved {len(done.gone)} things, {readable(done.size)} in all.")
    for p, why in done.left:
        print(f"Still there: {p} ({why})")
    for n in done.notes:
        print(n)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
