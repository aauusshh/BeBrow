"""What happens to every request before it leaves the computer."""

from __future__ import annotations

from collections import OrderedDict
from typing import TYPE_CHECKING

from PySide6.QtCore import QObject, QUrl
from PySide6.QtNetwork import QNetworkAccessManager, QNetworkReply, QNetworkRequest
from PySide6.QtWebEngineCore import QWebEngineUrlRequestInfo, QWebEngineUrlRequestInterceptor

from bebrow.urls import human_bytes

if TYPE_CHECKING:
    from bebrow.context import Context
    from bebrow.tab import Tab

_R = QWebEngineUrlRequestInfo.ResourceType
KINDS = {
    _R.ResourceTypeSubFrame: "subdocument",
    _R.ResourceTypeStylesheet: "stylesheet",
    _R.ResourceTypeScript: "script",
    _R.ResourceTypeImage: "image",
    _R.ResourceTypeFontResource: "font",
    _R.ResourceTypeSubResource: "other",
    _R.ResourceTypeObject: "object",
    _R.ResourceTypeMedia: "media",
    _R.ResourceTypeWorker: "script",
    _R.ResourceTypeSharedWorker: "script",
    _R.ResourceTypeServiceWorker: "script",
    _R.ResourceTypePrefetch: "other",
    _R.ResourceTypeFavicon: "image",
    _R.ResourceTypeXhr: "xmlhttprequest",
    _R.ResourceTypePing: "ping",
    _R.ResourceTypeCspReport: "csp_report",
    _R.ResourceTypePluginResource: "object",
    _R.ResourceTypeWebSocket: "websocket",
}
_MAIN = (_R.ResourceTypeMainFrame, _R.ResourceTypeNavigationPreloadMainFrame)


class RequestFilter(QWebEngineUrlRequestInterceptor):
    """Runs for each request, on the main thread, so it does as little as it can."""

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self._context = context

    def interceptRequest(self, info: QWebEngineUrlRequestInfo) -> None:
        url = info.requestUrl()
        if url.scheme() not in ("http", "https", "ws", "wss"):
            return
        ctx = self._context
        prefs = ctx.settings
        kind = info.resourceType()
        if prefs["blocking"]:
            info.setHttpHeader(b"Sec-GPC", b"1")  # "do not sell or share", legally binding in some places
        page_host = info.firstPartyUrl().host()
        lite = prefs.lite_on(page_host)
        if lite:
            info.setHttpHeader(b"Save-Data", b"on")
        if kind in _MAIN:
            return
        name = KINDS.get(kind, "other")
        if prefs.blocking_on(page_host):
            host = url.host()
            if ctx.blocker.blocks(url.toString(QUrl.ComponentFormattingOption.FullyEncoded), host, page_host, name):
                info.block(True)
                ctx.count_blocked(page_host, host)
                return
        if lite:
            if name == "font":
                info.block(True)
            elif name == "image" and kind is not _R.ResourceTypeFavicon and not ctx.lite.may_load(url, page_host):
                info.block(True)


class LiteImages(QObject):
    """Finds out how big a picture is before loading it.

    The size is only known once the server answers, so the first request is held
    back and the server is asked for the headers alone.  Small pictures then load;
    large ones become a button that says what they would cost.
    """

    def __init__(self, context: Context) -> None:
        super().__init__(context)
        self._context = context
        self._net: QNetworkAccessManager | None = None
        self._sizes: OrderedDict[str, int] = OrderedDict()  # -1: the server did not say
        self._allowed: set[str] = set()
        self._asking: set[str] = set()

    def _small(self, size: int) -> bool:
        return 0 <= size <= self._context.settings["lite_image_kb"] * 1024

    def may_load(self, url: QUrl, page_host: str) -> bool:
        key = url.toString()
        if key in self._allowed:
            return True
        size = self._sizes.get(key)
        if size is None:
            self._ask(url, page_host)
            return False
        if self._small(size):
            return True
        self._tell(key, size, page_host)
        return False

    def allow(self, url: str, tab: Tab) -> None:
        self._allowed.add(url)
        self._run(tab, f"allow({_js(url)})")

    def _ask(self, url: QUrl, page_host: str) -> None:
        key = url.toString()
        if key in self._asking:
            return
        if self._net is None:
            self._net = QNetworkAccessManager(self)
            self._net.setAutoDeleteReplies(True)
            self._net.setTransferTimeout(8000)
        self._asking.add(key)
        request = QNetworkRequest(url)
        request.setRawHeader(b"User-Agent", self._context.user_agent.encode())
        request.setRawHeader(b"Accept", b"image/*")
        request.setAttribute(QNetworkRequest.Attribute.CookieLoadControlAttribute, QNetworkRequest.LoadControl.Manual)
        request.setAttribute(QNetworkRequest.Attribute.CookieSaveControlAttribute, QNetworkRequest.LoadControl.Manual)
        reply = self._net.head(request)
        reply.finished.connect(lambda: self._answered(key, page_host, reply))

    def _answered(self, key: str, page_host: str, reply: QNetworkReply) -> None:
        self._asking.discard(key)
        size = -1
        if reply.error() == QNetworkReply.NetworkError.NoError:
            length = reply.header(QNetworkRequest.KnownHeaders.ContentLengthHeader)
            size = int(length) if length is not None and int(length) > 0 else -1
        self._sizes[key] = size
        while len(self._sizes) > 3000:
            self._sizes.popitem(last=False)
        if self._small(size):
            for tab in self._context.tabs_showing(page_host):
                self._run(tab, f"allow({_js(key)})")
        else:
            self._tell(key, size, page_host)

    def _tell(self, key: str, size: int, page_host: str) -> None:
        label = human_bytes(size) if size > 0 else "size unknown"
        for tab in self._context.tabs_showing(page_host):
            self._run(tab, f"hold({_js(key)},{_js(label)})")

    @staticmethod
    def _run(tab: Tab, call: str) -> None:
        from bebrow.tab import APP_WORLD

        if tab.page and tab.awake:
            # The element may not exist yet when the request is seen, so look again shortly after.
            code = f"(()=>{{const go=()=>window.__bebrow?.lite?.{call};go();setTimeout(go,400);setTimeout(go,1800)}})()"
            tab.page.runJavaScript(code, APP_WORLD)


def _js(text: str) -> str:
    import json

    return json.dumps(text)
