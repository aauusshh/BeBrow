"""The same bookmarks on several computers. shared/rules/share.json holds the cases that the version for Windows answers too."""

import json
import random
from pathlib import Path
from types import SimpleNamespace

import pytest
from conftest import spin, wait_until

from bebrow import share
from bebrow.settings import Settings
from bebrow.share import Computer, Mark, Sent, Sharing
from bebrow.storage import Entry, Library

SHARED = Path(__file__).resolve().parents[2] / "shared" / "rules"
CASES = json.loads((SHARED / "share.json").read_text("utf-8"))["cases"]


def marks(all_):
    return {u: Mark("", "", 0, m[0], True) if len(m) == 1 else Mark(*m) for u, m in all_.items()}


@pytest.mark.parametrize("case", CASES, ids=lambda c: c["name"])
def test_bookmarks_of_several_computers(case):
    known, now = marks(case["known"]), case.get("now", 1000)
    here = [Entry(u, t, a, 1, f) for u, t, f, a in case["here"]]
    others = [Computer(marks=marks(o)) for o in case["others"]]
    if case.get("join"):
        share.join(known, here, others, now)
    else:
        share.notice(known, here, now)
    share.take(known, others)
    assert known == marks(case["after"])
    add, change, remove = share.steps(known, here)
    got = {"add": [e.url for e in add], "change": [e.url for e in change], "remove": remove}
    assert {k: v for k, v in got.items() if v} == case["do"]


def meet(seed):
    """Three computers change things at random and look into the folder at random."""
    r, now = random.Random(seed), 1000
    here = [{}, {}, {}]
    files = [Computer(share.new_id(), f"PC{i}") for i in range(3)]
    joined = [False] * 3

    def look(i):
        others = [Computer.read(json.loads(json.dumps(files[j].to_json()))) for j in range(3) if j != i and joined[j]]
        if joined[i]:
            share.notice(files[i].marks, here[i].values(), now + i * 7)
        else:
            share.join(files[i].marks, here[i].values(), others, now)
        joined[i] = True
        share.take(files[i].marks, others)
        add, change, remove = share.steps(files[i].marks, here[i].values())
        here[i].update({e.url: e for e in add + change})
        for u in remove:
            del here[i][u]

    for _ in range(200):
        now += r.randrange(1, 50)
        i, url = r.randrange(3), f"https://{r.randrange(12)}.example/"
        match r.randrange(4):
            case 0:
                here[i][url] = Entry(url, f"t{r.randrange(5)}", now, 1, f"f{r.randrange(3)}")
            case 1:
                here[i].pop(url, None)
            case _:
                look(i)
    for i in range(9):
        look(i % 3)
        now += 1
    said = [sorted((e.url, e.title, e.folder) for e in h.values()) for h in here]
    return said


def test_all_computers_come_to_the_same_end():
    for seed in range(40):
        a, b, c = meet(seed)
        assert a == b == c


def test_what_others_wrote_is_checked():
    ident = share.new_id()
    assert share.is_id(ident)
    assert Computer.read(None) is None
    assert Computer.read({"bebrow": 1, "id": "../../x"}) is None
    assert Computer.read({"bebrow": 2, "id": ident}) is None
    c = Computer.read(
        {
            "bebrow": 1, "id": ident, "name": "Lap\ntop", "when": 5,
            "bookmarks": {
                "javascript:alert(1)": {"title": "x", "changed": 5}, "https://a.example/": {"title": "A\x07", "folder": 7, "added": -3, "changed": 5},
                "https://b.example/": {"changed": "soon"}, "https://c.example/": 7, "file:///etc/passwd": {"changed": 5},
            },
            "tabs": [{"url": "data:text/html,x"}, {"url": "https://t.example/", "title": "T"}, 5],
            "sent": [{"key": ident, "to": ident, "url": "file:///C:/x.exe"}, {"key": ident, "to": ident, "url": "https://s.example/", "when": 9}],
        }
    )  # fmt: skip
    assert c.name == "Lap top"
    assert c.marks == {"https://a.example/": Mark("A", "", 5, 5)}
    assert [t.url for t in c.tabs] == ["https://t.example/"]
    assert [s.url for s in c.sent] == ["https://s.example/"]
    assert share.file_name("A/B:C", ident) == f"Bebrow on A-B-C ({ident}).json"


def test_a_sent_page_arrives_once_and_only_where_it_should():
    a, b, key = share.new_id(), share.new_id(), share.new_id()
    one = Computer(a, "A", sent=[Sent(key, b, "https://x.example/", "X", 100)])
    assert len(share.arrived([one], b, [], 200)) == 1
    assert not share.arrived([one], a, [], 200)
    assert not share.arrived([one], b, [key], 200)
    assert not share.arrived([one], b, [], 1e8)
    assert len(share.kept([Sent(key, b, "", "", i) for i in range(50)], 100)) == share.MOST_SENT


class Bar:
    def __init__(self):
        self.asked, self.buttons = "", {}

    def isVisible(self):  # noqa: N802
        return bool(self.asked)

    def ask(self, text, buttons):
        self.asked, self.buttons = text, {t: do for t, do, _main in buttons}

    def hide(self):
        self.asked = ""


