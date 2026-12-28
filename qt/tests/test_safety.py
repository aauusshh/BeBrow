"""Promises that must not be broken by accident."""

import os
import re
import sys
from pathlib import Path

import pytest

from bebrow import app
from bebrow.app import FORBIDDEN, engine_flags, prepare_environment

SRC = Path(__file__).resolve().parent.parent / "bebrow"
CODE = {p: p.read_text("utf-8") for p in SRC.rglob("*.py")}


@pytest.mark.parametrize("bad", FORBIDDEN)
def test_protection_cannot_be_switched_off_from_outside(bad):
    flags = engine_flags(f"--foo=1 {bad} {bad}=x", software=True)
    assert "--foo=1" in flags and bad not in flags.split() and f"{bad}=x" not in flags


def test_environment_cannot_disable_the_sandbox(monkeypatch, tmp_path):
    monkeypatch.setenv("QTWEBENGINE_DISABLE_SANDBOX", "1")
    monkeypatch.setenv("QTWEBENGINE_CHROMIUM_FLAGS", "--no-sandbox")
    monkeypatch.setenv("QT_QUICK_BACKEND", "software")
    prepare_environment(tmp_path)
    import os

    assert "QTWEBENGINE_DISABLE_SANDBOX" not in os.environ
    assert "--no-sandbox" not in os.environ["QTWEBENGINE_CHROMIUM_FLAGS"]
    assert "--site-per-process" in os.environ["QTWEBENGINE_CHROMIUM_FLAGS"]


def test_certificates_are_never_accepted():
    assert not any("acceptCertificate" in text for text in CODE.values())
    assert not any("ignoreSslErrors" in text for text in CODE.values())


def test_permissions_are_granted_by_the_question_and_by_a_kept_answer_only():
    hits = [(p.name, len(re.findall(r"\.grant\(\)", text))) for p, text in CODE.items() if ".grant()" in text]
    assert sorted(hits) == [("tab.py", 1), ("window.py", 1)]
    assert "permission.grant() if kept else" in next(t for p, t in CODE.items() if p.name == "tab.py")


def test_only_the_list_makers_are_contacted():
    """Every address in the code is a filter list, a search engine, something a person asks for, or a placeholder."""
    allowed = {
        "easylist.to", "secure.fanboy.co.nz", "duckduckgo.com", "www.startpage.com", "www.ecosia.org",
        "search.brave.com", "www.google.com", "www.bing.com", "example.org", "www.w3.org",
        "translate.google.com",
        # Suggestions while typing, for those who switch them on, and extensions that somebody adds from their makers.
        "ac.ecosia.org", "suggestqueries.google.com", "api.bing.com", "github.com", "api.github.com",
        # Where the short words for searches lead, when a person types one.
        "www.youtube.com", "en.wikipedia.org",
    }  # fmt: skip
    found = {m for text in CODE.values() for m in re.findall(r"https?://([a-z0-9.-]+\.[a-z]+)", text)}
    assert found <= allowed


def test_no_password_or_encryption_code():
    for path, text in CODE.items():
        assert not re.search(r"\b(from|import) (cryptography|Crypto|keyring|nacl)\b", text), path


def test_start_refuses_without_a_sandbox_and_says_what_to_do(monkeypatch, tmp_path, capsys):
    from bebrow import sandbox

    monkeypatch.setattr(sandbox, "available", lambda: False)
    monkeypatch.delenv("DISPLAY", raising=False)
    monkeypatch.delenv("WAYLAND_DISPLAY", raising=False)
    monkeypatch.setattr("os.geteuid", lambda: 1000, raising=False)
    monkeypatch.setattr(app, "prepare_environment", lambda _folder: None)
    assert app.main(["--data-dir", str(tmp_path)]) == 3
    said = capsys.readouterr().err
    assert "sandbox" in said
    assert "--no-sandbox" not in said


def test_ubuntu_advice_names_this_program_only(monkeypatch, tmp_path):
    from bebrow import sandbox

    switch = tmp_path / "switch"
    switch.write_text("1")
    monkeypatch.setattr(sandbox, "APPARMOR_SWITCH", switch)
    text = sandbox.advice(tmp_path)
    profile = (tmp_path / "apparmor-profile").read_text()
    assert "/etc/apparmor.d/bebrow" in text
    assert os.path.realpath(sys.executable) in profile
    assert "userns" in profile


@pytest.mark.skipif(not sys.platform.startswith("linux"), reason="a Linux kernel feature")
def test_sandbox_check_leaves_this_process_alone():
    from bebrow import sandbox

    before = os.readlink("/proc/self/ns/user")
    assert sandbox.available(), "the tests with the real engine need it too"
    assert os.readlink("/proc/self/ns/user") == before
