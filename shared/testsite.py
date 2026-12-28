"""A local web server that plays the part of 30 different websites.

The benchmark needs both browsers to load exactly the same pages, and it has to
work on a machine with no internet access.  So this server answers for every
host name.  Start the browsers with ``--host-resolver-rules`` pointing all names
at it (``run_bench.py`` does that).

Tests can also run it as a program of its own and talk to it: see ``Control``.

Everything is generated from fixed seeds: the same page is byte for byte the
same on every run.  The pages are synthetic.  They copy the *shape* of common
pages (article, shop, dashboard, docs, feed, web app), not any real site.
"""

from __future__ import annotations

import argparse
import base64
import functools
import json
import random
import struct
import threading
import time
import zlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from typing import NamedTuple
from urllib.parse import parse_qs, urlsplit

CONTROL = "/__control/"
KINDS = ("news", "shop", "dash", "docs", "feed", "app")

# Real advertising and tracking host names, so filter lists have real work to
# do.  They never leave this machine: the resolver rules send them here.
AD_SCRIPTS = (
    "http://securepubads.g.doubleclick.net/tag/js/gpt.js",
    "http://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js",
    "http://c.amazon-adsystem.com/aax2/apstag.js",
    "http://cdn.taboola.com/libtrc/loader.js",
)
TRACKERS = (
    "http://www.google-analytics.com/analytics.js",
    "http://connect.facebook.net/en_US/fbevents.js",
    "http://static.hotjar.com/c/hotjar-1.js",
    "http://sb.scorecardresearch.com/beacon.js",
)

WORDS = (
    "river market window garden quiet signal copper lantern harbor engine paper "
    "morning ticket bridge weather corner silver village kitchen thread winter "
    "orange station letter forest button summer pocket candle meadow planet "
    "travel music number colour simple answer second island bottle family"
).split()


def site_host(i: int) -> str:
    return f"{KINDS[i % len(KINDS)]}{i:02d}.test"


def site_urls(count: int) -> list[str]:
    return [f"http://{site_host(i)}/" for i in range(count)]


def _text(rng: random.Random, n: int) -> str:
    words = [rng.choice(WORDS) for _ in range(n)]
    words[0] = words[0].capitalize()
    return " ".join(words) + "."


@functools.lru_cache(maxsize=512)
def png(seed: int, w: int, h: int) -> bytes:
    """A noisy gradient, so it neither compresses to nothing nor costs CPU to make."""
    rng = random.Random(seed)
    r0, g0, b0 = (rng.randrange(40, 200) for _ in range(3))
    rows = bytearray()
    noise = bytes(rng.randrange(0, 24) for _ in range(w * 3))
    for y in range(h):
        rows.append(0)
        k = (y * 7) % len(noise)
        line = noise[k:] + noise[:k]
        shade = y * 50 // h
        base = bytes(min(255, c + shade) for c in (r0, g0, b0)) * w
        rows += bytes(a + b if a + b < 256 else 255 for a, b in zip(base, line, strict=False))

    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    head = struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)
    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", head)
        + chunk(b"IDAT", zlib.compress(bytes(rows), 1))
        + chunk(b"IEND", b"")
    )


@functools.lru_cache(maxsize=64)
def bundle(seed: int, kb: int) -> str:
    """A script the size of a typical framework bundle, all of it really run."""
    rng = random.Random(seed)
    out = ["(function(){var M={};"]
    size = 0
    i = 0
    while size < kb * 1024:
        a, b, c = rng.randrange(1000), rng.randrange(1000), rng.choice(WORDS)
        s = (
            f"M.f{i}=function(x,y){{var t={{k:'{c}{i}',v:[x,y,{a}],n:{{p:{b}}}}};"
            f"for(var j=0;j<4;j++){{t.v.push((x*{a}+y*{b}+j)%997)}}"
            f"return t.v.reduce(function(p,q){{return p+q}},0)+t.k.length}};\n"
        )
        out.append(s)
        size += len(s)
        i += 1
    out.append(
        f"var s=0;for(var k in M){{s+=M[k]({seed},3)}}window.__bundle=(window.__bundle||0)+s;window.__M=M;}})();"
    )
    return "".join(out)