class Pc:
    """A computer with bookmarks, and a window that is in use."""

    def __init__(self, folder, shared, name):
        folder.mkdir(exist_ok=True)
        self.folder, self.windows, self.opened = folder, [], []
        self.settings = Settings(folder / "settings.json")
        self.settings["share_folder"], self.settings["share_name"] = str(shared), name
        self.library = Library(folder / "library.db")
        self.sharing = Sharing(self)
        self.window = SimpleNamespace(
            kept=True, tabs=[], infobar=Bar(), marks_changed=lambda: None, isActiveWindow=lambda: True,
            new_tab=lambda u: self.opened.append(u.toString()), area=SimpleNamespace(toast=SimpleNamespace(say=print)),
        )  # fmt: skip
        self.windows.append(self.window)
        self.sharing.start()

    def close(self):
        self.sharing.end()
        self.library.close()


def test_two_computers(tmp_path):
    shared = tmp_path / "shared"
    shared.mkdir()
    desk = Pc(tmp_path / "desk", shared, "Desk")
    desk.library.add_bookmark("https://one.example/", "One", "News")
    desk.library.add_bookmark("https://two.example/", "Two")
    desk.sharing.look()
    wait_until(lambda: len(list(shared.glob("Bebrow on Desk (*).json"))) == 1)
    lap = Pc(tmp_path / "lap", shared, "Lap")
    lap.library.add_bookmark("https://three.example/", "Three")
    wait_until(lambda: len(lap.library.bookmarks()) == 3)
    assert lap.library.bookmark("https://one.example/").folder == "News"
    lap.library.remove_bookmark("https://two.example/")
    lap.sharing.send(lap.sharing.others[0], "https://sent.example/", "A page")
    wait_until(lambda: "sent.example" in next(shared.glob("Bebrow on Lap*")).read_text())
    wait_until(lambda: not lap.sharing._busy)
    desk.sharing.look()
    wait_until(lambda: {e.title for e in desk.library.bookmarks()} == {"One", "Three"})
    wait_until(lambda: desk.window.infobar.asked == "Lap sent this page: A page, sent.example")
    desk.window.infobar.buttons["Open"]()
    assert desk.opened == ["https://sent.example/"]
    desk.sharing.look()
    wait_until(lambda: not desk.sharing._busy)
    assert not desk.window.infobar.asked, "shown once only"
    # Closing tells the last change, and the next start takes it from there.
    desk.library.remove_bookmark("https://one.example/")
    desk.close()
    lap.sharing.look()
    wait_until(lambda: [e.title for e in lap.library.bookmarks()] == ["Three"])
    lap.settings["share_folder"] = ""
    assert not list(shared.glob("Bebrow on Lap*"))
    assert len(lap.library.bookmarks()) == 1
    lap.close()


def test_two_computers_that_change_things_at_the_same_moment(tmp_path):
    shared = tmp_path / "shared"
    shared.mkdir()
    pcs = [Pc(tmp_path / n, shared, n) for n in ("desk", "lap")]
    for n in range(40):
        for pc, name in zip(pcs, "ab", strict=True):
            pc.library.add_bookmark(f"https://{name}.example/{n}", f"{name} {n}", "News")
            pc.library.add_bookmark("https://same.example/", f"{name} {n}")
            if n % 5 == 4:
                pc.library.remove_bookmark(f"https://{name}.example/{n - 1}")
            pc.sharing.look()  # both write now, and neither waits for the other
        for f in shared.glob("Bebrow on *).json"):  # what a copying service may leave behind
            text = f.read_text()
            f.with_name(f.name.replace(").json", ") conflicted copy.json")).write_text(
                text if n % 2 else text[: len(text) // 2]
            )
        spin(10)
    wanted = sorted(
        [f"https://{c}.example/{n}" for c in "ab" for n in range(40) if n % 5 != 3] + ["https://same.example/"]
    )

    def the_same():
        for pc in pcs:
            pc.sharing.look()
        spin(50)
        return all(sorted(e.url for e in pc.library.bookmarks()) == wanted for pc in pcs)

    wait_until(the_same, 15, "both to have everything once")
    wait_until(
        lambda: the_same() and len({pc.library.bookmark("https://same.example/").title for pc in pcs}) == 1,
        5,
        "one title for both",
    )
    for pc in pcs:
        pc.close()


def test_many_gone_are_asked_about(tmp_path):
    shared = tmp_path / "shared"
    shared.mkdir()
    pc = Pc(tmp_path / "pc", shared, "Desk")
    pc.library.import_bookmarks([Entry(f"https://{i}.example/", "n", 1000 + i) for i in range(30)])
    pc.sharing.look()
    wait_until(lambda: any("29.example" in f.read_text() for f in shared.glob("*.json")))
    wait_until(lambda: not pc.sharing._busy)
    for i in range(25):
        pc.library.remove_bookmark(f"https://{i}.example/")
    pc.sharing.look()
    wait_until(lambda: pc.window.infobar.asked.startswith("25 bookmarks are gone"))
    assert "gone" not in next(shared.glob("*.json")).read_text()
    pc.window.infobar.buttons["Bring them back here"]()
    assert len(pc.library.bookmarks()) == 30
    pc.close()


def test_a_folder_that_is_away_changes_nothing(tmp_path):
    pc = Pc(tmp_path / "pc", tmp_path / "stick", "Desk")
    pc.library.add_bookmark("https://one.example/", "One")
    wait_until(lambda: "not there" in pc.sharing.status)
    assert len(pc.library.bookmarks()) == 1
    assert not (tmp_path / "stick").exists()
    pc.close()
