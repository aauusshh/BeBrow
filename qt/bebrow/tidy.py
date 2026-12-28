"""Order among many tabs."""

from __future__ import annotations

from collections.abc import Sequence


def by_site(sites: Sequence[str]) -> list[int]:
    """The old places in their new order. The same sites come together, in the order of each site's first tab."""
    first: dict[str, int] = {}
    for i, site in enumerate(sites):
        first.setdefault(site.lower(), i)
    return sorted(range(len(sites)), key=lambda i: (first[sites[i].lower()], i))


def twice(addresses: Sequence[str], front: int = -1) -> list[int]:
    """The tabs that show an address another tab shows as well. Of each, the one in front stays, or else the first."""
    stays = {_bare(addresses[front]): front} if 0 <= front < len(addresses) else {}
    for i, a in enumerate(addresses):
        stays.setdefault(_bare(a), i)
    return [i for i, a in enumerate(addresses) if a and stays[_bare(a)] != i]


def _bare(url: str) -> str:
    """A mark after # is a place on the same page, except where a site uses it like an address of its own."""
    page, sign, mark = url.partition("#")
    return url if sign and mark.startswith(("!", "/")) else page
