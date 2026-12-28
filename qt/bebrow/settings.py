"""User settings: one JSON file, checked on the way in, saved safely on the way out."""

from __future__ import annotations

import json
import math
import sys
from collections.abc import Callable
from pathlib import Path
from typing import Any
from urllib.parse import quote

import psutil
from PySide6.QtCore import QObject, QTimer, Signal

from bebrow.paths import read_json, write_json
from bebrow.reading import FONTS
from bebrow.typed import WORDS

SEARCH_ENGINES: dict[str, tuple[str, str]] = {
    "duckduckgo": ("DuckDuckGo", "https://duckduckgo.com/?q=%s"),
    "startpage": ("Startpage", "https://www.startpage.com/do/search?q=%s"),
    "ecosia": ("Ecosia", "https://www.ecosia.org/search?q=%s"),
    "brave": ("Brave Search", "https://search.brave.com/search?q=%s"),
    "google": ("Google", "https://www.google.com/search?q=%s"),
    "bing": ("Bing", "https://www.bing.com/search?q=%s"),
    "custom": ("Custom address", ""),
}

# Where a search engine answers what others looked for. All of them answer in the same form: ["typed", ["first", …], …].
SUGGESTERS = {
    "duckduckgo": "https://duckduckgo.com/ac/?type=list&q=%s",
    "ecosia": "https://ac.ecosia.org/autocomplete?type=list&q=%s",
    "brave": "https://search.brave.com/api/suggest?q=%s",
    "google": "https://suggestqueries.google.com/complete/search?client=firefox&q=%s",
    "bing": "https://api.bing.com/osjson.aspx?query=%s",
}


def suggested(answer: str) -> list[str]:
    try:
        got = json.loads(answer)
        found = got[1] if isinstance(got, list) and len(got) > 1 and isinstance(got[1], list) else []
    except ValueError:
        return []
    return [s.strip() for s in found if isinstance(s, str) and 0 < len(s.strip()) < 200 and s.isprintable()][:5]


# name: (default, allowed values or (lowest, highest) or None for "same type")
SCHEMA: dict[str, tuple[Any, Any]] = {
    "theme": ("system", ("system", "light", "dark")),
    "tab_layout": ("top", ("top", "side")),
    "show_tab_cost": (True, None),
    "bookmarks_bar": (False, None),
    "startup": ("restore", ("restore", "new_tab")),
    "search_engine": ("duckduckgo", tuple(SEARCH_ENGINES)),
    "custom_search_url": ("", None),
    "search_words": (WORDS, None),
    # sleeping
    "sleep_enabled": (True, None),
    "live_tab_limit": (5, [1, 500]),
    "live_tabs": ("auto", ("auto", "number", "all")),  # after the number, which switches it to "number"
    "freeze_minutes": (2.0, [0.1, 1440.0]),
    "discard_minutes": (15.0, [0.1, 1440.0]),
    "quiet_busy_tabs": (True, None),
    "memory_budget_mb": (0, [0, 262144]),
    "battery_mode": ("auto", ("auto", "on", "off")),
    # reading and seeing
    "page_zoom": (100, [50, 300]),
    "minimum_text": (0, [0, 32]),
    "page_font": ("", ("", *FONTS)),
    "text_spacing": (False, None),
    "dark_pages": (False, None),
    "less_motion": (False, None),
    "focus_highlight": (False, None),
    "underline_links": (False, None),
    "captions": (False, None),
    "reading_speed": (1.0, [0.5, 3.0]),
    "message_time": ("normal", ("normal", "long", "stay")),
    "interface_size": (100, [75, 250]),
    # blocking and privacy
    "blocking": (True, None),
    "cookie_notices": ("", ("", "hide", "no")),  # until 0.3 there was only hiding
    "auto_update_lists": (True, None),
    "block_third_party_cookies": (True, None),
    "javascript": (True, None),
    "sound_needs_click": (True, None),
    "https_only": (False, None),
    "own_rules": ("", None),
    "search_suggestions": (False, None),
    "spellcheck": (True, None),
    # lite mode
    "lite_mode": (False, None),
    "lite_image_kb": (150, [10, 10000]),
    # downloads
    "download_dir": ("", None),
    "ask_download_location": (False, None),
    # several computers
    "share_folder": ("", None),
    "share_name": ("", None),
    "share_tabs": (True, None),
    "own_keys": ("", None),
    "hardware_acceleration": ("auto", ("auto", "on", "off")),
}

