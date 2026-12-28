"""Makes the two files that let Bebrow say no to cookie notices, from a release of DuckDuckGo's autoconsent.

python make_answers.py <the unpacked package> <esbuild>

The package is @duckduckgo/autoconsent from npm (Mozilla Public License 2.0). It goes into two files in shared/answers:
engine.js.gz, the part that runs in a page, and rules.txt.gz, what is known about single sites and makers of notices.
A page gets only the rules that can be about it, because all of them together cost 20 MB for each page. So the rules are
sorted here. rules.txt has a line for each site, with what is under it, one for frames, and one for each general rule. A
general rule stands beside the names of which the page must have one: #id, .class, <tag or [attribute. * is for any page.

  a.example   rule,rule
  frame       rule,rule
  #id .class  rule
  engine      names of the notices that the engine knows without a rule
"""

from __future__ import annotations

import gzip
import json
import re
import shutil
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

HERE = Path(__file__).resolve().parent.parent / "answers"
# The makers in autoconsent's lib/cmps. Its frame of Sourcepoint has rules of its own, see Answers.
KNOWN = """#onetrust-banner-sdk #onetrust-pc-sdk #cmpbox #cmpbox2 #CybotCookiebotDialog #dtcookie-container #_evidon_banner
#_evidon-barrier-wrapper .klaro #truste-show-consent #truste-consent-track .unic #uniccmp <tiktok-cookie-banner"""
COPIES = HERE.parent.parent / "qt" / "bebrow" / "data" / "answers"
GAP = "\0"  # stands for text that is not known


def split(pattern: str) -> list[str]:
    """The ways to go at the outermost | of a pattern."""
    out, depth, start, i, in_set = [], 0, 0, 0, False
    while i < len(pattern):
        c = pattern[i]
        if c == "\\":
            i += 1
        elif in_set:
            in_set = c != "]"
        elif c == "[":
            in_set = True
        elif c == "(":
            depth += 1
        elif c == ")":
            depth -= 1
        elif c == "|" and depth == 0:
            out.append(pattern[start:i])
            start = i + 1
        i += 1
    return [*out, pattern[start:]]


def spread(pattern: str) -> list[str]:
    """The pattern without groups: one for each way through them."""
    group = re.search(r"\((?:\?:)?((?:[^()\\]|\\.)*)\)([?*+]?)", pattern)
    if not group:
        return [pattern]
    ways, times = split(group[1]), group[2]
    if times:
        loose = [w for w in ways if times in "*+" or re.search(r"\\w|[\[*+]", w)]
        ways = [(GAP + r"\." if w.endswith(r"\.") else GAP) if w in loose else w for w in ways]
        if times != "+":
            ways.append("")
    return [x for w in ways for x in spread(pattern[: group.start()] + w + pattern[group.end() :])]


def hosts(pattern: str) -> set[str] | None:
    """The sites a rule's pattern can be about, or None when that cannot be told."""
    found = set()
    for way in split(pattern):
        if not way.startswith("^http"):
            return None
        for one in spread(way):
            host = re.sub(r"^\^https?\??://", "", one).split("/")[0]
            host = re.sub(r"\[[^\]]*\][*+?]?|\\w[*+?]?|\.\*|\.\+", GAP, host)
            parts = host.replace(r"\.", ".").replace(r"\-", "-").rstrip("$").split(GAP)
            host = parts[-1]
            if len(parts) > 1 and not host.startswith("."):
                host = host.partition(".")[2]  # only the end of a name is known here
            host = host.lstrip(".").removeprefix("www.")
            if not re.fullmatch(r"[a-z0-9-]+(\.[a-z0-9-]+)+", host):
                return None
            found.add(host)
    return found


def alternatives(selector: str) -> list[str]:
    """The parts of a selector between its outermost commas."""
    out, depth, start, quote = [], 0, 0, ""
    for i, c in enumerate(selector):
        if quote:
            quote = "" if c == quote else quote
        elif c in "\"'":
            quote = c
        elif c in "([":
            depth += 1
        elif c in ")]":
            depth -= 1
        elif c == "," and depth == 0:
            out.append(selector[start:i])
            start = i + 1
    return [*out, selector[start:]]


def names(selector: str | list[str]) -> set[str] | None:
    """Names of which a page must have at least one for the selector to find anything, or None when there are none."""
    selector = selector[0] if isinstance(selector, list) else selector  # the first of several is the one outside any shadow
    if selector.startswith("xpath/"):
        return None
    found = set()
    for one in alternatives(selector):
        while (less := re.sub(r":[\w-]+\((?:[^()\"']|\"[^\"]*\"|'[^']*')*\)", "", one)) != one:
            one = less
        exact = [f"#{v}" for v in re.findall(r"""\[id=["']?([\w-]+)["']?\]""", one)]
        exact += [f".{v}" for v in re.findall(r"""\[class~?=["']?([\w-]+)["']?\]""", one)]
        sets = re.findall(r"\[([\w-]+)", one)
        bare = re.sub(r"\[(?:[^\]\"']|\"[^\"]*\"|'[^']*')*\]", "", one)
        if "\\" in bare:
            return None
        ids = [*re.findall(r"#[\w-]+", bare), *(x for x in exact if x[0] == "#")]
        rest = [
            *re.findall(r"\.[A-Za-z_-][\w-]*", bare),
            *(x for x in exact if x[0] == "."),
            *(f"<{t}" for t in re.findall(r"(?<![\w.#-])[a-z]+(?:-[a-z0-9]+)+", bare)),
        ]
        rest += [f"[{a}" for a in sets if "-" in a and a not in COMMON]
        if not ids and not rest:
            return None
        found.add(max(ids or rest, key=len))
    return found


