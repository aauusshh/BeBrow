"""Spell checking. Qt WebEngine reads dictionaries in Chromium's own format (.bdic).

Linux distributions that build Qt WebEngine put them in one of the folders below. Where there are only ordinary Hunspell
dictionaries and Qt's tool to convert them, BeBrow converts the ones it needs. Without either, as on a Mac, there is the
American English one that comes with BeBrow.
"""

from __future__ import annotations

import contextlib
import locale
import os
import subprocess
from pathlib import Path

READY = (
    "/usr/share/qt6/qtwebengine_dictionaries", "/usr/share/qt/qtwebengine_dictionaries", "/usr/share/hunspell-bdic",
    "/usr/lib/qt6/qtwebengine_dictionaries", "/usr/lib64/qt6/qtwebengine_dictionaries",
)  # fmt: skip
PLAIN = ("/usr/share/hunspell", "/usr/share/myspell", "/usr/share/myspell/dicts")
TOOLS = (
    "/usr/lib/qt6/qwebengine_convert_dict", "/usr/lib64/qt6/qwebengine_convert_dict", "/usr/lib/qt6/libexec/qwebengine_convert_dict",
    "/usr/lib64/qt6/libexec/qwebengine_convert_dict", "/usr/lib/qt6/bin/qwebengine_convert_dict", "/usr/lib/x86_64-linux-gnu/qt6/libexec/qwebengine_convert_dict",
)  # fmt: skip


BUNDLED = Path(__file__).parent / "data" / "dictionaries"

found: list[str] = []  # what prepare() found, for the profiles and the settings window


def languages() -> list[str]:
    """The person's language first, then English."""
    mine = (
        os.environ.get("LC_ALL")
        or os.environ.get("LC_MESSAGES")
        or os.environ.get("LANG")
        or (locale.getlocale()[0] or "")
    ).split(".")[0]
    return list(dict.fromkeys(n.replace("_", "-") for n in (mine, "en-US") if n and n not in ("C", "POSIX")))


def _in(place: Path) -> list[str]:
    got = [
        v
        for n in languages()
        if (v := next((v for v in (n, n.replace("-", "_")) if (place / f"{v}.bdic").is_file()), ""))
    ]
    if got:
        os.environ["QTWEBENGINE_DICTIONARIES_PATH"] = str(place)
    return got


def prepare(folder: Path) -> list[str]:
    """Tells the engine where its dictionaries are, before it starts. Returns the languages it can check."""
    own = folder / "dictionaries"
    for place in (os.environ.get("QTWEBENGINE_DICTIONARIES_PATH", ""), *READY, str(own)):
        if place and (got := _in(Path(place))):
            return got
    tool = next((t for t in TOOLS if os.access(t, os.X_OK)), None)
    if not tool:
        return _in(BUNDLED)
    with contextlib.suppress(OSError):  # a full disk
        _translate(tool, own)
    return _in(own) or _in(BUNDLED)


def _translate(tool: str, own: Path) -> None:
    for n in languages():
        plain = next((p for d in PLAIN if (p := Path(d) / f"{n.replace('-', '_')}.dic").is_file()), None)
        if plain:
            own.mkdir(parents=True, exist_ok=True)
            to = own / f"{n}.bdic"
            done = subprocess.run([tool, str(plain), str(to)], capture_output=True, timeout=30, check=False)
            if done.returncode != 0 or not to.is_file() or not to.stat().st_size:
                to.unlink(missing_ok=True)
