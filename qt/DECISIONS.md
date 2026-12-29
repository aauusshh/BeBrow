# Decisions

What was decided along the way, why, and what was turned down. Newest facts were checked on 27 December 2026.

## Name

**BeBrow.** Before using it, we searched for software, browsers, packages and companies with that name. No browser or program called BeBrow turned up. The name is in use for eyebrow beauty ("Be Brows", "BeBrow"), which is a different trade, and the address bebrow.com is registered and offered for sale. This was a web search, not a legal trademark search. If the project ever becomes a business, have one done.

The logo is our own: a letter b made of the two things BeBrow shows on a tab, the bar for what it costs and the moon for a tab asleep. It comes from `shared/tools/make_logo.py`.

## Research changed the plan

- **Promises about sleeping got more care than timers.** People complain about sleeping tabs less because tabs sleep too late than because they lose things: text in a form, a call, a place on the page. So the guards came first, and a sleeping tab comes back at the same scroll position.
- **The live tab limit is on from the start**, not hidden in settings. Browsers with optional limiters get complaints from people who never found them or saw no effect.
- **Cookie notices were added** as an optional list. They came up often enough, but hiding them breaks some sites, so it is off by default.
- **Workspaces were left out.** They came up rarely, and people who dislike clutter named them as clutter. Side tabs, reader view and battery mode were built.

## Engine

- **Qt WebEngine through PySide6 6.12.1**, as asked. Its base is Chromium 140 with security fixes up to 157, while Chrome is at 159. That gap is the biggest reason for the "experimental" label.
- **Every site in its own process, embedded frames included.** Qt does not do this by default. It costs memory, and BeBrow pays it, because comparing ourselves with Chrome while leaving out one of its protections would not be honest.
- **The sandbox cannot be switched off.** BeBrow drops any switch that would do it, refuses to run as root, and on Linux checks first whether the system allows a sandbox. If not, it explains what to do and does not start.
- **Drawing without a graphics processor.** On a Linux machine with none, BeBrow uses Qt's own software drawing. In a trial with eight tabs this cut processor use from 42% to 11% and the main process from 332 to 146 MB. On Windows and macOS it leaves the choice to the system, and Settings has a switch.
- **The browser says it is Chrome-compatible, without naming Qt.** Many sites turn away names they do not know. The version number it gives is the engine's true one.

## Sleeping

- **Two stages.** Frozen stops a page's scripts and keeps it in memory. Discarded gives the memory back. A tab is frozen after 2 idle minutes and discarded after 15. Both can be changed.
- **The limit works sooner than the timers.** When more tabs are live than the limit allows, the least recently used ones over the limit are paused at once and discarded 15 seconds after they were last used, so flicking between tabs does not cost a reload.
- **Background tabs wait when there is no room.** Opening thirty links loads four next to the tab in front, or replaces older tabs that may sleep. The rest load when you open them. Loading all thirty and putting most to sleep at once would cost the memory, the processor time and the data for nothing. Whoever wants them all loaded can raise the limit.
- **What never sleeps:** tabs that play sound, are in a call, download, are pinned, hold unsaved form input, share the screen or have the developer tools open, and sites the user has exempted. Also pages the user gave files to, because an upload could be running, and sites allowed to show notifications, because a sleeping page cannot notify anyone. If that leaves more tabs awake than the limit, BeBrow lets it, and says why on the tab.
- **Qt's own advice is not enough.** `recommendedState()` protects tabs with sound or a camera. It does not notice text typed into a form or a data-only call, so BeBrow looks for those itself.
- **Protected tabs count toward the limit.** Otherwise "5 live tabs" would not mean 5.

## Figures per tab

- A tab's memory is the memory only its processes hold, so shared libraries are not counted several times. Tabs that share a process show the same figure with "shared by n tabs" next to it, and the total counts it once.
- What belongs to no tab, such as the network process, is shown as "BeBrow itself".
- Measuring costs something too, so it happens every 5 seconds, and less often when nobody is looking.

## Blocking

- **EasyList and EasyPrivacy**, the lists most blockers start from. About 138,000 rules.
- **Two engines, for memory.** Loaded whole into Brave's engine, the lists take 50 MB. Two thirds of the rules only name an address, so BeBrow keeps those in a sorted table of fingerprints, and gives the rest to Brave's engine. Together that takes 12 MB, and a decision about 6 millionths of a second.
- The `adblock` package has not had a release since 2022. It works and has builds for all three systems, but if it stops working with a future Python, the replacement is the current Rust crate behind a thin wrapper.
- **The lists in the download come from the npm package `@eyeo/filterlists`**, because the build machine could not reach easylist.to. BeBrow fetches fresh ones from easylist.to every four days. That is its only automatic download, and it can be switched off.
- **Third-party cookies are blocked** by default.

## Everything else

- **Search goes to DuckDuckGo** unless changed. No suggestions while typing, because that would send every keystroke to a search company.
- **Opening the last tabs is the default at start.** Only the tab in front loads.
- **A page opened from disk is locked in.** Qt lets such a page read any file the person can read. Chrome does not, and neither does BeBrow. The price is that local pages with pictures or styles in separate files look bare until the person allows it. "Save page" is not affected, because it keeps everything in one file.
- **Links to other programs ask first**, because such links have been used for attacks on Windows.
- **Look-alike addresses are shown in their technical form.** Names in one foreign alphabet under a matching ending stay readable.
- **Warning pages are our own**, drawn by the program and not by a web page. For a bad certificate there is an explanation and a way back, and no way past.
- **No sound before a click.** Qt lets every page play sound at once. Chrome does not, and neither does BeBrow. It can be switched off.
- **Permission answers last until the browser closes**, unless the person chose "Always allow" or "Always block" (new in 0.3). Only for sites with encryption, and never for the screen.
- **Extensions lie in a folder of BeBrow's own** and are handed to the engine at every start, because it forgets them. The places of the engine's data have to be set while it is made: set afterwards, as before 0.3, it crashes with the first extension.
- **A profile is a BeBrow of its own** with a data folder of its own, so nothing can get from one to the other.
- **"Only with encryption" tries `https` first** and asks when that fails. Computers in the own network are left out, and an answer lasts until BeBrow closes.
- **The new tab page is part of the window**, not a web page, so it costs next to nothing.
- **No password saving.** Use a password manager of your choice next to it.
- **A folder and a Python start command, not an installer.** Installers need signing certificates that cost money and carry a name. The GitHub build makes unsigned folders.

## How the work was checked

- The browser was built and fully tested on Linux only. Windows was tried through Wine, which imitates it: `Start Bebrow.bat`, the set-up, and the 151 tests that need no web page ran with the Windows versions of Python and Qt. That turned up a real fault, a damaged history file that would have stopped the start on Windows, and led to a sturdier `Start Bebrow.bat`. The web engine itself does not start under Wine, so the first real run on Windows is still to come. macOS is untried. The GitHub build runs the tests on all three systems.
- The build machine could reach only a few outside addresses, so the pages in the tests and the benchmark are our own, made to behave like news, shop, office and social sites, and loaded from the same machine.
- Reddit pages could not be opened with the research tool. Only titles and search excerpts were used, and PROBLEMS.md marks them.
- The benchmark machine has no graphics processor. That suits the laptop this was made for, and it means nothing here says how BeBrow does with one.
- "Here is what annoyed me: [list]" arrived with the list still empty. The extra round it asks for was done as round 4, on what we found ourselves. Rounds 4 and 5 still turned up serious things, so a fifth and a sixth followed.
