"""Extensions from the people who make them."""

import json

import pytest

from bebrow.makers import MAKERS

CASES = [
    ("ubol", "uBOLite_2025.711.1256", "uBOLite_2025.711.1256.edge.mv3.zip", "uBOLite_2025.711.1256.chromium.mv3.zip"),
    ("bitwarden", "browser-v2026.9.2", "browser-source-2026.9.2.zip", "dist-chrome-2026.9.2.zip"),
    ("keepassxc", "1.10.5.1", "keepassxc-browser_1.10.5.1_firefox.zip", "keepassxc-browser_1.10.5.1_chromium.zip"),
    ("darkreader", "v4.9.138", "darkreader-chrome.zip", "darkreader-chrome-mv3.zip"),
    ("sponsorblock", "6.1.7", "ChromeExtensionBeta.zip", "ChromeExtension.zip"),
    ("violentmonkey", "v2.50.0", "Violentmonkey-webext-v2.50.0.zip", "Violentmonkey-mv3-v2.50.0.zip"),
]


@pytest.mark.parametrize("key,tag,other,right", CASES)
def test_newest_finished_file(key, tag, other, right):
    m = next(x for x in MAKERS if x.key == key)

    def asset(name, t, host="https://github.com"):
        return {"name": name, "browser_download_url": f"{host}/{m.repository}/releases/download/{t}/{name}"}

    def answer(host="https://github.com"):
        return json.dumps(
            [
                {"tag_name": "desktop-v9", "assets": [{"name": "x", "browser_download_url": "y"}]},
                {"tag_name": tag, "prerelease": True, "assets": [asset(right, "beta", host)]},
                {"tag_name": tag, "assets": [asset(other, tag, host), asset(right, tag, host)]},
            ]
        )

    assert m.newest(answer()) == (tag, f"https://github.com/{m.repository}/releases/download/{tag}/{right}")
    assert m.newest(answer("https://evil.example")) is None
    assert m.newest('{"message": "API rate limit exceeded"}') is None
    assert m.newest("<html>") is None


def test_the_same_ones_as_on_windows():
    from pathlib import Path

    file = Path(__file__).resolve().parents[2] / "windows/Core/Packages.cs"
    if not file.exists():
        pytest.skip("the Windows version is not here")
    text = file.read_text("utf-8")
    for m in MAKERS:
        assert f'new("{m.key}", "{m.name}", "{m.about}", "{m.repository}", "{m.tag}", "{m.file}")' in text


def test_one_from_its_maker_is_remembered_with_its_version(browser, monkeypatch, tmp_path):
    import io
    import zipfile

    browser.start()
    makers, w = browser.context.makers, browser.window
    m = MAKERS[3]
    packed = io.BytesIO()
    with zipfile.ZipFile(packed, "w") as z:
        z.writestr("manifest.json", json.dumps({"manifest_version": 3, "name": m.name, "version": "1"}))
    url = f"https://github.com/{m.repository}/releases/download/v1/{m.file}"
    listed = json.dumps([{"tag_name": "v1", "assets": [{"name": m.file, "browser_download_url": url}]}])
    asked = []

    def fetch(address, most, done):
        asked.append(address)
        done(packed.getvalue() if address == url else listed.encode())

    monkeypatch.setattr(makers, "_fetch", fetch)
    monkeypatch.setattr(w, "ask_extension", lambda x: False)
    makers.get(m, w)
    assert asked == [m.releases, url] and not makers.have() and not browser.context.extensions.all
    monkeypatch.setattr(w, "ask_extension", lambda x: True)
    makers.get(m, w)
    assert makers.have() == {m.key: {"folder": m.name, "version": "v1"}} and not makers.busy
    makers.look_for_newer(w)
    assert "up to date" in w.area.toast._text.text()
    browser.context.extensions.remove(browser.context.extensions.all[0])
    assert not makers.have()