SITE_KEYS: dict[str, type | tuple[type, ...]] = {
    "javascript": bool,
    "blocking": bool,
    "lite": bool,
    "never_sleep": bool,
    "zoom": (int, float),
    "dark": bool,
}

# What a site may be allowed for good. The screen is not among them: it is asked for every time.
RIGHTS = ("microphone", "camera", "location", "notifications", "clipboard", "fonts")


def may_keep(origin: str) -> bool:
    """An answer is only worth keeping for an encrypted site: on any other, everybody on the way could pose as it."""
    scheme, _, host = origin.partition("://")
    name = host.rsplit(":", 1)[0]
    return bool(name) and (scheme == "https" or scheme == "http" and name in ("localhost", "127.0.0.1", "[::1]"))


def site_key(host: str) -> str:
    """The name site choices are stored under: the host without a leading www."""
    host = host.lower().strip(".")
    return host[4:] if host.startswith("www.") else host


def gigabytes(size: float) -> int:
    """What was built in. A part of it may be set aside for the graphics, so a computer with 16 GB says 15.4."""
    return math.ceil(size / 2**30 - 0.05)


def fitting(size: float) -> int:
    """The number of tabs whose memory fits a computer: one for each GB, at least 5 and at most 50."""
    return max(5, min(50, gigabytes(size)))


FITS_HERE = fitting(psutil.virtual_memory().total)


def clean(name: str, value: Any) -> Any:
    """The value if the setting allows it, otherwise the nearest allowed value or the default."""
    default, rule = SCHEMA[name]
    if isinstance(default, bool):
        return value if isinstance(value, bool) else default
    if isinstance(rule, tuple):
        return value if value in rule else default
    if isinstance(rule, list):
        if isinstance(value, bool) or not isinstance(value, (int, float)) or value != value:
            return default
        low, high = rule
        return type(default)(min(high, max(low, value)))
    return value if isinstance(value, type(default)) else default


