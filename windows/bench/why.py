"""Which processes hold the memory with one site open, and what switches change it. Only on a test branch."""
import contextlib, json, os, re, sys, time, threading, urllib.request
from pathlib import Path
import psutil, bench
from bench import Program, testsite
new, old, brave, url, stay = *sys.argv[1:5], float(sys.argv[5])
plain = {"auto_update_lists": False, "check_updates": False, "welcomed": True, "sound_needs_click": False}
chromium = ["--user-data-dir={folder}", "--no-first-run", "--no-default-browser-check", "--autoplay-policy=no-user-gesture-required"]
edge = next(c for c in bench.EDGE if Path(c).exists()); chrome = next(c for c in bench.CHROME if Path(c).exists())
flags = {"size": "--js-flags=--optimize-for-size", "lowend": "--enable-low-end-device-mode", "nospare": "--disable-features=SpareRendererForSitePerProcess", "nobfcache": "--disable-features=BackForwardCache",
         "liteV8": "--js-flags=--lite-mode", "nolayers": "--disable-partial-raster", "noedge": "--disable-features=msEdgeSplitTokens,msWebAssist,msUndersideButton,msSmartScreenProtection2,msEdgeOnRampFRE"}
ways = [("old", old, ""), ("new", new, ""), *[(k, new, v) for k, v in flags.items()], ("edge", edge, None), ("brave", brave, None), ("chrome", chrome, None)]
site = testsite.Server().start()
site.pages["/song.wav"] = ("audio/wav", bench.song()); site.pages["/beat"] = ("text/plain", b"")
site.pages["/player"] = ("text/html", bench.PLAYER.replace(b"</script>", b"""
let last=performance.now(),worst=0,t0=last;(function f(){const n=performance.now();if(n-t0>20000)worst=Math.max(worst,n-last);last=n;requestAnimationFrame(f)})();setInterval(()=>fetch('/beat?worst='+Math.round(worst)),5000)</script>"""))
if url == "player": url = f"http://127.0.0.1:{site.port}/player"
for name, exe, f in ways:
    p = Program(name, exe, chromium if f is None else ["--data-dir={folder}"], "Chrome_WidgetWin_1" if f is None else "BebrowWindow")
    if f is not None:
        (p.folder / "settings.json").write_text(json.dumps(plain))
        os.environ["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = f
    site.log.reset(); p.run(url); time.sleep(20); said = []
    for wait in (stay - 20, 60):
        time.sleep(wait); kinds = {}
        for x in p.processes():
            with contextlib.suppress(psutil.Error):
                line = " ".join(x.cmdline()); k = re.search(r"--type=([\w-]+)", line); u = re.search(r"--utility-sub-type=([\w.]+)", line)
                k = (u[1].split(".")[-1] if u else k[1] if k else x.name()); m = x.memory_full_info(); kinds.setdefault(k, []).append((m.uss >> 20, m.private >> 20))
        said.append(f"{sum(a for v in kinds.values() for a, _ in v):4} shown {sum(b for v in kinds.values() for _, b in v):4} private")
    with site.log.lock: worst = [a for _, a in site.log.requests if "worst" in a][-1:]
    print(f"{name:10} {' then '.join(said)} {worst} | " + ", ".join(f"{k} {'+'.join(str(a) for a, _ in sorted(v, reverse=True))}" for k, v in sorted(kinds.items(), key=lambda i: -sum(a for a, _ in i[1]))), flush=True)
    p.quit()
