"""Colours, icons and the style sheet. One place, so light and dark stay in step."""

from __future__ import annotations

from dataclasses import dataclass
from functools import lru_cache

from PySide6.QtCore import QByteArray, QRectF, QSize, Qt
from PySide6.QtGui import QColor, QGuiApplication, QIcon, QPainter, QPalette, QPixmap
from PySide6.QtSvg import QSvgRenderer

from bebrow.ui import tokens
from bebrow.ui.logo import LOGO


@dataclass(frozen=True)
class Palette:
    """The colours of shared/tokens.json under the names this code uses. Hover and press lie over what is below them."""

    dark: bool
    frame: str  # behind tabs
    bar: str  # toolbar and the tab in front
    page: str  # new tab page, notices
    popup: str  # menus, lists that open, side panel
    popup_line: str
    field: str
    field_line: str
    raised: str  # under the mouse
    press: str
    line: str
    ink: str
    soft: str
    faint: str
    accent: str
    accent_hover: str
    accent_ink: str
    accent_wash: str  # selected text and rows
    meter: str  # the line under a tab that is not in front
    warn: str
    danger: str
    private: str


def _palette(dark: bool) -> Palette:
    t = tokens.DARK if dark else tokens.LIGHT
    c = {k.replace("-", "_"): _qt(v) for k, v in t.items()}
    return Palette(
        dark=dark, frame=c["frame"], bar=c["surface"], page=c["page"], popup=c["popup"], popup_line=c["popup_line"], field=c["field"], field_line=c["field_line"],
        raised=c["hover"], press=c["press"], line=c["line"], ink=c["ink"], soft=c["soft"], faint=c["faint"], accent=c["accent"], accent_hover=c["accent_hover"],
        accent_ink=c["on_accent"], accent_wash=c["select"], meter=c["meter"], warn=c["warn"], danger=c["danger"], private=c["private"],
    )  # fmt: skip


def _qt(c: str) -> str:
    """CSS writes the transparency last, Qt first."""
    return f"#{c[7:9]}{c[1:7]}" if len(c) == 9 else c


LIGHT = _palette(False)
DARK = _palette(True)
S = tokens.SIZE

MB = 1024 * 1024


def svg(name: str, colour: str) -> bytes:
    box, path = tokens.ICONS[name]
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {box} {box}"><path fill="{colour}" d="{path}"/></svg>'.encode()


@lru_cache(maxsize=256)
def pixmap(name: str, colour: str, size: int = 16, ratio: float = 1.0) -> QPixmap:
    pm = QPixmap(QSize(round(size * ratio), round(size * ratio)))
    pm.setDevicePixelRatio(ratio)
    pm.fill(Qt.GlobalColor.transparent)
    painter = QPainter(pm)
    QSvgRenderer(QByteArray(svg(name, colour))).render(painter, QRectF(0, 0, size, size))
    painter.end()
    return pm


def icon(name: str, colour: str, size: int = 16, disabled: str | None = None) -> QIcon:
    screen = QGuiApplication.primaryScreen()
    ratio = max(1.0, screen.devicePixelRatio() if screen else 1.0)
    out = QIcon(pixmap(name, colour, size, ratio))
    if disabled:
        out.addPixmap(pixmap(name, disabled, size, ratio), QIcon.Mode.Disabled)
    return out


def app_icon() -> QIcon:
    out = QIcon()
    for size in (16, 20, 24, 32, 40, 48, 64, 128, 256):
        pm = QPixmap(size, size)
        pm.fill(Qt.GlobalColor.transparent)
        painter = QPainter(pm)
        QSvgRenderer(QByteArray(LOGO.get(size, LOGO[256]).encode())).render(painter)
        painter.end()
        out.addPixmap(pm)
    return out


def is_dark(choice: str) -> bool:
    if choice in ("light", "dark"):
        return choice == "dark"
    return QGuiApplication.styleHints().colorScheme() == Qt.ColorScheme.Dark


def current(choice: str) -> Palette:
    return DARK if is_dark(choice) else LIGHT


