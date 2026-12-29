"""Compare BeBrow with Chrome or Chromium on the same machine and the same pages.

    python bench/run_bench.py                         # built-in test pages, 10 and 30 tabs
    python bench/run_bench.py --urls my-sites.txt     # your own list of addresses
    python bench/run_bench.py --chrome "C:/.../chrome.exe" --tabs 10

What is measured, for every program in the same way:

* memory   added up over all its processes after the last tab has loaded and things have settled.
           Linux: proportional set size (PSS), so shared pages count once.
           Windows and macOS: private memory (USS), because PSS does not exist there.
* idle CPU processor time used by all its processes while nobody touches it, as a share of one core.
* start    from launching the program with one address until that page has loaded and drawn.

Both programs open tabs the way a person's other programs would: by being started again with an
address, which the running copy picks up.  Each run uses a new, empty profile.
"""

from __future__ import annotations

import argparse
import json
import os
import platform
import shutil
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

import psutil

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT.parent / "shared"))

import testsite  # noqa: E402

CHROME_PLACES = [
    "google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    "/Applications/Chromium.app/Contents/MacOS/Chromium",
]  # fmt: skip

# BeBrow settings per configuration. "bebrow" is exactly what a new user gets.
CONFIGS = {
    "bebrow": {},
    "bebrow-no-sleep": {"sleep_enabled": False},
    "bebrow-plain": {"sleep_enabled": False, "blocking": False, "block_third_party_cookies": False},
    "bebrow-lite": {"lite_mode": True},
    "chrome": None,
    # Chrome with a small add-on that keeps five tabs loaded, the same rule BeBrow has built in.
    # Needs "Chrome for Testing" or Chromium: ordinary Chrome no longer loads add-ons this way.
    "chrome-limit": None,
}


def find_chrome() -> str | None:
    for place in CHROME_PLACES:
        found = shutil.which(place) or (place if os.path.isabs(place) and os.path.exists(place) else None)
        if found:
            return found
    return None


class Program:
    def __init__(self, config: str, args: argparse.Namespace, rules: str | None, keep: Path | None = None) -> None:
        self.config = config
        self.keep = keep is not None
        self.folder = keep or Path(tempfile.mkdtemp(prefix="bench-"))
        self.env = dict(os.environ)
        if config.startswith("bebrow"):
            (self.folder / "settings.json").write_text(json.dumps({"auto_update_lists": False, **CONFIGS[config]}))
            self.command = [*(args.bebrow or [sys.executable, "-m", "bebrow"]), "--data-dir", str(self.folder)]
            if rules:
                self.env["QTWEBENGINE_CHROMIUM_FLAGS"] = f'--host-resolver-rules="{rules}"'
        else:
            self.command = [
                args.chrome,
                f"--user-data-dir={self.folder}",
                "--no-first-run",
                "--no-default-browser-check",
                "--window-size=1240,820",
            ]
            if rules:
                self.command.append(f"--host-resolver-rules={rules}")
            if config == "chrome-limit":
                self.command.append(f"--load-extension={ROOT / 'bench' / 'chrome_limit_extension'}")
        self.process: subprocess.Popen | None = None

    def start(self, url: str) -> None:
        self.process = subprocess.Popen(
            [*self.command, url],
            cwd=ROOT,
            env=self.env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            start_new_session=os.name == "posix",
        )

    def open(self, url: str) -> None:
        subprocess.run(
            [*self.command, url],
            cwd=ROOT,
            env=self.env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            timeout=60,
        )

    def processes(self) -> list[psutil.Process]:
        assert self.process
        try:
            root = psutil.Process(self.process.pid)
        except psutil.NoSuchProcess:
            return []
        found = {p.pid: p for p in [root, *root.children(recursive=True)]}
        # Helpers that detached themselves still carry the profile folder on their command line.
        for p in psutil.process_iter():
            try:
                if p.pid not in found and any(str(self.folder) in part for part in p.cmdline()):
                    found[p.pid] = p
            except psutil.Error:
                pass
        return list(found.values())

    def memory(self) -> tuple[int, int, int]:
        """(headline bytes, private bytes, processes)"""
        total = private = n = 0
        for p in self.processes():
            try:
                m = p.memory_full_info()
            except psutil.Error:
                continue
            total += getattr(m, "pss", 0) or m.uss
            private += m.uss
            n += 1
        return total, private, n

    def cpu_seconds(self) -> dict[int, float]:
        out = {}
        for p in self.processes():
            try:
                t = p.cpu_times()
                out[p.pid] = t.user + t.system
            except psutil.Error:
                pass
        return out

    def stop(self) -> None:
        procs = self.processes()
        if self.process:
            self.process.terminate()
            try:
                self.process.wait(15)
            except subprocess.TimeoutExpired:
                self.process.kill()
        for p in procs:
            try:
                p.kill()
            except psutil.Error:
                pass
        psutil.wait_procs(procs, 5)
        if not self.keep:
            shutil.rmtree(self.folder, ignore_errors=True)


def wait_loaded(server: testsite.Server | None, count: int, timeout: float, pause: float) -> float | None:
    """When the page reported itself as loaded. Without the test server: just wait."""
    if server is None:
        time.sleep(pause)
        return None
    end = time.time() + timeout
    while time.time() < end:
        with server.log.lock:
            if len(server.log.loaded) >= count:
                return server.log.loaded[count - 1][0]
        time.sleep(0.01)
    return None


