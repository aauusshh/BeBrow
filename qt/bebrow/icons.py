"""The small pictures of sites. Kept with the history, so that a sleeping tab, a bookmark and an often visited site have
theirs before the site is open again."""

from __future__ import annotations

from typing import TYPE_CHECKING

from PySide6.QtCore import QBuffer, QByteArray, QIODevice, QSize
from PySide6.QtGui import QIcon, QPixmap

from bebrow.storage import host_of

if TYPE_CHECKING:
    from bebrow.storage import Library

BIGGEST = 40_000  # letters of base64. A few sites use a photograph.


class Icons:
    def __init__(self, library: Library) -> None:
        self._library = library
        self._known: dict[str, QIcon] = {}

    def of(self, url: str) -> QIcon:
        """An empty icon when there is none."""
        host = host_of(url)
        if not host:
            return QIcon()
        if host not in self._known:
            icon = QIcon()
            if data := self._library.icon(host):
                picture = QPixmap()
                if picture.loadFromData(QByteArray.fromBase64(data.encode("ascii", "replace"))):
                    icon = QIcon(picture)
            self._known[host] = icon
        return self._known[host]

    def keep(self, url: str, icon: QIcon) -> bool:
        """Remembers the picture of a page. True when it is new."""
        host = host_of(url)
        if not host or icon.isNull():
            return False
        room = QBuffer()
        room.open(QIODevice.OpenModeFlag.WriteOnly)
        icon.pixmap(QSize(32, 32)).save(room, "PNG")
        data = bytes(room.data().toBase64()).decode("ascii")
        if (
            not data
            or len(data) > BIGGEST
            or self._library.icon(host) == data
            or not self._library.keep_icon(host, data)
        ):
            return False
        self._known.pop(host, None)
        return True

    def forget(self) -> None:
        self._known.clear()
