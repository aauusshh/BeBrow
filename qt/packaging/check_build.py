"""Starts the packaged program with an empty profile, loads a page from this computer and stops it.
Fails when the page never arrives. Needs a display (xvfb-run on a server).

Another way to start Bebrow can be given instead: python packaging/check_build.py python run.py"""

import http.server
import os
import signal
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

root = Path(__file__).resolve().parent.parent
program = {
    "win32": root / "dist/Bebrow/Bebrow.exe",
    "darwin": root / "dist/Bebrow.app/Contents/MacOS/Bebrow",
}.get(sys.platform, root / "dist/Bebrow/Bebrow")
arrived = threading.Event()
asked: set[str] = set()


class Page(http.server.BaseHTTPRequestHandler):
    def do_GET(self) -> None:
        if self.path == "/ran":  # only a page whose script ran asks for this
            arrived.set()
        asked.add(self.path)
        body = b"<!doctype html><title>Hello</title><script>fetch('/ran')</script>"
        self.send_response(200)
        self.send_header("Content-Type", "text/html")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args: object) -> None:
        pass


server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Page)
threading.Thread(target=server.serve_forever, daemon=True).start()
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as data:
    address = f"http://127.0.0.1:{server.server_port}/"
    process = subprocess.Popen([*(sys.argv[1:] or [program]), "--data-dir", data, address])
    ok = arrived.wait(90)
    process.terminate() if os.name == "nt" else process.send_signal(signal.SIGTERM)
    try:
        process.wait(20)
    except subprocess.TimeoutExpired:
        process.kill()
print("Bebrow started and loaded a page." if ok else "Bebrow did not load the page.")


def comes(path: str, seconds: float = 45) -> bool:
    end = time.monotonic() + seconds
    while path not in asked and time.monotonic() < end:
        time.sleep(0.2)
    return path in asked


if ok and sys.platform == "darwin" and os.environ.get("CI") and not sys.argv[1:]:
    # What a click on a link in another program does: once with Bebrow closed, once with Bebrow open.
    # This uses the ordinary data folder, so only on a machine that is thrown away.
    for path in ("/closed", "/open"):
        subprocess.run(["open", "-a", str(root / "dist/Bebrow.app"), address + path[1:]], check=True)
        ok = comes(path)
        print(f"A link from another program, Bebrow {path[1:]}: {'opens' if ok else 'DOES NOT OPEN'}")
        if not ok:
            break
    subprocess.run(["pkill", "-TERM", "-f", "Bebrow.app/Contents/MacOS/Bebrow"], check=False)
sys.exit(0 if ok else 1)
