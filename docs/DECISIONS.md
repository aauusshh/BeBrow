# Decisions in version 0.2

What was chosen, and why. The decisions of version 0.1, which the Mac and Linux version still rests on, are in [qt/DECISIONS.md](../qt/DECISIONS.md).

## The Windows version

**Its own program on WebView2.** Version 0.1 used the ready-made Qt engine everywhere. That engine has no H.264, no AAC and no copy protection, it is only as fresh as the last download, and it adds a second or more to the start. WebView2 is the engine of Edge as Windows itself ships and updates it. It has the codecs, it plays films protected with Widevine, and it gets security fixes without BeBrow doing anything.

**C#, compiled ahead of time.** The program is one 6 MB file without a runtime to install. The window is drawn with plain Windows calls and a small toolkit of its own (`windows/Kit`) instead of WinUI or WPF: neither can be compiled this way without a large runtime beside it. The price is that everything Windows normally gives a program for free had to be written, most of all what screen readers need. That is why there are tests which read the window the way a screen reader does.

**One live tab for each GB of memory, at least 5 and at most 50.** Version 0.2.0 kept five tabs live on every computer, which wastes a strong one. Now the starting value follows the memory that is built in, and anybody can pick another number or no limit, at the first start, in the list of costs or in the settings. The times after which an unused tab sleeps count beside it, so "no limit" does not mean that nothing sleeps. A number that somebody had chosen stays. Five was in every settings file, chosen or not, so a five from before 0.2.1 becomes the new starting value.

**The edge of the screen belongs to the tabs.** In a maximised window, the topmost row of pixels over a tab or a button is that tab or button, because people throw the mouse against the edge. In a smaller window the same row still resizes the window when it is pulled, and is a click on the tab when it is not. Above a close mark it is the tab and not the mark, so that aiming at the edge closes nothing. The empty part of the row moves the window.

**The window first, everything else later.** The window is made and drawn before the engine starts, and the filter lists, history, sessions and the meter load after that. There is no splash screen and nothing keeps running after BeBrow is closed.

**The oldest supported Windows is Windows 10 version 1709.** WebView2 needs it. One installer has the files for 64-bit Intel and AMD, ARM and 32-bit computers and picks the right ones.

**No disguise.** BeBrow says what WebView2 says. If a site turns WebView2 away, it stays turned away. No DRM file is taken from another browser.

**Things that make it easy to come over.** BeBrow reads the bookmarks and the history of other browsers from a copy of their files, and only when somebody asks. It does not look at their passwords or cookies: other programs should not be able to do that, and BeBrow will not be one that tries. What lies on the bookmarks bar there lies loose here, and everything else gets a folder, so that the bar holds what the person put on a bar.

**The bookmarks bar is off** until somebody switches it on or brings bookmarks over with it. It takes 34 pixels from every page.

**Translation is Google's page, not a part of BeBrow.** A translator of its own would need a server or a download of several hundred megabytes. The menu says whose service it is, and nothing is sent before it is chosen.

**Pictures of sites are kept with the history**, one for each site, and deleted with the last page of that site in the history and the bookmarks. They would otherwise tell where somebody has been.

**The logo** is a letter b made of the two things BeBrow draws on a tab: the bar for what it costs, and the moon for a tab asleep. `shared/tools/make_logo.py` draws it, with a shape of its own for each small size.

### Safety

- **SmartScreen** is on, and the settings say plainly that it sends addresses to Microsoft. One switch turns it off.
- **Passwords** are kept by WebView2's own store, which Windows encrypts for the account. It is off until somebody agrees. BeBrow has no password store of its own.
- **Links from other programs** arrive as one address after `--open`. Nothing in them can be read as a switch.
- **Bad certificates** cannot be passed. There is no button for it.
- **BeBrow's own scripts in pages leave nothing behind** that a page could find or call. They run as if nobody had clicked: WebView2's ordinary way to run a script counts as a click by the person, which would let any page open windows and play sound.
- **Permissions** such as camera and location are asked, and the answer is forgotten when BeBrow closes, unless the person chose "Always allow" or "Always block". An answer is kept only for a site with encryption: on any other, everybody on the way could pose as the site.
- **Cookies of other sites** are refused by the engine itself, with the switch Chromium has for testing exactly that. WebView2 has no call for it.
- **The switches BeBrow gives the engine** are listed in one function, and a test fails when one of them takes a protection away.
- **Edge's own tracking prevention** is off, so that there is one blocker and one switch per site, not two that hide each other's mistakes.