BASE_CSS = """
body{font:16px/1.6 system-ui,sans-serif;margin:0;color:#1c1d22;background:#fff}
header{padding:18px 32px;border-bottom:1px solid #ddd;display:flex;gap:24px;align-items:center}
main{max-width:980px;margin:0 auto;padding:24px}
img{max-width:100%;height:auto;border-radius:6px}
.grid{display:grid;grid-template-columns:repeat(4,1fr);gap:16px}
.card{border:1px solid #ddd;border-radius:8px;padding:12px}
.ad-slot{min-height:90px;background:#f3f3f3;margin:16px 0}
table{border-collapse:collapse;width:100%;font-size:13px}td{border:1px solid #eee;padding:4px 8px}
"""

AD_JS = """(function(){
 // stands in for an ad script: fills slots with animated frames and keeps some data
 var keep=window.__adKeep=window.__adKeep||[];
 for(var i=0;i<40000;i++)keep.push({id:i,bid:Math.random(),tag:'slot'+i});
 var slots=document.querySelectorAll('.ad-slot:not([data-f])');
 var n=0;slots.forEach(function(s){if(n++>1)return;s.setAttribute('data-f',1);
  var f=document.createElement('iframe');f.width=728;f.height=90;f.style.border=0;
  f.src='http://'+SCRIPTHOST+'/adframe?x='+n;s.appendChild(f)});
 setInterval(function(){var t=0;for(var i=0;i<3000;i++)t+=keep[i].bid;window.__t=t},500);
})();"""

AD_FRAME = """<!doctype html><body style="margin:0"><canvas id=c width=728 height=90></canvas><script>
var c=document.getElementById('c').getContext('2d'),x=0,d=[];for(var i=0;i<20000;i++)d.push({a:i,b:'x'+i});
setInterval(function(){x=(x+4)%728;c.fillStyle='#ffd24a';c.fillRect(0,0,728,90);c.fillStyle='#b3261e';
c.fillRect(x,20,120,50);c.fillStyle='#fff';c.font='20px sans-serif';c.fillText('BUY NOW',x+12,52)},50);
</script>"""

TRACKER_JS = """(function(){var q=[];
 document.addEventListener('mousemove',function(e){q.push([e.x,e.y,Date.now()])});
 setInterval(function(){try{navigator.sendBeacon('http://'+SCRIPTHOST+'/collect',JSON.stringify(q.splice(0)))}catch(e){}},2000);
})();"""


