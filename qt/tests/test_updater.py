"""Fetching fresh filter lists, against a server on this machine."""

import http.server
import threading
from dataclasses import replace

import pytest
from conftest import wait_until

from bebrow import blocking, updater
from bebrow.blocking import Blocker
from bebrow.paths import resource
from bebrow.settings import Settings

GOOD = "[Adblock Plus 2.0]\n! Title: Fresh\n! Version: 209901010000\n" + "".join(
    f"||fresh-ad-{n}.test^\n" for n in range(2000)
)


@pytest.fixture
def lists(monkeypatch, tmp_path):
    """An updater whose lists live on a small server. ``answer`` decides what it sends."""

    class Handler(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            seen.append(dict(self.headers))
            status, body = Handler.answer
            self.send_response(status)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def log_message(self, *args):
            pass

    seen: list[dict] = []
    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    here = tuple(replace(x, url=f"http://127.0.0.1:{server.server_port}/{x.key}") for x in blocking.LISTS)
    monkeypatch.setattr(updater, "LISTS", here)
    blocker = Blocker(resource("data"), tmp_path / "filters")
    settings = Settings(tmp_path / "settings.json")
    up = updater.ListUpdater(blocker, settings, tmp_path / "filters")
    up.start()
    up.said = []
    up.status.connect(up.said.append)
    up.seen, up.blocker, up.handler, up.server = seen, blocker, Handler, server
    yield up
    up._timer.stop()
    server.shutdown()
    server.server_close()


def blocked(up, host: str) -> bool:
    return up.blocker.blocks(f"https://{host}/x.js", host, "news.test", "script")


def test_fresh_lists_replace_the_old_ones(lists):
    assert not blocked(lists, "fresh-ad-7.test")
    lists.handler.answer = (200, GOOD.encode())
    lists.update_now()
    wait_until(lambda: blocked(lists, "fresh-ad-7.test"), 15, "the new rules")
    assert lists.said[-1] == "Filter lists are up to date."
    assert lists.last_update() > 0


@pytest.mark.parametrize(
    "answer", [(200, b"<html>Please log in to the hotel network</html>"), (500, GOOD.encode()), (200, b"")]
)
def test_a_wrong_answer_changes_nothing(lists, answer):
    assert blocked(lists, "securepubads.g.doubleclick.net")
    lists.handler.answer = answer
    lists.update_now()
    wait_until(lambda: len(lists.said) == 2, 15, "the updater to give up")
    assert "stay in use" in lists.said[-1]
    assert blocked(lists, "securepubads.g.doubleclick.net")
    assert lists.last_update() == 0, "so that it tries again"


def test_the_request_says_nothing_about_the_person(lists):
    lists.handler.answer = (200, GOOD.encode())
    lists.update_now()
    wait_until(lambda: len(lists.seen) == 2, 15)
    for headers in lists.seen:
        assert {h.lower() for h in headers} <= {
            "host",
            "user-agent",
            "connection",
            "accept-encoding",
            "accept-language",
        }
        assert {h.lower(): v for h, v in headers.items()}["user-agent"].startswith("Bebrow/")


def test_switched_off_means_off(lists):
    lists._settings["auto_update_lists"] = False
    lists.check()
    assert not lists.seen and not lists.said