- **A full disk stops nothing.** BeBrow says that it cannot save, tries again every 20 seconds, keeps history in memory meanwhile, and closes when you close it. A file is set aside as damaged only when it is damaged.

### Extensions

WebView2 loads extensions from a folder. It has no toolbar button and no side panel. BeBrow keeps a copy of each, asks before adding, and has a toolbar button and a small window of its own for what lies behind an extension's button.

**No Chrome Web Store.** Its page opens, and the engine even asks whether to add the extension. But the address it then fetches is `permanently-removed.invalid`: Microsoft took the real one out of WebView2. This was tried on a real machine on 28 December 2026. BeBrow could build the real address itself. It does not, because the store's terms allow its own button only, and because that would mean to pose as Chrome.

**Well-known extensions come from their makers.** Six free-software extensions have a button that fetches the finished file from the maker's own releases. No list of BeBrow's has to be kept up to date for that, and no server of BeBrow's is involved.

**Extensions cost nothing until there are some.** The engine is told to be ready for them only when one is there, so the first one needs a restart.

**Switching one off takes it out.** WebView2 has a call to switch an extension off, but version 158 leaves the extension running. So BeBrow takes it out and adds it again from its copy, and the extension forgets what it had stored. The settings say so. What works is tested with an extension made for that, see [the list](../README.md#extensions).

### New in 0.3

**A page with music that nobody looks at is asked to stay small.** Such a page may not be paused, so it used to count like the one in front, and its memory only grew. Now the engine gets the wish for low memory after ten seconds out of sight, and it is taken back when the tab comes to the front. The page in front gets the same wish after a minute in which another program was in use, because that is how people listen: the music plays and they work elsewhere. A page with a playing video is left out, since it may be watched from the side.

**BeBrow shows two figures for memory.** Its own counts what the processes of a tab hold, shared parts included. Windows' Task Manager leaves shared parts out. The list of costs has both, because people compare with the Task Manager.

**A profile is a data folder and a process of its own.** Nothing can get from one profile to another that way, and a crash takes only one with it. The price is an engine of its own for each profile that is open.

**Dark pages, reading aloud and the like are off, and leave no trace while they are.** Pages get no style and no script for them until somebody switches one on.

**Read later is a folder of the bookmarks.** So it is saved, searched and exported like them, and needs no store of its own.

**The QR code is drawn here.** No service on the internet hears which address it is for.

**Left out on purpose:** a list of saved passwords, saved cards and notifications of closed sites, because the engine keeps them to itself. A news page, a shop assistant and rewards, because nobody asked for them.

### New in 0.4

**Several computers share a folder and not an account.** An account needs a server, and data on a server needs encryption that BeBrow would have to build itself. A folder that OneDrive, Dropbox or Syncthing copies is something people already have. Each computer writes one file of its own and only reads the others, so the copying service never has two versions of one file to choose from. For each address the newest change counts. What was removed is remembered for half a year, so that a laptop from the drawer does not bring it back. A computer that joins never loses a bookmark.

**The files are readable, and the settings say so.** Encryption with a password of its own would be encryption made by BeBrow, which it does not do. So the file holds what is worth having on another computer and little else: bookmarks and open tabs, but no history, passwords or settings.

**Many bookmarks gone at once are a question, not an order.** A damaged file looks the same as somebody who tidied up, and the difference is whether all computers lose them.

**Cookie notices are told no by rules that others keep up.** Each maker of notices has its own buttons and changes them, which is more than one project can follow. DuckDuckGo does that for its own browser and gives the rules away. Loading all of them into every page took 20 MB for each, so BeBrow first takes a small look at the names a page uses, and only the few rules that can be about it go in, with the engine for them. A page without a notice gets nothing. It is off at first, because pressing buttons for somebody should be their wish.

**No answer is better than a wrong one.** 92 of the rules press a yes where a notice offers nothing else, or answer something that is no cookie notice, such as terms of use. They were left out. Others hide a notice that offers no choice, which answers nothing. Whatever a rule says, no button is pressed that says yes, OK or subscribe, and a wall of the kind "accept or pay" is left alone. A notice without a rule is answered only when its button plainly refuses, and only when the box is about cookies and asks for nothing else: a newsletter, a survey, an invitation, an order or new terms may mention cookies and have a "Decline" too. Such boxes are in `shared/rules/answers.json`, and a test makes sure that none is touched. A site that asks again after two noes is left alone.

**Every key can be changed, and one table says what they do.** Both versions read it, menus and tips name the keys that really work, and a key with neither Ctrl nor Alt is refused, because it would type a letter.

### AI apps that use BeBrow

**BeBrow has no AI of its own, it lets the app you already have in.** The other way, a panel with a key for an AI service, was built first and put aside: it costs extra for each question, while the app's plan is already paid. Apps connect through the Model Context Protocol, which most of them speak.

**A program on this computer, no server.** Some apps, like the websites of ChatGPT and Gemini, take only servers on the internet. That would mean a way from the internet into a browser with all your sign-ins, so it is not built.

**Two ways in that do the same.** The extension for the Claude app is a small program for Node, which that app brings along, so installing it is one press. Other apps start `Bebrow.exe --mcp`, because not everybody has Node. Both only pass lines on. Everything that counts, reading, clicking, rules and questions, is in BeBrow, so an old extension cannot get around a new rule. It also takes the list of tools from the BeBrow that is installed, because BeBrow updates itself and an extension stays as it was put in.

**The mark of the maker counts, not the name.** An app may call itself anything. BeBrow looks at the program at the other end of the pipe and goes up past Node and command lines to the one that started it.

**Few tools and short text.** An AI pays for the list of tools in every conversation and for every page it reads. So there are six tools, a page is text and not a tree or a picture, and after a step only what changed is said. Links are clicked by their name and get no number when the name is clear.

**Nothing visible is left out to save tokens.** At first a link that stood just above was not repeated, and the menus of a site were said only once. On a Wikipedia page that made "the second largest city after Kathmandu" into "after ,", which is worse than a long answer. Now every word that a person can see is in the text, checked against what the engine shows on real sites (`windows/Tests/Connect/RealSites.cs`). Space is saved only by writing menus closer together, by parts for long pages and by looking for one fact.

**Everyday steps ask once per site, others each time, some never.** If everything asked, people would stop reading the questions. If nothing asked, one page with hidden orders could send your mail. That is how it is at first. The line is drawn where something leaves your hands. Ads and shops do not get the last press either: paying is marked on the page and done by you.

**How often the everyday steps ask is the person's choice, for each app.** Asking for each site stays the first setting. Whoever finds that too much can let an app read everywhere, or also click and type on ordinary sites, or always allow single sites. None of it touches the questions about sending and deleting, government sites, the network at home and pages with hidden orders. The choices lie in the settings, and only BeBrow's own page can change them.

**A fourth choice asks nothing, and still leaves some things out.** Whoever has an app fill in ten forms does not want ten questions. "Do everything without asking" lets it send, post, upload and download on ordinary sites. It is off at first, because the words then leave unseen, and set for one app at a time. Paying, passwords, accounts and deleting stay as they were: those cannot be taken back, and a page can talk an AI into them. The same goes for agreeing to terms, installing, booking and calling, and for government sites and the network at home.

**What stands around a button counts then.** "Submit" sends a question to a shop on one page and an order on another, and "Yes" can answer anything. So with this choice BeBrow reads the dialog or the form around the button. Words about paying, deleting, accounts or terms bring the question back. Enter counts as the button it stands for. Two small things pass that would only be tiresome: a notice about cookies that has no button for saying no, and a page's own "Send it now?".

**Small print beside a button is not looked at.** "By sending you agree to our terms" stands under nearly every form. If it asked each time, the choice would be worth nothing. A box or a button that itself says "I agree" does ask.

**Uploads come out of one folder.** An app that could name any file could be talked into sending your letters. So it names a file, never a place, and BeBrow looks the name up in the list of one folder that you chose. Folders inside it and links do not count.

**A program is asked about whatever was chosen,** before it is on the disk. It is the one kind of file that does something when it is opened.

**The tool that clicks is marked as one that can delete.** The mark lets the Claude app look twice. Without it there would be fewer questions there, but it is true, so it stays.

**A click is never repeated.** BeBrow waits until a button stands still and the mouse is really on it, and only then presses, once. If the page moved it away before, it looks for it once more. If something was pressed and the page did not answer, the app is told so instead of a second press, because that could send a form twice.

**A name counts by whole words.** An app that asks for "Go" means the button "Go" and not "Logo". When several fit, nothing is pressed and the app gets their numbers. An icon without a word is called what the page's code calls it, and marked as a guess.

**A page may ask to stay.** When something typed would be lost, a site asks "Leave this page?", and nobody sits there to answer an app. BeBrow stays, says so, and opens the next address in a new tab. Nothing typed is thrown away for a step that can be done elsewhere.

**Checks for robots are not worked around.** BeBrow waits a few seconds, because most pass by themselves. If one stays, the app is told that this is the person's to do.

**A new version goes in beside an open connection.** The app holds the old program open, so Windows does not let it be replaced. It is put aside under another name, and the next version clears it away, or the remover. The open program knows the new one, and BeBrow knows the old one, so nobody is asked twice.

**Its own window, without the keyboard.** A shared tab strip would show the app what else you have open. The window comes up behind your work and never takes the keyboard.

**The rules are lists of words**, in `shared/rules/connect.json`, and code that compares. They miss some buttons and ask too often about others. But they cannot be talked out of it, and anybody can read them.

## Installing, updating, removing

- **For one person, without administrator rights**, into `%LOCALAPPDATA%\Programs\Bebrow`. A new version is unpacked beside the old one and swapped in. If anything fails, the old one comes back.
- **WebView2 is installed only when it is missing**, with Microsoft's own installer, after checking that Microsoft signed it.
- **Updates** are described in a small file with a signature. BeBrow knows the public half of the key. A file that does not fit the description, or a description that was not signed, is thrown away. Without an address in `update.json` there are no updates and nothing is asked. The description lies on a branch of its own, `update`, beside the installer it names, so no release is needed for each version. The key is in an environment of GitHub that only runs on `main` reach, and that can wait for the owner's yes. The secret half is made by a page that runs in the owner's own browser, because every Windows has one and nothing needs to be installed.
- **BeBrow asks before it installs a new version.** It fetches it in the background, says so once a day, and has the entry in the menu until then. Other open profiles are named before they close, and come back too.
- **Pinning and the default browser** go through Windows: the official pin request, and the page in Windows' settings. Where Windows refuses the request, BeBrow shows how to do it by hand.
- **"Remove BeBrow completely"** is a program of its own that does not need BeBrow to work. It deletes only what is on a fixed list, Windows 11's own notes about BeBrow in the Start menu included, checks each path, never follows a link, leaves files that are not BeBrow's and names them, and deletes itself last.
- **The installer is not signed yet.** Windows warns about it. The free way is [SignPath Foundation](https://signpath.org/terms), which signs open-source projects. It asks for a public repository, a published release, two-step sign-in and a page about the signing policy, and it wants a project that is already known a little, so it is something to apply for after the first release. Paid ways were looked at and not used.

- **The files people download lie on a branch of their own**, `download`, with one commit that each version replaces. Links on the front page point there, and the project does not grow by 17 MB with every version. Mac packages are larger than the 100 MB that GitHub takes for one file, so they need a release.

- **The sidebar's sites are tabs that are not in the strip.** So the ad blocker, the cost list, sleep, permissions and private windows work there without a second set of rules. Connected apps get neither a list of them nor the page: what a person hands to an app is always the tab in front. A site is listed under its host name, because a page's title can hold a name or the subject of a mail.

## Mac and Linux

**They keep the Qt version.** WebView2 exists only on Windows. They get the new colours, icons, tab strip, toolbar and new tab page, the keyboard and screen reader support for tabs, and "Remove BeBrow completely".

**With 0.3 they get nearly all of what is new**, written a second time in Python with the same rules, and tests for both. What the Qt engine has no way to do is left out and named in the documents: a small window for videos, a page saved as a picture, saved passwords, protected video. A site's window gets an entry in the menu of programs on Linux. A Mac wants a whole program for that, so there it opens from the menu.

**On Linux, the system's own Qt is used when there is one.** The Qt packages from PyPI are built without H.264 and AAC. Those of Fedora and Arch have both. So have Debian and Ubuntu 26.04. Version 0.2 takes the system's Qt when it is 6.10 or newer, and PyPI's otherwise: an older Qt has an older engine, and an old engine is a worse danger than a film that does not play. `BEBROW_QT=system` or `BEBROW_QT=own` decides otherwise.

**Nothing brings DRM there.** The Widevine module may not be passed on, and copying it from Chrome is out of the question. Netflix and Spotify therefore do not play in BeBrow on Mac and Linux.

## Testing

The Windows version is tested on real Windows machines at GitHub: about a hundred tests use the real window with real mouse and keyboard input, and the installer and the remover are used by pressing their buttons, with a comparison of all files and registry entries before and after.
