import pytest
from PySide6.QtCore import QUrl

from bebrow.urls import display_url, human_bytes, looks_like_address, parse_input, shown_host

S = "https://search.example/?q=%s"


@pytest.mark.parametrize(
    "text,url",
    [
        ("example.org", "https://example.org"),
        ("example.org/a?b=c#d", "https://example.org/a?b=c#d"),
        ("example.org:8443/x", "https://example.org:8443/x"),
        ("http://example.org/", "http://example.org/"),
        ("localhost:3000", "http://localhost:3000"),
        ("192.168.1.1", "http://192.168.1.1"),
        ("8.8.8.8", "https://8.8.8.8"),
        ("cheap flights", "https://search.example/?q=cheap+flights"),
        ("what is 3.14", "https://search.example/?q=what+is+3.14"),
        ("3.14", "https://search.example/?q=3.14"),
        ("weather", "https://search.example/?q=weather"),
        ("c++ & rust", "https://search.example/?q=c%2B%2B+%26+rust"),
        ("javascript:alert(1)", "https://search.example/?q=javascript%3Aalert%281%29"),
        ("define: word", "https://search.example/?q=define%3A+word"),
    ],
)
def test_parse(text, url):
    assert parse_input(text, S).toString(QUrl.ComponentFormattingOption.FullyEncoded).rstrip("/") == url.rstrip("/")


def test_empty():
    assert parse_input("   ", S).isEmpty()


def test_looks_like_address():
    assert looks_like_address("sub.example.co.uk/path")
    assert not looks_like_address("hello world.com")
    assert not looks_like_address("user:pass")


def test_display():
    assert display_url(QUrl("https://www.example.org/")) == "example.org"
    assert display_url(QUrl("https://example.org/a/")) == "example.org/a/"


def test_human_bytes():
    assert human_bytes(150 * 2**20) == "150 MB"
    assert human_bytes(3 * 2**30) == "3.0 GB"
    assert human_bytes(4096) == "4 KB"


def test_name_before_the_at_sign_is_not_shown():
    assert display_url(QUrl("https://bank.example@evil.example/")) == "evil.example"
    assert display_url(QUrl("https://ann:tea@router.test/x")) == "router.test/x"


@pytest.mark.parametrize(
    "ace, shown",
    [
        ("xn--mnchen-3ya.de", "münchen.de"),  # Latin letters with marks are fine
        ("xn--80ak6aa92e.com", "xn--80ak6aa92e.com"),  # Cyrillic letters that spell "apple"
        ("xn--e1afmkfd.xn--p1ai", "пример.рф"),  # a Russian name under a Russian ending
        ("example.org", "example.org"),
    ],
)
def test_look_alike_hosts_are_shown_in_technical_form(ace, shown):
    url = QUrl(f"https://{ace}/")
    assert shown_host(url) == shown
    assert display_url(url) == shown


def test_two_at_signs_are_not_an_address():
    assert parse_input("http://user:pw@bank.example@evil.example/", S).host() == "search.example"
