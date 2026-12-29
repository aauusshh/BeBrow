"""Ad and tracker blocking.

Filter lists are mostly plain host rules (``||ads.example^``): about 90,000 of
140,000 lines in EasyList plus EasyPrivacy.  Those go into a sorted table of
64-bit hashes that takes under 1 MB.  Everything else goes to Brave's Rust
engine through the ``adblock`` package.  Splitting the work this way holds about
12 MB instead of 50 MB, which matters for a browser that promises to be light.
"""

from __future__ import annotations

import gzip
import hashlib
import logging
import re
from array import array
from bisect import bisect_left
from collections.abc import Iterable
from dataclasses import dataclass
from pathlib import Path

from bebrow.paths import read_json, write_atomic, write_json

try:
    import adblock
except ImportError:  # no wheel for this system: host rules still work
    adblock = None

log = logging.getLogger(__name__)

_CACHE_ERRORS: tuple[type[Exception], ...] = (OSError, ValueError, KeyError)
if adblock:
    _CACHE_ERRORS += (adblock.AdblockException,)

FORMAT = 2  # raise when the cached files change shape


@dataclass(frozen=True)
class FilterList:
    key: str
    title: str
    url: str
    licence: str


LISTS = (
    FilterList("easylist", "EasyList (ads)", "https://easylist.to/easylist/easylist.txt", "GPL-3.0+ or CC BY-SA 3.0+"),
    FilterList(
        "easyprivacy",
        "EasyPrivacy (trackers)",
        "https://easylist.to/easylist/easyprivacy.txt",
        "GPL-3.0+ or CC BY-SA 3.0+",
    ),
    FilterList(
        "cookies",
        "EasyList Cookie (consent notices)",
        "https://secure.fanboy.co.nz/fanboy-cookiemonster.txt",
        "GPL-3.0+ or CC BY-SA 3.0+",
    ),
)

_HOST_RULE = re.compile(r"\|\|([a-z0-9.-]+)\^\s*$")
_VERSION = re.compile(r"^!\s*(?:Version|Last modified):\s*(.+)$", re.M | re.I)


def _digest(host: str) -> int:
    return int.from_bytes(hashlib.blake2b(host.encode(), digest_size=8).digest(), "big")


class HostTable:
    """A set of host names. A match on a parent domain counts."""

    def __init__(self, hosts: Iterable[str] = ()) -> None:
        self._table = array("Q", sorted({_digest(h) for h in hosts}))

    def __len__(self) -> int:
        return len(self._table)

    def __contains__(self, host: str) -> bool:
        table, n = self._table, len(self._table)
        while host:
            d = _digest(host)
            i = bisect_left(table, d)
            if i < n and table[i] == d:
                return True
            host = host.partition(".")[2]
        return False

    def to_bytes(self) -> bytes:
        return self._table.tobytes()

    @classmethod
    def from_bytes(cls, data: bytes) -> HostTable:
        out = cls()
        out._table.frombytes(data)
        return out


def split_rules(text: str) -> tuple[set[str], str]:
    """Plain host rules on one side, everything that needs the full engine on the other."""
    hosts: set[str] = set()
    rest: list[str] = []
    for line in text.splitlines():
        m = _HOST_RULE.match(line)
        if m:
            hosts.add(m.group(1))
        else:
            rest.append(line)
    return hosts, "\n".join(rest)


def looks_like_filter_list(text: str) -> bool:
    """Refuse a login page or an error page that arrived in place of a list."""
    head = text[:4000]
    return len(text) > 1000 and "<html" not in head.lower() and ("[Adblock" in head or head.lstrip().startswith("!"))


def list_version(text: str) -> str:
    m = _VERSION.search(text[:4000])
    return m.group(1).strip() if m else "unknown"


@dataclass(frozen=True)
class Compiled:
    hosts: HostTable
    engine: object | None
    rules: int


def compile_lists(texts: Iterable[str]) -> Compiled:
    hosts: set[str] = set()
    count = 0
    filters = adblock.FilterSet() if adblock else None
    for text in texts:
        more, rest = split_rules(text)
        hosts |= more
        count += len(more) + sum(1 for x in rest.splitlines() if x and not x.startswith(("!", "[")))
        if filters is not None:
            filters.add_filter_list(rest)
    return Compiled(HostTable(hosts), adblock.Engine(filters) if adblock else None, count)


