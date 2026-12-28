"""Ad and tracker blocking, against small rules and the real bundled lists."""

import time

import pytest

from bebrow.blocking import Blocker, HostTable, compile_lists, looks_like_filter_list, split_rules
from bebrow.paths import resource

RULES = """[Adblock Plus 2.0]
! Title: test
||ads.example^
||tracker.example^$third-party
||cdn.example/banner/*$image
@@||ads.example/allowed.js$script
@@||partner.example^$document
##.sponsored
site.example##.promo
site.example#@#.sponsored
"""


@pytest.fixture
def small(tmp_path):
    b = Blocker(tmp_path)
    b.install(compile_lists([RULES]), ("test",))
    return b


@pytest.fixture(scope="module")
def real(tmp_path_factory):
    b = Blocker(resource("data"), tmp_path_factory.mktemp("filters"))
    b.load()
    return b


def test_split_keeps_every_rule():
    hosts, rest = split_rules(RULES)
    assert hosts == {"ads.example"}
    assert "||tracker.example^$third-party" in rest and "@@||ads.example/allowed.js$script" in rest


def test_host_table_matches_parents_not_lookalikes():
    t = HostTable(["ads.example", "b.co.uk"])
    assert "ads.example" in t and "x.y.ads.example" in t
    assert "badads.example" not in t and "example" not in t and "co.uk" not in t and "" not in t
    again = HostTable.from_bytes(t.to_bytes())
    assert "ads.example" in again and len(again) == 2


@pytest.mark.parametrize(
    "url,page,kind,blocked",
    [
        ("https://ads.example/x.js", "news.example", "script", True),
        ("https://sub.ads.example/x.gif", "news.example", "image", True),
        ("https://ads.example/allowed.js", "news.example", "script", False),  # exception beats host rule
        ("https://tracker.example/t.js", "news.example", "script", True),
        ("https://tracker.example/t.js", "tracker.example", "script", False),  # first party
        ("https://cdn.example/banner/1.png", "news.example", "image", True),
        ("https://cdn.example/banner/1.js", "news.example", "script", False),  # other kind
        ("https://news.example/story.js", "news.example", "script", False),
    ],
)
def test_small_rules(small, url, page, kind, blocked):
    assert small.blocks(url, url.split("/")[2], page, kind) is blocked


def test_visiting_a_blocked_host_itself_still_works(small):
    assert small.blocks("https://ads.example/app.js", "ads.example", "ads.example", "script") is False


def test_hiding_rules(small):
    css, general = small.page_css("https://site.example/")
    assert ".promo{" in css and general
    assert ".promo" not in small.page_css("https://other.example/")[0]
    assert ".sponsored{" in small.css_for_names("https://other.example/", ["sponsored", "text"], [])
    assert ".sponsored" not in small.css_for_names("https://site.example/", ["sponsored"], [])


@pytest.mark.parametrize(
    "url,blocked",
    [
        ("https://securepubads.g.doubleclick.net/tag/js/gpt.js", True),
        ("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js", True),
        ("https://www.google-analytics.com/analytics.js", True),
        ("https://connect.facebook.net/en_US/fbevents.js", True),
        ("https://static.hotjar.com/c/hotjar-1.js", True),
        ("https://cdn.jsdelivr.net/npm/vue@3/dist/vue.global.js", False),
        ("https://code.jquery.com/jquery-3.7.1.min.js", False),
        ("https://fonts.gstatic.com/s/inter/v1/x.woff2", False),
    ],
)
def test_real_lists(real, url, blocked):
    assert real.blocks(url, url.split("/")[2], "www.example-news.org", "script") is blocked


def test_real_lists_are_complete_and_cached(real, tmp_path):
    assert real.rules > 100_000
    started = time.perf_counter()
    real.load()  # second time comes from the compiled cache
    assert time.perf_counter() - started < 0.5


def test_split_answers_like_the_full_engine(real):
    """Moving host rules to the table must not change a single answer."""
    adblock = pytest.importorskip("adblock")
    fs = adblock.FilterSet()
    for key in real.keys:
        fs.add_filter_list(real.list_text(key))
    full = adblock.Engine(fs)
    hosts = [
        m
        for line in real.list_text("easylist").splitlines()[::97]
        if (m := line.strip("|^")) and line.startswith("||") and line.endswith("^") and "/" not in m and "*" not in m
    ]
    urls = [f"https://{h}/a.js" for h in hosts[:300]] + [
        f"https://www{i}.example.org/ads/banner{i}.js" for i in range(200)
    ]
    assert len(urls) > 300
    for url in urls:
        host = url.split("/")[2]
        for kind in ("script", "image"):
            assert (
                real.blocks(url, host, "page.test", kind)
                == full.check_network_urls(url, "https://page.test/", kind).matched
            ), url


def test_matching_is_fast(real):
    n = 5000
    started = time.perf_counter()
    for i in range(n):
        real.blocks(f"https://cdn{i}.example.net/lib/app{i}.js", f"cdn{i}.example.net", "news.example", "script")
    each = (time.perf_counter() - started) / n
    assert each < 0.0005  # half a millisecond is already generous; it is normally under 10 microseconds


def test_refuses_things_that_are_not_lists(tmp_path):
    b = Blocker(tmp_path, tmp_path / "c")
    assert not looks_like_filter_list("<html>" + "x" * 5000)
    assert not looks_like_filter_list("")
    assert not b.store_list("easylist", "<!doctype html><html>Sign in to the hotel network" + " " * 2000)
    assert b.store_list("easylist", RULES + "! padding\n" * 200)
    b.load(("easylist",))
    assert b.blocks("https://ads.example/", "ads.example", "x.example", "image")


def test_damaged_cache_is_rebuilt(tmp_path):
    b = Blocker(tmp_path, tmp_path / "c")
    b.store_list("easylist", RULES + "! padding\n" * 200)
    b.load(("easylist",))
    (tmp_path / "c" / "engine.bin").write_bytes(b"broken")
    (tmp_path / "c" / "hosts.bin").write_bytes(b"123")
    c = Blocker(tmp_path, tmp_path / "c")
    c.load(("easylist",))
    assert c.blocks("https://ads.example/", "ads.example", "x.example", "image")
    assert c.blocks("https://tracker.example/", "tracker.example", "x.example", "image")


def test_works_without_the_rust_engine(tmp_path, monkeypatch):
    import bebrow.blocking as m

    monkeypatch.setattr(m, "adblock", None)
    b = m.Blocker(tmp_path)
    b.install(m.compile_lists([RULES]), ("t",))
    assert b.blocks("https://ads.example/x.js", "ads.example", "news.example", "script")
    assert not b.blocks("https://news.example/x.js", "news.example", "news.example", "script")
    assert b.page_css("https://news.example/") == ("", False)
