#!/usr/bin/env python3
"""Start BeBrow. The first time, this also fetches the libraries it needs.

    python run.py                 start the browser
    python run.py example.org     start and open an address
    python run.py --check         only set up, do not start
    python run.py --update        fetch the newest engine, with its security fixes
    python run.py --install       put BeBrow into the menu of programs (Linux)
    python run.py --remove        show everything of BeBrow on this computer, and delete it if you agree

Everything is installed into a folder named .venv next to this file, not into
your system. Deleting that folder undoes it.

On Linux, when your distribution has PySide6 6.10 or newer with its web engine installed, that one is used. It plays more
kinds of video (H.264 and AAC), because distributions build it with their own media libraries, and it is updated with your
system. An older one is left alone, because its engine lacks years of security fixes. To decide yourself, set BEBROW_QT to
"system" or "own" before the first start.
"""

from __future__ import annotations

import os
import platform
import shutil
import subprocess
import sys
import venv
from pathlib import Path

HERE = Path(__file__).resolve().parent
ENV = HERE / ".venv"
WINDOWS = os.name == "nt"
PYTHON = ENV / ("Scripts/python.exe" if WINDOWS else "bin/python")
STAMP = ENV / "bebrow-ready.txt"


def usable(python: str) -> bool:
    test = "import PySide6.QtWebEngineWidgets, psutil"
    return subprocess.run([python, "-c", test], capture_output=True, check=False).returncode == 0


def system_engine() -> bool:
    """Does this Linux bring a PySide6 that is new enough? PySide6 from PyPI has no H.264 and no AAC."""
    choice = os.environ.get("BEBROW_QT", "")
    if not sys.platform.startswith("linux") or choice == "own":
        return False
    test = "import PySide6, PySide6.QtWebEngineWidgets; print(PySide6.__version__)"
    done = subprocess.run([sys.executable, "-c", test], capture_output=True, text=True, check=False)
    try:
        found = tuple(map(int, done.stdout.strip().split(".")[:2])) if done.returncode == 0 else ()
    except ValueError:
        return False
    if found and found < (6, 10) and choice != "system":
        print(
            f"Your system has Qt {found[0]}.{found[1]}. BeBrow does not use it, because its web engine is old. It would play more kinds"
            " of video: if that matters more to you, run this again with BEBROW_QT=system."
        )
        return False
    return bool(found)


def install() -> None:
    """A menu entry and an icon for this person. "--remove" takes them away again."""
    if not sys.platform.startswith("linux"):
        sys.exit("This is for Linux. On a Mac, drag BeBrow.app into Applications.")
    set_up()
    share = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share")
    icon = share / "icons/hicolor/256x256/apps/bebrow.png"
    icon.parent.mkdir(parents=True, exist_ok=True)
    icon.write_bytes((HERE / "packaging/bebrow.png").read_bytes())
    entry = (HERE / "packaging/linux/bebrow.desktop").read_text("utf-8")
    command = f'"{sys.executable}" "{HERE / "run.py"}"'
    entry = entry.replace("/opt/Bebrow/Bebrow", command).replace("/opt/Bebrow/bebrow.png", "bebrow")
    file = share / "applications/bebrow.desktop"
    file.parent.mkdir(parents=True, exist_ok=True)
    file.write_text(entry, "utf-8")
    if tool := shutil.which("update-desktop-database"):
        subprocess.run([tool, str(file.parent)], capture_output=True, check=False)
    print("BeBrow is in the menu of programs now.")


def remove(args: list[str]) -> None:
    """With BeBrow's own window if that still works, otherwise here in the terminal."""
    python = str(PYTHON) if PYTHON.exists() else sys.executable
    if usable(python) and (sys.platform == "darwin" or os.environ.get("DISPLAY") or os.environ.get("WAYLAND_DISPLAY")):
        sys.exit(subprocess.run([python, "-m", "bebrow", "--remove", *args], cwd=HERE, check=False).returncode)
    sys.exit(subprocess.run([sys.executable, str(HERE / "bebrow/remove.py"), *args], check=False).returncode)


def update() -> None:
    """BeBrow never updates itself. This fetches the newest Qt that requirements.txt allows."""
    if not PYTHON.exists():
        set_up()
        return
    command = [str(PYTHON), "-m", "pip", "install", "--disable-pip-version-check", "--upgrade"]
    if subprocess.run([*command, "-r", str(HERE / "requirements.txt")], check=False).returncode:
        sys.exit("The update did not work. Check the internet connection. BeBrow still runs as before.")


def set_up() -> str:
    """The Python to run BeBrow with, creating its own environment when needed."""
    if sys.version_info < (3, 10):  # noqa: UP036  (this file may be started with any Python)
        sys.exit("BeBrow needs Python 3.10 or newer. Get it from https://www.python.org/downloads/")
    if WINDOWS and platform.machine() == "ARM64":
        sys.exit("BeBrow cannot run here: Qt has no web engine for Windows on ARM processors.")
    wanted = (HERE / "requirements.txt").read_text("utf-8")
    if PYTHON.exists() and STAMP.exists() and STAMP.read_text("utf-8") == wanted:
        return str(PYTHON)
    ours = not sys.platform.startswith("linux") or sys.prefix != sys.base_prefix  # the system's own is judged below
    if ours and not ENV.exists() and usable(sys.executable):  # already installed, for example by a developer
        return sys.executable
    system = system_engine()
    print(
        "First start: using the Qt of your system and fetching two small libraries."
        if system
        else "First start: fetching Qt and the other libraries (about 270 MB, more on a Mac). This happens once.",
        flush=True,
    )
    if not PYTHON.exists():
        try:
            venv.create(ENV, with_pip=True, system_site_packages=system)
        except (subprocess.CalledProcessError, OSError) as e:
            sys.exit(f"Could not create {ENV}: {e}\nOn Debian and Ubuntu, install the package python3-venv first.")
    needed = [n for n in wanted.split() if not (system and n.startswith("PySide6"))]
    done = subprocess.run([str(PYTHON), "-m", "pip", "install", "--disable-pip-version-check", *needed], check=False)
    if done.returncode:
        hint = "" if sys.version_info < (3, 16) else " This Python may be too new for them: version 3.13 works."
        sys.exit(f"The libraries could not be installed. Check the internet connection and run this again.{hint}")
    STAMP.write_text(wanted, "utf-8")
    return str(PYTHON)


def main() -> None:
    args = sys.argv[1:]
    if args == ["--update"]:
        update()
        print("Up to date.")
        return
    if args[:1] == ["--remove"]:
        remove(args[1:])
    if args == ["--install"]:
        install()
        return
    python = set_up()
    if args == ["--check"]:
        print("Ready.")
        return
    command = [python, "-m", "bebrow", *args]
    if WINDOWS:
        quiet = Path(python).with_name("pythonw.exe")  # no console window behind the browser
        if quiet.exists() and not {"--help", "-h", "--version"} & set(args):
            command[0] = str(quiet)
            subprocess.Popen(command, cwd=HERE)
            return
        sys.exit(subprocess.run(command, cwd=HERE, check=False).returncode)
    os.chdir(HERE)
    os.execv(python, command)


if __name__ == "__main__":
    main()
