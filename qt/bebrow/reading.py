"""Style rules for people who want pages easier to read or to follow. The same as in the Windows version."""

from __future__ import annotations

import json
from typing import Any

# Settings that open pages follow at once.
NAMES = ("page_font", "text_spacing", "focus_highlight", "underline_links", "less_motion")
FONTS = ("Verdana", "Arial", "Georgia", "Times New Roman", "Courier New", "DejaVu Sans", "Noto Sans")

# Signs drawn with letters of a special font would turn into boxes or words.
TEXT = (
    "body :not(svg,svg *,i,code,pre,kbd,samp,code *,pre *,math,math *,[class*=icon i],[class*=symbol i],"
    "[class^=fa-],[class*=' fa-'],[class*=glyph i],[aria-hidden=true])"
)


def css(s: Any) -> str:
    """Empty while nothing is switched on, so that pages cost no more than before."""
    out = []
    if s["page_font"]:
        out.append(f"body,{TEXT}{{font-family:{json.dumps(s['page_font'])},sans-serif!important}}")
    if s["text_spacing"]:  # the distances that the accessibility guidelines (WCAG 1.4.12) ask pages to bear
        out.append(f"{TEXT}{{line-height:1.6!important;letter-spacing:.12em!important;word-spacing:.16em!important}}")
        out.append("p{margin-bottom:2em!important}")
    if s["focus_highlight"]:  # two colours, so that one of them stands out on any ground
        out.append(
            ":focus-visible{outline:3px solid #ffbf47!important;outline-offset:2px!important;"
            "box-shadow:0 0 0 2px #1b1b1b,0 0 0 7px #1b1b1b!important}"
        )
    if s["underline_links"]:
        out.append(
            "a[href]:not(:has(img,svg,picture)){text-decoration:underline!important;text-underline-offset:.15em}"
        )
    if s["less_motion"]:
        out.append(
            "*,*::before,*::after{animation-duration:.001ms!important;animation-delay:0s!important;"
            "animation-iteration-count:1!important;transition-duration:.001ms!important;"
            "transition-delay:0s!important;scroll-behavior:auto!important}"
        )
    return "\n".join(out)
