"""Bookmarks in and out, in the HTML file every browser can export and import."""

from __future__ import annotations

import html
import time
from collections.abc import Iterable
from html.parser import HTMLParser

from bebrow.storage import Entry

# The bar of a browser. What is on it there is on the bar here, so it needs no folder.
BARS = {"bookmarks bar", "bookmarks toolbar", "favorites bar", "favourites bar"}
OTHERS = "Other bookmarks"


class _Reader(HTMLParser):
    def __init__(self, has_bar: bool) -> None:
        super().__init__(convert_charrefs=True)
        self._has_bar = has_bar
        self.found: list[Entry] = []
        self._folders: list[str] = []
        self._next_folder = ""
        self._text: list[str] | None = None
        self._link: tuple[str, float] | None = None

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        if tag == "dl":
            self._folders.append(self._next_folder)
            self._next_folder = ""
        elif tag == "h3":
            self._text = []
        elif tag == "a":
            a = dict(attrs)
            url = (a.get("href") or "").strip()
            try:
                when = float(a.get("add_date") or 0)
            except ValueError:
                when = 0.0
            # Scripts saved as bookmarks and a browser's own pages stay behind.
            if url.lower().startswith(("http://", "https://")):
                self._link = (url, when if 0 < when < 1e10 else time.time())
            self._text = []

    def handle_endtag(self, tag: str) -> None:
        text = " ".join("".join(self._text or ()).split())
        if tag == "dl" and self._folders:
            self._folders.pop()
        elif tag == "h3":
            self._next_folder, self._text = text, None
        elif tag == "a":
            if self._link:
                self.found.append(Entry(self._link[0], text, self._link[1], folder=self._folder()))
            self._link = self._text = None

    def _folder(self) -> str:
        named = [f for f in self._folders if f]
        path = [f for f in named if f.lower() not in BARS]
        if self._has_bar and path == named and (not path or path[0].lower() != OTHERS.lower()):
            path.insert(0, OTHERS)
        return " / ".join(path)

    def handle_data(self, data: str) -> None:
        if self._text is not None:
            self._text.append(data)


def read(text: str) -> list[Entry]:
    # Chrome and Firefox write everything that is not on their bar loose beside it.
    r = _Reader("personal_toolbar_folder" in text.lower())
    r.feed(text)
    r.close()
    return r.found


def write(entries: Iterable[Entry]) -> str:
    folders: dict[str, list[Entry]] = {}
    for e in entries:
        folders.setdefault(e.folder, []).append(e)
    out = [
        "<!DOCTYPE NETSCAPE-Bookmark-file-1>",
        '<META HTTP-EQUIV="Content-Type" CONTENT="text/html; charset=UTF-8">',
        "<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>",
    ]
    for folder, inside in folders.items():
        if folder:
            out.append(f"<DT><H3>{html.escape(folder)}</H3>\n<DL><p>")
        for e in inside:
            out.append(
                f'<DT><A HREF="{html.escape(e.url)}" ADD_DATE="{int(e.when)}">{html.escape(e.title or e.url)}</A>'
            )
        if folder:
            out.append("</DL><p>")
    return "\n".join([*out, "</DL><p>\n"])
