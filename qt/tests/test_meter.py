import os
import sys
import time

import psutil
import pytest

from bebrow.meter import ResourceMeter, mac_footprint


class Fake:
    def __init__(self, memory, cpu):
        self._m, self._c = memory, cpu

    def memory(self):
        return self._m

    def total_share(self):
        return self._m // 2

    def cpu(self):
        return self._c


def meter(table, dead=()):
    def make(pid):
        if pid in dead:
            raise psutil.NoSuchProcess(pid)
        return Fake(*table[pid])

    return ResourceMeter(make, lambda: [p for p in table if p != os.getpid()], lambda: 1.0)


def test_shared_process_is_labelled_not_divided():
    me = os.getpid()
    snap = meter({me: (100, 1), 11: (40, 5), 12: (60, 7), 13: (8, 0)}).sample({1: 11, 2: 11, 3: 12, 4: 0})
    assert snap.tabs[1].memory == snap.tabs[2].memory == 40
    assert snap.tabs[1].shared_by == snap.tabs[2].shared_by == 2
    assert snap.tabs[3].shared_by == 1
    assert 4 not in snap.tabs
    assert (snap.core.memory, snap.helpers.memory, snap.helper_count) == (100, 8, 1)


def test_total_counts_a_shared_process_once():
    me = os.getpid()
    snap = meter({me: (100, 1), 11: (40, 5)}).sample({1: 11, 2: 11, 3: 11})
    assert snap.total == 70 and snap.cpu == 6


def test_process_that_ends_while_measuring():
    me = os.getpid()
    snap = meter({me: (100, 1), 11: (40, 5)}, dead={11}).sample({1: 11})
    assert snap.tabs == {} and snap.core.memory == 100


def test_real_process():
    snap = ResourceMeter().sample({})
    assert snap.core.memory > 1_000_000 and snap.total > 1_000_000


@pytest.mark.skipif(sys.platform != "darwin", reason="a figure only a Mac has")
def test_memory_on_a_mac_is_what_the_activity_monitor_says():
    before = mac_footprint(os.getpid())
    much = bytearray(os.urandom(1 << 20) * 60)
    after = mac_footprint(os.getpid())
    assert 5 << 20 < before < after - (50 << 20) and len(much) == 60 << 20
    with pytest.raises(psutil.NoSuchProcess):
        mac_footprint(99999999)
    start = time.perf_counter()
    for _ in range(100):
        mac_footprint(os.getpid())
    assert time.perf_counter() - start < 0.5


def test_a_process_that_hides_its_details_is_still_counted(monkeypatch):
    def refuse(self):
        raise OSError(87, "not available here")

    monkeypatch.setattr("psutil.Process.memory_full_info", refuse)
    snap = ResourceMeter().sample({})
    assert snap.core.memory > 1_000_000 and snap.total > 1_000_000