def page(host: str) -> str:
    kind = host.rstrip("0123456789.tes").rstrip("0123456789") if host.endswith(".test") else "docs"
    for k in KINDS:
        if host.startswith(k):
            kind = k
    digits = "".join(ch for ch in host if ch.isdigit())
    i = int(digits) if digits else 0
    rng = random.Random(1000 + i)
    title = f"{_text(rng, 3)[:-1].title()} {i:02d}"
    ads = "".join(f'<script async src="{u}"></script>' for u in rng.sample(AD_SCRIPTS, 2))
    trk = "".join(f'<script async src="{u}"></script>' for u in rng.sample(TRACKERS, 2))
    slot = '<div class="ad-slot"></div>'
    js = '<script src="/bundle.js?kb=%d"></script>'
    body = ""
    extra = ""
    if kind == "news":
        parts = [f"<h1>{_text(rng, 8)}</h1><img src='/img/{i}00.png?w=960&h=480' width=960 height=480>"]
        for p in range(24):
            parts.append(f"<p>{_text(rng, 70)}</p>")
            if p % 6 == 2:
                parts.append(f"<img src='/img/{i}{p:02d}.png?w=800&h=420' width=800 height=420>")
            if p % 8 == 4:
                parts.append(slot)
        body, extra = "<article>" + "".join(parts) + "</article>", ads + trk + js % 400
    elif kind == "shop":
        cards = "".join(
            f"<div class=card><img src='/img/{i}{c:02d}.png?w=320&h=320' width=220 height=220>"
            f"<b>{_text(rng, 3)}</b><p>{rng.randrange(5, 200)}.99</p></div>"
            for c in range(48)
        )
        body, extra = slot + f"<div class=grid>{cards}</div>", ads + trk + js % 500
    elif kind == "dash":
        body = "<canvas id=chart width=900 height=260></canvas><table id=t></table>"
        extra = (
            trk
            + js % 700
            + """<script>
var T=document.getElementById('t'),H='';for(var r=0;r<1200;r++){H+='<tr>';for(var c=0;c<8;c++)H+='<td>'+((r*31+c*17)%997)+'</td>';H+='</tr>'}T.innerHTML=H;
var S=[];for(var i=0;i<60000;i++)S.push({t:i,v:Math.sin(i/50)});
var g=document.getElementById('chart').getContext('2d'),o=0;
setInterval(function(){o+=5;g.clearRect(0,0,900,260);g.beginPath();for(var x=0;x<900;x++)g.lineTo(x,130+S[(o+x)%S.length].v*100);g.strokeStyle='#2563eb';g.stroke()},1000);
</script>"""
        )
    elif kind == "docs":
        body = f"<h1>{title}</h1>" + "".join(
            f"<h2>{_text(rng, 4)}</h2><p>{_text(rng, 90)}</p><pre>{_text(rng, 30)}</pre>" for _ in range(30)
        )
        extra = trk + js % 150
    elif kind == "feed":
        body = "<div id=f></div>" + slot
        extra = (
            ads
            + trk
            + js % 600
            + """<script>
var F=document.getElementById('f'),items=[];
function add(n){for(var i=0;i<n;i++){var k=items.length;items.push({k:k,likes:k*3,text:'post '+k});var d=document.createElement('div');d.className='card';d.style.marginBottom='12px';
d.innerHTML='<b>Person '+k+'</b><p>'+'words and more words '.repeat(8)+'</p>'+(k%4==0?'<img loading=lazy src="/img/9'+k+'.png?w=640&h=360" width=640 height=360>':'');F.appendChild(d)}}
add(150);setInterval(function(){fetch('/api/poll').then(function(r){return r.json()}).then(function(j){document.title='('+j.n%9+') Feed'})},4000);
</script>"""
        )
    else:
        body = "<div id=app></div><textarea id=note rows=6 cols=80 placeholder='Write here'></textarea>"
        extra = (
            trk
            + js % 900
            + """<script>
var store={rows:[]};for(var i=0;i<80000;i++)store.rows.push({id:i,name:'item '+i,done:i%3==0});
var A=document.getElementById('app');A.innerHTML=store.rows.slice(0,800).map(function(r){return '<div class=card>'+r.name+'</div>'}).join('');
setInterval(function(){var n=0;for(var i=0;i<store.rows.length;i++)if(store.rows[i].done)n++;A.firstChild.textContent=n+' done'},1000);
</script>"""
        )
    beacon = "<script>addEventListener('load',function(){requestAnimationFrame(function(){setTimeout(function(){fetch('/loaded?h='+location.hostname,{cache:'no-store'})},0)})})</script>"
    return (
        f"<!doctype html><html lang=en><head><meta charset=utf-8><title>{title}</title>"
        f"<meta name=viewport content='width=device-width'><style>{BASE_CSS}</style></head>"
        f"<body><header><b>{title}</b><a href='/'>Home</a><a href='/about'>About</a></header><main>{body}</main>{extra}{beacon}</body></html>"
    )


class Extra(NamedTuple):
    """A page a test made up. ``login`` is "name:password" and makes the server ask for it."""

    ctype: str
    data: bytes
    login: str = ""
    status: int = 200
    wait: float = 0
    headers: dict[str, str] | None = None