def qt_palette(p: Palette) -> QPalette:
    pal = QPalette()
    role = QPalette.ColorRole
    for r, c in (
        (role.Window, p.bar), (role.WindowText, p.ink), (role.Base, p.field), (role.AlternateBase, p.bar),
        (role.Text, p.ink), (role.Button, p.bar), (role.ButtonText, p.ink), (role.Highlight, p.accent),
        (role.HighlightedText, p.accent_ink), (role.ToolTipBase, p.popup), (role.ToolTipText, p.ink),
        (role.PlaceholderText, p.soft), (role.Link, p.accent), (role.Mid, p.line), (role.Dark, p.line),
        (role.Light, p.page), (role.Accent, p.accent),
    ):  # fmt: skip
        pal.setColor(r, QColor(c))
    for r in (role.Text, role.ButtonText, role.WindowText):
        pal.setColor(QPalette.ColorGroup.Disabled, r, QColor(p.faint))
    return pal


def style_sheet(p: Palette) -> str:
    r = S["radius"]
    return f"""
    QToolTip {{ background: {p.popup}; color: {p.ink}; border: 1px solid {p.popup_line}; padding: 4px 6px; }}
    #toolbar {{ background: {p.bar}; border-bottom: 1px solid {p.line}; }}
    #toolbar QToolButton, #panel QToolButton, #findbar QToolButton {{
        border: 1px solid transparent; border-radius: {r}px; padding: 7px 8px; background: transparent; color: {p.ink}; }}
    #toolbar QToolButton:hover, #panel QToolButton:hover, #findbar QToolButton:hover {{ background: {p.raised}; }}
    #toolbar QToolButton:pressed, #toolbar QToolButton:checked {{ background: {p.press}; }}
    #toolbar QToolButton::menu-indicator {{ image: none; }}
    #toolbar QToolButton:focus, #panel QToolButton:focus, #findbar QToolButton:focus {{ border: 1px solid {p.ink}; }}
    #address {{ background: {p.field}; border: 1px solid {p.field_line}; border-radius: {r}px; padding: 5px 6px 5px 4px; min-height: 20px;
        color: {p.ink}; selection-background-color: {p.accent}; selection-color: {p.accent_ink}; }}
    #address:hover {{ border-color: {p.soft}; }}
    #address:focus {{ border: 2px solid {p.accent}; padding: 4px 5px 4px 3px; }}
    #suggest, #toast {{ background: {p.popup}; border: 1px solid {p.popup_line}; border-radius: {S["popup-radius"]}px; padding: 4px; outline: none; }}
    #suggest::item {{ padding: 7px 8px; border-radius: {r}px; color: {p.ink}; }}
    #suggest::item:hover {{ background: {p.raised}; }}
    #suggest::item:selected {{ background: {p.press}; color: {p.ink}; }}
    #toolbar[joined="true"] {{ border-bottom: none; }}
    #marks {{ background: {p.bar}; border-bottom: 1px solid {p.line}; }}
    #marks QToolButton {{ border: 1px solid transparent; border-radius: {r}px; padding: 4px 6px; background: transparent; color: {p.ink}; }}
    #marks QToolButton:hover {{ background: {p.raised}; }}
    #marks QToolButton:pressed {{ background: {p.press}; }}
    #marks QToolButton:focus {{ border: 1px solid {p.ink}; }}
    #infobar {{ background: {p.bar}; border-bottom: 1px solid {p.line}; }}
    #infobar QLabel {{ color: {p.ink}; }}
    #findbar {{ background: {p.popup}; border-bottom: 1px solid {p.line}; }}
    #panel {{ background: {p.bar}; border-left: 1px solid {p.line}; }}
    #panelTitle {{ font-weight: 600; font-size: 15px; color: {p.ink}; }}
    #soft {{ color: {p.soft}; }}
    #danger {{ color: {p.danger}; }}
    #newtab, #notice {{ background: {p.page}; }}
    #strong {{ font-size: 14px; font-weight: 600; color: {p.ink}; }}
    #big {{ font-size: 20px; font-weight: 600; color: {p.ink}; }}
    #figure {{ font-size: 20px; font-weight: 600; color: {p.ink}; }}
    #status {{ background: {p.popup}; color: {p.soft}; border: 1px solid {p.popup_line}; border-top-right-radius: {r}px; padding: 3px 8px; }}
    QLineEdit, QComboBox, QSpinBox, QDoubleSpinBox {{ background: {p.field}; border: 1px solid {p.field_line}; border-radius: {r}px;
        padding: 5px 8px; color: {p.ink}; min-height: 20px; selection-background-color: {p.accent}; selection-color: {p.accent_ink}; }}
    QLineEdit:focus, QComboBox:focus, QSpinBox:focus, QDoubleSpinBox:focus {{ border: 2px solid {p.accent}; padding: 4px 7px; }}
    QComboBox {{ padding-right: 26px; }}
    QComboBox::drop-down {{ border: none; width: 22px; }}
    QSpinBox, QDoubleSpinBox {{ padding-right: 24px; }}
    QAbstractSpinBox::up-button, QAbstractSpinBox::down-button {{ border: none; background: transparent; width: 22px; }}
    QAbstractSpinBox::up-button:hover, QAbstractSpinBox::down-button:hover {{ background: {p.raised}; }}
    QAbstractSpinBox::up-arrow, QAbstractSpinBox::down-arrow, QComboBox::down-arrow {{ image: none; width: 0; height: 0; }}
    QComboBox QAbstractItemView {{ background: {p.popup}; border: 1px solid {p.popup_line}; selection-background-color: {p.press};
        selection-color: {p.ink}; outline: none; padding: 4px; }}
    QPushButton {{ background: {p.field}; border: 1px solid {p.field_line}; border-radius: {r}px; padding: 5px 14px; min-height: 20px; color: {p.ink}; }}
    QPushButton:hover {{ border-color: {p.soft}; }}
    QPushButton:pressed {{ background: {p.bar}; }}
    QPushButton:focus {{ border: 2px solid {p.ink}; padding: 4px 13px; }}
    QPushButton[primary="true"] {{ background: {p.accent}; border-color: {p.accent}; color: {p.accent_ink}; }}
    QPushButton[primary="true"]:hover {{ background: {p.accent_hover}; }}
    QPushButton:disabled {{ color: {p.faint}; }}
    QCheckBox {{ spacing: 9px; color: {p.ink}; padding: 3px 0; }}
    QCheckBox::indicator {{ width: 16px; height: 16px; border: 1px solid {p.soft}; border-radius: 3px; background: {p.field}; }}
    QCheckBox::indicator:hover {{ border-color: {p.ink}; }}
    QCheckBox::indicator:focus {{ border: 2px solid {p.ink}; width: 14px; height: 14px; }}
    QCheckBox::indicator:checked {{ background: {p.accent}; border-color: {p.accent}; }}
    QMenu {{ background: {p.popup}; border: 1px solid {p.popup_line}; border-radius: {S["popup-radius"]}px; padding: 4px; }}
    QMenu::item {{ padding: 6px 24px 6px 12px; border-radius: {r}px; color: {p.ink}; }}
    QMenu::item:selected {{ background: {p.press}; }}
    QMenu::item:disabled {{ color: {p.soft}; }}
    QMenu::separator {{ height: 1px; background: {p.line}; margin: 4px 8px; }}
    QListWidget {{ background: transparent; border: none; outline: none; }}
    QListWidget::item {{ border-radius: {r}px; color: {p.ink}; }}
    QListWidget::item:hover {{ background: {p.raised}; }}
    QListWidget::item:selected {{ background: {p.press}; color: {p.ink}; }}
    QScrollBar:vertical {{ background: transparent; width: 10px; margin: 0; }}
    QScrollBar::handle:vertical {{ background: {p.meter}; border-radius: 3px; min-height: 30px; margin: 2px; }}
    QScrollBar::handle:vertical:hover {{ background: {p.soft}; }}
    QScrollBar::add-line, QScrollBar::sub-line, QScrollBar::add-page, QScrollBar::sub-page {{ background: none; height: 0; width: 0; }}
    QProgressBar {{ background: {p.line}; border: none; border-radius: 1px; max-height: 2px; min-height: 2px; }}
    QProgressBar::chunk {{ background: {p.accent}; border-radius: 1px; }}
    """