class Settings(QObject):
    changed = Signal(str)
    site_changed = Signal(str, str)

    def __init__(self, path: Path | None = None, parent: QObject | None = None) -> None:
        super().__init__(parent)
        self._path = path
        self.failed: Callable[[Exception], None] | None = None  # hears when the file could not be written
        self._values: dict[str, Any] = {k: d for k, (d, _) in SCHEMA.items()}
        self._sites: dict[str, dict[str, Any]] = {}
        self._rights: dict[str, dict[str, bool]] = {}
        self._timer = QTimer(self, singleShot=True, interval=400)
        self._timer.timeout.connect(self.save)
        self._load()

    def _load(self) -> None:
        raw = read_json(self._path) if self._path else None
        if not isinstance(raw, dict):
            if self._path and self._path.exists():  # damaged: keep it for the user, start fresh
                self._path.replace(self._path.with_suffix(".damaged"))
            return
        for name, value in raw.items():
            if name in SCHEMA:
                self._values[name] = clean(name, value)
        # Until 0.2.1 there was only a number, 5 for everybody. A different one was somebody's choice and stays.
        if raw.get("block_cookie_notices") is True and "cookie_notices" not in raw:
            self._values["cookie_notices"] = "hide"
        if "live_tabs" not in raw and self._values["live_tab_limit"] != 5:
            self._values["live_tabs"] = "number"
        sites = raw.get("sites")
        if isinstance(sites, dict):
            for host, choices in sites.items():
                if isinstance(choices, dict):
                    kept = {k: v for k, v in choices.items() if k in SITE_KEYS and isinstance(v, SITE_KEYS[k])}
                    if kept:
                        self._sites[site_key(str(host))] = kept

        rights = raw.get("permissions")
        for origin, answers in rights.items() if isinstance(rights, dict) else ():
            if isinstance(answers, dict) and may_keep(origin):
                kept = {k: v for k, v in answers.items() if k in RIGHTS and isinstance(v, bool)}
                if kept:
                    self._rights[origin] = kept

    def save(self) -> None:
        self._timer.stop()
        if not self._path:
            return
        try:
            write_json(self._path, {**self._values, "sites": self._sites, "permissions": self._rights})
        except OSError as e:
            if not self.failed:
                raise
            self.failed(e)

    def __getitem__(self, name: str) -> Any:
        return self._values[name]

    def __setitem__(self, name: str, value: Any) -> None:
        value = clean(name, value)
        if name == "live_tab_limit":
            self["live_tabs"] = "number"
        if value != self._values[name]:
            self._values[name] = value
            self._timer.start()
            self.changed.emit(name)

    def reset(self) -> None:
        for name, (default, _) in SCHEMA.items():
            if self._values[name] != default:
                self[name] = default

    @property
    def live_limit(self) -> int:
        """How many tabs may be live at once, as chosen. A number nobody reaches for no limit."""
        mode = self._values["live_tabs"]
        return sys.maxsize if mode == "all" else self._values["live_tab_limit"] if mode == "number" else FITS_HERE

    # -- what sites may do ----------------------------------------------------

    def right(self, origin: str, name: str) -> bool | None:
        """The kept answer, or None when there is none."""
        return self._rights.get(origin, {}).get(name)

    def rights(self) -> dict[str, dict[str, bool]]:
        return {o: dict(a) for o, a in self._rights.items()}

    def set_right(self, origin: str, name: str, yes: bool | None) -> None:
        """None forgets the answer."""
        if yes is None:
            self._rights.get(origin, {}).pop(name, None)
            if not self._rights.get(origin):
                self._rights.pop(origin, None)
        elif name in RIGHTS and may_keep(origin):
            self._rights.setdefault(origin, {})[name] = yes
        self._timer.start()

    # -- choices for one site -------------------------------------------------

    def site(self, host: str, key: str) -> Any | None:
        """The choice for a host, looking at parent domains too. None means no choice made."""
        host = site_key(host)
        while host:
            choice = self._sites.get(host, {}).get(key)
            if choice is not None:
                return choice
            _, _, host = host.partition(".")
            if "." not in host:
                return None
        return None

    def set_site(self, host: str, key: str, value: Any | None) -> None:
        host = site_key(host)
        if not host or key not in SITE_KEYS:
            return
        if value is None:
            self._sites.get(host, {}).pop(key, None)
            if not self._sites.get(host):
                self._sites.pop(host, None)
        elif isinstance(value, SITE_KEYS[key]):
            self._sites.setdefault(host, {})[key] = value
        self._timer.start()
        self.site_changed.emit(host, key)

    def sites(self) -> dict[str, dict[str, Any]]:
        return {h: dict(c) for h, c in self._sites.items()}

    def _effective(self, host: str, site_name: str, name: str) -> bool:
        choice = self.site(host, site_name)
        return self._values[name] if choice is None else choice

    def javascript_on(self, host: str) -> bool:
        return self._effective(host, "javascript", "javascript")

    def lite_on(self, host: str) -> bool:
        return self._effective(host, "lite", "lite_mode")

    def blocking_on(self, host: str) -> bool:
        # The main switch wins: a site can opt out of blocking, not opt in.
        return self._values["blocking"] and self.site(host, "blocking") is not False

    def suggest_url(self, text: str) -> str:
        """The address that answers with suggestions. Empty when nobody asked for them, or the engine has none."""
        url = SUGGESTERS.get(self["search_engine"], "") if self["search_suggestions"] else ""
        return url.replace("%s", quote(text, safe=""))

    def search_url(self) -> str:
        if self["search_engine"] == "custom":
            custom = self["custom_search_url"]
            if custom.startswith(("https://", "http://")) and "%s" in custom:
                return custom
            return SEARCH_ENGINES["duckduckgo"][1]
        return SEARCH_ENGINES[self["search_engine"]][1]
