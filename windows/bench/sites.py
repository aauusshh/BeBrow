"""Opens real sites in Bebrow and in Chrome on the same machine and notes what each of them shows.

    python sites.py --bebrow BebrowTests.exe --out results [--part 1/2]
    python sites.py --bebrow BebrowTests.exe --out results --weigh      # what each site costs to open, in data and time

Bebrow is the test build, because a script cannot look into the ordinary one. Both programs are asked over the same developer
protocol: how much text there is, how many pictures are broken, what the page's own scripts complain about, and a picture.
Nobody is signed in anywhere and nothing is typed or clicked, apart from what a page does by itself.
"""

from __future__ import annotations

import argparse
import base64
import json
import subprocess
import tempfile
import time
import urllib.request
from pathlib import Path

import websocket  # websocket-client

HERE = Path(__file__).resolve().parent
CHROME = [r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"]
LOOK = """JSON.stringify({title:document.title,url:location.href,text:document.body?document.body.innerText.length:0,height:document.documentElement.scrollHeight,
pictures:document.images.length,broken:[...document.images].filter(i=>i.complete&&!i.naturalWidth&&i.currentSrc&&i.getClientRects().length).map(i=>i.currentSrc.slice(0,120)).slice(0,5),
videos:document.querySelectorAll('video').length,start:document.body?document.body.innerText.trim().slice(0,160):'',ready:document.readyState,
took:Math.round((performance.getEntriesByType('navigation')[0]||{}).loadEventEnd||0),drawn:Math.round((performance.getEntriesByName('first-contentful-paint')[0]||{}).startTime||0)})"""


class Browser:
    def __init__(self, name: str, command: list[str], port: int) -> None:
        self.name = name
        self.process = subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        end = time.monotonic() + 40
        while True:
            try:
                pages = json.load(urllib.request.urlopen(f"http://127.0.0.1:{port}/json", timeout=3))
                page = next(p for p in pages if p["type"] == "page")
                break
            except Exception:
                if time.monotonic() > end:
                    raise
                time.sleep(0.3)
        self.ws = websocket.create_connection(page["webSocketDebuggerUrl"], timeout=20, suppress_origin=True)
        self.n = 0
        self.seen: list[dict] = []
        for m in ("Page.enable", "Runtime.enable", "Log.enable"):
            self.ask(m)

    def weigh(self) -> None:
        """From now on, count what arrives from the network, in frames of other sites as well."""
        self.ask("Network.enable")
        self.ask("Target.setAutoAttach", autoAttach=True, waitForDebuggerOnStart=False, flatten=True)

    def note(self, m: dict) -> None:
        self.seen.append(m)
        if m.get("method") == "Target.attachedToTarget":  # a frame of another site: it has a voice of its own
            for method, params in (("Network.enable", {}), ("Target.setAutoAttach", {"autoAttach": True, "waitForDebuggerOnStart": False, "flatten": True})):
                self.n += 1
                self.ws.send(json.dumps({"id": self.n, "sessionId": m["params"]["sessionId"], "method": method, "params": params}))

    def ask(self, method: str, **params) -> dict:
        self.n += 1
        mine = self.n
        self.ws.send(json.dumps({"id": mine, "method": method, "params": params}))
        while True:
            m = json.loads(self.ws.recv())
            if m.get("id") == mine:
                return m.get("result", {"error": m.get("error")})
            self.note(m)

    def hear(self, seconds: float, until: str = "") -> bool:
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            self.ws.settimeout(max(0.05, end - time.monotonic()))
            try:
                m = json.loads(self.ws.recv())
            except websocket.WebSocketTimeoutException:
                break
            finally:
                self.ws.settimeout(20)
            self.note(m)
            if m.get("method") == until:
                return True
        return False

    def cost(self, url: str) -> dict:
        """Data and requests until 8 seconds after the page is there, and the time until it was."""
        self.ask("Page.navigate", url="about:blank")
        self.hear(1.5)
        self.seen.clear()
        begun = time.monotonic()
        r = self.ask("Page.navigate", url=url)
        loaded = self.hear(30, "Page.loadEventFired")
        took = time.monotonic() - begun
        self.hear(8)
        done = [e["params"]["encodedDataLength"] for e in self.seen if e.get("method") == "Network.loadingFinished"]
        look = self.ask("Runtime.evaluate", expression=LOOK, returnByValue=True)
        try:
            page = json.loads(look["result"]["value"])
        except (KeyError, TypeError, ValueError):
            page = {}
        return {"mb": round(sum(done) / 1e6, 2), "requests": len(done), "loaded": round(took, 2) if loaded else None, "drawn": page.get("drawn"),
                "letters": page.get("text", 0), "title": page.get("title", ""), "error": r.get("errorText", "")}  # fmt: skip

    def visit(self, url: str, picture: Path) -> dict:
        self.seen.clear()
        r = self.ask("Page.navigate", url=url)
        loaded = self.hear(25, "Page.loadEventFired")
        self.hear(5)
        got = self.ask("Runtime.evaluate", expression=LOOK, returnByValue=True)
        try:
            out = json.loads(got["result"]["value"])
        except (KeyError, TypeError, ValueError):
            out = {"trouble": str(got)[:300]}
        out["loaded"] = loaded
        if r.get("errorText"):
            out["error"] = r["errorText"]
        out["complaints"] = [e["params"]["exceptionDetails"].get("exception", {}).get("description", "")[:200] for e in self.seen if e.get("method") == "Runtime.exceptionThrown"][:5]
        shot = self.ask("Page.captureScreenshot", format="jpeg", quality=60)
        if "data" in shot:
            picture.write_bytes(base64.b64decode(shot["data"]))
        return out


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--bebrow", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--part", default="1/1")
    ap.add_argument("--weigh", action="store_true")
    ap.add_argument("--list", default=str(HERE / "sites.txt"))
    a = ap.parse_args()
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    k, n = map(int, a.part.split("/"))
    urls = [u for u in Path(a.list).read_text().split() if u.startswith("http")][k - 1 :: n]
    chrome = next(c for c in CHROME if Path(c).exists())
    both = [
        Browser("bebrow", [str(Path(a.bebrow).resolve()), "--browse", f"--data={tempfile.mkdtemp()}", f"--out={out}"], 9333),
        Browser("chrome", [chrome, f"--user-data-dir={tempfile.mkdtemp()}", "--remote-debugging-port=9334", "--no-first-run", "--no-default-browser-check", "--window-size=1000,700", "about:blank"], 9334),
    ]
    got = {}
    if a.weigh:
        for b in both:
            b.weigh()
        for i, u in enumerate(urls):
            got[u] = {}
            for b in both[:: 1 if i % 2 else -1]:  # take turns, or one of them would always find the names looked up
                try:
                    got[u][b.name] = b.cost(u)
                except Exception as e:  # noqa: BLE001 - one bad site must not end the check
                    got[u][b.name] = {"trouble": f"{type(e).__name__}: {e}"[:300]}
            print(f"{u[:50]:50}", {k: (v.get("mb"), v.get("requests"), v.get("loaded"), v.get("drawn")) for k, v in got[u].items()}, flush=True)
            (out / f"weight{k}.json").write_text(json.dumps(got, indent=1))
        urls = []
    for u in urls:
        name = u.split("/")[2].removeprefix("www.")
        got[u] = {}
        for b in both:
            try:
                got[u][b.name] = b.visit(u, out / f"{name}-{b.name}.jpg")
            except Exception as e:  # noqa: BLE001 - one bad site must not end the check
                got[u][b.name] = {"trouble": f"{type(e).__name__}: {e}"[:300]}
        (out / f"sites{k}.json").write_text(json.dumps(got, indent=1))
        r = got[u]
        print(f"{name:28} " + "   ".join(f"{b}: {v.get('text', '-')} letters, {len(v.get('broken', []))} broken, {v.get('took', '-')} ms {v.get('trouble', '')[:80]}" for b, v in r.items()), flush=True)
    for b in both:
        b.process.kill()


if __name__ == "__main__":
    main()
