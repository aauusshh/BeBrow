"""Bebrow and Chrome on the same Windows machine, measured from the outside in the same way.

    python bench.py start  --bebrow Bebrow.exe --out results    # cold and warm starts, 10 of each
    python bench.py memory --bebrow Bebrow.exe --out results    # memory and idle processor time with 10 and 30 tabs
    python bench.py real   --bebrow Bebrow.exe --out results    # the same with real sites from sites.txt

How each number is made:

* window     from starting the program until its window is on the screen, its toolbar is drawn, and it answers Windows.
             The toolbar counts as drawn once a strip across it shows more than one colour.
* page       from starting the program with an address until that page has loaded and been drawn. The page itself reports it.
* cold       every file is dropped from Windows' file cache first, as after switching the computer on.
* warm       the program ran a moment ago. No process of it is left. All warm starts come before the cold ones.
* memory     private bytes of all processes of the program, 20 seconds after the last tab was opened.
* idle CPU   processor time of all its processes over 20 seconds without touching anything, as a share of one core.

Both programs get a folder of their own that has been used once before, so the first start with its one-time work is not counted.
Test sites: names ending in .test lead to this computer through the hosts file (needs an administrator, so a throw-away machine).
"""

from __future__ import annotations

import argparse
import contextlib
import ctypes
import json
import os
import random
import shutil
import statistics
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
    """Where the time of a start of Bebrow goes, as Bebrow itself notes it."""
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


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("what", choices=("start", "memory", "real"))
    ap.add_argument("--bebrow", required=True)
    ap.add_argument("--out", default=".")
    ap.add_argument("--runs", type=int, default=10, help="warm starts of each program")
    ap.add_argument("--cold", type=int, default=10, help="cold starts of each program")
    ap.add_argument("--settle", type=float, default=30, help="how long each program runs once before anything counts")
    ap.add_argument("--tabs", type=int, nargs="+", default=[10, 30])
    a = ap.parse_args()
    args_picture = a.out
    result = {"start": start, "memory": memory, "real": real}[a.what](a)
    Path(a.out).mkdir(parents=True, exist_ok=True)
    (Path(a.out) / f"bench-{a.what}.json").write_text(json.dumps(result, indent=1))
