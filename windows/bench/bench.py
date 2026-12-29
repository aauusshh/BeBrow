"""BeBrow and Chrome on the same Windows machine, measured from the outside in the same way.

    python bench.py start  --bebrow Bebrow.exe --out results    # cold and warm starts, 10 of each
    python bench.py memory --bebrow Bebrow.exe --out results    # memory and idle processor time with 10 and 30 tabs
    python bench.py real   --bebrow Bebrow.exe --out results    # the same with real sites from sites.txt
    python bench.py left   --bebrow Bebrow.exe --out results    # the same sites, left alone for two and a half hours
    python bench.py music  --bebrow Bebrow.exe --older 0.2.1/Bebrow.exe --out results    # a page that plays music for a while

How each number is made:

* window     from starting the program until its window is on the screen, its toolbar is drawn, and it answers Windows.
             The toolbar counts as drawn once a strip across it shows more than one colour.
* page       from starting the program with an address until that page has loaded and been drawn. The page itself reports it.
* cold       every file is dropped from Windows' file cache first, as after switching the computer on.
* warm       the program ran a moment ago. No process of it is left. All warm starts come before the cold ones.
* memory     private bytes of all processes of the program, 20 seconds after the last tab was opened.
* idle CPU   processor time of all its processes over 20 seconds without touching anything, as a share of one core.

* music      one page that plays a song over and over and keeps changing, as a music site does. Measured in front, then beside
             another program that is in use, then behind a new tab, then with the window minimised, each after two minutes. "Task Manager" is the private working set, the
             figure Windows shows there. Chrome, Edge and Brave take part when they are there. It is a page made for this.
             With --page it is the start page of a site instead, such as https://open.spotify.com, which plays nothing.

* left       real sites, looked at after the last one was opened and again and again over the next hours, with nobody touching anything.
             Chrome's Memory Saver is on its strongest setting, Maximum, and Brave and Edge are as they come. These three free a
             tab only after a long time, so the figure of the first minutes says little about them. --only names the ones to run.

Both programs get a folder of their own that has been used once before, so the first start with its one-time work is not counted.
Test sites: names ending in .test lead to this computer through the hosts file (needs an administrator, so a throw-away machine).
"""

from __future__ import annotations

import argparse
import contextlib
import ctypes
import json
import math
import os
import random
import shutil
import statistics
import struct
import subprocess
import sys
import tempfile
import time
from ctypes import wintypes as w
from pathlib import Path

import psutil

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent.parent / "shared")]
import testsite  # noqa: E402

