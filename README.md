<p align="center"><img src="docs/images/logo.png" width="96" alt="BeBrow logo: a letter b made of a white bar and a yellow moon"></p>

<h1 align="center">BeBrow</h1>

<p align="center">A web browser that shows what each tab costs,<br>and puts the ones you do not use to sleep.</p>

<p align="center">
  <a href="https://github.com/aauusshh/BeBrow/raw/download/BeBrowSetup.exe"><img src="docs/images/download-windows.png" height="46" alt="Download for Windows"></a>
  &nbsp;
  <a href="https://github.com/aauusshh/BeBrow/raw/download/BeBrow-linux.tar.gz"><img src="docs/images/download-linux.png" height="46" alt="Download for Linux"></a>
</p>

<p align="center"><sub>For Windows 10 and 11, 21 MB, no administrator rights needed. <a href="CHANGELOG.md">What is new</a>. <a href="#mac-and-linux">Mac</a>?</sub></p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/costs-dark.png">
    <img src="docs/images/costs.png" alt="BeBrow on Windows with six tabs and the list of what each one costs">
  </picture>
</p>

- **You see the cost.** The line under a tab grows with the memory its page takes. One click lists them all.
- **Unused tabs sleep.** Open as many as you like. How many stay live at once is up to you, from one to no limit, and it starts with a number that fits your computer.
- **Ads and trackers are blocked** before they load.
- **The Claude app can work in it**, if you want that: read pages, click, type, fill in forms, upload and download. [Three steps](#connect-claude).
- **Nothing to sign up for.** No account and no news feed, and BeBrow itself reports nothing about you. [What Microsoft's engine sends](#your-data) is written down, with the switch for it.

Coming from Chrome, Edge or Firefox? BeBrow brings your bookmarks and history over at the first start, and changes nothing there.

> BeBrow is young, and nobody outside the project has checked its security. Please do not use it for banking or anything else where a mistake would be costly. [Known limits](#known-limits) has the details.

## Get it

### Windows

Windows 10 (version 1709 or newer) or 11, on Intel, AMD or ARM, 64-bit or 32-bit.

1. Download **[BeBrowSetup.exe](https://github.com/aauusshh/BeBrow/raw/download/BeBrowSetup.exe)** and open it.
2. Windows warns that it does not know the publisher, because the file is not signed by one it knows. Press **More info**, then **Run anyway**, if you trust where you got it.
3. Choose your shortcuts and press **Install**.

**Updating:** BeBrow looks for a new version once a day and tells you when it is ready. Press **Update and restart**. Your tabs, bookmarks, history and settings stay. If your BeBrow does not do that yet, download it once more and open it over the one you have.

<details>
<summary>More about the installer</summary>

- It installs for your account only and needs no administrator rights.
- If the WebView2 Runtime is missing, which happens on some Windows 10 computers, the installer fetches it from Microsoft.
- To see whether the file arrived whole, compare `certutil -hashfile BeBrowSetup.exe SHA256` with [the list of checksums](https://github.com/aauusshh/BeBrow/blob/download/SHA256SUMS.txt).
- Do you have BeBrow 0.1? Settings, bookmarks, history and open tabs come over at the first start. The old files stay where they are.

</details>

### Connect Claude

On Windows, with the Claude desktop app. It works with every plan.

1. In BeBrow, press the three dots at the top right, choose **Connect an AI app** and switch it on.
2. Press **Add to Claude**. The Claude app opens and asks whether to install the extension BeBrow. Say yes.
3. Ask Claude for something, such as *In BeBrow, look up Pokhara on Wikipedia and tell me how high it lies.* BeBrow asks whether Claude may use it. Press **Allow**.

<p align="center"><img src="docs/images/connect.png" width="720" alt="The settings for connected apps, with the button Add to Claude"></p>

**Fewer questions:** under **Settings > Connected apps**, choose **Do everything without asking** beside Claude. Typing, forms, sending, uploads and downloads on ordinary sites then need no click. Paying and passwords stay yours, and deleting still asks.

Claude gets a window of its own with a **Stop** button. [The whole guide](docs/CONNECT.md) covers ChatGPT's desktop app, Cursor and others too, and what to watch for. If the button does not open the Claude app, [download the extension](https://github.com/aauusshh/BeBrow/raw/download/BeBrow.mcpb) and open the file.

### Mac and Linux

These run the older Qt version of BeBrow with the same look. On **Linux**, [download the package](https://github.com/aauusshh/BeBrow/raw/download/BeBrow-linux.tar.gz), unpack it and run `python3 run.py` in its folder. For a **Mac** there is no download here yet, because the package is larger than GitHub takes outside a release. [qt/README.md](qt/README.md) says how to start it from the source, and what this version cannot do.

| | Windows | Linux | Mac |
|---|---|---|---|
| Engine | WebView2, updated by Windows | Qt WebEngine | Qt WebEngine |
| H.264 and AAC video | Yes | With the Qt of Fedora, Arch and Ubuntu 26.04 | No |
| Protected video, such as Netflix | Yes | No | No |
| Extensions, from their makers, a file or a folder | Yes | Yes | Yes |
| Tab groups, two pages side by side, profiles | Yes | Yes | Yes |
| Sidebar with your own sites and lists | Yes | No | No |
| The same bookmarks on several computers, shortcuts of your own | Yes | Yes | Yes |
| Sites with a window of their own | Yes | Yes | Yes, without an icon of their own |
| A small window for a video, a page saved as a picture | Yes | No | No |
| AI apps that work in BeBrow | Yes | No | No |
| Saved passwords, SmartScreen | Yes | No | No |
| Help with reading: size, font, dark pages, reading aloud, keyboard | Yes | Yes | Yes |
| Spell check | Yes | Yes | American English |
| Cost on every tab, sleeping, blocking, lite mode, reader view | Yes | Yes | Yes |

## What it does

**Keeps tabs in check**

- **Cost on every tab**: memory and processor use, measured from the processes themselves. `Shift+Esc` opens the list.
- **Sleeping.** A tab you leave alone is paused after 2 minutes, which stops its scripts. After 15 minutes its memory is freed, and it loads again at the same place when you come back. Both times can be changed.
- **You choose how many stay live.** One for each GB of memory to begin with, at least 5 and at most 50. Pick another number or no limit under **Tabs kept live** in the list of costs, or in **Settings > Tabs and memory**. Beyond that number, the ones used longest ago go to sleep first.
- **It will not put to sleep** a tab that plays sound, is in a call, is downloading, is pinned, may notify you, or holds text you have not sent. Closing a tab with unsent text asks first.

**Keeps pages in check**

- **Ad and tracker blocking** with EasyList and EasyPrivacy. The shield shows the count, and one click turns blocking off for a site.
- **Cookie notices** can be told no. BeBrow presses the button that refuses, or switches off all that can be, and never a yes. A notice without a choice is left alone, closed or hidden. Off at first, under **Settings > Privacy and protection**.
- **For each site**: JavaScript, blocking, lite mode, sleeping, zoom.
- **Lite mode**: no autoplay, no web fonts, large pictures only when you click them.
- **Asks** before a site gets your camera, microphone, location or notifications, and before a link opens another program. **Always allow** keeps the answer for that site, and the lock beside the address takes it back. No sound before you click.
- **Hide something on this page** for good, or write filter rules of your own. **Only with encryption** asks before it opens a site that has none. **Copy without tracking** leaves out the parts of an address that follow you.

**Helps with many tabs**

- **Tidy up tabs** puts the same sites side by side, closes duplicates, or bookmarks all tabs in a folder, each with a way back.
- **Search open tabs** with `Ctrl+Shift+A`, and bring back any of the last closed ones.
- **A sidebar** with your bookmarks, Read later, history and the sites you add with **+**. Each opens in a panel beside the page, on Windows.
- **Tab groups** with a name and a colour, which open and close with a click. **Two pages side by side** in one window with `Ctrl+\`.
- **Tabs down the side** when the row gets too full.
- **Profiles** for work and home, or for several people. Each has its own tabs, bookmarks, cookies, extensions and settings.
- **Several computers, no account:** choose a folder that all of them see, such as one in OneDrive, Dropbox or Syncthing. Bookmarks and pages kept for later are then the same everywhere, the menu shows the tabs open on the others, and you can send a page from one to another. Works between Windows, Mac and Linux.
- **Read later** keeps a page until you have read it. **Make it a window of its own** puts a site into the Start menu, like a program.

**Easier to read, see and use**

- **Size** of all pages and of BeBrow itself, a smallest text size, a font of your choice, more space between letters and lines, underlined links.
- **Dark pages everywhere**, also on sites without a dark look, with a switch for each site. **Less movement** stops animation.
- **Read aloud** with the voices of your computer, sentence by sentence. **Subtitles** come on by themselves where a video has them.
- **Shortcuts of your own** for more than 60 commands, in **Settings > Keyboard**.
- **Short words for searches** in the address field: `yt lo-fi` searches YouTube, `wiki`, `gh` and `maps` do the same, and you can add your own. It works out sums such as `15% of 80`, too.
- **Speed of a video**, from a quarter to four times, on any site.
- **Without a mouse:** letters on every link, a text cursor on the page, a list of the headings, and `F1` finds any command.

All of it is off at first and costs nothing until you use it.

**Lets an AI app do the clicking, if you want**

- The **Claude** app, **ChatGPT's** desktop app, Cursor, VS Code and others can work in a BeBrow window of their own: open pages, read, click, type, fill in forms, upload and download. They use the plan you have there, and BeBrow sends them little text, so it lasts longer.
- **Off until you switch it on.** You choose for each app how often BeBrow asks. Paying and passwords stay yours and deleting always asks, whatever you choose, and a Stop button stands above the page. [How to set it up, and what to watch for](docs/CONNECT.md).

**The rest you expect**: bookmarks with folders, a bar for them if you want one, import and export, history, downloads, find, zoom, private windows, reader view, PDF, printing, translation with Google, a small window for videos and a page saved as a picture on Windows, opening a page in another browser when a site does not work, spell check, saved passwords if you want them, tabs along the top or down the side, light and dark. On Windows it follows the contrast themes and the text size you chose there.

<table>
  <tr>
    <td width="50%"><img src="docs/images/beside.png" alt="Two pages side by side, and tab groups"><br><sub>Two pages side by side, and two tab groups</sub></td>
    <td width="50%"><img src="docs/images/reading.png" alt="Settings for reading and seeing"><br><sub>Help with reading and seeing</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/side-dark.png" alt="Tabs down the side in the dark look"><br><sub>Tabs down the side, in the dark look</sub></td>
    <td width="50%"><img src="docs/images/settings.png" alt="Settings for tabs and memory"><br><sub>How many tabs stay live, and when they sleep</sub></td>
  </tr>
  <tr>
    <td><img src="docs/images/new-tab.png" alt="New tab page"><br><sub>A new tab: the sites you open often, and nothing else</sub></td>
    <td><img src="docs/images/private.png" alt="A private window"><br><sub>A private window</sub></td>
  </tr>
</table>

<details>
<summary>Keyboard shortcuts</summary>

These are the ones BeBrow comes with. **Settings > Keyboard** changes them.

| Keys | |
|---|---|
| `Ctrl+T`, `Ctrl+W`, `Ctrl+Shift+T` | New tab, close tab, bring back the last closed one |
| `Ctrl+Tab`, `Ctrl+Shift+Tab`, `Ctrl+1` to `9` | Next, previous, or a certain tab |
| `Ctrl+Shift+A` | Search open tabs |
| `Ctrl+L` | Address field |
| `F1` | Find a command and its shortcut |
| `Ctrl+Shift+L` | Letters on links and buttons. With `Shift`, a link opens in a new tab |
| `Ctrl+Shift+U` | Read aloud, or stop |
| `Ctrl+Shift+H` | Headings of the page |
| `F7` | Text cursor on the page |
| `Ctrl+Shift+E` | Keep this page for later |
| `Ctrl+\`, `Ctrl+Shift+\`, `Alt+Shift+O` | Two pages side by side, change sides, go to the other one |
| `Alt+Shift+G` | New group with this tab |
| `Shift+Esc` | What tabs cost |
| `Ctrl+Shift+S` | Put all other tabs to sleep |
| `Ctrl+F`, `F3` | Find in page, next match |
| `Ctrl++`, `Ctrl+-`, `Ctrl+0` | Zoom |
| `Ctrl+D`, `Ctrl+Shift+D` | Bookmark this page, or all tabs in a folder |
| `Ctrl+B`, `Ctrl+Shift+B` | Show bookmarks, show the bookmarks bar |
| `Ctrl+Shift+K` | Open or close the panel of the sidebar (Windows) |
| `Ctrl+H`, `Ctrl+J` | History, downloads |
| `F9` | Reader view |
| `Ctrl+Enter` | In the address field: adds `www.` and `.com` |
| `Shift+Delete` | In the list of suggestions: forgets this page |
| `Ctrl+U` | Source text of the page |
| `Ctrl+Shift+N` | Private window |
| `Ctrl+M` | Mute the tab |
| `F6`, `Tab`, arrow keys | Move between the parts of the window |
| `F11`, `F12` | Full screen, developer tools |
| `Ctrl+,` | Settings |

</details>

## How it compares with Chrome

Measured on GitHub's Windows machines with Chrome 159, the same way for both. All figures, how they were made and where they vary are in [docs/RESULTS.md](docs/RESULTS.md).

| | BeBrow | Chrome |
|---|--:|--:|
| Memory, 30 real sites open, five kept live | **865 MB** | 4,290 MB |
| Memory, 10 real sites open, five kept live | **1,091 MB** | 1,850 MB |
| Processor while idle, 30 real sites | **4%** | 161% |
| Processor while idle, 10 real sites | **76%** | 114% |
| Data to open 34 real sites | **139 MB** | 156 MB |
| Window after a warm start | **89 ms** | 744 ms |
| First page after a warm start | **874 ms** | 930 ms |
| Window after a cold start | **3.4 s** | 6.9 s |
| First page after a cold start | 8.0 s | **7.2 s** |

100% is one processor core. The figures are from version 0.2.0 with five tabs kept live.

**Left alone for two and a half hours**, thirty real sites took 383 MB in BeBrow, 702 MB in Chrome, 3,594 MB in Brave and 5,374 MB in Edge. That was one run each on GitHub's machines, with Chrome's Memory Saver on Maximum and the other three as they come. BeBrow and Chrome have to load a sleeping tab again when you go back to it, Brave and Edge kept theirs ready. [All figures](docs/RESULTS.md#left).

**More live tabs take more memory.** With 30 real sites open, BeBrow's own list showed 681 MB with five of them live, 1,254 MB with eight, 2,224 MB with 16 and 3,056 MB without a limit. A computer with 8 GB starts with eight.

**Where Chrome is ahead:** the first page after a cold start on this machine (on three others BeBrow was first), cold starts that take the same time every time, and the first text of pages without ads, by 20 to 45 thousandths of a second. A tab that BeBrow put to sleep has to load again when you go back to it. Not measured: battery, a machine with a graphics card, and Windows 10.

## Extensions

**Settings > Extensions** has three ways to add one:

- **Straight from their makers**: uBlock Origin Lite, Bitwarden, KeePassXC-Browser, Dark Reader, SponsorBlock and Violentmonkey, with one click. BeBrow finds newer versions of these when you ask.
- **From a file**, a `.crx` or `.zip`. Dropping it on the window works too.
- **From a folder**, the way developers do it.

The **Chrome Web Store** cannot add anything to BeBrow. Microsoft left the address behind its button out of the engine, and BeBrow does not go round that. Many makers put the same extension on their own page as a `.zip` or `.crx`.

Before it adds one, BeBrow shows in plain words what the extension will be able to do. Its button sits in the toolbar if you want it there, and what lies behind the button opens under it.

An extension made for this test tried what extensions can ask for:

| Works | Does not work |
|---|---|
| Scripts and styles in pages, blocking rules, watching requests, its own storage, cookies, timers, entries in the right-click menu, notifications, downloads, bookmarks, history, the list of tabs and windows, hidden pages, signing in through the browser, side panel settings | Opening a tab itself, tab groups, opening its own window, a side panel |

"Works" means that the engine did it. Bookmarks and history are the engine's own and stay empty, because BeBrow keeps its own. Switching an extension off also clears what it saved. An extension that asks from its hidden part which tab is in front gets a wrong answer, so Dark Reader's switch for a single site and Violentmonkey's list of scripts for a page do not work there. The rest of them does.

On a Mac and Linux, extensions come from their makers, a file or a folder, have to be of the current kind (Manifest V3), and what lies behind their button opens in a tab.

## Your data

Everything stays on your computer: settings, history, bookmarks and cookies.

| System | Folder |
|---|---|
| Windows | `%LOCALAPPDATA%\Bebrow` |
| Mac | `~/Library/Application Support/Bebrow` |
| Linux | `~/.local/share/bebrow` |

What BeBrow itself fetches: fresh filter lists from easylist.to, every four days, which you can switch off. On Windows, BeBrow also asks this page on GitHub once a day for a newer version, and downloads it when there is one. **Settings > About** has the switch. Search words go to the search engine you chose, DuckDuckGo to begin with, when you press Enter. They go there while you type only if you switch on **Suggest searches while you type**. An extension you add from its maker comes from GitHub. Bookmarks and history of another browser are read from its files on your computer when you ask for it. If you choose a folder for several computers, BeBrow writes your bookmarks and, unless you switch that off, your open tabs into it, and whoever runs that folder can read them. **Translate with Google** in the menu opens Google's translation in a new tab. Google is told the address of that page then, and fetches it itself.

On Windows, the engine is Microsoft's. With SmartScreen on, which it is at first, it sends addresses you open to Microsoft to check them. **Settings > Privacy and protection** has the switch. The engine also asks Microsoft for settings of its own at the start, and fetches its own updates.

## Remove it

- **Windows Settings > Apps > BeBrow > Uninstall** asks whether to keep your browsing data.
- **Remove BeBrow completely**, in the Start menu and in **Settings > About**, shows every file and registry entry of BeBrow with its size and deletes them when you agree. It also finds what version 0.1 left. It works when BeBrow itself does not start.
- On a Mac and Linux: **Settings > About**, or `python3 run.py --remove`.

Files you downloaded, Python, the WebView2 Runtime and anything else that other programs may use are never touched.

## Known limits

**On Windows**

- **Windows does not know the publisher** and warns when you open `BeBrowSetup.exe`. [docs/RELEASING.md](docs/RELEASING.md) says what signing would take.
- **Services with an account:** signing in to Google, Netflix and Spotify worked when they were tried by hand, on one PC with one account each. YouTube has not been tried with an account, and it wanted GitHub's machine to sign in before it played anything.
- **Films protected by the hardware of the computer** (the highest quality of some services) have not been tried.
- **Extensions** have limits that come from the engine. See [Extensions](#extensions).
- **Some sites ask for a proof of being human** more often than in Chrome when they do not know a browser. BeBrow does not hide what it is.
- **Frames of other sites** inside a page are one line of their own in the list of costs. The engine does not say which tab they belong to.
- **Screen readers**: the window answers the way Windows asks for it, and a test checks that. Nobody has used it with a screen reader yet.
- **Tested on** GitHub's machines: Windows Server 2025, and the installer also on Windows 11 for ARM. They have no graphics card, no battery, no touch screen and no sound, so games, battery life and touch are untested. So is Windows 10.
- **Saved passwords of other browsers do not come over.** The engine has no way to take them in.
- **No notifications while a site is closed**, and no saved cards: the engine keeps both to itself. The same goes for a list of saved passwords.
- **Bookmarks on several computers** need a folder that all of them see. The files in it are not encrypted. History, passwords, settings and extensions do not go along, and there is no BeBrow for a phone.
- The window speaks English only.
- **Translation** is Google's page for it. It does not work for pages behind a sign-in, because Google fetches the page itself.

**On a Mac and Linux**: older engine, no protected video, no saved passwords, no small window for videos, no warnings about dangerous sites. H.264 and AAC only with the Qt of some Linux distributions. [qt/README.md](qt/README.md) has the rest.

## For developers

| Where | What |
|---|---|
| `windows/App` | The browser for Windows: C#, compiled ahead of time, on WebView2 |
| `windows/Core` | Rules for sleeping, blocking, addresses, storage, with no Windows in them |
| `windows/Kit` | The small window toolkit: drawing, menus, keyboard, screen readers |
| `windows/Install`, `Setup`, `Remove` | Installing, updating, removing |
| `windows/Tests` | Tests. Most need a real Windows |
| `windows/bench` | Measurements beside Chrome |
| `qt/` | The version for Mac and Linux, in Python |
| `shared/` | What both versions use: icons, colours, the pages for settings and history, and test cases |
| `docs/`, `tools/` | Results, decisions, how a new version comes out |

On Windows, with the [.NET 10 SDK](https://dotnet.microsoft.com/download): `windows\tools\build.ps1` makes `BeBrowSetup.exe`, and `dotnet test windows\Tests\Core` runs the tests that need no window. [CONTRIBUTING.md](CONTRIBUTING.md) says how to help, and [docs/RELEASING.md](docs/RELEASING.md) how a new version comes out.

[docs/DECISIONS.md](docs/DECISIONS.md) has the choices and why, [docs/PROBLEMS.md](docs/PROBLEMS.md) what became of each known limit, [SECURITY.md](SECURITY.md) what protects you and what does not, and [CHANGELOG.md](CHANGELOG.md) what each round of testing found.

## Licence

[MIT](LICENSE) for BeBrow's own code. The parts it builds on keep theirs, listed in [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).

The pictures show pages of [Wikipedia](https://en.wikipedia.org/wiki/Moon) (text under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), [photo of the Moon](https://en.wikipedia.org/wiki/File:FullMoon2010.jpg) by Gregory H. Revera under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/)). None of the sites in them has anything to do with BeBrow.
