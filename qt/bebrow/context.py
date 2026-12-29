"""Everything the windows share: settings, storage, blocking, profiles, sleep and downloads."""

from __future__ import annotations

import contextlib
import os
import re
from pathlib import Path
from typing import TYPE_CHECKING, Any

from PySide6.QtCore import QObject, QTimer, Signal
from PySide6.QtWebEngineCore import (
    QWebEnginePermission,
    QWebEngineProfile,
    QWebEngineProfileBuilder,
    QWebEngineScript,
)

from bebrow import shortcuts, spelling
from bebrow.answers import Answers
from bebrow.blocking import Blocker
from bebrow.downloads import Downloads
from bebrow.extensions import Extensions
from bebrow.filtering import LiteImages, RequestFilter
from bebrow.icons import Icons
from bebrow.makers import Makers
from bebrow.manager import TabManager
from bebrow.paths import resource
from bebrow.reading import NAMES as READING
from bebrow.session import SessionStore
from bebrow.settings import Settings
from bebrow.share import Sharing
from bebrow.storage import Library
from bebrow.tab import APP_WORLD, Tab, script
from bebrow.updater import ListUpdater
from bebrow.urls import origin_of

if TYPE_CHECKING:
    from bebrow.ui.window import Window

Point = QWebEngineScript.InjectionPoint
Ask = QWebEnginePermission.PermissionType
RIGHT_NAMES = {  # the names in the settings file
    Ask.MediaAudioCapture: ("microphone",),
    Ask.MediaVideoCapture: ("camera",),
    Ask.MediaAudioVideoCapture: ("camera", "microphone"),
    Ask.Geolocation: ("location",),
    Ask.Notifications: ("notifications",),
    Ask.ClipboardReadWrite: ("clipboard",),
    Ask.LocalFontsAccess: ("fonts",),
}


def _profile_script(name: str, world: int) -> QWebEngineScript:
    s = QWebEngineScript()
    s.setName(name)
    s.setSourceCode(script(name))
    s.setInjectionPoint(Point.DocumentCreation)
    s.setWorldId(world)
    s.setRunsOnSubFrames(True)
    return s