class Blocker:
    """Answers "should this request load?" and "what should this page hide?"."""

    def __init__(self, bundled: Path, cache: Path | None = None) -> None:
        self._bundled = bundled
        self._cache = cache
        self._hosts = HostTable()
        self._engine: object | None = None
        self.rules = 0
        self.keys: tuple[str, ...] = ()

    # -- loading --------------------------------------------------------------

    def list_text(self, key: str) -> str | None:
        """The downloaded list if there is one, otherwise the copy that shipped with BeBrow."""
        if self._cache:
            try:
                return (self._cache / f"{key}.txt").read_text("utf-8")
            except (OSError, UnicodeDecodeError):
                pass
        try:
            return gzip.decompress((self._bundled / f"{key}.txt.gz").read_bytes()).decode("utf-8")
        except (OSError, EOFError, UnicodeDecodeError):
            return None

    def store_list(self, key: str, text: str) -> bool:
        if not self._cache or not looks_like_filter_list(text):
            return False
        write_atomic(self._cache / f"{key}.txt", text.encode("utf-8"))
        return True

    def _stamp(self, keys: tuple[str, ...]) -> dict[str, object]:
        """Changes whenever a list, the format or the engine changes."""
        from bebrow import __version__

        files: dict[str, object] = {}
        for key in keys:
            path = self._cache / f"{key}.txt" if self._cache else None
            if path is None or not path.exists():
                path = self._bundled / f"{key}.txt.gz"
            if path.exists():
                st = path.stat()
                files[key] = [path.name, st.st_size, int(st.st_mtime)]
        return {
            "format": FORMAT,
            "bebrow": __version__,
            "adblock": getattr(adblock, "__version__", None),
            "files": files,
        }

    def prepare(self, keys: tuple[str, ...], force: bool = False) -> Compiled:
        """Load the compiled rules, compiling first if needed. Safe to call off the main thread."""
        stamp = self._stamp(keys)
        c = self._cache
        if c and not force:
            meta = read_json(c / "compiled.json")
            if isinstance(meta, dict) and meta.get("stamp") == stamp:
                try:
                    hosts = HostTable.from_bytes((c / "hosts.bin").read_bytes())
                    engine = None
                    if adblock:
                        engine = adblock.Engine(adblock.FilterSet())
                        engine.deserialize_from_file(str(c / "engine.bin"))
                    if len(hosts) == meta["hosts"]:
                        return Compiled(hosts, engine, meta["rules"])
                except _CACHE_ERRORS:
                    log.info("compiled filter cache unreadable, rebuilding")
        compiled = compile_lists(t for k in keys if (t := self.list_text(k)))
        if c:
            c.mkdir(parents=True, exist_ok=True)
            try:
                write_atomic(c / "hosts.bin", compiled.hosts.to_bytes())
                if compiled.engine is not None:
                    write_atomic(c / "engine.bin", compiled.engine.serialize())
                write_json(c / "compiled.json", {"stamp": stamp, "hosts": len(compiled.hosts), "rules": compiled.rules})
            except OSError as e:
                log.warning("could not save compiled filters: %s", e)
        return compiled

    def install(self, compiled: Compiled, keys: tuple[str, ...]) -> None:
        self._hosts, self._engine, self.rules, self.keys = compiled.hosts, compiled.engine, compiled.rules, keys

    def load(self, keys: tuple[str, ...] = ("easylist", "easyprivacy")) -> None:
        self.install(self.prepare(keys), keys)

    @property
    def ready(self) -> bool:
        return self.rules > 0

    # -- answering ------------------------------------------------------------

    def blocks(self, url: str, host: str, page_host: str, kind: str) -> bool:
        """kind uses filter list names: script, image, stylesheet, font, xmlhttprequest, ..."""
        if not host or host == page_host:
            hit = False  # host rules are about other people's servers; paths are the engine's job
        else:
            hit = host in self._hosts
        if self._engine is None:
            return hit
        r = self._engine.check_network_urls_with_hostnames_subset(url, host, page_host, kind, None, hit, False)
        return r.matched

    def page_css(self, url: str) -> tuple[str, bool]:
        """Style rules that hide empty ad boxes on this page, and whether general rules apply too."""
        if self._engine is None:
            return "", False
        res = self._engine.url_cosmetic_resources(url)
        return _hide(sorted(res.hide_selectors)), not res.generichide

    def css_for_names(self, url: str, classes: list[str], ids: list[str]) -> str:
        """General hiding rules, but only for class names and ids the page really uses."""
        if self._engine is None:
            return ""
        exceptions = self._engine.url_cosmetic_resources(url).exceptions
        return _hide(self._engine.hidden_class_id_selectors(classes, ids, exceptions))


def _hide(selectors: Iterable[str]) -> str:
    # One rule per selector: a single unsupported selector would void a joined list.
    return "\n".join(f"{s}{{display:none!important}}" for s in selectors if "{" not in s and "}" not in s)