CHROME = [r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"]
BRAVE = [r"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe", str(Path(os.environ.get("LOCALAPPDATA", "")) / r"BraveSoftware\Brave-Browser\Application\brave.exe")]
EDGE = [r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"]
user, gdi, kernel, ntdll, advapi = (ctypes.WinDLL(n, use_last_error=True) for n in ("user32", "gdi32", "kernel32", "ntdll", "advapi32"))
user.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
P, N = ctypes.c_void_p, ctypes.c_int
for f, back, a in ((user.GetDC, P, [P]), (user.ReleaseDC, N, [P, P]), (gdi.CreateCompatibleDC, P, [P]), (gdi.CreateCompatibleBitmap, P, [P, N, N]), (gdi.SelectObject, P, [P, P]),
                (gdi.BitBlt, N, [P, N, N, N, N, P, N, N, w.DWORD]), (gdi.GetDIBits, N, [P, P, w.UINT, w.UINT, P, P, w.UINT]), (gdi.DeleteObject, N, [P]), (gdi.DeleteDC, N, [P])):  # fmt: skip
    f.restype, f.argtypes = back, a
EACH = ctypes.WINFUNCTYPE(ctypes.c_int, ctypes.c_void_p, ctypes.c_void_p)
for f, a in ((user.EnumWindows, [EACH, ctypes.c_void_p]), (user.GetClassNameW, [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int]), (user.IsWindowVisible, [ctypes.c_void_p]),
             (user.GetWindowRect, [ctypes.c_void_p, ctypes.c_void_p]), (user.SendMessageTimeoutW, [ctypes.c_void_p, w.UINT, ctypes.c_void_p, ctypes.c_void_p, w.UINT, w.UINT, ctypes.c_void_p]),
             (user.PostMessageW, [ctypes.c_void_p, w.UINT, ctypes.c_void_p, ctypes.c_void_p]), (user.GetWindowThreadProcessId, [ctypes.c_void_p, ctypes.c_void_p])):  # fmt: skip
    f.argtypes = a


def drop_file_cache() -> None:
    """What RAMMap calls "empty standby list": Windows forgets the files it kept in memory."""

    class Luid(ctypes.Structure):
        _fields_ = [("n", w.DWORD), ("low", w.DWORD), ("high", w.LONG), ("attributes", w.DWORD)]

    token = ctypes.c_void_p()
    kernel.GetCurrentProcess.restype = ctypes.c_void_p
    advapi.OpenProcessToken.argtypes = [ctypes.c_void_p, w.DWORD, ctypes.c_void_p]
    advapi.OpenProcessToken(kernel.GetCurrentProcess(), 0x28, ctypes.byref(token))
    p = Luid(1, 0, 0, 2)
    advapi.LookupPrivilegeValueW(None, "SeProfileSingleProcessPrivilege", ctypes.byref(p, 4))
    advapi.AdjustTokenPrivileges.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p, w.DWORD, ctypes.c_void_p, ctypes.c_void_p]
    advapi.AdjustTokenPrivileges(token, 0, ctypes.byref(p), 0, None, None)
    for what in (2, 3, 4):  # empty working sets, write out changed pages, drop the standby list
        command = ctypes.c_int(what)
        r = ntdll.NtSetSystemInformation(80, ctypes.byref(command), 4)
        if r and what == 4:
            raise SystemExit(f"the file cache cannot be dropped (0x{r & 0xFFFFFFFF:X}); run as administrator")


def colours(x: int, y: int, wide: int, high: int) -> set[int]:
    """The colours on a piece of the screen, copied in one go. Asking for single points takes a sixtieth of a second each."""
    screen = user.GetDC(None)
    memory = gdi.CreateCompatibleDC(screen)
    picture = gdi.CreateCompatibleBitmap(screen, wide, high)
    old = gdi.SelectObject(memory, picture)
    gdi.BitBlt(memory, 0, 0, wide, high, screen, x, y, 0x00CC0020)
    gdi.SelectObject(memory, old)
    about = (ctypes.c_uint32 * 10)(40, wide, high & 0xFFFFFFFF, 1 | 32 << 16, 0, 0, 0, 0, 0, 0)
    bits = (ctypes.c_uint32 * (wide * high))()
    gdi.GetDIBits(memory, picture, 0, high, bits, about, 0)
    gdi.DeleteObject(picture)
    gdi.DeleteDC(memory)
    user.ReleaseDC(None, screen)
    return {b & 0xFFFFFF for b in bits}


class Program:
    def __init__(self, name: str, exe: str, rest: list[str], window: str) -> None:
        self.name, self.exe, self.window = name, exe, window
        self.folder = Path(tempfile.mkdtemp(prefix=f"bench-{name}-"))
        self.rest = [r.format(folder=self.folder) for r in rest]
        self.image = Path(exe).name.lower()

    def run(self, *more: str) -> subprocess.Popen:
        return subprocess.Popen([self.exe, *self.rest, *more], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def windows(self) -> list[int]:
        got: list[int] = []
        name = ctypes.create_unicode_buffer(80)

        def each(h, _l):
            if user.IsWindowVisible(h):
                user.GetClassNameW(h, name, 80)
                if name.value == self.window:
                    pid = w.DWORD()
                    user.GetWindowThreadProcessId(h, ctypes.byref(pid))
                    got.append(h)
            return 1

        user.EnumWindows(EACH(each), None)
        return got

    def processes(self) -> list[psutil.Process]:
        """All processes that use this folder, and their children."""
        found: dict[int, psutil.Process] = {}
        for p in psutil.process_iter(["name", "cmdline"]):
            if str(self.folder).lower() in " ".join(p.info["cmdline"] or []).lower() and p.pid != os.getpid():
                found[p.pid] = p
                try:
                    found.update({c.pid: c for c in p.children(recursive=True)})
                except psutil.Error:
                    pass
        return list(found.values())

    def quit(self) -> None:
        for h in self.windows():
            user.PostMessageW(h, 0x10, None, None)
        end = time.monotonic() + 12
        gone = 0  # a process that Windows is just moving about in memory can be missing from the list for a moment
        while time.monotonic() < end and gone < 3:
            gone = 0 if self.processes() else gone + 1
            time.sleep(0.2)
        for p in self.processes():
            try:
                p.kill()
            except psutil.Error:
                pass
        time.sleep(0.5)

    def drawn(self) -> bool:
        """The window is on the screen, its toolbar has something in it, and it answers."""
        for h in self.windows():
            r = w.RECT()
            user.GetWindowRect(h, ctypes.byref(r))
            if r.right - r.left < 300:
                continue
            seen = colours(r.left + 14, r.top + 54, 136, 12)  # through the buttons and the address field of both programs
            answer = ctypes.c_void_p()
            if len(seen) > 3 and user.SendMessageTimeoutW(h, 0, None, None, 2, 40, ctypes.byref(answer)):
                return True
        return False


def programs(args) -> list[Program]:
    chrome = next((c for c in CHROME if Path(c).exists()), None)
    got = [Program("bebrow", str(Path(args.bebrow).resolve()), ["--data-dir={folder}"], "BebrowWindow")]
    (got[0].folder / "settings.json").write_text(json.dumps({"auto_update_lists": False, "check_updates": False, "welcomed": True}))
    if chrome:
        got.append(Program("chrome", chrome, ["--user-data-dir={folder}", "--no-first-run", "--no-default-browser-check"], "Chrome_WidgetWin_1"))
    return got


def steps(p: Program, site: testsite.Server, cold: bool) -> str:
    """Where the time of a start of BeBrow goes, as BeBrow itself notes it."""
    if cold:
        drop_file_cache()
        time.sleep(1.5)
    note = p.folder / "trace.txt"
    note.unlink(missing_ok=True)
    p.run(f"--trace={note}", f"http://127.0.0.1:{site.port}/start")
    end = time.monotonic() + 30
    while not note.exists() and time.monotonic() < end:
        time.sleep(0.1)
    time.sleep(1)
    p.quit()
    return note.read_text() if note.exists() else "nothing"


def what_runs(p: Program, started: subprocess.Popen) -> str:
    """For a start that takes far too long: is the program waiting, reading, or gone?"""
    if args_picture:
        with contextlib.suppress(ImportError, OSError):
            from PIL import ImageGrab

            ImageGrab.grab().save(Path(args_picture) / f"slow-{p.name}-{time.time():.0f}.png")
    got = []
    for x in p.processes():
        with contextlib.suppress(psutil.Error):
            c, io = x.cpu_times(), x.io_counters()
            got.append(f"{x.name()} {x.pid} {x.status()} for {time.time() - x.create_time():.0f} s, {c.user + c.system:.1f} s of work, {io.read_bytes >> 20} MB read, {x.num_threads()} threads")
    wrong = p.folder / "error.txt"
    return f"exit code {started.poll()}, {len(p.windows())} windows; " + "; ".join(got) + (wrong.read_text() if wrong.exists() else "")


def one_start(p: Program, site: testsite.Server, cold: bool) -> dict[str, float]:
    if cold:
        drop_file_cache()
        time.sleep(1.5)
    site.log.reset()
    t = time.perf_counter()
    at = time.time()
    started = p.run(f"http://127.0.0.1:{site.port}/start")
    window = page = 0.0
    told = False
    while time.perf_counter() - t < 150 and not (window and page):
        if not told and time.perf_counter() - t > 40:
            told = True
            print(f"  {p.name} is not there after 40 s: {what_runs(p, started)}", flush=True)
        if not window and p.drawn():
            window = time.perf_counter() - t
        with site.log.lock:
            if site.log.loaded:
                page = site.log.loaded[0][0] - at
        time.sleep(0.004)
    time.sleep(1.2)
    p.quit()
    return {"window": round(window * 1000), "page": round(page * 1000)}


def start(args) -> dict:
    site = testsite.Server().start()
    site.pages["/start"] = ("text/html", b"<!doctype html><title>start</title><h1>Hello</h1><script>addEventListener('load',()=>requestAnimationFrame(()=>setTimeout(()=>fetch('/loaded?h=start'),0)))</script>")
    all_ = programs(args)
    for p in all_:  # time for everything a program does only once, before anything counts
        p.run(f"http://127.0.0.1:{site.port}/start")
        time.sleep(args.settle)
        p.quit()
        one_start(p, site, False)
    got: dict = {p.name: {"warm": [], "cold": []} for p in all_}
    for kind, runs in (("warm", args.runs), ("cold", args.cold)):
        for _ in range(runs):
            random.shuffle(all_)  # so that neither always follows the other
            for p in all_:
                got[p.name][kind].append(one_start(p, site, kind == "cold"))
    bebrow = next(p for p in all_ if p.name == "bebrow")
    for kind in ["warm"] * 4 + ["cold"] * (args.cold > 0):
        print(f"steps of a {kind} start:\n{steps(bebrow, site, kind == 'cold')}", flush=True)
    for name, kinds in got.items():
        for kind, runs in kinds.items():
            if not runs:
                continue
            for what in ("window", "page"):
                v = [r[what] or 150_000 for r in runs]  # one that never came counts as the slowest, not as the fastest
                print(f"{name:8} {kind:5} {what:7} median {statistics.median(v):6.0f} ms   {min(v)} to {max(v)}", flush=True)
    return got


def measure(p: Program, urls: list[str], settle: float, idle: float) -> dict:
    p.run(urls[0])
    end = time.monotonic() + 30
    while not p.windows() and time.monotonic() < end:
        time.sleep(0.1)
    time.sleep(4)
    for u in urls[1:]:
        p.run(u)
        time.sleep(args_pace)
    time.sleep(settle)
    ps = p.processes()

    def private() -> list[int]:
        got = []
        for x in p.processes():
            try:
                got.append(x.memory_info().private)
            except psutil.Error:
                pass
        return got

    memory = sum(private())

    # Look again and again: the time of a process that ends or begins meanwhile must count too.
    first: dict[tuple, float] = {}
    last: dict[tuple, float] = {}

    def look(beginning: bool = False) -> None:
        for x in p.processes():
            try:
                c, who = x.cpu_times(), (x.pid, x.create_time())
                last[who] = c.user + c.system
                first.setdefault(who, last[who] if beginning else 0.0)
            except psutil.Error:
                pass

    look(True)
    t = time.monotonic()
    while time.monotonic() - t < idle:
        time.sleep(1)
        look()
    share = 100 * sum(last[w] - first[w] for w in last) / (time.monotonic() - t)
    later = private()
    print(f"  {p.name}, {len(urls)} tabs, {idle:.0f} s later: {sum(later) >> 20} MB = {sorted((m >> 20 for m in later), reverse=True)}", flush=True)
    if args_picture:
        try:
            from PIL import ImageGrab  # only for looking at, not needed for the numbers

            ImageGrab.grab().save(Path(args_picture) / f"bench-{p.name}-{len(urls)}.png")
        except ImportError:
            pass
    p.quit()
    return {"tabs": len(urls), "processes": len(ps), "memory_mb": round(memory / 2**20), "idle_cpu_percent": round(share, 1)}


args_pace = 1.0
args_picture = ""


def memory(args) -> dict:
    hosts = Path(os.environ["SystemRoot"]) / "System32/drivers/etc/hosts"
    names = [testsite.site_host(i) for i in range(30)] + sorted({u.split("/")[2] for u in testsite.AD_SCRIPTS + testsite.TRACKERS})
    was = hosts.read_text()
    hosts.write_text(was + "\n" + "\n".join(f"127.0.0.1 {n}" for n in names) + "\n")
    subprocess.run(["ipconfig", "/flushdns"], capture_output=True)
    site = testsite.Server(80).start()
    got: dict = {}
    try:
        for count in args.tabs:
            for p in programs(args):
                r = measure(p, testsite.site_urls(count), 20, 20)
                got.setdefault(p.name, []).append(r)
                print(p.name, r, flush=True)
                shutil.rmtree(p.folder, ignore_errors=True)
    finally:
        hosts.write_text(was)
        site.stop()
    return got


def real(args) -> dict:
    urls = [u for u in (HERE / "sites.txt").read_text().split() if u.startswith("http")]
    got: dict = {}
    for count in args.tabs:
        for p in programs(args):
            r = measure(p, urls[:count], 25, 20)
            got.setdefault(p.name, []).append(r)
            print(p.name, r, flush=True)
            shutil.rmtree(p.folder, ignore_errors=True)
    return got


def left(args) -> dict:
    urls = [u for u in (HERE / "sites.txt").read_text().split() if u.startswith("http")]
    all_ = programs(args)
    for p in all_:
        if p.name == "chrome":  # what the settings page writes: Memory Saver on, and Maximum
            (p.folder / "Default").mkdir()
            (p.folder / "Default" / "Preferences").write_text("{}")
            (p.folder / "Local State").write_text(json.dumps({"performance_tuning": {"high_efficiency_mode": {"state": 2, "aggressiveness": 2}}}))
    for name, places in (("brave", [args.brave, *BRAVE]), ("edge", EDGE)):
        if found := next((b for b in places if b and Path(b).exists()), None):
            all_.append(Program(name, found, ["--user-data-dir={folder}", "--no-first-run", "--no-default-browser-check"], "Chrome_WidgetWin_1"))
    got: dict = {}
    for count in args.tabs:
        for p in [p for p in all_ if not args.only or p.name in args.only]:
            p.run(urls[0])
            time.sleep(8)
            for u in urls[1:count]:
                p.run(u)
                time.sleep(3)
            began, looks = time.monotonic(), got.setdefault(p.name, {}).setdefault(str(count), {})
            for minute in args.minutes:
                time.sleep(max(0, minute * 60 - (time.monotonic() - began)))
                private = shown = busy = pages = 0
                for x in p.processes():
                    with contextlib.suppress(psutil.Error):
                        m = x.memory_full_info()
                        private, shown, pages = private + m.private, shown + m.uss, pages + ("--type=renderer" in x.cmdline())
                        busy += sum(x.cpu_times()[:2])
                looks[str(minute)] = {"private_mb": private >> 20, "task_manager_mb": shown >> 20, "page_processes": pages}
                print(f"{p.name:8} {count} tabs, {minute:4g} min: {private >> 20:6} MB private, {shown >> 20:6} MB in Task Manager, {pages} page processes, {busy:.0f} s of processor time so far", flush=True)
            if p.name == "chrome":
                with contextlib.suppress(OSError, ValueError, KeyError):
                    print("  Memory Saver as Chrome keeps it:", json.loads((p.folder / "Local State").read_text())["performance_tuning"]["high_efficiency_mode"], flush=True)
            p.quit()
            shutil.rmtree(p.folder, ignore_errors=True)
    return got


def song(seconds: int = 20) -> bytes:
    """Two quiet tones as a WAV file, 8,000 samples a second."""
    n = 8000 * seconds
    data = bytes(128 + int(20 * math.sin(i * 0.35) + 12 * math.sin(i * 0.21)) for i in range(n))
    head = b"RIFF" + struct.pack("<I", 36 + n) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, 8000, 8000, 1, 8)
    return head + b"data" + struct.pack("<I", n) + data


PLAYER = b"""<!doctype html><meta charset=utf-8><title>player</title>
<style>body{font:15px sans-serif;margin:0} .row{display:flex;gap:12px;padding:6px 20px} canvas{width:48px;height:48px} #bar{height:4px;background:#393}</style>
<div id=bar></div><div id=list></div><audio id=a src=/song.wav autoplay loop></audio><script>
const list = document.getElementById("list"), bar = document.getElementById("bar");
let n = 0; const words = [];
function row() {
  const r = document.createElement("div"); r.className = "row";
  const c = document.createElement("canvas"); c.width = c.height = 300;
  const g = c.getContext("2d"); g.fillStyle = `hsl(${n * 37 % 360} 40% 50%)`; g.fillRect(0, 0, 300, 300);
  const t = document.createElement("span"); t.textContent = "Song number " + ++n;
  r.append(c, t); list.append(r); if (list.children.length > 60) list.firstChild.remove();
  words.push({ n, text: "a line of the words of this song ".repeat(200) }); if (words.length > 400) words.shift();
}
for (let i = 0; i < 40; i++) row();
setInterval(row, 700);
(function draw() { const a = document.getElementById("a"); bar.style.width = 100 * a.currentTime / (a.duration || 1) + "%"; requestAnimationFrame(draw); })();
setInterval(() => fetch("/beat?" + Math.round(document.getElementById("a").currentTime * 10) + "&" + n), 5000);
</script>"""


def music(args) -> dict:
    site = testsite.Server().start()
    site.pages["/song.wav"] = ("audio/wav", song())
    site.pages["/player"] = ("text/html", PLAYER)
    site.pages["/beat"] = ("text/plain", b"")
    site.pages["/other"] = ("text/html", b"<!doctype html><title>other</title><h1>Another page</h1>")
    all_ = programs(args)
    more = [("older", args.older)] if args.older else []
    for name, exe in more:
        all_.append(Program(name, str(Path(exe).resolve()), ["--data-dir={folder}"], "BebrowWindow"))
    for p in all_:
        if p.window == "BebrowWindow":  # sound without a click, and nothing that comes in between
            (p.folder / "settings.json").write_text(json.dumps({"auto_update_lists": False, "check_updates": False, "welcomed": True, "sound_needs_click": False}))
        else:
            p.rest.append("--autoplay-policy=no-user-gesture-required")
    for name, places in (("brave", [args.brave, *BRAVE]), ("edge", EDGE)):
        if found := next((b for b in places if b and Path(b).exists()), None):
            all_.append(Program(name, found, ["--user-data-dir={folder}", "--no-first-run", "--no-default-browser-check", "--autoplay-policy=no-user-gesture-required"], "Chrome_WidgetWin_1"))
    random.shuffle(all_)
    player = args.page or f"http://127.0.0.1:{site.port}/player"
    got: dict = {}

    def note(p: Program, when: str) -> None:
        private = shown = 0
        for x in p.processes():
            with contextlib.suppress(psutil.Error):
                m = x.memory_full_info()
                private, shown = private + m.private, shown + m.uss
        with site.log.lock:
            beats = [path for _host, path in site.log.requests if path.startswith("/beat")]
        got.setdefault(p.name, {})[when] = {"private_mb": private >> 20, "task_manager_mb": shown >> 20, "beats": len(beats)}
        print(f"{p.name:8} {when:10} {private >> 20:5} MB private, {shown >> 20:5} MB in Task Manager, {len(beats)} signs of life, {beats[-1:]}", flush=True)
        with contextlib.suppress(ImportError, OSError):
            from PIL import ImageGrab

            ImageGrab.grab().save(Path(args.out) / f"music-{p.name}-{when.replace(' ', '-')}.png")

    for p in all_:
        site.log.reset()
        p.run(player)
        time.sleep(args.stay)
        note(p, "in front")
        other = subprocess.Popen([sys.executable, "-c", "import tkinter as t;r=t.Tk();r.title('other');r.geometry('400x300+600+400');r.after(300,r.focus_force);r.mainloop()"])
        time.sleep(3)
        if user.GetForegroundWindow() in p.windows():
            print(f"{p.name} is still the program in use", flush=True)
        time.sleep(args.stay)
        note(p, "beside")
        other.kill()
        p.run(f"http://127.0.0.1:{site.port}/other")
        time.sleep(args.stay)
        note(p, "behind")
        for h in p.windows():
            user.PostMessageW(h, 0x112, 0xF020, None)  # minimise
        time.sleep(args.stay)
        note(p, "minimised")
        p.quit()
        shutil.rmtree(p.folder, ignore_errors=True)
    site.stop()
    return got


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("what", choices=("start", "memory", "real", "left", "music"))
    ap.add_argument("--bebrow", required=True)
    ap.add_argument("--out", default=".")
    ap.add_argument("--runs", type=int, default=10, help="warm starts of each program")
    ap.add_argument("--cold", type=int, default=10, help="cold starts of each program")
    ap.add_argument("--settle", type=float, default=30, help="how long each program runs once before anything counts")
    ap.add_argument("--tabs", type=int, nargs="+", default=[10, 30])
    ap.add_argument("--older", default="", help="music: an older Bebrow.exe to put beside it")
    ap.add_argument("--brave", default="", help="left and music: where brave.exe is, if it is not installed")
    ap.add_argument("--only", nargs="*", default=[], help="left: only these programs")
    ap.add_argument("--minutes", type=float, nargs="+", default=[1, 15, 60, 130, 150], help="left: when to look")
    ap.add_argument("--page", default="", help="music: the address of a site in place of the page made for this")
    ap.add_argument("--stay", type=float, default=120, help="music: seconds before each look")
    a = ap.parse_args()
    args_picture = a.out
    Path(a.out).mkdir(parents=True, exist_ok=True)
    result = {"start": start, "memory": memory, "real": real, "left": left, "music": music}[a.what](a)
    (Path(a.out) / f"bench-{a.what}.json").write_text(json.dumps(result, indent=1))