class Context(QObject):
    windows_changed = Signal()
    blocked_changed = Signal(object)
    icons_changed = Signal()

    def __init__(self, folder: Path) -> None:
        super().__init__()
        self.folder = folder
        folder.mkdir(parents=True, exist_ok=True)
        if os.name == "posix":
            folder.chmod(0o700)
        self.windows: list[Window] = []
        self._cannot_save = False
        self._closing = False
        self._again = QTimer(self, interval=20_000)
        self._again.timeout.connect(self.save_again)
        self.settings = Settings(folder / "settings.json", self)
        self.settings.failed = self.cannot_save
        self.answers = Answers()
        self.keys = shortcuts.current = shortcuts.Shortcuts(self.settings["own_keys"])
        self.library = Library(folder / "library.db", self.cannot_save)
        self.icons = Icons(self.library)
        self.session = SessionStore(folder / "session")
        self.blocker = Blocker(resource("data"), folder / "filters")
        self.updater = ListUpdater(self.blocker, self.settings, folder / "filters", self)
        self.lite = LiteImages(self)
        self.filter = RequestFilter(self)
        self.manager = TabManager(self)
        self.downloads = Downloads(self)
        self.blocked_total = 0
        self.may_notify: set[str] = set()  # hosts allowed to show notifications, until BeBrow closes
        self.user_agent = ""
        # Sites opened without encryption although it is wanted everywhere. Only until BeBrow closes.
        self.unencrypted: set[str] = set()
        self.had_window = False  # there was an ordinary window, so what is saved of the tabs can be written anew
        self._private: QWebEngineProfile | None = None

        # The places have to be known from the beginning. Moved later, the engine crashes with the first extension.
        builder = QWebEngineProfileBuilder()
        builder.setPersistentStoragePath(str(folder / "profile"))
        builder.setCachePath(str(folder / "cache"))
        builder.setHttpCacheMaximumSize(150 * 1024 * 1024)
        self.profile = builder.createProfile("main", self)
        self._set_up(self.profile)
        self.extensions = Extensions(self)
        self.makers = Makers(self)
        self.sharing = Sharing(self)
        self.settings.changed.connect(self._setting_changed)

    def _set_up(self, profile: QWebEngineProfile) -> None:
        if not self.user_agent:
            # Leave out the toolkit's name: it breaks some sites and makes people easier to track.
            self.user_agent = re.sub(r"\s*QtWebEngine/\S+", "", profile.httpUserAgent())
        profile.setHttpUserAgent(self.user_agent)
        profile.setUrlRequestInterceptor(self.filter)
        profile.setPersistentPermissionsPolicy(QWebEngineProfile.PersistentPermissionsPolicy.StoreInMemory)
        profile.setPushServiceEnabled(False)
        profile.scripts().insert(_profile_script("page_state.js", APP_WORLD))
        profile.scripts().insert(_profile_script("call_hook.js", QWebEngineScript.ScriptWorldId.MainWorld.value))
        self._quiet_start(profile)
        self._captions(profile)
        profile.setSpellCheckLanguages(spelling.found)
        profile.setSpellCheckEnabled(bool(spelling.found) and self.settings["spellcheck"])
        profile.cookieStore().setCookieFilter(self._cookie_allowed)
        profile.downloadRequested.connect(self.downloads.handle)
        profile.setNotificationPresenter(self._notify)

    def _quiet_start(self, profile: QWebEngineProfile) -> None:
        name, scripts = "quiet_start.js", profile.scripts()
        for old in scripts.find(name):
            scripts.remove(old)
        if self.settings["sound_needs_click"]:
            scripts.insert(_profile_script(name, QWebEngineScript.ScriptWorldId.MainWorld.value))

    def _captions(self, profile: QWebEngineProfile) -> None:
        for old in profile.scripts().find("captions.js"):
            profile.scripts().remove(old)
        if self.settings["captions"]:
            profile.scripts().insert(_profile_script("captions.js", APP_WORLD))

    def private_profile(self) -> QWebEngineProfile:
        """Lives in memory only and is thrown away with the last private window."""
        if self._private is None:
            self._private = QWebEngineProfile(self)
            assert self._private.isOffTheRecord()
            self._set_up(self._private)
        return self._private

    def drop_private_profile(self) -> None:
        if self._private is not None:
            self.downloads.drop_private()
            old, self._private = self._private, None
            old.deleteLater()

    def _cookie_allowed(self, request: Any) -> bool:
        if not request.thirdParty or not self.settings["block_third_party_cookies"]:
            return True
        return self.settings.site(request.firstPartyUrl.host(), "blocking") is False

    def kept_answer(self, permission: Any) -> bool | None:
        """What the person said for good. For camera and microphone together both have to be settled."""
        names = RIGHT_NAMES.get(permission.permissionType(), ())
        answers = [self.settings.right(origin_of(permission.origin()), n) for n in names]
        if not answers or None in answers and False not in answers:
            return None
        yes = False not in answers
        if yes and "notifications" in names:
            self.may_notify.add(permission.origin().host())
        return yes

    def _notify(self, notification: Any) -> None:
        if self.windows:
            self.windows[0].show_notification(notification)

    # -- tabs ----------------------------------------------------------------------

    def tabs(self) -> list[Tab]:
        return [t for w in self.windows for t in w.tabs]

    def tabs_showing(self, host: str) -> list[Tab]:
        return [t for t in self.tabs() if t.page and t.awake and t.host == host]

    def window_of(self, tab: Tab) -> Window | None:
        return next((w for w in self.windows if tab in w.tabs), None)

    def figures_wanted(self) -> bool:
        """Measuring costs a little, so only do it while someone could see the result
        or a rule needs it."""
        return (
            self.settings["quiet_busy_tabs"]
            or self.settings["memory_budget_mb"] > 0
            or any(w.isActiveWindow() for w in self.windows)
        )

    def count_blocked(self, page_host: str, host: str) -> None:
        self.blocked_total += 1
        candidates = self.tabs_showing(page_host) or [t for t in self.tabs() if t.loading]
        if not candidates:
            return
        # Two tabs on one site look the same from here. The loading one is the likely source.
        tab = max(candidates, key=lambda t: (t.loading, t.visible, t.last_active))
        tab.blocked += 1
        tab.blocked_hosts[host] = tab.blocked_hosts.get(host, 0) + 1
        self.blocked_changed.emit(tab)

    def visited(self, tab: Tab) -> None:
        if not tab.private and tab.url.scheme() in ("http", "https", "file"):
            self.library.add_visit(tab.url.toString())  # the title follows when it is known

    # -- requests from pages, passed to the window that holds the tab ----------------

    def _for(self, tab: Tab, method: str, *args: Any) -> Any:
        w = self.window_of(tab)
        return getattr(w, method)(tab, *args) if w else None

    def open_requested(self, tab: Tab, request: Any) -> None:
        self._for(tab, "open_requested", request)

    def full_screen(self, tab: Tab, request: Any) -> None:
        self._for(tab, "full_screen", request)

    def sign_in(self, tab: Tab, url: Any, auth: Any, proxy: str = "") -> None:
        self._for(tab, "sign_in", url, auth, proxy)

    def page_dialog(self, tab: Tab, *args: Any) -> tuple[bool, str, bool]:
        return self._for(tab, "page_dialog", *args) or (False, "", False)

    def other_program(self, tab: Tab, url: Any) -> None:
        self._for(tab, "other_program", url)

    def wants_neighbours(self, tab: Tab) -> None:
        self._for(tab, "wants_neighbours")

    def only_downloaded(self, tab: Tab) -> None:
        self._for(tab, "only_downloaded")

    def close_requested(self, tab: Tab) -> None:
        self._for(tab, "close_tab")

    def link_hovered(self, tab: Tab, url: str) -> None:
        self._for(tab, "link_hovered", url)

    def share_screen(self, tab: Tab, request: Any) -> None:
        self._for(tab, "share_screen", request)

    def found(self, tab: Tab, result: Any) -> None:
        self._for(tab, "found", result)

    def choose_save_path(self, tab: Tab | None, suggestion: str) -> str:
        from PySide6.QtWidgets import QFileDialog

        parent = self.window_of(tab) if tab else None
        return QFileDialog.getSaveFileName(parent, "Save file", suggestion)[0]

    # -- saving ------------------------------------------------------------------------

    def save_session(self) -> None:
        if self._closing:  # a Mac asks once more after the windows are gone, and nothing would be left of the tabs
            return
        if not self.had_window and self.windows and all(w.site for w in self.windows):
            return  # the tabs from last time are not here, so what is saved of them stays
        windows = [w.to_dict() for w in self.windows if w.kept]
        windows = [w for w in windows if w["tabs"]]
        try:
            self.session.save({"windows": windows})
        except OSError as e:
            self.cannot_save(e)

    def cannot_save(self, _why: Exception) -> None:
        """Nothing can be written, for example on a full disk. That must not stop anything, least of all closing the
        window, but the person hears of it."""
        if self._cannot_save or self._closing:
            return
        self._cannot_save = True
        self._again.start()
        QTimer.singleShot(0, self._say_cannot_save)

    def _say_cannot_save(self) -> None:
        if self.windows and self._cannot_save:
            self.windows[0].cannot_save()

    def save_again(self) -> bool:
        """Is there room again? Then everything that waited is written."""
        probe = self.folder / "room.tmp"
        try:
            probe.write_bytes(bytes(1 << 18))
        except OSError:
            return False
        finally:
            with contextlib.suppress(OSError):
                probe.unlink(missing_ok=True)
        self._cannot_save = False
        self._again.stop()
        if self.library.only_in_memory:
            self.library.close()
            self.library = Library(self.folder / "library.db", self.cannot_save)
        self.save_session()
        self.settings.save()
        if not self._cannot_save:
            for w in self.windows:
                w.can_save_again()
        return not self._cannot_save

    def clear_data(self, history: bool, cookies: bool, cache: bool, since: float = 0) -> bool:
        """False when the history could not be cleared."""
        cleared = True
        if history:
            cleared = self.library.clear_history(since) and self.library.clear_downloads()
            self.icons.forget()
            self.downloads.clear()
            self.profile.clearAllVisitedLinks()
            if not since:
                self.session.forget()
        if cookies:
            self.profile.cookieStore().deleteAllCookies()
        if cache:
            self.profile.clearHttpCache()
        return cleared

    def _setting_changed(self, name: str) -> None:
        if name == "own_keys":
            self.keys.use(self.settings[name])
        elif name == "own_rules":
            self.updater.own_changed()
        elif name == "cookie_notices":
            self.updater.reload()
            if self.settings[name] == "hide":
                self.updater.update_now()
        elif name == "spellcheck":
            for p in (self.profile, self._private):
                if p is not None:
                    p.setSpellCheckEnabled(bool(spelling.found) and self.settings["spellcheck"])
        elif name == "sound_needs_click":
            for profile in filter(None, (self.profile, self._private)):
                self._quiet_start(profile)
        elif name == "captions":
            for profile in filter(None, (self.profile, self._private)):
                self._captions(profile)
        elif name in READING or name in ("page_zoom", "minimum_text", "dark_pages"):
            for tab in self.tabs():
                tab.read_anew(name)
        elif name in (
            "live_tab_limit",
            "live_tabs",
            "sleep_enabled",
            "freeze_minutes",
            "discard_minutes",
            "memory_budget_mb",
            "battery_mode",
        ):
            self.manager.nudge()

    def shut_down(self) -> None:
        self._closing = True
        self._again.stop()
        self.manager.stop()
        self.settings.save()
        self.library.close()
