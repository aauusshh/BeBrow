import json
from pathlib import Path

import pytest

from bebrow import typed

ALL = json.loads((Path(__file__).resolve().parents[2] / "shared" / "rules" / "typed.json").read_text("utf-8"))


@pytest.mark.parametrize("text, answer", ALL["sums"])
def test_sums_are_worked_out(text, answer):
    assert typed.sum_of(text) == answer


@pytest.mark.parametrize("text, word, address", ALL["searches"])
def test_short_words_search_where_they_should(text, word, address):
    assert typed.search(text, ALL["words"]) == (word, address)


def test_deep_nonsense_ends():
    assert typed.sum_of("(" * 90 + "1") == typed.sum_of("1+" + "-" * 90 + "1") == ""


def test_the_words_that_come_with_it_work():
    assert len(typed.words(typed.WORDS)) == 4


def test_the_address_field_offers_both(browser):
    b = browser
    b.start()
    bar = b.window.address
    bar.setFocus()
    bar.setText("yt lo-fi")
    bar._edited("yt lo-fi")
    rows = [bar.list.item(i).text() for i in range(bar.list.count())]
    assert rows[0].startswith("lo-fi    Search on") and "youtube.com" in rows[0] and rows[1].startswith("yt lo-fi")
    bar.setText("12*3.5")
    bar._edited("12*3.5")
    row = next(bar.list.item(i) for i in range(bar.list.count()) if bar.list.item(i).text().startswith("= 42"))
    assert bar.list.currentRow() == 0, "Enter still searches"
    n = len(b.window.tabs)
    bar._use(row, False)
    from PySide6.QtGui import QGuiApplication

    assert QGuiApplication.clipboard().text() == "42" and len(b.window.tabs) == n
