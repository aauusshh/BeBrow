#!/usr/bin/env python3
"""Draws the logo and writes every file that needs it. Run it after a change here. Needs PySide6.

A letter b, made of the two things BeBrow shows on a tab: the bar for what it costs, and the moon for a tab asleep.

Small sizes have shapes of their own. A shape that is only made smaller falls between the pixels and looks blurred.
"""

import math
import struct
import sys
from pathlib import Path

from PySide6.QtCore import QBuffer, QByteArray, QIODevice, QRectF, Qt
from PySide6.QtGui import QGuiApplication, QImage, QPainter
from PySide6.QtSvg import QSvgRenderer

ROOT = Path(__file__).resolve().parent.parent.parent
TILE, BAR, MOON = "#0C7672", "#FFFFFF", "#FFC83D"

# size: the bar (left, top, width, height), the moon (middle x and y, radius, middle x and radius of what is cut out), the tile's corner
SHAPES = {
    16: ((3, 3, 3, 10), (9, 9, 4, 6.6, 3), 3.5),
    20: ((4, 3, 3, 14), (11, 12, 5, 8, 3.7), 4.5),
    24: ((5, 4, 4, 16), (13, 14, 6, 9.6, 4.4), 5.4),
    32: ((7, 5, 5, 22), (17.5, 19.5, 7.5, 13.6, 5.6), 7),
    40: ((9, 7, 7, 26), (21.5, 23.5, 9.5, 16.4, 7), 9),
    48: ((11, 8, 8, 32), (26, 28.5, 11.5, 19.9, 8.6), 10.7),
    256: ((60, 44, 42, 168), (137, 152, 60, 105, 45), 57),
}


def moon(x: float, y: float, r: float, cut_x: float, cut_r: float) -> str:
    """A disc without the part that another disc to the left covers."""
    d = x - cut_x
    a = (r * r - cut_r * cut_r + d * d) / (2 * d)
    h = math.sqrt(r * r - a * a)
    tip = f"{x - a:.3f},"
    return f"M{tip}{y - h:.3f}A{r},{r} 0 {int(a > 0)} 1 {tip}{y + h:.3f}A{cut_r},{cut_r} 0 {int(a > d)} 0 {tip}{y - h:.3f}Z"


def svg(size: int, inset: float = 0) -> str:
    (left, top, wide, high), m, corner = SHAPES[size]
    shapes = (
        f'<rect width="{size}" height="{size}" rx="{corner}" fill="{TILE}"/>'
        f'<path d="{moon(*m)}" fill="{MOON}"/>'
        f'<rect x="{left}" y="{top}" width="{wide}" height="{high}" rx="{wide / 2:g}" fill="{BAR}"/>'
    )
    if inset:
        shapes = f'<g transform="translate({size * inset:g} {size * inset:g}) scale({1 - 2 * inset:g})">{shapes}</g>'
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {size} {size}">{shapes}</svg>'


def picture(size: int, inset: float = 0) -> QImage:
    out = QImage(size, size, QImage.Format.Format_ARGB32_Premultiplied)
    out.fill(Qt.GlobalColor.transparent)
    painter = QPainter(out)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing)
    shape = size if size in SHAPES and not inset else 256
    QSvgRenderer(QByteArray(svg(shape, inset).encode())).render(painter, QRectF(0, 0, size, size))
    painter.end()
    return out.convertToFormat(QImage.Format.Format_ARGB32)


def png(im: QImage) -> bytes:
    buffer = QBuffer()
    buffer.open(QIODevice.OpenModeFlag.WriteOnly)
    im.save(buffer, "PNG")
    return bytes(buffer.data())


def bitmap(im: QImage) -> bytes:
    """The older form that every program can read: 32 bits a point, from the bottom up, and a mask that is not used."""
    n = im.width()
    rows = [bytes(im.constScanLine(y))[: n * 4] for y in range(n - 1, -1, -1)]
    mask = bytes((n + 31) // 32 * 4 * n)
    return struct.pack("<IiiHHIIiiII", 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0) + b"".join(rows) + mask


def ico(sizes: tuple[int, ...]) -> bytes:
    parts = [png(picture(s)) if s >= 128 else bitmap(picture(s)) for s in sizes]
    head, at = struct.pack("<HHH", 0, 1, len(sizes)), 6 + 16 * len(sizes)
    for s, part in zip(sizes, parts, strict=True):
        head += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(part), at)
        at += len(part)
    return head + b"".join(parts)


def icns() -> bytes:
    """For the Mac, which wants the tile smaller than its square: 824 of 1024 points."""
    kinds = ((b"icp4", 16), (b"icp5", 32), (b"ic11", 32), (b"ic12", 64), (b"ic07", 128), (b"ic13", 256), (b"ic08", 256), (b"ic14", 512), (b"ic09", 512), (b"ic10", 1024))
    parts = b""
    for kind, size in kinds:
        data = png(picture(size, 100 / 1024))
        parts += kind + struct.pack(">I", len(data) + 8) + data
    return b"icns" + struct.pack(">I", len(parts) + 8) + parts


if __name__ == "__main__":
    app = QGuiApplication(["-platform", "offscreen", *sys.argv])
    (ROOT / "shared/logo.svg").write_text(svg(256) + "\n")
    lines = "\n".join(f"    {s}: '{svg(s)}'," for s in SHAPES)
    (ROOT / "qt/bebrow/ui/logo.py").write_text(
        f'"""The logo at every size, made by shared/tools/make_logo.py."""\n\n# ruff: noqa: E501\n\nLOGO = {{\n{lines}\n}}\n'
    )
    icon = ico((16, 20, 24, 32, 40, 48, 64, 96, 128, 256))
    for to in ("windows/App/bebrow.ico", "qt/packaging/bebrow.ico"):
        (ROOT / to).write_bytes(icon)
    (ROOT / "qt/packaging/bebrow.png").write_bytes(png(picture(256)))
    (ROOT / "qt/packaging/bebrow.icns").write_bytes(icns())
