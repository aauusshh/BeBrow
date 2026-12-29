# Changelog

Each round went the same way: use the browser as a critical newcomer, write down the five worst problems, fix them, run all tests and the benchmark again.

## 1.1.0

Nothing new on Mac and Linux. The sidebar is on Windows only. [The common list](../CHANGELOG.md) has the details.

## 1.0.0

Nothing new on Mac and Linux. AI apps can use BeBrow on Windows only. [The common list](../CHANGELOG.md) has the details.

## 0.4.0

Bookmarks on several computers through a folder, shortcuts of your own, the speed of a video, short words for searches, and an answer to cookie notices. [The common list](../CHANGELOG.md) has the details.

## 0.3.0

Extensions from a file or folder, help with reading and with the keyboard, answers about permissions that can be kept, and a minimised window that stops drawing. [The common list](../CHANGELOG.md) has the details.

## 0.2.2

Nothing new on Mac and Linux. The fault that [the common list](../CHANGELOG.md) describes was on Windows only.

## 0.2.1

The space above the tabs, and beside them when they are down the side, belongs to the tabs. You choose how many tabs stay live. [The common list](../CHANGELOG.md) has the details.

## 0.2.0

What changed is in [the common list](../CHANGELOG.md). In short: the new look, keyboard and screen reader support for the tabs, spell checking, "Remove BeBrow completely", the Qt of the Linux distribution when it is new enough, a packaged program for the Mac, an entry in the menu of programs on Linux, bookmarks and history from other browsers, a bookmarks bar, pictures of sites that are kept, tidying up tabs, a list of closed tabs, and translation.

## Round 6

Round 5 had still found serious things, so there was another, this time with an ordinary Windows laptop in mind. Windows itself was not at hand, so the Windows versions of Python and Qt ran under Wine, which imitates it. The five worst, and what was done:

1. **A damaged history file would have stopped BeBrow from starting on Windows**, because Windows does not move a file that is still open. It is now closed first, set aside, and BeBrow starts with a new one.
2. **The first window was taller than a small laptop screen**, so its lower edge was out of reach. New and restored windows now always fit the screen they are on.
3. **`Start Bebrow.bat` trusted that a "python" it found was real.** On a new Windows, that name only opens the Store. It now tries each one and explains what to install.
4. **A virus scanner that holds a file for a moment could have made saving fail.** BeBrow now tries again for up to a third of a second.
5. **Sites with a dark look of their own stayed light** on Linux desktops where Qt does not pass the choice on. They now follow it.

Also: the cost panel fits beside the page in a narrow window, it tells paused tabs apart from live ones, and a page that reports while BeBrow quits no longer causes an error.

The last look, with the final version: 101 tabs open at once, 64 tabs opened and closed in a row (memory settled at 309 MB after 16 and stood at 314 MB after 64), a narrow window, a scaled screen and the keyboard alone. It found only small things: the tab row cannot be reached with the Tab key or read by screen readers, which is listed under Known limits. So the rounds ended here.

## Round 5

Round 4 still found real problems, so there was one more, aimed at safety. The five worst, and what was done:

1. **A web page saved to the computer could read other files on it**, private ones included, because Qt allows that. It no longer can. If such a page wants pictures or styles from files next to it, BeBrow explains the risk and offers to allow it for that page.
2. **A click on a page could start another program without a question.** Links such as `mailto:` now ask first and show what would be opened.
3. **"Copy" buttons on sites asked for permission to read the clipboard.** Copying now simply works, and only reading asks.
4. **An address could pass for another site.** `https://bank.example@evil.example` showed the bank first, and Cyrillic letters could spell a well-known name. The address bar now leaves out what stands before the @ and shows such look-alike names in their technical form.
5. **Fetching fresh filter lists had no tests.** It has now: new lists take over, and a wrong answer, an empty one or a failing server changes nothing.

## Round 4

This is the extra round that was asked for. The five worst problems, and what was done:

