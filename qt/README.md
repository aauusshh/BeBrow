<p align="center"><img src="packaging/bebrow.png" width="80" alt="BeBrow logo: a letter b made of a white bar and a yellow moon"></p>

<h1 align="center">BeBrow for Mac and Linux</h1>

<p align="center">A browser that shows what each tab costs, and puts the ones you do not use to sleep.</p>

> BeBrow is young, and nobody outside the project has checked its security. Please do not use it for banking or anything else where a mistake would be costly. [Known limits](#known-limits) has the details.

![BeBrow with six tabs and the list of what they cost](docs/costs.png)

This is BeBrow on the Qt engine. **On Windows, take [the Windows version](../README.md)**: it plays more video, and Windows keeps its engine up to date.

## Start it

**On a Mac**, when there is a release, take `BeBrow-mac-arm64.zip` (Apple chips) or `BeBrow-mac-intel.zip` from its files, unpack it and move **BeBrow** to **Applications**. It is not signed with an Apple certificate, so the Mac refuses the first start. If you trust where you got it, **System Settings > Privacy & Security** then has **Open Anyway**.

**On Linux**, take `BeBrow-linux.tar.gz` and unpack it, or use this folder of the project. You need [Python](https://www.python.org/downloads/) 3.10 to 3.15, which most systems have. Then, in that folder:

```
python3 run.py
```

The first start downloads what BeBrow is built on, about 270 MB, into the folder `.venv` beside it. After that it starts right away. The same works on a Mac with Python, with about 460 MB.

<details>
<summary>If it does not start on Linux</summary>

- A message about the **sandbox**: Ubuntu 23.10 and newer, and some related systems, ask you to allow the sandbox per program. BeBrow prints the two commands that do it. It does not run without the sandbox.
- A message about **libEGL** or **xcb**: install the display libraries. On Ubuntu and Debian:
  `sudo apt install libegl1 libgl1 libopengl0 libxkbcommon-x11-0 libxcb-cursor0 libxcb-icccm4 libxcb-keysyms1 libxcb-shape0 libnss3 libxkbfile1 libasound2t64`
- It does not start as **root**. Use a normal account.

</details>

## Video on Linux

The Qt packages that Python downloads have no H.264 and AAC, the formats of most video sites. The Qt of a distribution often does. When Qt 6.10 or newer is installed with its WebEngine and PySide6, `run.py` uses it:

| | |
|---|---|
| Fedora | `sudo dnf install python3-pyside6 qt6-qtwebengine` |
| Arch | `sudo pacman -S pyside6 qt6-webengine` |
| Ubuntu 26.04 | `sudo apt install python3-pyside6.qtwebenginewidgets` |

`BEBROW_QT=own python3 run.py` takes the downloaded one all the same, and `BEBROW_QT=system` takes the system's even when it is older. An older Qt has an older engine with known security holes, so BeBrow does not do that by itself.

## What it does

**Keeps tabs in check**

- **Cost on every tab.** Memory and processor use, measured from the processes themselves. Tabs that share a process are labelled so, and what belongs to no tab is listed as BeBrow's own. `Shift+Esc` opens the list.
- **Sleeping.** A tab you leave alone is paused after 2 minutes, which stops its scripts. After 15 minutes its memory is freed, and it reloads at the same place when you come back. Both times can be changed.
- **You choose how many tabs stay live.** One for each GB of memory to begin with, at least 5 and at most 50. Pick another number or no limit in the list of costs or in the settings. The least recently used tabs sleep first.
- **It will not put to sleep** a tab that plays sound, is in a call, is downloading, is pinned, may notify you, or holds text you have not sent or files you gave it. Closing a tab with unsent text asks first.
- **Battery mode** tightens the limits while a laptop runs on battery.

**Keeps pages in check**

- **Ad and tracker blocking** with EasyList and EasyPrivacy, about 138,000 rules. The shield shows the count, and one click turns blocking off for the site.
- **Per site:** JavaScript, blocking, lite mode, sleeping, zoom.
- **Lite mode:** no autoplay, no web fonts, large pictures only when you click them.
- **Asks** before a site gets your camera, microphone, location or notifications, and before a link opens another program. No sound before you click. No way past a bad certificate.

**Tabs and pages**

- **Tab groups** with a name and a colour. A closed one shows its name only, and its tabs sleep.
- **Two pages side by side** in one window. A click on either brings the toolbar to it.
- **Profiles** for work and home, each with tabs, bookmarks, cookies, extensions and settings of its own.
- **Sites with a window of their own**, without tabs and address field. On Linux they get an entry in the menu of programs. On a Mac they open from the menu each time.
- **Several computers, no account:** the same bookmarks through a folder that all of them see, the tabs open on the others, and pages sent from one to another.
- **Cookie notices** can be told no, under **Settings > Blocking and privacy**.
- **Short words for searches**, such as `yt lo-fi`, sums in the address field, **shortcuts of your own**, and the **speed of a video**.
- **Read later**, a QR code for the phone, copying an address without the parts that follow you, and hiding something on a page for good.
- **Only sites with encryption**, if you want that, and suggestions from the search engine, if you switch them on.

**Easier to read, see and use:** size of all pages and of BeBrow itself, smallest text, a font of your choice, more space between letters and lines, underlined links, dark pages everywhere, less movement, subtitles, reading aloud with the voices of your computer, letters on links, a text cursor, a list of headings, and `F1` to find any command.

**Extensions** come straight from their makers with one click, from a file or from a folder. BeBrow says what each will be able to do before it adds it.

**The rest you expect:** address field with search, bookmarks with folders, a bar for them if you want one, import from other browsers and from files, history, tidying up tabs, translation with Google, downloads, find in page, zoom, private windows, reader view, PDF, printing, spell checking, tabs along the top or down the side, light and dark. After a crash your tabs come back, and the last six sessions are kept.

| | |
|---|---|
| ![Tabs down the side in the dark look](docs/dark-side.png) | ![New tab page](docs/new-tab.png) |
| ![Settings for tabs and memory](docs/settings.png) | ![A private window](docs/private.png) |

<details>
<summary>Keyboard shortcuts</summary>

| Keys | |
|---|---|
| `Ctrl+T`, `Ctrl+W`, `Ctrl+Shift+T` | New tab, close tab, bring back the last closed one |
| `Ctrl+Tab`, `Ctrl+Shift+Tab`, `Ctrl+1` to `9` | Next, previous, or a certain tab |
| `Ctrl+Shift+A` | Search open tabs |
| `Ctrl+L` | Address field |
| `F1` | Find a command and its shortcut |
| `Ctrl+\`, `Ctrl+Shift+\`, `Alt+Shift+O` | Two pages side by side, change sides, go to the other one |
| `Alt+Shift+G` | New group with this tab |
| `Ctrl+Shift+E` | Keep this page for later |
| `Ctrl+Shift+L`, `Ctrl+Shift+U`, `Ctrl+Shift+H`, `F7` | Letters on links, read aloud, headings, text cursor |
| `Shift+Esc` | What tabs cost |
| `Ctrl+Shift+S` | Put all other tabs to sleep |
| `Ctrl+F`, `F3` | Find in page, next match |
| `Ctrl++`, `Ctrl+-`, `Ctrl+0` | Zoom |
| `Ctrl+D`, `Ctrl+Shift+D` | Bookmark this page, or all tabs in a folder |
| `Ctrl+B`, `Ctrl+Shift+B` | Show bookmarks, show the bookmarks bar |
| `Ctrl+H`, `Ctrl+J` | History, downloads |
| `F9` | Reader view |
| `Ctrl+Shift+N` | Private window |
| `Ctrl+M` | Mute the tab |
| `Tab`, arrow keys | Move between the parts of the window and along the tabs |
| `F11`, `F12` | Full screen, developer tools |
| `Ctrl+,` | Settings |

On a Mac, use `Cmd` in place of `Ctrl`. History is `Cmd+Y` there and mute is `Cmd+Shift+M`.

</details>

## How it compares with Chrome

Version 0.1.0, measured on 27 December 2026 with Chrome 159 on the same Linux machine without a graphics processor, with the same thirty made-up pages. They are lighter than most real ones. Version 0.2.0 takes the same memory: 530 and 542 MB.

| | BeBrow | Chrome | |
|---|--:|--:|---|
| Memory, 10 tabs | **530 MB** | 897 MB | 41% less |
| Memory, 30 tabs | **545 MB** | 1,643 MB | 67% less |
| Idle CPU, 10 tabs (100% is one core) | **0.3%** | 1.6% | |
| Idle CPU, 30 tabs | **0.5%** | 3.9% | |
| Everyday start | 0.42 s | **0.21 s** | BeBrow is slower |

The saving comes from sleeping tabs and blocked ads. With both switched off, 30 tabs take 1,585 MB, about what Chrome needs, because the engines are close relatives. Sleeping alone brings 30 tabs from 1,403 to 545 MB. A sleeping tab has to load again when you come back to it.

[bench/RESULTS.md](bench/RESULTS.md) has the method, all the figures and where BeBrow loses.

## Known limits

- **It is one engine generation behind.** Qt WebEngine 6.12.1 is based on Chromium 140 with security fixes up to 157, while Chrome is at 159. Fixes arrive when Qt releases them and you update, with `python3 run.py --update` or a new package. BeBrow does not update itself here.
- **No warning about dangerous sites or downloads.** Chrome checks them against Google's Safe Browsing list. BeBrow has no such list.
- **H.264 and AAC only with the Qt of some Linux systems**, see [above](#video-on-linux), and not on a Mac. Sites that offer VP9 or AV1 play everywhere.
- **No protected video anywhere.** Netflix, Spotify and similar services need Widevine, whose owner does not allow it to be passed on, and BeBrow does not take it from another browser.
- **No saved passwords, no small window for videos, no page saved as a picture, no contrast themes.**
- **Extensions** come from their makers, a file or a folder, not from the stores of Chrome or Firefox. They have to be of the current kind (Manifest V3). What lies behind their button opens in a tab. They do not run in private windows.
- **Spell checking knows American English.** On Linux it also uses the dictionaries of your system that Qt can read.
- **On some Linux desktops**, sites follow a change between light and dark only after a restart.
- **The Mac package is not signed**, so the Mac asks before the first start.
- **Tested against made-up pages**, on Fedora, Debian 13, Ubuntu 26.04 and a Mac with an Apple chip. On a Mac with an Intel chip, only the start of the finished program and links from other programs were tried. The day with real sites was done with the Windows version. Expect sites that misbehave, and please report them.
- **Blocking is good, not perfect.** Ads that a site serves from its own address get through.
- **Memory saved by sleeping is paid for when you come back**: the page loads again.

## Your data

Everything stays on your computer: settings, history, bookmarks and cookies.

| System | Folder |
|---|---|
| macOS | `~/Library/Application Support/Bebrow` |
| Linux | `~/.local/share/bebrow` |

The only thing BeBrow fetches on its own is fresh filter lists from easylist.to, every four days. You can switch that off. Search words go to the search engine you chose, DuckDuckGo to begin with, when you press Enter. They go there while you type only if you switch on **Suggest searches while you type**. An extension you add from its maker comes from GitHub. **Translate with Google** in the menu opens Google's translation in a new tab. Google is told the address of that page then, and fetches it itself.

## Remove it

**Settings > About > Remove BeBrow completely**, or `python3 run.py --remove`, shows everything BeBrow left on the computer with its size and deletes it when you agree. Files you downloaded, Python and Qt are never touched.

## For developers

```
python run.py --check                           # makes .venv with everything needed
.venv/bin/python -m pip install pytest ruff
.venv/bin/python -m pytest                      # opens real windows; use xvfb-run on a server
.venv/bin/python bench/run_bench.py             # compares with a Chrome or Chromium it finds
```

| Where | What |
|---|---|
| `bebrow/sleep.py` | The rules for sleeping, with no Qt in them |
| `bebrow/manager.py`, `meter.py` | Carrying them out, and measuring |
| `bebrow/blocking.py`, `filtering.py` | Filter lists and requests |
| `bebrow/tab.py`, `ui/` | Pages and the window |
| `bebrow/extensions.py`, `makers.py` | Extensions, and where they come from |
| `bebrow/profiles.py`, `grouping.py` | Profiles, and the rules for tab groups |
| `bench/` | The benchmark and its test pages |

[PROBLEMS.md](../docs/PROBLEMS.md) has the research this is based on, [DECISIONS.md](DECISIONS.md) the choices and why, and [CHANGELOG.md](CHANGELOG.md) what each round of fixes changed.

## Licence

[MIT](LICENSE) for BeBrow's own code. Qt, PySide6, the filter lists and the other parts keep theirs, listed in [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).
