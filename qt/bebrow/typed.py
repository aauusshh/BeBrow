"""Two things the address field does by itself: sums, and short words for searches, such as "yt music".

Nothing of it leaves the computer before Enter. The version for Windows answers the cases in shared/rules/typed.json alike.
"""

from __future__ import annotations

import math
import re
from urllib.parse import quote_plus

WORDS = (
    "yt https://www.youtube.com/results?search_query=%s\n"
    "wiki https://en.wikipedia.org/w/index.php?search=%s\n"
    "gh https://github.com/search?q=%s\n"
    "maps https://www.google.com/maps/search/%s"
)


class _NoSum(Exception):
    pass


class _Reader:
    def __init__(self, text: str) -> None:
        self.parts = re.findall(r"[0-9.,]+|[-+*/^%()]", text)
        # Two numbers with nothing but a space between them are no sum.
        if re.search(r"[0-9.,]\s+[0-9.,]", text):
            raise _NoSum
        self.at = self.deep = 0
        self.calculated = False

    def next(self) -> str:
        return self.parts[self.at] if self.at < len(self.parts) else ""

    def add(self) -> float:
        v = self.times()
        while self.next() in ("+", "-"):
            sign = 1 if self.next() == "+" else -1
            self.at += 1
            v += sign * self.times()
            self.calculated = True
        return v

    def times(self) -> float:
        v = self.signed()
        while self.next() in ("*", "/"):
            by = self.next() == "/"
            self.at += 1
            w = self.signed()
            v = v / w if by else v * w
            self.calculated = True
        return v

    def signed(self) -> float:
        self.deep += 1
        if self.deep > 50:
            raise _NoSum
        try:
            if self.next() == "-":
                self.at += 1
                return -self.signed()
            v = self.one()
            while self.next() == "%":
                self.at += 1
                v /= 100
            if self.next() != "^":
                return v
            self.at += 1
            self.calculated = True
            return math.pow(v, self.signed())
        finally:
            self.deep -= 1

    def one(self) -> float:
        part = self.next()
        self.at += 1
        if part == "(":
            v = self.add()
            if self.next() != ")":
                raise _NoSum
            self.at += 1
            return v
        # A comma before three digits stands between thousands, any other one before the decimals.
        if re.fullmatch(r"[0-9]+,([0-9]{1,2}|[0-9]{4,})", part):
            part = part.replace(",", ".")
        elif "," in part and not re.fullmatch(r"[0-9]+(,[0-9]{3})+(\.[0-9]+)?", part):
            raise _NoSum
        part = part.replace(",", "")
        if not re.fullmatch(r"[0-9]*\.?[0-9]+", part):
            raise _NoSum
        return float(part)


def sum_of(text: str) -> str:
    """The answer to a sum, or an empty text when it is none."""
    text = text.strip().removesuffix("=")
    for was, to in (("×", "*"), ("÷", "/"), ("−", "-"), ("% of ", "%*")):
        text = text.replace(was, to)
    if len(text) > 100 or not re.fullmatch(r"[-+*/^%()., 0-9]*[0-9][-+*/^%()., 0-9]*", text):
        return ""
    # A date or a telephone number is no sum.
    if re.fullmatch(r"[0-9]*(-[0-9]*){2,}|[0-9]*(/[0-9]*){2,}", text):
        return ""
    try:
        r = _Reader(text)
        answer = r.add()
    except (_NoSum, ArithmeticError, ValueError):
        return ""
    if r.next() or not r.calculated or not math.isfinite(answer) or abs(answer) >= 1e15:
        return ""
    said = f"{answer:.10f}".rstrip("0").rstrip(".")
    return "0" if said == "-0" else said


def words(lines: str) -> list[tuple[str, str]]:
    """The words and where they search: one to a line, first the word, then an address with %s in it."""
    pairs = [line.split(None, 1) for line in lines.split("\n")]
    pattern = re.compile(r"https?://\S*%s\S*", re.I)
    return [(p[0].lower(), p[1].strip()) for p in pairs if len(p) == 2 and pattern.fullmatch(p[1].strip())]


def search(text: str, lines: str) -> tuple[str, str]:
    """For "yt music": the word, and where it leads. Empty when the text does not begin with such a word."""
    parts = text.split(None, 1)
    if len(parts) == 2:
        for word, address in words(lines):
            if word == parts[0].lower():
                return word, address.replace("%s", quote_plus(parts[1].strip()))
    return "", ""
