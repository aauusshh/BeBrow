# Decisions in version 0.2

What was chosen, and why. The decisions of version 0.1, which the Mac and Linux version still rests on, are in [qt/DECISIONS.md](../qt/DECISIONS.md).

## The Windows version

**Its own program on WebView2.** Version 0.1 used the ready-made Qt engine everywhere. That engine has no H.264, no AAC and no copy protection, it is only as fresh as the last download, and it adds a second or more to the start. WebView2 is the engine of Edge as Windows itself ships and updates it. It has the codecs, it plays films protected with Widevine, and it gets security fixes without Bebrow doing anything.

**C#, compiled ahead of time.** The program is one 6 MB file without a runtime to install. The window is drawn with plain Windows calls and a small toolkit of its own (`windows/Kit`) instead of WinUI or WPF: neither can be compiled this way without a large runtime beside it. The price is that everything Windows normally gives a program for free had to be written, most of all what screen readers need. That is why there are tests which read the window the way a screen reader does.

**One live tab for each GB of memory, at least 5 and at most 50.** Version 0.2.0 kept five tabs live on every computer, which wastes a strong one. Now the starting value follows the memory that is built in, and anybody can pick another number or no limit, at the first start, in the list of costs or in the settings. The times after which an unused tab sleeps count beside it, so "no limit" does not mean that nothing sleeps. A number that somebody had chosen stays. Five was in every settings file, chosen or not, so a five from before 0.2.1 becomes the new starting value.

**The edge of the screen belongs to the tabs.** In a maximised window, the topmost row of pixels over a tab or a button is that tab or button, because people throw the mouse against the edge. In a smaller window the same row still resizes the window when it is pulled, and is a click on the tab when it is not. Above a close mark it is the tab and not the mark, so that aiming at the edge closes nothing. The empty part of the row moves the window.

**The window first, everything else later.** The window is made and drawn before the engine starts, and the filter lists, history, sessions and the meter load after that. There is no splash screen and nothing keeps running after Bebrow is closed.

**The oldest supported Windows is Windows 10 version 1709.** WebView2 needs it. One installer has the files for 64-bit Intel and AMD, ARM and 32-bit computers and picks the right ones.

**No disguise.** Bebrow says what WebView2 says. If a site turns WebView2 away, it stays turned away. No DRM file is taken from another browser.

**Things that make it easy to come over.** Bebrow reads the bookmarks and the history of other browsers from a copy of their files, and only when somebody asks. It does not look at their passwords or cookies: other programs should not be able to do that, and Bebrow will not be one that tries. What lies on the bookmarks bar there lies loose here, and everything else gets a folder, so that the bar holds what the person put on a bar.

**The bookmarks bar is off** until somebody switches it on or brings bookmarks over with it. It takes 34 pixels from every page.

**Translation is Google's page, not a part of Bebrow.** A translator of its own would need a server or a download of several hundred megabytes. The menu says whose service it is, and nothing is sent before it is chosen.

**Pictures of sites are kept with the history**, one for each site, and deleted with the last page of that site in the history and the bookmarks. They would otherwise tell where somebody has been.

**The logo** is a letter b made of the two things Bebrow draws on a tab: the bar for what it costs, and the moon for a tab asleep. `shared/tools/make_logo.py` draws it, with a shape of its own for each small size.

### Safety

- **SmartScreen** is on, and the settings say plainly that it sends addresses to Microsoft. One switch turns it off.
- **Passwords** are kept by WebView2's own store, which Windows encrypts for the account. It is off until somebody agrees. Bebrow has no password store of its own.
- **Links from other programs** arrive as one address after `--open`. Nothing in them can be read as a switch.
- **Bad certificates** cannot be passed. There is no button for it.
- **Bebrow's own scripts in pages leave nothing behind** that a page could find or call. They run as if nobody had clicked: WebView2's ordinary way to run a script counts as a click by the person, which would let any page open windows and play sound.
- **Permissions** such as camera and location are asked each time Bebrow runs and forgotten when it closes.
- **Cookies of other sites** are refused by the engine itself, with the switch Chromium has for testing exactly that. WebView2 has no call for it.
- **The switches Bebrow gives the engine** are listed in one function, and a test fails when one of them takes a protection away.
- **Edge's own tracking prevention** is off, so that there is one blocker and one switch per site, not two that hide each other's mistakes.

- **A full disk stops nothing.** Bebrow says that it cannot save, tries again every 20 seconds, keeps history in memory meanwhile, and closes when you close it. A file is set aside as damaged only when it is damaged.

### Extensions

