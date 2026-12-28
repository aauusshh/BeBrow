import json
from pathlib import Path

import pytest
from conftest import SITE, spin, wait_until
from PySide6.QtWidgets import QComboBox

from bebrow.answers import Answers
from bebrow.ui.dialogs import SettingsDialog

ROOT = Path(__file__).resolve().parents[2]
ALL = json.loads((ROOT / "shared" / "rules" / "answers.json").read_text("utf-8"))
NO = "document.querySelector('p').textContent='said no';this.closest('div').remove()"
YES = "document.querySelector('p').textContent='said yes';this.closest('div').remove()"
BOX = '<div class="zz" style="position:fixed;bottom:0;width:100%;height:160px;background:#ccc"><span>We use cookies to improve your visit.</span>'


@pytest.fixture(scope="module")
def answers():
    return Answers()


@pytest.mark.parametrize("case", ALL["pages"], ids=lambda c: f"{c['host']} {c['names']}")
def test_a_page_gets_the_rules_about_it(answers, case):
    code = answers.page(case["host"], case["names"], case["refuses"], case["hint"])
    assert bool(code) is case["script"]
    names = [r["name"] for r in json.loads(f"[{','.join(answers.rules(case['host'], case['names'], case['hint']))}]")]
    assert set(case.get("rules", ())) <= set(names) and len(names) < 80


@pytest.mark.parametrize("url, wanted", ALL["frames"])
def test_only_frames_that_can_hold_a_notice_are_touched(answers, url, wanted):
    assert bool(answers.in_frame(url)) is wanted


def test_both_versions_have_the_same_files():
    for f in (ROOT / "shared" / "answers").glob("*.[jg][sz]"):
        assert (ROOT / "qt" / "bebrow" / "data" / "answers" / f.name).read_bytes() == f.read_bytes(), f.name


def notice(name: str, buttons: str, script: str = "") -> None:
    SITE.pages[name] = (
        "text/html; charset=utf-8",
        f"<!doctype html><title>n</title><p>words</p>{BOX}{buttons}</div>{script}".encode(),
    )


def test_a_notice_is_refused_and_never_accepted(browser):
    both = f'<button onclick="{YES}">Accept all</button><button onclick="{NO}">Reject all</button>'
    notice("/both", both)
    notice("/yes", f'<button onclick="{YES}">Accept all</button>')
    browser.start()
    text = "document.querySelector('p').textContent"
    tab = browser.open("http://a.test/both")
    spin(1500)
    assert browser.js(tab, text) == "words", "nothing happens unless asked"
    browser.context.settings["cookie_notices"] = "no"
    tab.reload()
    wait_until(lambda: browser.js(tab, text) == "said no", 15, "the notice to be refused")
    other = browser.open("http://b.test/yes")
    spin(6000)
    assert browser.js(other, text) == "words", "a notice with only a yes stays"


def test_makers_of_notices_are_told_no(browser):
    browser.start()
    browser.context.settings["cookie_notices"] = "no"
    for i, (name, box) in enumerate(ALL["notices"].items()):
        SITE.pages[f"/maker{i}"] = (
            "text/html; charset=utf-8",
            f"<!doctype html><title>t</title><p>words</p>{box}".encode(),
        )
        tab = browser.open(f"http://m{i}.test/maker{i}")
        wait_until(lambda tab=tab: browser.js(tab, "document.querySelector('p').textContent") == "said no", 15, name)


def test_a_site_that_keeps_asking_is_left_alone(browser):
    notice("/again", f'<button onclick="{YES}">Accept all</button><button onclick="location.reload()">Reject all</button>',
           "<script>sessionStorage.n=1+ +(sessionStorage.n||0)</script>")  # fmt: skip
    browser.start()
    browser.context.settings["cookie_notices"] = "no"
    tab = browser.open("http://a.test/again")
    spin(12000)
    assert browser.js(tab, "sessionStorage.n") == "3", "two noes, then it stays"


def test_the_choice_is_in_the_settings(browser):
    browser.start()
    dialog = SettingsDialog(browser.window, "Blocking and privacy")
    box = next(b for b in dialog.findChildren(QComboBox) if b.findData("hide") >= 0)
    box.setCurrentIndex(box.findData("no"))
    assert browser.context.settings["cookie_notices"] == "no"
    dialog.close()


def test_nothing_else_is_ever_answered(browser):
    """Boxes that look like a notice and ask for something else, or offer no plain no."""
    style = "position:fixed;bottom:0;left:0;width:100%;min-height:160px;background:#ccc;z-index:99"
    boxes = {
        name: f"<div role=dialog style='{style}'><span>{words}</span>{''.join(f'<button>{b}</button>' for b in buttons)}</div>"
        for name, (words, buttons) in ALL["traps"].items()
    } | ALL["walls"]
    told = "<script>addEventListener('click',e=>{if(e.target.textContent!=='Settings')document.querySelector('p').textContent='pressed '+e.target.textContent},true)</script>"
    end = "<footer>We use cookies. <a href='#c'>Cookie settings</a></footer>"
    browser.start()
    browser.context.settings["cookie_notices"] = "no"
    said = {}
    for i, (name, box) in enumerate(boxes.items()):
        SITE.pages[f"/trap{i}"] = (
            "text/html; charset=utf-8",
            f"<!doctype html><title>t</title><p>words</p>{told}{box}{end}".encode(),
        )
        tab = browser.open(f"http://t{i}.test/trap{i}")
        spin(3800)
        said[name] = browser.js(tab, "document.querySelector('p').textContent")
    assert said == dict.fromkeys(boxes, "words")