class Log:
    """What the browsers asked for, so tests and the benchmark can look."""

    def __init__(self) -> None:
        self.lock = threading.Lock()
        self.loaded: list[tuple[float, str]] = []
        self.requests: list[tuple[str, str]] = []
        self.logins: list[str] = []

    def reset(self) -> None:
        with self.lock:
            self.loaded.clear()
            self.requests.clear()
            self.logins.clear()


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    log: Log
    extra_pages: dict[str, tuple] = {}
    control = False

    def log_message(self, *_args) -> None:
        pass

    def _send(self, body: bytes, ctype: str, cache: bool = False, head: bool = False, status: int = 200, headers: dict | None = None) -> None:
        self.send_response(status)
        for name, value in (headers or {}).items():
            self.send_header(name, value)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Cache-Control", "max-age=3600" if cache else "no-store")
        self.end_headers()
        if not head:
            self.wfile.write(body)

    def do_POST(self) -> None:  # noqa: N802
        n = int(self.headers.get("Content-Length") or 0)
        body = self.rfile.read(n)
        if self.path.startswith(CONTROL) and self.control:
            self._control(json.loads(body or b"{}"))
        else:
            self._route(False)

    def do_HEAD(self) -> None:  # noqa: N802
        self._route(True)

    def do_GET(self) -> None:  # noqa: N802
        self._route(False)

    def _control(self, ask: dict) -> None:
        """Lets a test in another program use this server: pages of its own, and what was asked for."""
        what = self.path[len(CONTROL):]
        answer: object = True
        if what == "page":
            data = base64.b64decode(ask["data"])
            self.extra_pages[ask["path"]] = Extra(
                ask["type"], data, ask.get("login", ""), int(ask.get("status", 200)), float(ask.get("wait", 0)), ask.get("headers")
            )
        elif what == "reset":
            self.extra_pages.clear()
            self.log.reset()
        elif what == "log":
            with self.log.lock:
                answer = {"requests": [h + p for h, p in self.log.requests], "logins": list(self.log.logins)}
        self._send(json.dumps(answer).encode(), "application/json")

    def _route(self, head: bool) -> None:
        host = (self.headers.get("Host") or "").split(":")[0]
        parts = urlsplit(self.path)
        q = parse_qs(parts.query)
        with self.log.lock:
            self.log.requests.append((host, self.path))
        path = parts.path
        try:
            if path in self.extra_pages:
                e = Extra(*self.extra_pages[path])
                if e.login:
                    said = self.headers.get("Authorization", "")
                    with self.log.lock:
                        self.log.logins.append(said)
                    if said != "Basic " + base64.b64encode(e.login.encode()).decode():
                        self._send(b"no", "text/html", head=head, status=401, headers={"WWW-Authenticate": 'Basic realm="Kitchen"'})
                        return
                if e.wait:
                    time.sleep(e.wait)
                self._send(e.data, e.ctype, head=head, status=e.status, headers=e.headers)
            elif path == "/loaded":
                with self.log.lock:
                    self.log.loaded.append((time.time(), q.get("h", [""])[0]))
                self._send(b"ok", "text/plain")
            elif path == "/bundle.js":
                self._send(
                    bundle(len(host) * 7 + sum(host.encode()), int(q["kb"][0])).encode(), "text/javascript", True, head
                )
            elif path.startswith("/img/"):
                seed = int("".join(c for c in path if c.isdigit()) or 1)
                self._send(png(seed, int(q["w"][0]), int(q["h"][0])), "image/png", True, head)
            elif path == "/api/poll":
                self._send(json.dumps({"n": int(time.time())}).encode(), "application/json")
            elif path == "/collect":
                self._send(b"", "text/plain")
            elif path == "/adframe":
                self._send(AD_FRAME.encode(), "text/html")
            elif path == "/favicon.ico":
                seed = sum(host.encode())
                self._send(png(seed, 32, 32), "image/png", True, head)
            elif not host.endswith(".test") and path.endswith(".js"):
                src = AD_JS if "http://" + host + path in AD_SCRIPTS else TRACKER_JS
                self._send(src.replace("SCRIPTHOST", json.dumps(host)).encode(), "text/javascript", True)
            else:
                self._send(page(host).encode(), "text/html; charset=utf-8", head=head)
        except (BrokenPipeError, ConnectionResetError):
            pass


class Many(ThreadingHTTPServer):
    """Room for many connections at once. With the usual five, Windows turns the sixth away while thirty tabs open."""

    request_queue_size = 256
    daemon_threads = True


class Server:
    def __init__(self, port: int = 0, control: bool = False) -> None:
        self.log = Log()
        self.pages: dict[str, tuple] = {}
        handler = type("H", (Handler,), {"log": self.log, "extra_pages": self.pages, "control": control})
        self.httpd = Many(("127.0.0.1", port), handler)
        self.httpd.daemon_threads = True
        self.port = self.httpd.server_address[1]
        self.thread = threading.Thread(target=self.httpd.serve_forever, daemon=True)

    @property
    def resolver_rules(self) -> str:
        """Chromium switch value that sends every host name here."""
        return f"MAP * 127.0.0.1:{self.port}, EXCLUDE 127.0.0.1"

    def start(self) -> Server:
        self.thread.start()
        return self

    def stop(self) -> None:
        self.httpd.shutdown()
        self.httpd.server_close()


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--port", type=int, default=8800)
    ap.add_argument("--control", action="store_true", help="let tests add pages and read the log")
    args = ap.parse_args()
    s = Server(args.port, args.control).start()
    print("serving on", s.port, flush=True)
    print("start a browser with:\n  --host-resolver-rules=" + repr(s.resolver_rules), flush=True)
    try:
        while True:
            time.sleep(3600)
    except KeyboardInterrupt:
        s.stop()
