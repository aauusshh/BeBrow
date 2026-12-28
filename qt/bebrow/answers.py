"""Says no to cookie notices: whether a page needs that, and what goes into it.

The work in the page is done by DuckDuckGo's autoconsent, which knows the common makers of notices and many single sites.
All of its rules at once would cost each page 20 MB, so a small look at the page comes first, and only the rules that can be
about it follow. The files come from shared/tools/make_answers.py. Nothing is read before the first page that needs it, and
nothing at all while the setting is off. The version for Windows has the same rules, see shared/rules/answers.json.
"""

from __future__ import annotations

import gzip
import json
import re
from collections.abc import Iterable
from urllib.parse import parse_qs, urlsplit

from bebrow.paths import resource

# Where Sourcepoint shows its notices. They sit in a frame under any site's own name.
SOURCEPOINT = {"/index.html", "/privacy-manager/index.html", "/ccpa_pm/index.html", "/us_pm/index.html"}
# When a page is looked at, in milliseconds after it started. Many notices come late.
LOOKS = (700, 1800, 3500, 6500, 12000)


def _text(name: str) -> str:
    raw = resource("data", f"answers-{name}").read_bytes()
    return (gzip.decompress(raw) if name.endswith(".gz") else raw).decode()


class Answers:
    def __init__(self) -> None:
        self._engine = self._in_frames = ""
        self._sites: dict[str, str] = {}
        self._known: list[str] = []
        self._general: list[tuple[list[str], str]] = []
        self._frames: list[re.Pattern[str]] = []

    def _load(self) -> None:
        if self._engine:
            return
        for line in _text("rules.txt.gz").splitlines():
            key, rest = line.split("\t", 1)
            if key == "engine":
                self._known = rest.split(" ")
            elif key[0] in "*#.<[":
                self._general.append((key.split(" "), rest))
            else:
                self._sites[key] = rest
        self._in_frames = self._sites.pop("frame")
        self._frames = [re.compile(r["runContext"]["urlPattern"]) for r in json.loads(f"[{self._in_frames}]")]
        self._engine = _text("gate.js") + _text("engine.js.gz")

    def probe(self, last: int = 0) -> str:
        """The small look at a page. It answers with names, refuses, hint and how many elements there are; with nothing when
        there are as many as last time."""
        return _text("probe.js").replace("LAST", str(last))

    def rules(self, host: str, names: Iterable[str], hint: bool) -> list[str]:
        """The rules that can be about a page of this site which uses these names, as JSON."""
        self._load()
        parts, there = host.lower().removeprefix("www.").split("."), set(names)
        found = [self._sites[k] for i in range(len(parts)) if (k := ".".join(parts[i:])) in self._sites]
        some = [rule for keys, rule in self._general if any(k in there for k in keys)]
        if found or some or hint:
            some += [rule for keys, rule in self._general if keys == ["*"]]
        return found + some

    def page(self, host: str, names: Iterable[str], refuses: bool, hint: bool) -> str:
        """What runs in the page, or nothing when there is no sign of a notice. It gives back whether it went to work."""
        there = set(names)
        rules = self.rules(host, there, hint)
        known = [k.removeprefix("<") for k in self._known if k in there]
        return self._script(rules, refuses, ",".join(known)) if rules or known or refuses else ""

    def in_frame(self, url: str) -> str:
        """What runs in a frame with this address, or nothing: only few frames can hold a notice."""
        try:
            u = urlsplit(url)
        except ValueError:
            return ""
        if u.scheme not in ("http", "https"):
            return ""
        self._load()
        asked = parse_qs(u.query, keep_blank_values=True)
        source = u.path in SOURCEPOINT and any(k in asked for k in ("message_id", "requestUUID", "consentUUID"))
        if (
            source
            or u.hostname in ("ccpa-notice.sp-prod.net", "ccpa-pm.sp-prod.net")
            or any(p.search(url) for p in self._frames)
        ):
            return self._script([self._in_frames], True, "")
        return ""

    def _script(self, rules: list[str], sure: bool, known: str) -> str:
        start = f"const RULES=[{','.join(rules)}],SURE={json.dumps(sure)},ENGINE={json.dumps(known)};"
        return f'(()=>{{"use strict";{start}{self._engine};return true}})()'