WebView2 loads extensions from a folder. It has no store, no toolbar button and no side panel. Bebrow keeps a copy of the folder, asks before adding, and opens what lies behind an extension's button in a tab. WebView2 has a call to switch an extension off, but version 158 leaves the extension running. So Bebrow takes it out and adds it again from its copy, and the extension forgets what it had stored. The settings say so. What works is tested with an extension made for that, see [the list](../README.md#extensions).

### AI apps that use Bebrow

**Bebrow has no AI of its own, it lets the app you already have in.** The other way, a panel with a key for an AI service, was built first and put aside: it costs extra for each question, while the app's plan is already paid. Apps connect through the Model Context Protocol, which most of them speak.

**A program on this computer, no server.** Some apps, like the websites of ChatGPT and Gemini, take only servers on the internet. That would mean a way from the internet into a browser with all your sign-ins, so it is not built.

**Two ways in that do the same.** The extension for the Claude app is a small program for Node, which that app brings along, so installing it is one press. Other apps start `Bebrow.exe --mcp`, because not everybody has Node. Both only pass lines on. Everything that counts, reading, clicking, rules and questions, is in Bebrow, so an old extension cannot get around a new rule.

**The mark of the maker counts, not the name.** An app may call itself anything. Bebrow looks at the program at the other end of the pipe and goes up past Node and command lines to the one that started it.

**Few tools and short text.** An AI pays for the list of tools in every conversation and for every page it reads. So there are six tools, a page is text and not a tree or a picture, a site's frame is said once, and after a step only what changed is said. Links are clicked by their name and get no number when the name is clear.

**Everyday steps ask once per site, others each time, some never.** If everything asked, people would stop reading the questions. If nothing asked, one page with hidden orders could send your mail. The line is drawn where something leaves your hands. Ads and shops do not get the last press either: paying is marked on the page and done by you.

**Its own window, without the keyboard.** A shared tab strip would show the app what else you have open. The window comes up behind your work and never takes the keyboard.

**The rules are lists of words**, in `shared/rules/connect.json`, and code that compares. They miss some buttons and ask too often about others. But they cannot be talked out of it, and anybody can read them.

## Installing, updating, removing

- **For one person, without administrator rights**, into `%LOCALAPPDATA%\Programs\Bebrow`. A new version is unpacked beside the old one and swapped in. If anything fails, the old one comes back.
- **WebView2 is installed only when it is missing**, with Microsoft's own installer, after checking that Microsoft signed it.
- **Updates** are described in a small file with a signature. Bebrow knows the public half of the key. A file that does not fit the description, or a description that was not signed, is thrown away. Without an address in `update.json` there are no updates and nothing is asked.
- **Pinning and the default browser** go through Windows: the official pin request, and the page in Windows' settings. Where Windows refuses the request, Bebrow shows how to do it by hand.
- **"Remove Bebrow completely"** is a program of its own that does not need Bebrow to work. It deletes only what is on a fixed list, Windows 11's own notes about Bebrow in the Start menu included, checks each path, never follows a link, leaves files that are not Bebrow's and names them, and deletes itself last.
- **The installer is not signed yet.** Windows warns about it. The free way is [SignPath Foundation](https://signpath.org/terms), which signs open-source projects. It asks for a public repository, a published release, two-step sign-in and a page about the signing policy, and it wants a project that is already known a little, so it is something to apply for after the first release. Paid ways were looked at and not used.

- **The files people download lie on a branch of their own**, `download`, with one commit that each version replaces. Links on the front page point there, and the project does not grow by 17 MB with every version. Mac packages are larger than the 100 MB that GitHub takes for one file, so they need a release.

## Mac and Linux

**They keep the Qt version.** WebView2 exists only on Windows. They get the new colours, icons, tab strip, toolbar and new tab page, the keyboard and screen reader support for tabs, and "Remove Bebrow completely".

**On Linux, the system's own Qt is used when there is one.** The Qt packages from PyPI are built without H.264 and AAC. Those of Fedora and Arch have both. So have Debian and Ubuntu 26.04. Version 0.2 takes the system's Qt when it is 6.10 or newer, and PyPI's otherwise: an older Qt has an older engine, and an old engine is a worse danger than a film that does not play. `BEBROW_QT=system` or `BEBROW_QT=own` decides otherwise.

**Nothing brings DRM there.** The Widevine module may not be passed on, and copying it from Chrome is out of the question. Netflix and Spotify therefore do not play in Bebrow on Mac and Linux.

## Testing

The Windows version is tested on real Windows machines at GitHub: about a hundred tests use the real window with real mouse and keyboard input, and the installer and the remover are used by pressing their buttons, with a comparison of all files and registry entries before and after.
