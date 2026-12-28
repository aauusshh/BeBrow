"""Draws a text as a QR code (ISO/IEC 18004), for taking a page along to a phone. Made here, so no address goes to a
service for it. The same code as in the Windows version, for error correction level M and the versions 1 to 25."""

from __future__ import annotations

CHECK = (10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28)
BLOCKS = (1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21)
MASKS = (
    lambda x, y: (x + y) % 2 == 0, lambda x, y: y % 2 == 0, lambda x, y: x % 3 == 0, lambda x, y: (x + y) % 3 == 0,
    lambda x, y: (x // 3 + y // 2) % 2 == 0, lambda x, y: x * y % 2 + x * y % 3 == 0, lambda x, y: (x * y % 2 + x * y % 3) % 2 == 0,
    lambda x, y: ((x + y) % 2 + x * y % 3) % 2 == 0,
)  # fmt: skip


def _raw(v: int) -> int:
    n = (16 * v + 128) * v + 64
    if v >= 2:
        a = v // 7 + 2
        n -= (25 * a - 10) * a - 55
        if v >= 7:
            n -= 36
    return n


def draw(text: str) -> list[list[bool]] | None:
    """Rows of squares, true for dark. None when the text is too long."""
    data = text.encode()
    for v in range(1, len(CHECK) + 1):
        room = _raw(v) // 8 - CHECK[v - 1] * BLOCKS[v - 1]
        if (12 if v < 10 else 20) + len(data) * 8 <= room * 8:
            return _draw(v, _words(v, data, room))
    return None


def _words(v: int, data: bytes, room: int) -> bytes:
    bits = "0100" + format(len(data), f"0{8 if v < 10 else 16}b") + "".join(format(b, "08b") for b in data)
    bits += "0" * min(4, room * 8 - len(bits))
    bits += "0" * (-len(bits) % 8)
    words = bytes(int(bits[i : i + 8], 2) for i in range(0, len(bits), 8))
    words += (b"\xec\x11" * room)[: room - len(words)]
    # Spread over the blocks, each with its own check bytes.
    blocks, check, all_ = BLOCKS[v - 1], CHECK[v - 1], _raw(v) // 8
    small, size = blocks - all_ % blocks, all_ // blocks - check
    divisor, parts, at = _divisor(check), [], 0
    for b in range(blocks):
        end = at + size + (b >= small)
        parts.append((words[at:end], _remainder(words[at:end], divisor)))
        at = end
    return bytes(
        [d[i] for i in range(size + 1) for d, _ in parts if i < len(d)] + [c[i] for i in range(check) for _, c in parts]
    )


def _times(a: int, b: int) -> int:
    z = 0
    for i in range(7, -1, -1):
        z = z << 1 ^ (z >> 7) * 0x11D
        z ^= (b >> i & 1) * a
    return z


def _divisor(n: int) -> list[int]:
    d, root = [0] * (n - 1) + [1], 1
    for _ in range(n):
        d = [_times(d[j], root) ^ (d[j + 1] if j + 1 < n else 0) for j in range(n)]
        root = _times(root, 2)
    return d


def _remainder(data: bytes, divisor: list[int]) -> list[int]:
    r = [0] * len(divisor)
    for b in data:
        f = b ^ r[0]
        r = [x ^ _times(d, f) for x, d in zip([*r[1:], 0], divisor, strict=True)]
    return r


def _draw(v: int, words: bytes) -> list[list[bool]]:
    n = v * 4 + 17
    dark = [[False] * n for _ in range(n)]
    taken = [[False] * n for _ in range(n)]

    def put(x: int, y: int, on: bool) -> None:
        dark[y][x], taken[y][x] = on, True

    def form(m: int) -> None:
        rest = m  # level M is 00
        for _ in range(10):
            rest = rest << 1 ^ (rest >> 9) * 0x537
        bits = (m << 10 | rest) ^ 0x5412
        b = [bool(bits >> i & 1) for i in range(15)]
        for i in range(6):
            put(8, i, b[i])
        put(8, 7, b[6])
        put(8, 8, b[7])
        put(7, 8, b[8])
        for i in range(9, 15):
            put(14 - i, 8, b[i])
        for i in range(8):
            put(n - 1 - i, 8, b[i])
        for i in range(8, 15):
            put(8, n - 15 + i, b[i])
        put(8, n - 8, True)

    for i in range(n):
        put(6, i, i % 2 == 0)
        put(i, 6, i % 2 == 0)
    for cx, cy in ((3, 3), (n - 4, 3), (3, n - 4)):
        for dy in range(-4, 5):
            for dx in range(-4, 5):
                if 0 <= cx + dx < n and 0 <= cy + dy < n:
                    put(cx + dx, cy + dy, max(abs(dx), abs(dy)) not in (2, 4))
    if v >= 2:
        many = v // 7 + 2
        step = (v * 8 + many * 3 + 5) // (many * 4 - 4) * 2
        spots = [6, *reversed([n - 7 - i * step for i in range(many - 1)])]
        for i in range(many):
            for j in range(many):
                if (i, j) not in ((0, 0), (0, many - 1), (many - 1, 0)):
                    for dy in range(-2, 3):
                        for dx in range(-2, 3):
                            put(spots[i] + dx, spots[j] + dy, max(abs(dx), abs(dy)) != 1)
    form(0)
    if v >= 7:
        rest = v
        for _ in range(12):
            rest = rest << 1 ^ (rest >> 11) * 0x1F25
        bits = v << 12 | rest
        for i in range(18):
            on = bool(bits >> i & 1)
            put(n - 11 + i % 3, i // 3, on)
            put(i // 3, n - 11 + i % 3, on)

    k, right = 0, n - 1
    while right >= 1:
        if right == 6:
            right = 5
        for y0 in range(n):
            for j in range(2):
                x, y = right - j, y0 if (right + 1) & 2 else n - 1 - y0
                if not taken[y][x] and k < len(words) * 8:
                    dark[y][x] = bool(words[k >> 3] >> 7 - (k & 7) & 1)
                    k += 1
        right -= 2

    def mask(m: int) -> None:
        for y in range(n):
            for x in range(n):
                if not taken[y][x] and MASKS[m](x, y):
                    dark[y][x] = not dark[y][x]

    def cost(m: int) -> int:
        mask(m)
        form(m)
        p = _penalty(dark, n)
        mask(m)
        return p

    best = min(range(8), key=cost)  # the pattern that makes it easiest to read
    mask(best)
    form(best)
    return dark


def _penalty(m: list[list[bool]], n: int) -> int:
    p = 0
    for lines in (m, [list(c) for c in zip(*m, strict=True)]):
        for line in lines:
            s = "".join("1" if x else "0" for x in line)
            run = 1
            for b in range(1, n):
                run = run + 1 if s[b] == s[b - 1] else 1
                p += 3 if run == 5 else 1 if run > 5 else 0
            wide = "0000" + s + "0000"  # looks like one of the three large corners
            at = wide.find("1011101")
            while at >= 0:
                p += 40 * (wide[at - 4 : at] == "0000" or wide[at + 7 : at + 11] == "0000")
                at = wide.find("1011101", at + 1)
    for y in range(1, n):
        for x in range(1, n):
            p += 3 * (m[y][x] == m[y - 1][x] == m[y][x - 1] == m[y - 1][x - 1])
    count = sum(map(sum, m))
    return p + max(0, (abs(count * 20 - n * n * 10) + n * n - 1) // (n * n) - 1) * 10
