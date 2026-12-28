#!/usr/bin/env python3
"""Collects the icons Bebrow uses from Microsoft's Fluent UI System Icons (MIT) into icons.json.

usage: make_icons.py path/to/@fluentui/svg-icons/icons

Every path is rewritten with absolute M, L, C and Z commands only, so the Windows and the Qt version
need nothing more than "move, line, curve, close" to draw them.
"""
import json
import math
import re
import sys
from pathlib import Path

NAMES = {
    "back": "arrow_left_20_regular", "forward": "arrow_right_20_regular", "reload": "arrow_clockwise_20_regular",
    "stop": "dismiss_20_regular", "close": "dismiss_16_regular", "add": "add_20_regular", "star": "star_20_regular",
    "star-on": "star_20_filled", "shield": "shield_20_regular", "shield-off": "shield_dismiss_20_regular",
    "tune": "options_20_regular", "lock": "lock_closed_20_regular", "warning": "warning_20_regular",
    "download": "arrow_download_20_regular", "menu": "more_horizontal_20_regular", "moon": "weather_moon_16_regular",
    "sound": "speaker_2_16_regular", "mute": "speaker_mute_16_regular", "pin": "pin_16_regular", "pause": "pause_16_regular",
    "search": "search_20_regular", "history": "history_20_regular", "bookmarks": "bookmark_20_regular",
    "folder": "folder_20_regular", "document": "document_20_regular", "delete": "delete_20_regular", "globe": "globe_20_regular",
    "check": "checkmark_16_regular", "chevron-down": "chevron_down_16_regular", "chevron-right": "chevron_right_16_regular",
    "chevron-up": "chevron_up_16_regular", "gauge": "top_speed_20_regular", "info": "info_20_regular",
    "error": "error_circle_20_regular", "key": "key_20_regular", "extension": "puzzle_piece_20_regular", "private": "eye_off_20_regular",
    "camera": "camera_20_regular", "microphone": "mic_20_regular", "location": "location_20_regular", "bell": "alert_20_regular",
    "settings": "settings_20_regular", "print": "print_20_regular", "window": "window_20_regular", "reader": "book_open_20_regular",
    "undo": "arrow_undo_20_regular", "open": "open_16_regular", "copy": "copy_20_regular", "side": "panel_left_20_regular",
    "find": "document_search_20_regular", "broom": "broom_20_regular", "battery": "battery_5_20_regular", "zoom": "zoom_in_20_regular", "minus": "subtract_20_regular", "play": "play_16_regular",
    "edit": "edit_20_regular", "chevrons-right": "chevron_double_right_16_regular",
    "group": "tab_group_20_regular", "split": "layout_column_two_20_regular", "person": "person_20_regular", "accessibility": "accessibility_20_regular",
    "later": "book_clock_20_regular", "app": "apps_20_regular", "aloud": "read_aloud_20_regular", "qr": "qr_code_20_regular", "keyboard": "keyboard_20_regular", "target": "target_20_regular",
}


def arc(x1, y1, rx, ry, phi, large, sweep, x2, y2):
    """One SVG arc as cubic curves (SVG 1.1, appendix F.6)."""
    if rx == 0 or ry == 0:
        return [("L", x2, y2)]
    rx, ry, phi = abs(rx), abs(ry), math.radians(phi)
    c, s = math.cos(phi), math.sin(phi)
    dx, dy = (x1 - x2) / 2, (y1 - y2) / 2
    xp, yp = c * dx + s * dy, -s * dx + c * dy
    lam = xp * xp / (rx * rx) + yp * yp / (ry * ry)
    if lam > 1:
        rx, ry = rx * math.sqrt(lam), ry * math.sqrt(lam)
    num = max(0, rx * rx * ry * ry - rx * rx * yp * yp - ry * ry * xp * xp)
    k = math.sqrt(num / (rx * rx * yp * yp + ry * ry * xp * xp)) if num else 0
    k = -k if large == sweep else k
    cxp, cyp = k * rx * yp / ry, -k * ry * xp / rx
    cx, cy = c * cxp - s * cyp + (x1 + x2) / 2, s * cxp + c * cyp + (y1 + y2) / 2
    a1 = math.atan2((yp - cyp) / ry, (xp - cxp) / rx)
    a2 = math.atan2((-yp - cyp) / ry, (-xp - cxp) / rx)
    d = a2 - a1
    if sweep and d < 0:
        d += 2 * math.pi
    if not sweep and d > 0:
        d -= 2 * math.pi
    n = max(1, math.ceil(abs(d) / (math.pi / 2) - 1e-9))
    out, step = [], d / n
    t = 4 / 3 * math.tan(step / 4)
    pt = lambda ux, uy: (c * rx * ux - s * ry * uy + cx, s * rx * ux + c * ry * uy + cy)
    for i in range(n):
        a, b = a1 + i * step, a1 + (i + 1) * step
        p1 = pt(math.cos(a) - t * math.sin(a), math.sin(a) + t * math.cos(a))
        p2 = pt(math.cos(b) + t * math.sin(b), math.sin(b) - t * math.cos(b))
        out.append(("C", *p1, *p2, *pt(math.cos(b), math.sin(b))))
    return out