def tab_run(config: str, tabs: int, args: argparse.Namespace, server: testsite.Server | None, urls: list[str]) -> dict:
    if server:
        server.log.reset()
    prog = Program(config, args, server.resolver_rules if server else None)
    try:
        prog.start(urls[0])
        wait_loaded(server, 1, 40, 6)
        time.sleep(1)
        for i, url in enumerate(urls[1:tabs], 2):
            prog.open(url)
            wait_loaded(server, i, 25, 4)
            time.sleep(args.pause)
        time.sleep(args.settle)
        samples = []
        for _ in range(3):
            samples.append(prog.memory())
            time.sleep(1)
        memory, private, n = sorted(samples)[1]
        before, t0 = prog.cpu_seconds(), time.monotonic()
        time.sleep(args.idle)
        after, t1 = prog.cpu_seconds(), time.monotonic()
        cpu = sum(after[p] - before.get(p, 0) for p in after) / (t1 - t0) * 100
        loaded = len(server.log.loaded) if server else tabs
        return {
            "config": config,
            "tabs": tabs,
            "loaded": loaded,
            "memory_mb": round(memory / 2**20),
            "private_mb": round(private / 2**20),
            "processes": n,
            "idle_cpu_percent": round(cpu, 1),
        }
    finally:
        prog.stop()


def start_run(
    config: str, args: argparse.Namespace, server: testsite.Server, url: str, keep: Path | None
) -> float | None:
    """Seconds from launch until the page reports that it has loaded."""
    server.log.reset()
    prog = Program(config, args, server.resolver_rules, keep)
    try:
        began = time.time()
        prog.start(url)
        at = wait_loaded(server, 1, 40, 0)
        return round(at - began, 3) if at else None
    finally:
        time.sleep(0.5)
        prog.stop()


def machine() -> dict:
    cpu = platform.processor() or platform.machine()
    try:
        for line in Path("/proc/cpuinfo").read_text().splitlines():
            if line.startswith("model name"):
                cpu = line.split(":")[1].strip()
                break
    except OSError:
        pass
    return {
        "system": f"{platform.system()} {platform.release()}", "cpu": cpu, "cores": psutil.cpu_count(),
        "ram_gb": round(psutil.virtual_memory().total / 2**30), "python": platform.python_version(),
        "graphics": "none (software drawing)" if sys.platform == "linux" and not list(Path("/dev").glob("dri/renderD*")) else "present",
    }  # fmt: skip


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--tabs", type=int, nargs="*", default=[10, 30])
    ap.add_argument(
        "--configs",
        nargs="*",
        default=["bebrow", "bebrow-no-sleep", "bebrow-plain", "chrome", "chrome-limit"],
        choices=list(CONFIGS),
    )
    ap.add_argument("--chrome", default=find_chrome())
    ap.add_argument("--bebrow", nargs="*", help="command that starts BeBrow, if not the source here")
    ap.add_argument("--urls", type=Path, help="text file with one address per line, instead of the built-in pages")
    ap.add_argument(
        "--starts", type=int, default=7, help="how many starts to time, each with a new and with a used profile"
    )
    ap.add_argument("--settle", type=float, default=30)
    ap.add_argument("--idle", type=float, default=30)
    ap.add_argument("--pause", type=float, default=0.5, help="seconds between tabs")
    ap.add_argument("--out", type=Path, default=ROOT / "bench" / "out" / "results.json")
    args = ap.parse_args()
    if not args.chrome:
        args.configs = [c for c in args.configs if not c.startswith("chrome")]
        print("No Chrome or Chromium found, so only BeBrow is measured. Use --chrome to point at one.")

    server = None if args.urls else testsite.Server().start()
    urls = args.urls.read_text().split() if args.urls else testsite.site_urls(max([1, *args.tabs]))
    versions = {}
    if args.chrome:
        versions["chrome"] = (
            subprocess.run([args.chrome, "--version"], capture_output=True, text=True).stdout.strip()
            if os.name == "posix"
            else args.chrome
        )
    versions["bebrow"] = subprocess.run(
        [*(args.bebrow or [sys.executable, "-m", "bebrow"]), "--version"], capture_output=True, text=True, cwd=ROOT
    ).stdout.strip()
    results: dict = {
        "when": time.strftime("%Y-%m-%d %H:%M"),
        "machine": machine(),
        "versions": versions,
        "pages": "own list" if args.urls else "built-in",
        "tabs": [],
        "start": {},
    }
    args.out.parent.mkdir(parents=True, exist_ok=True)

    def save() -> None:
        args.out.write_text(json.dumps(results, indent=1))

    for tabs in args.tabs:
        for config in args.configs:
            row = tab_run(config, min(tabs, len(urls)), args, server, urls)
            results["tabs"].append(row)
            print(row, flush=True)
            save()
    if args.starts and server:
        url = testsite.site_urls(4)[3]
        kept = {c: Path(tempfile.mkdtemp(prefix="bench-kept-")) for c in ("bebrow", "chrome") if c in args.configs}
        first: dict[str, list[float]] = {}
        later: dict[str, list[float]] = {}
        for round_ in range(args.starts + 1):
            for config, folder in kept.items():  # taking turns, so a busy moment hits both
                for times, where in ((first, None), (later, folder)):
                    t = start_run(config, args, server, url, where)
                    if round_ and t:  # the first round warms the disk cache and fills the kept profile
                        times.setdefault(config, []).append(t)
        for folder in kept.values():
            shutil.rmtree(folder, ignore_errors=True)
        for name, times in (("start_new_profile", first), ("start", later)):
            results[name] = {c: {"median_s": round(statistics.median(v), 2), "all_s": v} for c, v in times.items()}
            print(name, results[name], flush=True)
    save()
    if server:
        server.stop()


if __name__ == "__main__":
    main()
