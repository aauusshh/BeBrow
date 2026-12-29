# Changes

What changed, and what each round of testing found. Earlier versions: [qt/CHANGELOG.md](qt/CHANGELOG.md).

## 1.1.0

**A sidebar, on Windows**

- A narrow strip of icons at the right edge holds your bookmarks, your Read later list, your history and the sites you put there. A press opens one in a panel beside the page, another press closes it. The edge of the panel can be dragged.
- **+** in the strip adds the site you are on, or one whose address you type. A site opens in the panel itself, so a chat or music can stay beside what you read. The button with the arrow carries on in a tab, without loading the page again.
- Icons can be dragged into another order. A right click has the rest: mute, sleep, name and address, take it out.
- A site in the sidebar is treated like a tab. It counts in the list of costs, sleeps when you have not looked at it for a while, and the ad blocker and your answers to its questions apply. Nothing is loaded before you press an icon, and the three lists are drawn by BeBrow itself.
- Connected AI apps do not see the pages in the sidebar, and their windows have none.
- **Settings > General** hides it or puts it on the left. `Ctrl+Shift+K` opens and closes the panel.

## 1.0.0

**AI apps can use BeBrow, on Windows**

- The Claude app, ChatGPT's desktop app, Cursor, Visual Studio Code and others can open pages in BeBrow, read them, click, type and fill in forms, on the plan you have there. **Connect an AI app** in the menu shows the way. It is off until you switch it on. [The guide](docs/CONNECT.md) says how to set it up and what to watch for.
- The app works in a window of its own, with a line above the page that says what it does, and a button that stops it at once. It does not see your other tabs.
- You choose for each app: ask for each site, read any site and ask before clicking and typing, click and type on ordinary sites without asking, or **do everything without asking**, with forms, sending, uploads and downloads. A question about a site also has **Always allow on this site**, and the settings list these sites with a button to remove each.
- With every choice, BeBrow asks before anything is deleted, agreed to or installed. Paying, signing in, passwords and codes stay with you. Banks and payment services are closed to it.
- Apps can upload files, out of one folder that you choose for that, and download into your download folder.
- An app gets every word you can see, and every button and field with its name and state. On 44 real sites, 7 of 125,637 words counted as missing, [and the guide says which](docs/CONNECT.md#how-much-of-a-page-arrives).
- The extension for the Claude app takes its list of tools from the BeBrow that is installed, so it need not be added again after an update. If BeBrow ended without closing properly, the extension used to stop working. It now says that BeBrow is not open.
- It is made to use little of your plan. In six test tasks the app read and wrote 16,217 tokens, against 57,484 with Playwright, a widely used way to connect an AI to a browser. Claude in Chrome could not be measured.

**What was tested:** 82 scenes with pages that try to trick the app or are hard to use, in Chromium and inside BeBrow on a real Windows, thirty everyday tasks on real websites, which all worked in the last run, and the extension file with the checking tool of the Claude app's maker. The tasks were carried out by hand through the same extension, step by step. **Not tested here:** the real Claude and ChatGPT apps, and sites you are signed in to. The first version was tried with the real Claude app, and what went wrong there is fixed.

**New versions of BeBrow, on Windows**

- BeBrow can find a new version of itself, check its signature and install it with one press on **Update and restart**. Whoever has 0.4.0 or older downloads this one by hand, once.
- The new version is fetched once and kept, also when you say **Later**. BeBrow reminds you once a day at most, and not while a video fills the screen. Until you install it, it is the first entry of the menu.
- Before it restarts, BeBrow asks about text you typed and did not send, and about downloads that still run. Before, an update closed BeBrow without asking.
- Other profiles that are open are named first, and open again afterwards. Before, only the first profile came back.
- Without internet, or when a download breaks off, it says so in plain words and tries again later. As an update, an older version is refused.
- **The button of the ad blocker is called "Refresh lists" now.** It was "Update now", and looked like an update of BeBrow.

**Also new**

- Cookie notices that sit in a part of the page of its own, such as the one of bahn.de, are found and told no too.

**Tests**

- On a real Windows, BeBrow found a higher version by itself, on this computer and on GitHub, installed it with one press, and had the same tabs, bookmarks, history and settings afterwards. Two open profiles came back too.
- Refused, and nothing changed: another key, a changed description, a changed, shorter or longer file, an address without encryption, an older version, and a file that was changed on the disk before it was opened.
- The page that makes the key was used in Edge on a real Windows, and an update signed with that key was accepted.

## 0.4.0

**Several computers**

- The same bookmarks and pages kept for later on all your computers, through a folder that they all see. No account and no server. It works between Windows, Mac and Linux.
- **Other computers** in the menu shows what is open on the others, and sends this page to one of them.

**Cookie notices**

- They can be told no, by themselves. BeBrow presses the button that refuses, or switches off all that can be, and never a yes. A notice without a choice is left alone, closed or hidden. **Settings > Privacy and protection** has the choice between leaving them, saying no and hiding them.

**Address field, keyboard and video**

- Short words for searches: `yt lo-fi` in the address field searches YouTube. `wiki`, `gh` and `maps` come with BeBrow, and **Settings > General** takes your own. The ordinary search stays one step below in the list.
- Sums such as `12*3.5` or `15% of 80` get their answer in the list. Choosing it copies it.
- **Settings > Keyboard** gives any of more than 60 commands the keys you want, some of which had none before: pin, duplicate, dark pages, save as PDF.
- **Speed of the video** in the menu, from a quarter to four times. A site can still set it back.

**Less memory for the page in front**

- Half a minute after a page has loaded, it gives back what was needed only for loading. Spotify's page went from 416 to 270 MB in Windows' Task Manager, YouTube from 319 to 225 and a long Wikipedia article from 282 to 192. Brave takes 325, 325 and 297. What the pages reserve does not change. [All figures](docs/RESULTS.md#front).

**Tests**

- All tests of the window, of installing, updating and removing pass on Windows, and so do the 328 of the rules. The version for Mac and Linux passes all of its own on Linux and, for the first time, on a Mac.
- A test has four computers write their bookmarks into one folder at the same moment, with half-written and second copies about. None got lost or stood there twice. OneDrive, Dropbox and Syncthing themselves were not tried.
- Cookie notices were tried on 26 real sites, see [problem 12](docs/PROBLEMS.md#12-cookie-notices). Boxes that only look like one, such as newsletters, orders and new terms, are not touched.
- Not tried: Spotify with an account and a song playing beside Brave, and a screen reader used by a person.

## 0.3.0

**Less memory with music playing**

- A tab that plays music in the background was treated like the one in front, so its memory only grew. After ten seconds out of sight, BeBrow now asks the engine to keep such a page small. The music goes on.
- A minimised window went on drawing its page. Now it rests.
- When you work in another program for a minute, the page in front gives back what it can do without, unless it shows a video.
- The list of costs has a line with the figure that Windows' Task Manager shows. The two count differently: BeBrow's own figure includes memory that the engine's processes share.

**Extensions**

- They come from their makers with one click, from a file or from a folder. Before, there was only the folder. The Chrome Web Store cannot add anything, because Microsoft left the address behind its button out of the engine. BeBrow says so on the store's page.
- Before adding, BeBrow says what the extension will be able to do. Each can have a button in the toolbar, and what is behind it opens under the button.
- They work on a Mac and Linux too, from their makers, a file or a folder.

**Easier to read, see and use**

- New page **Reading and seeing** in the settings: size of pages and of BeBrow itself, smallest text, font, spacing, underlined links, dark pages everywhere, less movement, a clear mark for the keyboard, subtitles, and how long messages stay.
- Reading aloud, letters on links, a text cursor, a list of headings, and `F1` to find any command.
- The settings can be searched.

**New on Windows, Mac and Linux**

- Tab groups, two pages side by side, profiles, sites with a window of their own, read later, a QR code for the phone, copying an address without tracking, a list of what plays sound.
- Hide something on a page for good, filter rules of your own, only sites with encryption, and suggestions from the search engine for those who switch them on.
- **Always allow** or **Always block** keeps an answer about camera, microphone, location and notifications for a site. Only for sites with encryption, never in private windows, and it can be taken back.

**Tests**

- All tests of the window, of installing, updating and removing pass on Windows, and so do the 211 of the rules. On Linux 357 pass. One more needs a Mac, and nothing of 0.3 was run on a Mac.
- A page with music behind another tab takes 143 to 146 MB in Windows' Task Manager. It was 185 to 188 MB with 0.2.2, and it is 187 MB in Brave. With the window minimised, 84 MB instead of 126, and 153 MB in Brave. Spotify's own page in front still takes more than in Brave. [All figures](docs/RESULTS.md#music)
- All six extensions with one click were added and opened on a real Windows. On Linux they were not tried with the makers' files.
- Not tried: Spotify with an account beside Brave, reading aloud with a sound card, and a screen reader used by a person.

## 0.2.2

- **On Windows, the password is hidden while you type it into the box "Log in".** Some servers, such as routers, ask for a name and password themselves instead of showing a page. BeBrow then opens a box of its own, and in 0.2.0 and 0.2.1 the password could be read there. Windows hides letters only in fields for a single line, and this one was made as a field for several. Passwords typed into web pages were never affected, and neither was the version for Mac and Linux.
- A test types two passwords of the same length into that box and compares the pictures. They have to be the same. It also tries to copy the password, which must not work.

**The project**

- Each new version is built and tested on Windows by GitHub when it reaches `main`, and only then put behind the download button.

## 0.2.1

**On Windows, Mac and Linux**

- **Clicks at the very top reach the tabs.** The upper 6 pixels of the window counted as the title bar or the edge that resizes, also in a maximised window, so throwing the mouse to the top and clicking did nothing. Now that row belongs to the tab, the button for a new tab or the window button below it, for all three mouse buttons and for dragging. With tabs down the side, the same goes for the left edge.
- A window that is not maximised can still be resized at its upper edge and moved by the empty part of the row. That part is a little wider now.
- **Choose how many tabs stay live.** The list of what tabs cost, the first start on Windows and the settings have the choice: a number that fits the computer, your own number, or no limit. The starting value was 5 for everybody. Now it is one for each GB of memory, at least 5 and at most 50. A number you had chosen stays.

**The project**

- Every version can be downloaded from the front page.
- Google sign-in, Netflix and Spotify were tried by hand on a PC with Windows, and work.
- A test clicks on each of the upper rows of pixels on a real Windows, in a maximised and in a smaller window. Another installs this version over 0.2.0 while BeBrow is open, and compares bookmarks, history, tabs and settings.
- All 121 tests of the window and 164 of the rules pass on Windows, 291 on Linux, and 7 of installing, updating and removing with this installer. The Mac version has the same changes, but they were not run on a Mac yet, and there is no Mac package of this version.

## 0.2.0

**Windows: a new program on Microsoft's WebView2**

- Video in H.264 with AAC sound plays, and so does video protected with Widevine.
- Windows keeps the engine up to date. BeBrow offers a restart when a newer one is ready.
- Everything from 0.1 is still there: the cost on every tab, sleeping tabs, the live tab limit, blocking, lite mode, choices per site, reader view and session copies.
- New: warnings about dangerous sites (SmartScreen, with a switch), saved passwords (off until you agree), extensions from a folder, spell checking, and tabs that the keyboard and screen readers reach.
- A new look with light and dark, sharp from 100 to 200% scaling.
- `BeBrowSetup.exe` installs for one person without administrator rights, on 64-bit, ARM and 32-bit Windows from Windows 10 version 1709.
- "Remove BeBrow completely" shows everything BeBrow left on the computer and deletes it when you agree.
- Settings, bookmarks, history and open tabs of 0.1 come over. The old files stay where they are.
- A small window for a video, and a whole page saved as a picture.

**On Windows, Mac and Linux**

- Bookmarks and history come over from Chrome, Edge, Firefox, Brave, Opera, Vivaldi and Chromium.
- A bookmarks bar for those who want one, with folders, dragging and a window to change the name and folder.
- Sites keep their small picture, so sleeping tabs, bookmarks, history and often visited sites are easy to tell apart after a restart.
- "Tidy up tabs" puts the same sites together and closes duplicates. "Recently closed" brings any of the last tabs back.
- A page can be translated with Google, when you ask for it.
- A new logo.

**Mac and Linux: the Qt version goes on**

- The new look, keyboard and screen reader support for tabs, spell checking, and "Remove BeBrow completely".
- On Linux, BeBrow uses the Qt of the distribution when it is new enough. That one plays H.264 and AAC.
- A packaged program for the Mac, and an entry in the menu of programs on Linux.

## The rounds of testing before 0.2.0

Each round had three looks at BeBrow: as somebody who loves Chrome, as a designer and as a security reviewer. The ten worst finds are listed, the most harmful first. The numbers come from GitHub's Windows machines (Windows Server 2025, 2 processor cores, no graphics card).

### Round 1: the first complete run on real Windows

| | Found | Now |
|---|---|---|
| 1 | BeBrow crashed when a page was closed while the engine was still answering for it | Fixed: answers wait until the engine has let go |
| 2 | After a restart of the engine, the page stayed empty | Fixed |
| 3 | A link from another program could bring command-line switches along | Fixed: what follows `--open` is one address, whatever is in it |
| 4 | The switch that turns an extension off did nothing, because WebView2 only says that it did | Fixed: BeBrow takes the extension out and puts it back from its copy |
| 5 | The first click into an embedded form lost the keyboard | Fixed |
| 6 | Pages that were loading while an extension started were cut off | Fixed: they are fetched once more |
| 7 | The settings for cookies of other sites and for sound had no effect | Fixed, with a test for each |
| 8 | "Remove BeBrow completely" would have removed a folder that belongs to a git repository | Fixed: such a folder is never touched |
| 9 | Spell checking was off | Fixed, but see round 4 |
| 10 | The list of extensions showed parts of the engine itself | Fixed |

Tests passed: 87 of 92 before, 91 of 95 after the first fixes, all in the end.

*Learned:* an answer from the engine is no proof. Every switch now has a test that looks at what a page notices.

### Round 2: a day with real sites

Thirty steps with a real mouse and keyboard on Wikipedia, YouTube, Google Maps, GitHub, news sites, shops and web mail, with a picture of every step.

| | Found | Now |
|---|---|---|
| 1 | After a download or a stopped visit, the address field showed one site and the page another | Fixed: the address goes back with the page |
| 2 | The notice about a bad certificate could name the wrong site, and never said what was wrong | Fixed |
| 3 | On a Mac, BeBrow stopped the log-out, and links from other programs did not open | Fixed |
| 4 | The Mac package did not start when it was built on a computer that had run the tests | Fixed |
| 5 | Pages that never arrived were in the history | Fixed |
| 6 | A tab lost its name when a page changed its own address, as Google Maps does | Fixed |
| 7 | A question about "keeping data" came up that nobody could answer sensibly | Gone: nothing changes for the person |
| 8 | On Linux, the system's Qt was used even when its engine was years old | Fixed: only from Qt 6.10 on |
| 9 | Work that a site leaves running for half a minute was shown as "shared by all pages" | Fixed: it has a line of its own |
| 10 | The window looked inactive while a panel was open, and the hint about F11 stayed | Fixed |

Tests passed: 94 of 97 before, 97 of 97 after.

*Learned:* the made-up pages of the tests end, answer and close properly. Real ones do not. The day with real sites is now a test that can be run again.

### Round 3: thirty real sites, and somebody who plants files

| | Found | Now |
|---|---|---|
| 1 | The last change had broken the start on Mac and Linux. The new tests passed, the old ones had not been run again | Fixed |
| 2 | Real pages that never finish loading stayed awake for ever, so 30 sites took 2.7 GB and one and a half processor cores | Fixed: a page gets 20 seconds for the rest once it is there |
| 3 | A web page could put a file named like a part of Windows into the download folder, and the installer would have loaded it | Fixed: all programs of BeBrow load parts of Windows from Windows only |
| 4 | Some kinds of downloaded files that run code opened without a question, among them help files, shortcuts to settings and Office add-ins | Fixed: 60 more kinds ask |
| 5 | With more tabs than fit in the row, the rest was out of reach for the mouse | Fixed: a button at the end lists all tabs |
| 6 | A page removed from the history could still be read in the file of the history | Fixed |
| 7 | The shield counted what the page before had asked for while leaving | Fixed |
| 8 | On small tabs the moon left no room for the name | Fixed |
| 9 | A folder that cannot be read did nothing when it was added as an extension | Fixed: BeBrow says so |
| 10 | Habits from Chrome did nothing: `Ctrl+U`, `Ctrl+Enter`, `Shift+Delete` in the list of suggestions, a middle click on back, forward or reload | They work |

Looked at and left alone: The New York Times, Etsy and Reddit ask GitHub's machines for a proof of being human. They do so with blocking on and off, and BeBrow does not hide what it is.

| 30 real sites (middle of 3 machines) | Before | After | Chrome |
|---|--:|--:|--:|
| Memory | 2,657 MB (one machine) | 679 MB | 4,384 MB |
| Idle CPU, 100% is one core | 157% | 4% | 150% |

*Learned:* run every test after every change, not only the new ones, and measure with real sites more than once. The same program needed 1.7 and 2.7 GB in two runs, and only the slower run showed the fault.

### Round 4: Windows' own settings, and the first word after a start

| | Found | Now |
|---|---|---|
| 1 | In about half of all starts, the first page had no spell checking for as long as it was open | Fixed: right in 16 of 16 fresh starts |
| 2 | The contrast themes of Windows changed the web pages but not BeBrow's window | Fixed: the window takes the colours of the theme |
| 3 | The text size chosen in Windows was ignored | Fixed: the window grows with it, up to 1.5 times |
| 4 | The page with a source text lost its address, and would have come back from sleep as the ordinary page | Fixed |
| 5 | The settings said that word lists come from Microsoft. A look at the network traffic showed that the engine uses the checker Windows has | The sentence is gone |
| 6 | "Remove BeBrow completely" had a heading that was not good English | Reworded |
| 7 | "Pin to taskbar" and "Make default" had only been tried by looking at them | Tested on Windows: the default browser page opens, and where Windows refuses the pin, BeBrow shows the way by hand |
| 8 | On the Mac, links from other programs had only been tested from the source | The finished package is tested with BeBrow closed and open |

| Tests on Windows | Before | After |
|---|--:|--:|
| Passed | 98 of 99 | 102 of 102 |

*Learned:* a test that fails now and then is telling the truth. The spelling test had looked unreliable for two rounds, and the fault was real.

### Round 5: Windows 11 itself, and a full disk

| | Found | Now |
|---|---|---|
| 1 | On a full disk the window could not be closed any more, and the history was set aside as if it were damaged | Fixed: BeBrow says that it cannot save, tries again, closes when asked, and loses nothing |
| 2 | "Remove BeBrow completely" left notes that the Start menu of Windows 11 keeps about programs. The other test machines run Windows Server, which has none | Fixed, and tested on Windows 11 for ARM |
| 3 | `paypaı.com`, with another letter for the l, was shown as if it were an ordinary name | Fixed: names with doubles of ordinary letters are shown in their technical form |
| 4 | Settings that another program held for a moment were taken for damaged | Fixed: BeBrow waits and reads again |
| 5 | After a slow start the figure in the toolbar counted BeBrow alone for up to five seconds | Fixed: it is taken again when the first page is there |
| 6 | "Browsing data cleared" could have been said although the history could not be written | Fixed |
| 7 | On Linux, a full disk could leave an empty dictionary behind, and spell checking stayed off for good | Fixed |
| 8 | What BeBrow shows when the WebView2 Runtime is missing had only been tested in the installer | Tested |

Also measured: BeBrow's own process after opening and closing 20 and 120 tabs, with windows, menus and panels in between. It stays between 29 and 31 MB, and nothing piles up.

*Learned:* test where things fail, not only where they work. A small disk that was filled on purpose found the worst fault of the last three rounds.

### Round 6: the day with real sites once more

| | Found | Now |
|---|---|---|
| 1 | In the dark look, sites that set no background of their own, such as the BBC, had dark text on a dark ground | Fixed: the ground under a page is white unless the page says that it can be dark. A test looks at the screen |
| 2 | A second window showed no figures for up to five seconds | Fixed: at once |
| 3 | "Browsing data cleared" and "Remove from history" could have reported success while another program held the history | Fixed: BeBrow says that it did not work |

Looked at and left alone: Discord's sign-in page stays empty for several seconds on GitHub's slow machines, with blocking on or off. IMDb had once not answered in time and opens normally.

*Learned:* look at every picture, not only at the ones of a failed test. The dark page had been in the pictures of round 2 as well.

### Round 7: long lists, the dark look, and no mouse

| | Found | Now |
|---|---|---|
| 1 | A page's question, for instance for your location, stayed when the tab went on to another page, and looked like a question of that page | Fixed on all systems, with a test |

Checked, with nothing to fix: twelve sites and kinds of files in the dark look; a start with 200 tabs (the window came after 24 ms, with one tab after 48 ms); the installer, the uninstaller and "Remove BeBrow completely" with the keyboard alone.

*Learned:* what a page asks for belongs to the page, not to the tab. Think of the next page whenever something appears beside a page.

### Round 8: pressing everything in any order

A new test takes hundreds of random steps: keys, clicks, tabs, windows, sleep, sizes, looks. The steps depend on one number, so a fault can be found again.

| | Found | Now |
|---|---|---|
| 1 | In full screen, the address showed through at the top of the page after changing tabs | Fixed: in full screen only the page shows. Ctrl+L, F6 and a new tab leave full screen, because they need the address bar |
| 2 | An arrow key caused an error inside BeBrow while the chosen tab was hidden. BeBrow kept running | Fixed |
| 3 | Mac and Linux: a closed window was never let go. It kept its memory and wrote an error each time a tab fell asleep | Fixed. From now on every test there fails when anything goes wrong inside BeBrow |
| 4 | Wide tables made the reader view scroll sideways | Fixed: the table scrolls by itself |
| 5 | Changing a setting while a window opened or closed could stop half-way with an error inside BeBrow | Fixed: windows and tabs may come and go meanwhile |

Seven different orders of up to 400 steps pass on Windows, fourteen of up to 300 on Linux.

| Tests | Round 6 | Now |
|---|---|---|
| In a real window on Windows | 103 of 103 | 107 of 107 |
| Without a window | 138 of 138 | 138 of 138 |
| Mac and Linux version | 256 of 256 | 258 of 258 |

*Learned:* people do things in an order nobody plans. A test with random steps found in ten minutes what seven rounds of planned tests had not.

### Round 9: the finished installer, once from beginning to end

| | Found | Now |
|---|---|---|
| 1 | Installing the same version again had a button "Update", and an older installer called itself an update of a newer BeBrow | Fixed: "Install" and "Replace" |

All 17 tests of installing, updating and removing passed with it on Windows Server 2025, and four of them again on Windows 11 for ARM. A fifth, by keyboard alone, cannot run there: a question of Windows itself covers the screen. The [comparison with Chrome](docs/RESULTS.md) was measured with the same program.

Rounds 7, 8 and 9 found only small things: nobody could have lost anything, and BeBrow kept running. The next round therefore asked another question.

### Round 10: why would somebody leave Chrome?

This time the list holds what a person who comes from Chrome would miss on the first day.

| | Found | Now |
|---|---|---|
| 1 | A link opened from another program while BeBrow was closing got lost | Fixed: BeBrow stays, or starts again, and opens it |
| 2 | Moving meant starting from nothing. Bookmarks needed a file that the other browser had to export first | BeBrow finds the other browsers on the computer and brings bookmarks and the history of 90 days over. It copies what it reads, leaves passwords and cookies alone and changes nothing there |
| 3 | After a restart, every sleeping tab had the same globe | Fixed: the pictures of sites are kept with the history, and go with it |
| 4 | No bookmarks bar | There is one, off until you want it |
| 5 | A bookmark could not be renamed or moved, and "Undo" after removing one forgot its folder | Fixed |
| 6 | Only the last closed tab could be brought back, one after the other | "Recently closed" lists the last 15 |
| 7 | Forty open tabs were hard to put in order | "Tidy up tabs": the same sites side by side, duplicates closed, both with "Undo" |
| 8 | A page in another language was the end of the road | "Translate with Google", only when you ask |
| 9 | A video in a small window over other programs would have been paused with its tab when it had no sound | Fixed: such a tab stays awake. The small window is in the menu now, because many sites hide the way to it |
| 10 | Sites without a picture of their own had the engine's black globe, in the dark look too | Fixed: BeBrow's own globe, in the colour of the look |

Also new: the logo, and saving a whole page as one long picture.

*Learned:* nine rounds had looked for what is broken. Nobody had asked what is missing.

### Round 11: every menu, by mouse and by keyboard

| | Found | Now |
|---|---|---|
| 1 | Menus inside the main menu closed the moment they opened. "Reader view", "Save as PDF" and earlier sessions could not be reached with the mouse | Fixed. A test now opens every one of them by mouse and by keyboard |
| 2 | When the mouse rested where the menu opened, the arrow keys moved in the wrong menu | Fixed: a mouse that rests chooses nothing |
| 3 | "Close duplicates" could count one too few on a slow computer, and "Undo" then brought back one too few | Fixed on all systems |
| 4 | The main menu had grown higher than a small screen | Fixed: shorter, with a menu "Show" for what is on and off |
| 5 | `F6` went past the bookmarks bar | Fixed |
| 6 | When a site does not work in BeBrow, one had to copy the address and start another browser | "Open in another browser" in the menu |
| 7 | Mac and Linux: a download that ended while BeBrow was closing caused an error inside BeBrow | Fixed |

| Tests | Round 9 | Now |
|---|--:|--:|
| In a real window on Windows | 107 of 107 | 117 of 117 |
| Without a window | 138 of 138 | 149 of 149 |
| Mac and Linux version | 258 of 258 | 274 of 274 |

*Learned:* a button that works in a test because the test calls it is not yet a button that a hand can press.

### Round 12: a real Mac again, and what 40 sites cost to open

The Mac and Linux version had been tested on Linux only since round 2. A real Mac found what Linux cannot show:

| | Found | Now |
|---|---|---|
| 1 | Mac: BeBrow could freeze for a minute and more while it measured the memory of a tab | Fixed: it asks macOS for the figure that the Activity Monitor shows |
| 2 | Mac: after quitting, the open tabs were forgotten. macOS asks a program to save once more when its windows are gone already, and BeBrow saved an empty list | Fixed, with a test |
| 3 | Mac: an address given in the Terminal opened twice, the second time as a file that does not exist | Fixed, with a test |
| 4 | Mac: hints named `Ctrl` where a Mac has other keys | Fixed |
| 5 | The measuring program counted a start that never came as the fastest one | Fixed: it counts as the slowest |
| 6 | The test with a full disk waited for a message that never came. Windows had found room for the small list of tabs all the same, so nothing was lost and there was nothing to say | The test was wrong and now uses a longer list. The message comes then |

Also measured: 34 real sites cost 139 MB to open in BeBrow and 156 MB in Chrome, and all of them together were loaded in 56 against 118 seconds. Pages with many ads make the difference. Starts were measured again with the finished program. [docs/RESULTS.md](docs/RESULTS.md) has both.

| Tests of the Mac and Linux version | Before | Now |
|---|---|---|
| On Linux | 274 of 274 | 276 of 276 |
| On a Mac | one stood still, two failed | those three pass, as all others had before |

The finished installer passes all 17 tests of installing, updating and removing on Windows, and the finished packages start on a Mac with an Apple chip and on one with an Intel chip.

*Learned:* a system that is not tested after a change is a system that is not supported. Three of these faults had passed every test on Linux.