NEED = {"M": 2, "L": 2, "H": 1, "V": 1, "C": 6, "S": 4, "Q": 4, "T": 2, "A": 7, "Z": 0}


def numbers(text, cmd):
    """Arc flags may be written without separators, so they are read one digit at a time."""
    pos, out = 0, []
    pat = re.compile(r"[\s,]*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)")
    flag = re.compile(r"[\s,]*([01])")
    while text[pos:].strip(" ,\n\t"):
        m = (flag if cmd == "A" and len(out) % 7 in (3, 4) else pat).match(text, pos)
        out.append(float(m.group(1)))
        pos = m.end()
    return out


def absolute(d):
    out, x, y, sx, sy, last, quad = [], 0.0, 0.0, 0.0, 0.0, None, None
    for cmd, args in re.findall(r"([MmLlHhVvCcSsQqTtAaZz])([^MmLlHhVvCcSsQqTtAaZz]*)", d):
        up, rel = cmd.upper(), cmd.islower()
        v = numbers(args, up)
        if up == "Z":
            out.append(("Z",))
            x, y, last = sx, sy, None
            continue
        n = NEED[up]
        for i in range(0, len(v), n):
            a = v[i : i + n]
            ox, oy = (x, y) if rel else (0, 0)
            quad = quad if up in "QT" else None
            if up == "M":
                x, y = a[0] + ox, a[1] + oy
                sx, sy = x, y
                out.append(("M", x, y))
                up, n = "L", 2
                last = None
            elif up in "LHV":
                x = a[0] + ox if up in "LH" else x
                y = (a[1] + oy if up == "L" else a[0] + oy if up == "V" else y)
                out.append(("L", x, y))
                last = None
            elif up in "CS":
                if up == "S":
                    first = (2 * x - last[0], 2 * y - last[1]) if last else (x, y)
                    p = [*first, a[0] + ox, a[1] + oy, a[2] + ox, a[3] + oy]
                else:
                    p = [a[j] + (ox if j % 2 == 0 else oy) for j in range(6)]
                out.append(("C", *p))
                last, x, y = (p[2], p[3]), p[4], p[5]
            elif up in "QT":
                if up == "T":
                    q, end = ((2 * x - quad[0], 2 * y - quad[1]) if quad else (x, y)), (a[0] + ox, a[1] + oy)
                else:
                    q, end = (a[0] + ox, a[1] + oy), (a[2] + ox, a[3] + oy)
                third = lambda p, m: p + 2 / 3 * (m - p)
                out.append(("C", third(x, q[0]), third(y, q[1]), third(end[0], q[0]), third(end[1], q[1]), *end))
                (x, y), last, quad = end, None, q
                continue
            else:
                ex, ey = a[5] + ox, a[6] + oy
                out += arc(x, y, a[0], a[1], a[2], a[3], a[4], ex, ey)
                x, y, last = ex, ey, None
    return " ".join(c[0] + ",".join(f"{round(n, 3):g}" for n in c[1:]) for c in out)


folder, icons = Path(sys.argv[1]), {}
for name, file in NAMES.items():
    svg = (folder / f"{file}.svg").read_text()
    size = int(re.search(r'viewBox="0 0 (\d+)', svg).group(1))
    icons[name] = [size, " ".join(absolute(d) for d in re.findall(r'<path[^>]*\bd="([^"]+)"', svg))]
target = Path(__file__).parent.parent / "icons.json"
target.write_text(json.dumps(icons, indent=0, separators=(",", ":")) + "\n")
print(len(icons), "icons,", target.stat().st_size, "bytes")
