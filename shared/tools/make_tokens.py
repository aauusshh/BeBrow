#!/usr/bin/env python3
"""Writes the colours, sizes and icons from tokens.json and icons.json into the form each version needs."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
t = json.loads((ROOT / "shared/tokens.json").read_text())
icons = json.loads((ROOT / "shared/icons.json").read_text())


def camel(s):
    return "".join(p.capitalize() for p in s.split("-"))


def argb(c):
    c = c.lstrip("#")
    return f"0x{c[6:8] or 'FF'}{c[:6]}".upper().replace("0X", "0x")


names = list(t["light"])
cs = ["// Written by shared/tools/make_tokens.py. Do not edit.", "namespace Bebrow.Kit;", "",
      "/// <summary>One look: every colour as 0xAARRGGBB.</summary>",
      f"public sealed partial record Palette(bool Dark, {', '.join('uint ' + camel(n) for n in names)})", "{"]
for mode in ("light", "dark"):
    cs.append(f"    public static readonly Palette {mode.capitalize()}Look = new({'true' if mode == 'dark' else 'false'}, {', '.join(argb(t[mode][n]) for n in names)});")
cs += ["}", "", "/// <summary>Sizes at 100% scaling.</summary>", "public static class Sizes", "{"]
cs += [f"    public const int {camel(k)} = {v};" for k, v in t["size"].items()]
cs += ["}", "", "/// <summary>Icons from Microsoft's Fluent UI System Icons (MIT): box size, then absolute M, L, C and Z commands.</summary>",
       "public static class Icons", "{", "    public static (int Box, string Path) Get(string name) => name switch", "    {"]
cs += [f'        "{k}" => ({v[0]}, "{v[1]}"),' for k, v in icons.items()]
cs += ['        _ => throw new ArgumentException(name),', "    };", "}", ""]
(ROOT / "windows/Kit/Tokens.g.cs").write_text("\n".join(cs))

css = ["/* Written by shared/tools/make_tokens.py. Do not edit. */", ":root{color-scheme:light;" + "".join(f"--{k}:{v};" for k, v in t["light"].items()) + "}",
       "@media (prefers-color-scheme:dark){:root{color-scheme:dark;" + "".join(f"--{k}:{v};" for k, v in t["dark"].items()) + "}}", ""]
(ROOT / "shared/pages").mkdir(exist_ok=True)
(ROOT / "shared/pages/tokens.css").write_text("\n".join(css))

py = ['"""Written by shared/tools/make_tokens.py. Do not edit."""', "", f"LIGHT = {json.dumps(t['light'])}", f"DARK = {json.dumps(t['dark'])}", f"SIZE = {json.dumps(t['size'])}",
      "", "# Icons from Microsoft's Fluent UI System Icons (MIT): box size, then an SVG path.", "ICONS = {"]
py += [f"    {json.dumps(k)}: ({v[0]}, {json.dumps(v[1])})," for k, v in icons.items()] + ["}", ""]
(ROOT / "qt/bebrow/ui/tokens.py").write_text("\n".join(py))
