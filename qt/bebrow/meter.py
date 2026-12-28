"""Measuring what tabs cost.

Memory is private memory: what the system would get back if the process ended.
Shared library pages are left out per tab, because every process maps the same
ones and counting them again would make tabs look worse than they are.

Tabs of one site can share a process.  The system cannot split a process
between tabs, so those tabs show the number for the whole process together with
how many tabs share it.  Nothing is divided up and presented as a measurement.
"""

from __future__ import annotations

import ctypes
import os
import sys
import time
from collections.abc import Callable, Mapping
from dataclasses import dataclass, field
from typing import Protocol

import psutil


@dataclass(frozen=True)
class Cost:
    memory: int = 0
    cpu: float = 0.0  # percent of one processor core
    shared_by: int = 1
    pid: int = 0


@dataclass(frozen=True)
class Snapshot:
    tabs: dict[int, Cost] = field(default_factory=dict)
    helpers: Cost = field(default_factory=Cost)  # embedded frames, network, start-up helpers
    helper_count: int = 0
    core: Cost = field(default_factory=Cost)  # the browser itself: window, lists, caches
    total: int = 0
    cpu: float = 0.0
    taken: float = 0.0


class Reader(Protocol):
    """One process as the meter needs it. Tests supply their own."""

    def memory(self) -> int: ...
    def total_share(self) -> int: ...
    def cpu(self) -> float: ...


def mac_footprint(pid: int, library: str = "/usr/lib/libproc.dylib") -> int:
    """What a Mac's Activity Monitor calls "Memory". The system keeps this figure for every process, so asking costs nothing.
    psutil adds up the memory of a process piece by piece, and once did not come to an end within a minute."""
    usage = (
        ctypes.c_uint64 * 64
    )()  # an identity of 16 bytes, then times and sizes. The eighth of them is the footprint
    if ctypes.CDLL(library).proc_pid_rusage(ctypes.c_int(pid), ctypes.c_int(0), ctypes.byref(usage)):
        raise psutil.NoSuchProcess(pid)
    return usage[2 + 7]


class ProcessReader:
    def __init__(self, pid: int) -> None:
        self._p = psutil.Process(pid)
        self._p.cpu_percent(None)
        self._share = 0

    def memory(self) -> int:
        if sys.platform == "darwin":
            self._share = mac_footprint(self._p.pid)
            return self._share
        try:
            full = self._p.memory_full_info()
        except psutil.NoSuchProcess:
            raise
        except (psutil.Error, OSError, NotImplementedError):  # not allowed, or not known here
            self._share = self._p.memory_info().rss
            return self._share
        # PSS splits shared pages fairly between processes, so it adds up to a true
        # total. Only Linux has it; elsewhere the total is the sum of private memory.
        private = full.uss or full.rss  # some systems cannot tell them apart and say 0
        self._share = getattr(full, "pss", 0) or private
        return private

    def total_share(self) -> int:
        return self._share

    def cpu(self) -> float:
        return self._p.cpu_percent(None)


TOTAL_NOTE = (
    "Total uses proportional memory, so shared pages count once."
    if sys.platform.startswith("linux")
    else "Total adds up private memory. Pages shared between processes are not included."
)


def child_pids() -> list[int]:
    return [p.pid for p in psutil.Process().children(recursive=True)]


class ResourceMeter:
    def __init__(
        self,
        make_reader: Callable[[int], Reader] = ProcessReader,
        children: Callable[[], list[int]] = child_pids,
        clock: Callable[[], float] = time.monotonic,
    ) -> None:
        self._make, self._children, self._clock = make_reader, children, clock
        self._readers: dict[int, Reader] = {}

    def _read(self, pid: int) -> tuple[int, int, float] | None:
        try:
            reader = self._readers.get(pid)
            if reader is None:
                reader = self._readers[pid] = self._make(pid)
            memory = reader.memory()
            return memory, reader.total_share(), reader.cpu()
        except (psutil.Error, OSError):  # ended between listing and reading
            self._readers.pop(pid, None)
            return None

    def sample(self, tab_pids: Mapping[int, int]) -> Snapshot:
        """tab_pids maps a tab id to the process that draws its page (0 when asleep)."""
        me = os.getpid()
        pids = {me, *self._children()}
        for gone in set(self._readers) - pids:
            del self._readers[gone]
        by_pid: dict[int, list[int]] = {}
        for tab, pid in tab_pids.items():
            if pid in pids:
                by_pid.setdefault(pid, []).append(tab)

        tabs: dict[int, Cost] = {}
        core = Cost()
        helper_mem = helper_n = total = 0
        helper_cpu = cpu_sum = 0.0
        for pid in pids:
            got = self._read(pid)
            if got is None:
                continue
            memory, share, cpu = got
            total += share
            cpu_sum += cpu
            if pid in by_pid:
                for tab in by_pid[pid]:
                    tabs[tab] = Cost(memory, cpu, len(by_pid[pid]), pid)
            elif pid == me:
                core = Cost(memory, cpu, 1, pid)
            else:
                helper_mem += memory
                helper_cpu += cpu
                helper_n += 1
        return Snapshot(tabs, Cost(helper_mem, helper_cpu), helper_n, core, total, cpu_sum, self._clock())