COMMON = {"aria-label", "aria-hidden"}  # nearly every page has these


def needs(steps: list[dict]) -> set[str] | None:
    """The same for the steps that find a notice. All of them have to hold, so the names of one are enough."""
    best = None
    for step in steps:
        if step.get("negated") or step.get("optional"):
            continue
        got = None
        if "any" in step:
            ways = [needs([s]) for s in step["any"]]
            got = set().union(*ways) if all(ways) else None
        elif selector := step.get("exists") or step.get("visible"):
            got = names(selector)
        if got and (best is None or min(map(len, got)) > min(map(len, best))):
            best = got
    return best


def slim(rule: dict) -> dict:
    """Without what is only for the people who write the rules, and without what would say yes."""

    def bare(x):
        if isinstance(x, dict):
            return {k: bare(v) for k, v in x.items() if k != "comment"}
        return [bare(v) for v in x] if isinstance(x, list) else x

    left = {k: v for k, v in rule.items() if k not in ("comment", "test", "vendorUrl", "_metadata", "optIn")}
    return bare(left) | {"optIn": []}


# Words for a button that says yes, and words that turn it into something else, such as "accept only what is needed".
YES = re.compile(r"accept|agree|allow|approve|\bok\b|-ok\b|understood", re.IGNORECASE)
LESS = re.compile(
    r"reject|decline|deny|refus|dis|not|dont|without|false|none|less|necess|essential|need|requir|mandat|select|some|only|minim|partial|basic|strict|functional|techni"
    r"|custom|edit|prefer|setting|save|update|current|choi|chosen|checked|close|dismiss|hide|\+ button|has\(|~",
    re.IGNORECASE,
)


# These answer or hide something that is no cookie notice: terms of use, a legal notice, an age question, a wish to notify.
OTHER = """invision-guest-terms optum-legal-banner wbd-legal-terms bringatrailer givedirectly adultfriendfinder subaru-ca thecrag
barstoolsports-vppa shopify-warehouse-cookie-bar""".split()


def presses(steps: list[dict]) -> list[str]:
    """Everything that a rule may press."""
    out = []
    for s in steps:
        out += [json.dumps(s[k]) for k in ("click", "waitForThenClick") if k in s]
        for more in ("then", "else", "any"):
            out += presses(s.get(more, []))
        out += presses([s["if"]] if "if" in s else [])
    return out


def says_yes(rule: dict) -> bool:
    """Some rules press "OK" where a notice offers nothing else, or have no other way. Bebrow promised a no and never a yes."""
    return any(YES.search(x) and not LESS.search(x) for x in presses(rule["optOut"]))


def main(package: Path, esbuild: str) -> None:
    sites: dict[str, list[dict]] = defaultdict(list)
    general: list[tuple[str, dict]] = []
    rules = json.loads((package / "rules" / "rules.json").read_text(encoding="utf-8"))["autoconsent"]
    left_out = [r["name"] for r in rules if says_yes(r) or r["name"] in OTHER]
    for rule in rules:
        if rule["name"] in left_out:
            continue
        where, less = rule.get("runContext", {}), slim(rule)
        pattern = where.get("urlPattern")
        if where.get("frame") and pattern:  # one without an address would run in every frame there is
            sites["frame"].append(less)
        if where.get("main", True):
            found = hosts(pattern) if pattern else None
            for key in found or ():
                sites[key].append(less)
            if not found:
                general.append((" ".join(sorted(needs(rule["detectCmp"]) or {"*"})), less))
    pack = lambda x: json.dumps(x, ensure_ascii=False, separators=(",", ":"))  # noqa: E731
    text = "".join(f"{k}\t{pack(v)[1:-1]}\n" for k, v in sorted(sites.items())) + "".join(f"{k}\t{pack(v)}\n" for k, v in general)
    text += f"engine\t{' '.join(KNOWN.split())}\n"
    with tempfile.TemporaryDirectory() as tmp:
        shutil.copy(HERE / "engine.ts", tmp)
        shutil.copytree(package / "lib", Path(tmp, "autoconsent", "lib"))
        done = subprocess.run(
            [esbuild, "engine.ts", "--bundle", "--minify", "--format=iife", "--target=chrome120", "--alias:autoconsent=./autoconsent"],
            cwd=tmp, check=True, capture_output=True, text=True,
        )  # fmt: skip
    version = json.loads((package / "package.json").read_text(encoding="utf-8"))["version"]
    engine = f"// autoconsent {version}, © DuckDuckGo, MPL-2.0, https://github.com/duckduckgo/autoconsent\n{done.stdout}"
    for name, content in (("engine.js.gz", engine), ("rules.txt.gz", text)):
        packed = gzip.compress(content.encode(), 9, mtime=0)
        (HERE / name).write_bytes(packed)
        (COPIES / name).write_bytes(packed)
        print(f"{name}: {len(packed) // 1024} KB, {len(content.encode()) // 1024} KB unpacked")
    for name in ("probe.js", "gate.js"):
        shutil.copy(HERE / name, COPIES / name)
    always = sum(k == "*" for k, _ in general)
    print(f"left out, because they would say yes or answer something else: {', '.join(left_out)}")
    print(f"autoconsent {version}: {len(rules) - len(left_out)} rules, {len(sites) - 1} sites, {len(general)} general, {always} of them for any page")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), str(Path(sys.argv[2]).resolve()))
