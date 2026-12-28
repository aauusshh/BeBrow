"""The sleep rules, without a browser."""

import pytest

from bebrow.sleep import Action, Level, SleepConfig, TabInfo, Why, plan

NOW = 10_000.0
CFG = SleepConfig(freeze_after=60, discard_after=600, live_limit=5, limit_grace=15, busy_after=20)


def tab(i, idle, level=Level.LIVE, keep=(), **kw):
    return TabInfo(i, level, NOW - idle, frozenset(keep), **kw)


def decide(tabs, cfg=CFG):
    return {a.tab: a.to for a in plan(tabs, NOW, cfg)}


def test_nothing_happens_to_recent_tabs():
    assert decide([tab(1, 5), tab(2, 30)]) == {}


def test_idle_tab_is_frozen_then_discarded():
    assert decide([tab(1, 61)]) == {1: Level.FROZEN}
    assert decide([tab(1, 61, Level.FROZEN)]) == {}
    assert decide([tab(1, 601, Level.FROZEN)]) == {1: Level.ASLEEP}


def test_timers_are_adjustable():
    slow = SleepConfig(freeze_after=1000, discard_after=2000)
    assert decide([tab(1, 601)], slow) == {}
    assert decide([tab(1, 1001)], slow) == {1: Level.FROZEN}


@pytest.mark.parametrize("why", list(Why))
def test_every_protection_beats_timers_limit_budget_and_busy_rule(why):
    strict = SleepConfig(freeze_after=1, discard_after=2, live_limit=1, limit_grace=0, busy_after=1, memory_budget=1)
    held = tab(1, 5000, keep=[why], memory=10**9, busy_since=NOW - 500)
    assert 1 not in decide([held, tab(2, 0, keep=[Why.VISIBLE])], strict)


def test_limit_takes_least_recently_used_first():
    tabs = [tab(i, idle=20 + i) for i in range(8)]  # 7 is the oldest
    assert decide(tabs) == {7: Level.ASLEEP, 6: Level.ASLEEP, 5: Level.ASLEEP}


def test_over_limit_but_just_left_is_only_paused():
    tabs = [tab(i, idle=i) for i in range(6)]
    assert decide(tabs) == {5: Level.FROZEN}


def test_protected_tabs_count_towards_the_limit():
    tabs = [tab(i, 50, keep=[Why.PINNED]) for i in range(4)] + [tab(4, 40), tab(5, 30), tab(6, 0, keep=[Why.VISIBLE])]
    assert decide(tabs) == {4: Level.ASLEEP, 5: Level.ASLEEP}


def test_limit_cannot_be_met_when_everything_is_protected():
    assert decide([tab(i, 9999, keep=[Why.AUDIO]) for i in range(10)]) == {}


def test_sleeping_tabs_do_not_count():
    tabs = [tab(i, 5000, Level.ASLEEP) for i in range(50)] + [tab(100 + i, 1) for i in range(5)]
    assert decide(tabs) == {}


def test_busy_background_tab_is_paused():
    assert decide([tab(1, 30, busy_since=NOW - 25)]) == {1: Level.FROZEN}
    assert decide([tab(1, 30, busy_since=NOW - 5)]) == {}
    assert decide([tab(1, 30, busy_since=NOW - 25)], SleepConfig(busy_after=None)) == {}


def test_memory_budget_frees_oldest_until_it_fits():
    tabs = [tab(1, 50, memory=300), tab(2, 40, memory=300), tab(3, 30, memory=300)]
    cfg = SleepConfig(freeze_after=1e6, discard_after=1e6, memory_budget=650)
    assert decide(tabs, cfg) == {1: Level.ASLEEP}


def test_switched_off_means_off():
    assert plan([tab(1, 1e6)], NOW, SleepConfig(enabled=False)) == []


def test_battery_only_ever_tightens():
    b = SleepConfig(freeze_after=10, discard_after=100, live_limit=2).on_battery()
    assert (b.freeze_after, b.discard_after, b.live_limit) == (10, 100, 2)
    b = SleepConfig().on_battery()
    assert (b.freeze_after, b.discard_after, b.live_limit) == (30, 300, 3)


def test_reason_is_given():
    (a,) = plan([tab(1, 61)], NOW, CFG)
    assert a == Action(1, Level.FROZEN) and a.reason
