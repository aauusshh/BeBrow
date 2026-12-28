"""Turning what people type into an address, and addresses into something readable."""

from __future__ import annotations

import ipaddress
import re
import unicodedata
from urllib.parse import quote_plus

from PySide6.QtCore import QUrl

_SCHEME = re.compile(r"^[a-z][a-z0-9+.-]*:", re.I)
_WEB_SCHEMES = {"http", "https", "file", "ftp", "view-source", "about", "data", "blob"}
_HOST = re.compile(r"^[^\s/?#@:]+$")


def _is_ip(host: str) -> bool:
    try:
        ipaddress.ip_address(host.strip("[]"))
        return True
    except ValueError:
        return False


def is_local(host: str) -> bool:
    """Hosts that normally have no certificate, so plain http is the sensible default."""
    host = host.lower().strip("[]")
    if host == "localhost" or host.endswith((".localhost", ".local", ".test", ".internal")):
        return True
    try:
        ip = ipaddress.ip_address(host)
        return ip.is_private or ip.is_loopback
    except ValueError:
        return False


_SHARED_ENDINGS = set("co com net org gov edu ac or ne go gob nom mil sch ltd plc me info web id in biz".split())
_SHARED_HOSTS = set(
    "github.io gitlab.io pages.dev workers.dev netlify.app vercel.app herokuapp.com blogspot.com web.app firebaseapp.com "
    "azurewebsites.net cloudfront.net amazonaws.com appspot.com r2.dev fly.dev onrender.com".split()
)


def site_of(host: str) -> str:
    """The part of a host that one owner holds. A short list of shared endings stands in for the full public suffix list."""
    labels = host.lower().split(".")
    if len(labels) <= 2 or _is_ip(host):
        return host.lower()
    take = 3 if len(labels[-1]) == 2 and labels[-2] in _SHARED_ENDINGS else 2
    if ".".join(labels[-2:]) in _SHARED_HOSTS:
        take = 3
    return ".".join(labels[-take:])


def looks_like_address(text: str) -> bool:
    if not text or re.search(r"\s", text):
        return False
    host = re.split(r"[/?#]", text, maxsplit=1)[0]
    host = host.rpartition("@")[2]
    name, colon, port = host.rpartition(":")
    if colon and port.isdigit():
        host = name
    elif colon and not _is_ip(host):
        return False
    if host.lower() == "localhost" or _is_ip(host):
        return True
    if "." not in host or not _HOST.match(host):
        return False
    last = host.rstrip(".").rpartition(".")[2]
    # "3.14" is a number and "main.py" is ambiguous; a real top level has no digits
    # unless it is an internationalised (xn--) one.
    return len(last) >= 2 and (last.isalpha() or last.lower().startswith("xn--"))


def parse_input(text: str, search_url: str) -> QUrl:
    """An address if it looks like one, otherwise a search."""
    text = text.strip()
    if not text:
        return QUrl()
    m = _SCHEME.match(text)
    if m:
        scheme = m.group(0)[:-1].lower()
        if scheme == "javascript":  # pasting scripts into the bar is a known trick on people
            return QUrl(search_url.replace("%s", quote_plus(text)))
        if scheme in _WEB_SCHEMES:
            url = QUrl(text)
            if url.isValid():
                return url
            return QUrl(search_url.replace("%s", quote_plus(text)))
    if looks_like_address(text):
        host = re.split(r"[/?#:]", text, maxsplit=1)[0]
        url = QUrl(("http://" if is_local(host) else "https://") + text)
        if url.isValid():
            return url
    return QUrl(search_url.replace("%s", quote_plus(text)))


def _one_script(label: str) -> bool:
    """Letters of one alphabet only, plus digits and hyphens."""
    kinds = {unicodedata.name(ch, "?").split()[0] for ch in label if ch.isalpha()}
    return len(kinds) <= 1


_DOUBLES = "ıĸſƅƚƨƽǀǃȷ"  # Latin letters without any mark that are easily taken for an ordinary one


def _is_latin(ch: str) -> bool:
    return ord(ch) < 0x250 or 0x1E00 <= ord(ch) < 0x1F00


def origin_of(url: QUrl) -> str:
    """Scheme, host and port: what a permission belongs to."""
    host = f"[{url.host()}]" if ":" in url.host() else url.host()
    return f"{url.scheme()}://{host}{f':{url.port()}' if url.port() >= 0 else ''}"


def shown_host(url: QUrl) -> str:
    """The host as people should read it. Names that use foreign letters to look like another site, such as
    a Cyrillic "apple.com" or a "paypal" with another letter for the l, are shown in their technical form (xn--…)."""
    host = url.host()
    if host.isascii():
        return host
    labels = host.split(".")
    turkish = labels[-1] in ("tr", "az")  # there the dotless i is an ordinary letter
    latin = all(_is_latin(ch) and (ch not in _DOUBLES or (ch == "ı" and turkish)) for ch in host)
    foreign_all_through = not labels[-1].isascii() and all(_one_script(x) for x in labels)
    if latin or foreign_all_through:
        return host
    return url.host(QUrl.ComponentFormattingOption.EncodeUnicode)


def display_url(url: QUrl) -> str:
    """Short form for the address bar when it is not being edited. Leaves out a name before an @,
    because "bank.example@evil.example" leads to evil.example."""
    plain = QUrl(url)
    plain.setUserInfo(None)
    text = plain.toDisplayString()
    if url.host() and (host := shown_host(url)) != url.host():
        text = text.replace(url.host(), host, 1)
    for prefix in ("https://", "http://"):
        if text.startswith(prefix):
            text = text[len(prefix) :]
            break
    if text.startswith("www."):
        text = text[4:]
    return text[:-1] if text.endswith("/") and text.count("/") == 1 else text


def human_bytes(n: float) -> str:
    if n < 1024 * 1024:
        return f"{max(0, n) / 1024:.0f} KB"
    mb = n / (1024 * 1024)
    return f"{mb:.0f} MB" if mb < 1000 else f"{mb / 1024:.1f} GB"