1. **One bad page could lock the whole browser** by opening message boxes without end, and a tab in the background could do it too. Messages now name the site they come from, offer "No more messages from this page" from the second one on, and tabs in the background cannot open any.
2. **A busy tab in the background was paused without a word.** Someone waiting for a video to render would only have noticed later. BeBrow now says so, with a button to always let that site run.
3. **Log-ins that use a small extra window could fail**, because the page behind it could be put to sleep while you typed. It now stays awake until the small window closes. Editors that ask "leave without saving?" are now asked when you close their tab.
4. **Nothing told you how to get security fixes.** `python run.py --update` fetches the newest engine, and Settings > About says so.
5. **History and bookmarks were a wall of text.** Titles, addresses, days and folders now look different.

## Round 3

The five worst problems, and what was done:

1. **Any page could start talking the moment it opened**, in the background too, because Qt allows it. Now a page makes no sound before you click or type on it. Silent video still plays, and sites are told in the standard way so they can fall back to silence. A setting turns the rule off.
2. **Sleeping could cut off an upload and silence a messenger.** Pages you gave files to now stay awake, and so do sites you allowed to show notifications.
3. **Downloads left a mess.** A file link that opens in a new tab left an empty tab behind, "Save link as…" saved without asking where, the pause button showed a moon, and files from a private window stayed in the list after it closed. All fixed.
4. **Holding Ctrl+Tab woke every sleeping tab on the way.** A sleeping tab now wakes only if you stay on it for a quarter of a second.
5. **Tabs that had not loaded yet all looked the same**, a grey globe. They now show the first letter of the site.

Also: the benchmark now times everyday starts with a used profile, not just the very first one.

## Round 2

The five worst problems, and what was done:

1. **The live tab limit was no limit when many tabs were opened at once.** Thirty links opened in the background all loaded, 30 live tabs and 1.1 GB, before the limit caught up. Now a background tab loads only if there is room or an older tab can sleep in its place. The others wait and load when you open them. The same thirty links: 5 live tabs and 444 MB.
2. **With many tabs open, the tabs showed nothing but dots.** Tabs that are too narrow for a title now show the site's icon over its memory, or a moon when asleep. The tab in front stays wide enough to read.
3. **Servers that ask for a name and password by themselves could not be opened at all**, for example routers and test sites. BeBrow now asks, warns when the connection is not encrypted, and keeps nothing.
4. **In the dark look, empty tick boxes were invisible**, and memory figures disappeared for a few seconds after changing the look or the tab layout. Both fixed.
5. **A page that failed to load kept the title of the page before it.** It now shows the address that failed.

Also: "Move to a new window" and "Close tabs after this one" in the tab menu, a readable error window on Windows when the start fails, Mac shortcuts that do not clash with the system's own, no "not encrypted" warning for pages from your own computer, and a hint on the empty list of site choices.

## Round 1

The five worst problems, and what was done:

1. **Closing a tab threw away typed text without a word.** BeBrow protected such tabs from sleeping, but not from a slip of the hand. Now it asks before it closes a tab, a window or itself while text is waiting. "Close other tabs" leaves those tabs open and says so.
2. **No way to bring bookmarks along.** The bookmarks panel can now import the HTML file every browser exports, folders included, and export one.
3. **Sleeping tabs did not give back all they could.** Their pictures and page data were freed inside BeBrow's own process, and the C library on Linux kept that memory. With ten small pages open and nine of them put to sleep, BeBrow's own process stayed at 280 MB. It now drops to 170 MB. This is a Linux matter; Windows and macOS were not measured.
4. **On systems such as Ubuntu 24.04 the start could end in a cryptic crash**, because they refuse the feature that the sandbox for web pages needs. BeBrow now checks first and explains what to do. It still never runs without the sandbox.
5. **Number and choice fields had broken or missing arrows, and the memory figure showed "…" for the first seconds.** Both fixed.

Also: "Quit" in the menu asks about unfinished downloads, as closing the window already did.

## First version

- Tabs, address bar with search, back, forward and reload, downloads, bookmarks, history, find in page, zoom, private windows
- Session restore, also after a crash, with the last six sessions kept
- Tab sleeping in two stages, a live tab limit, and guards for sound, calls, downloads, pins and unsent text
- Memory and processor use per tab, with shared processes labelled
- Ad and tracker blocking with EasyList and EasyPrivacy
- Switches per site for JavaScript, blocking, lite mode and sleeping
- Lite mode, reader view, battery mode, tabs down the side, tab search
- Light and dark look
