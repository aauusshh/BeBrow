# Known limits, and what people dislike about today's browsers

## The limits of version 0.1, and where they are now

**Fixed**, **partly fixed** and **impossible** are about Windows, where Bebrow was rebuilt. The last column is about Mac and Linux, which keep the Qt engine. "Test" means one that runs on a real Windows machine and is named in `windows/Tests`.

| Limit of 0.1 | Windows | Proof | Mac and Linux |
|---|---|---|---|
| The engine was a generation behind | **Fixed.** Windows updates the WebView2 Runtime by itself, and Bebrow offers a restart | The offer: test `Newer_engine_is_offered`. That Microsoft's updater runs is Microsoft's word | Not fixed. As new as the Qt you have |
| Bebrow did not update itself | **Fixed, from the first signed version on.** It looks for a newer version once a day, checks its signature and installs it with one press. Whoever has 0.3.0 or older downloads one more version by hand | Tests of both ways on Windows, of tabs, bookmarks, history and settings afterwards, and of wrong keys, changed files, older versions, broken downloads and no internet | `python run.py --update` for the engine |
| No warning about dangerous sites | **Fixed** with SmartScreen, which tells Microsoft what you open. One switch turns it off | Test `Protection_against_dangerous_sites_follows_the_switch`. It checks the switch, not Microsoft's list | Impossible without a service that is told the addresses. None is built in |
| No H.264, no AAC | **Fixed** | An H.264 film with AAC sound played on a real page, see [Do films play?](RESULTS.md#do-films-play) | Linux: fixed where the distribution's own Qt is used. Mac: not fixed |
| No Netflix, Spotify and the like | **Fixed.** Netflix and Spotify work, and so does signing in to Google | Tried by hand on 28 December 2026, on one PC with one account each. A public Widevine test film also played on GitHub's machine, with its keys | Impossible: the module may not be passed on, and Bebrow does not copy it from other browsers |
| No saved passwords | **Fixed** with the store of WebView2, off until you agree | Tests of the switch and of clearing. Saving on a real site was not tried | None |
| No extensions | **Fixed** for most. From their makers, from a file or a folder, not from the Chrome Web Store. [What works](../README.md#extensions) | Tests with an extension that tries 21 abilities, 18 work | Fixed in 0.3, from a file or folder, with tests |
| No spell check | **Fixed** | Test `Spelling_is_checked` | Fixed. American English comes with Bebrow, other languages from the system on Linux |
| Tab key and screen readers did not reach the tabs | **Fixed** | Tests `Keyboard_reaches_everything_in_the_window`, `Screen_readers_see_the_tabs`. The second asks Windows the way a screen reader does. Nobody has tried it with one | Fixed, with tests |
| Tested against made-up pages only | **Fixed** | 40 real sites beside Chrome | Not tested with real sites |
| Never run on real Windows | **Fixed** | All tests run on real Windows machines | The tests ran on a real Mac and on Fedora, Debian and Ubuntu |
| No translation | **Partly fixed.** "Translate with Google" in the menu opens Google's translation in a new tab. Pages behind a sign-in cannot be translated that way | A page of the French Wikipedia came back in English on Windows | |
| No sync | **Partly fixed** in 0.4. Bookmarks, pages kept for later and open tabs, through a folder that all computers see. No history, passwords or settings, and no phone | Test `Bookmarks_go_from_one_computer_to_the_other`, and 19 cases that both versions answer the same way | The same, with tests |

# What people dislike about today's browsers

Researched on 27 December 2026, before version 0.1. It covers Chrome, Edge, Firefox, Brave, Arc, Opera and Vivaldi.

## How to read this

**How common** is a judgement, not a count. It rests on two surveys, how many separate places raise the problem, and the size of threads where a size was visible.

- **Very common**: raised in most places looked at, for several browsers.
- **Common**: raised often, usually about one or two browsers.
- **Sometimes**: a steady trickle.

**Links marked † are Reddit threads.** The tool used for reading pages does not open Reddit, so for those only the title and the excerpt shown by a search engine were read, not the whole thread. All other links were opened and read, unless marked ‡, which were also seen only as a search result.

**Fixable** says what a browser built on somebody else's engine can do about it. **Now** says where Bebrow 0.4 stands and why.

## The ranking

Ordered by how common and how fixable, taken together.

| # | Problem | How common | Fixable | Now |
|--:|---|---|---|---|
| 1 | High memory use | Very common | Partly | **Partly solved** |
| 2 | Ads and trackers, and weaker blockers | Very common | Yes | **Solved** for most sites |
| 3 | Unwanted AI features | Very common | Yes | **Solved** |
| 4 | Too many tabs | Very common | Partly | **Partly solved** |
| 5 | Sleeping tabs that lose your work | Common | Mostly | **Partly solved** |
| 6 | Clutter, promotions and news feeds | Common | Yes | **Solved** |
| 7 | High processor use and fan noise | Common | Partly | **Partly solved** |
| 8 | Lost sessions | Common | Yes | **Solved** for the cases we can test |
| 9 | Tracking and fingerprinting | Common | Partly | **Partly solved** |
| 10 | Battery drain | Common | Partly | **Partly solved**, not measured |
| 11 | No way to see what one tab costs | Sometimes | Mostly | **Partly solved** |
| 12 | Cookie notices | Common | Partly | **Mostly solved**, off by default |
| 13 | Interface changes nobody asked for | Common | Partly | **Partly solved** |
| 14 | Sites that do not work, video that does not play | Sometimes | Mostly | **Mostly solved** on Windows, not on a Mac |
| 15 | Browsers that get abandoned | Sometimes | No | **Not solved** |

## The problems

### 1. High memory use

Raised about every browser on the list, in both 2025 and 2026.

- Chrome: ["Chrome keeps using far too much RAM"](https://www.reddit.com/r/chrome/comments/1prtnn5/chrome_keeps_using_far_too_much_ram_is_there_any/)†, ["Chrome using way too much memory"](https://www.reddit.com/r/chrome/comments/1u0qix1/chrome_using_way_too_much_memory/)†, ["I'm sick of Chrome eating all my RAM"](https://news.ycombinator.com/item?id=20856836)‡ (Hacker News)
- Firefox: ["Firefox using massive amounts of RAM"](https://www.reddit.com/r/firefox/comments/1pp9z79/firefox_using_massive_amounts_of_ram_and_slowing/)†
- Opera GX: a [forum topic on high CPU and RAM](https://forums.opera.com/topic/48016/the-high-cpu-ram-etc-usage-topic-opera-gx/99) with 214,000 views, posts read from 2022 and 2023. One poster had both of its limiters set to the lowest and saw no effect.
- Vivaldi: ["Vivaldi slow and laggy?"](https://forum.vivaldi.net/topic/73879/vivaldi-slow-and-laggy), 17,400 views, from 2022
- "Too slow" is the second most common reason to switch (26%) in [a survey of 925 US adults](https://investor.opera.com/news-releases/news-release-details/gen-z-wants-browser-fits-their-life-85-would-switch-try-or) paid for by Opera, October 2026.
- The other side: [some people argue the reputation is out of date](https://www.reddit.com/r/browsers/comments/1u880ze/why_do_people_keep_saying_that_chrome_uses_so/)†.

**Now: partly solved.** Only as many tabs as you choose hold a page at a time, a new tab is part of the window and not a web page, and blocked ads never start their own processes. In our benchmark this uses clearly less than Chrome, and the numbers are in [docs/RESULTS.md](RESULTS.md). It is only partly solved because the page you are looking at costs what the engine makes it cost, and Bebrow uses the same kind of engine as Chrome.

### 2. Ads and trackers, and weaker blockers

- [uBlock Origin on Chrome is finally gone](https://news.ycombinator.com/item?id=44538517)‡ and [three](https://news.ycombinator.com/item?id=41252462)‡ [more](https://news.ycombinator.com/item?id=41757178)‡ [threads](https://news.ycombinator.com/item?id=43239774)‡ on Hacker News
- ["Why I'm leaving Chrome"](https://support.google.com/chrome/thread/479691883/manifest-v3-and-the-loss-of-full-ublock-origin-support-why-i-m-leaving-chrome?hl=en), Google's own forum, 30 November 2026
- Ads also explain part of problem 1: one ad-heavy page can start [ten or more extra processes](https://www.superchargebrowser.com/library/fix-high-memory-usage/) (a blog that sells an extension, so read it with that in mind).

**Now: solved for most sites.** EasyList and EasyPrivacy run inside the browser, about 138,000 rules, with a count and a one-click off switch per site. Two limits: sites that serve ads from their own address, and the special scripts uBlock Origin uses against sites that fight blockers. Those still get through.

### 3. Unwanted AI features

The loudest topic of the past year.

- Firefox: ["Firefox is becoming an AI browser and the internet is not at all happy about it"](https://news.ycombinator.com/item?id=46302114)‡, ["No AI here"](https://news.ycombinator.com/item?id=46295268)‡, [a former Mozilla employee on why a switch is not enough](https://hidde.blog/mozilla-ai-kill-switch/), [the Privacy Guides forum](https://discuss.privacyguides.net/t/kill-switch-firefox-confirms-it-will-soon-allow-users-to-disable-all-ai-features/34022)
- Chrome: [a 4 GB AI model downloaded without asking](https://www.malwarebytes.com/blog/news/2026/05/google-chromes-silent-4gb-ai-download-problem), and downloaded again if deleted
- Edge: ["I am uninstalling Microsoft Edge because copilot button"](https://learn.microsoft.com/en-us/answers/questions/5792304/i-am-uninstalling-microsoft-edge-because-copilot-b)‡
- Arc was [shut down on 22 December 2026](https://techcrunch.com/2026/10/22/arc-browser-sunsets-december-22-as-the-browser-company-doubles-down-on-dia/)‡ in favour of an AI browser. The [farewell thread](https://news.ycombinator.com/item?id=50197601)‡ had 184 comments within six hours.

**Now: solved.** There is none, so there is nothing to switch off.

### 4. Too many tabs

- ["100+ open at any time across multiple windows, most of them forgotten"](https://www.reddit.com/r/productivity/comments/1slw817/how_do_you_deal_with_having_way_too_many_tabs_open/)†, ["How do you deal with 80+ tabs"](https://www.reddit.com/r/chrome/comments/1qwlk4r/how_do_you_deal_with_80_tabs_without_losing_your/)†, ["Best browser if you use A LOT of tabs?"](https://www.reddit.com/r/browsers/comments/1kzzuws/best_browser_if_you_use_a_lot_of_tabs/)†
- [One in five people keep 11 or more tabs](https://martechseries.com/mts-insights/guest-authors/the-state-of-browsing-in-2026-why-digital-burnout-is-now-a-marketing-problem-and-opportunity/) open, in a survey of 1,000 US adults by the browser maker Shift. Three in four older adults keep five or fewer, which fits our default limit of five.

**Now: partly solved.** Extra tabs cost almost nothing, also when you open thirty links at once, and tab search finds them again. **Tidy up tabs** puts tabs of the same site together and closes duplicates. There are no named or coloured groups.

### 5. Sleeping tabs that lose your work

This was not on the list we started from. It is the main complaint about the cure for problem 1, so it matters for a browser built around sleeping.

- ["Memory saver keeps discarding my pinned tabs and losing typed data"](https://support.google.com/chrome/thread/457356570/memory-saver-keeps-discarding-my-pinned-tabs-and-losing-typed-data?hl=en), August 2026
- ["Chrome's new memory-saving feature made my laptop worse"](https://www.makeuseof.com/chromes-new-memory-saving-feature-made-my-laptop-worse/): lost unsaved text "a couple of times"
- [Ars Technica readers on automatic discarding](https://arstechnica.com/civis/threads/chrome-110-will-automatically-discard-background-tabs-here%E2%80%99s-how-to-stop-it.1490133/), 147 replies
- ["Edge keeps sleeping my tabs although I've told it not to"](https://www.reddit.com/r/edge/comments/uev363/edge_keeps_sleeping_my_tabs_although_ive_told_it/)†

**Now: partly solved.** Before a tab sleeps, Bebrow asks the page and every frame in it whether there is text you typed and did not send. Closing such a tab asks first. Pinned tabs, sound, calls, downloads, pages you gave files to, sites you allowed to notify you and the results of sent forms are protected too. You can keep a whole site awake, and the tab says why it is awake. It returns to the place you had scrolled to. What it cannot see is work a page keeps only in its own memory, such as a half-finished game. That is lost, as in every browser that does this.

### 6. Clutter, promotions and news feeds

- Edge: ["the most bloated app"](https://www.reddit.com/r/MicrosoftEdge/comments/1g8uxox/sorry_to_say_but_edge_has_become_the_most_bloated/)†, ["The real reason why no one uses edge"](https://www.reddit.com/r/Windows11/comments/190idwu/the_real_reason_why_no_one_uses_edge_is_because/)† (277 comments), [someone who tried every setting to remove the news feed](https://learn.microsoft.com/en-us/answers/questions/2374782/remove-dont-show-news-feed-links-my-interests-etc)
- Brave: ["Brave Will Charge Users Remove The Bloat"](https://www.reddit.com/r/browsers/comments/1pyg1q9/brave_will_charge_users_remove_the_bloat/)†, about crypto, rewards and VPN extras

**Now: solved.** The window holds tabs, an address bar and five buttons. The new tab page shows a search field, the sites you visit most and three figures.

### 7. High processor use and fan noise

- ["Constant High CPU usage"](https://support.google.com/chrome/thread/60223994/constant-high-cpu-usage?hl=en)‡, ["Why is Firefox using 60% of my cpu?"](https://www.reddit.com/r/firefox/comments/1m3kg0o/why_is_firefox_using_60_of_my_cpu/)†, and most of the Opera GX topic above

**Now: partly solved.** Idle tabs are paused, busy background tabs are paused after 20 seconds, and blocked ads do not animate. The page in front runs at full speed, and that is usually where video and games are. The [results](RESULTS.md) have the figures.

### 8. Lost sessions

People mostly do not complain that restore is missing. They complain that it failed once.

- ["Lost all my open tabs/groups and can't recover last session"](https://www.reddit.com/r/firefox/comments/1xx09t7/lost_all_my_open_tabsgroups_and_cant_recover_last/)†, ["Restore tabs failed"](https://www.reddit.com/r/chrome/comments/1ip7l7z/restore_tabs_failed_manual_restore_was_only_able/)†, ["Restarted chrome and now session is lost"](https://support.google.com/chrome/thread/469994116/restarted-chrome-and-now-session-is-lost?hl=en)‡, ["Forced Chrome update not restoring tabs"](https://support.google.com/chrome/thread/416387288/forced-chrome-update-not-restoring-tabs?hl=en)‡

**Now: solved for the cases we can test.** Tabs are saved within two seconds of a change, always as a complete new file. The last six sessions are kept as dated copies in the menu. The tests kill the program and damage the file, and the tabs come back both times. A disk that fails is beyond us.

### 9. Tracking and fingerprinting

- Better privacy is the top reason to switch (27%) in [the survey above](https://investor.opera.com/news-releases/news-release-details/gen-z-wants-browser-fits-their-life-85-would-switch-try-or).
- [Chrome kept third-party cookies](https://www.cookiebot.com/en/google-third-party-cookies/)‡ after years of saying it would drop them; ["The privacy nightmare of browser fingerprinting"](https://news.ycombinator.com/item?id=46016249) on Hacker News

**Now: partly solved.** Known trackers and cookies from other sites are blocked, sites are told not to sell or share your data, and Bebrow itself reports nothing to anyone. It does nothing against fingerprinting. A rare browser is easier to recognise than a common one, so on that point you are worse off than with Chrome.

### 10. Battery drain

- [A writer who switched from Chrome to Edge](https://www.makeuseof.com/switching-from-chrome-to-edge-fixed-battery-drain/) saw 15 to 20% longer battery life, and credits stricter sleeping and a memory cap. ["Google chrome draining a lot of battery"](https://learn.microsoft.com/en-us/answers/questions/3895923/google-chrome-draining-a-lot-of-battery)

**Now: partly solved, not measured.** On battery, Bebrow pauses tabs after 30 seconds and keeps at most three live. The machine it was built on has no battery, so we make no claim about hours gained.

### 11. No way to see what one tab costs

- ["Why is Chrome using so much memory and showing 50+ processes"](https://www.reddit.com/r/chrome/comments/1l0dagz/why_is_chrome_using_so_much_memory_and_showing_50/)†, ["how to kill the invasion of subframes in chrome task manager"](https://www.reddit.com/r/chrome/comments/8owrep/how_to_kill_the_invasion_of_subframes_in_chrome/)†, [which tab does a subframe belong to](https://superuser.com/questions/1721409/chrome-how-to-identify-which-tab-does-a-subframe-belong-to)‡

**Now: partly solved.** Every tab shows its memory, and a panel lists all of them with processor use. Two things stay imprecise, and the panel says so: tabs that share a process show one shared number, and the engine does not reveal which tab an embedded frame belongs to, so frames are one line of their own.

### 12. Cookie notices

Also not on our starting list, and raised often.

- ["Cookies consent banners are basically useless"](https://www.reddit.com/r/TechNook/comments/1to3bu7/cookies_consent_banners_are_basically_useless_and/)†, ["Can we stop with the cookie acceptance pop-ups already?"](https://www.reddit.com/r/softwaredevelopment/comments/o49rhe/can_we_stop_with_the_cookie_acceptance_popups/)†

**Now: mostly solved, off by default.** One setting has three choices: leave them, say no to them, or hide them. Saying no uses the rules that DuckDuckGo collects for the makers of notices and for more than a thousand sites, and a general rule for the rest that presses only a button which plainly refuses. Rules that press a yes were left out, and so is any box that asks for something else. Hiding uses EasyList's cookie list and answers nothing, so some sites stop scrolling. Of 26 well-known sites opened from GitHub's machine, 15 showed a notice. Nine were told no and did not ask again (bahn.de only since the fix after 0.4.0), and one (nos.nl) was only hidden and came back. Five offer nothing but "accept or pay" and stayed.

### 13. Interface changes nobody asked for

- ["Could devs please stop changing UI every year"](https://www.reddit.com/r/firefox/comments/1tki33z/could_devs_please_stop_changing_ui_every_year_or/)†, ["So you guys took our feedback"](https://www.reddit.com/r/firefox/comments/1y4jxda/so_you_guys_took_our_feedback_and_decided_to_act/)† (170 comments, about Firefox's new look), ["needless UI updates just for the sake of it"](https://www.reddit.com/r/chrome/comments/1bogneq/why_do_tech_companies_keep_doing_this_chrome/)†

**Now: partly solved.** Bebrow asks before it installs a new version, so the window does not change overnight. The engine under it is updated by Windows without asking, because that is where the security fixes are.

### 14. Sites that do not work, video that does not play

- ["What site doesn't support Firefox?"](https://www.reddit.com/r/firefox/comments/1i8owcb/what_do_you_do_when_a_site_youre_on_doesnt/)†

**Now: mostly solved on Windows.** Bebrow uses the engine Windows keeps up to date, which plays H.264, AAC and video protected with Widevine. Of 40 popular sites opened beside Chrome, all but a few looked the same, and [the results](RESULTS.md#real-sites) name those few. On Linux the distribution's own Qt plays H.264 and AAC. On a Mac those videos do not play. Protected video plays on neither.

### 15. Browsers that get abandoned

- Arc, above, is the example everyone gives.

**Now: not solved.** This is an experiment by one person. All we can offer is that the code is open and your data is in plain files on your own computer.

## What this changed in the plan

1. **Protecting typed text moved up** from a bullet point to a main feature, with its own tests, because losing it is what people hate most about sleeping tabs.
2. **Session restore got dated copies**, because the complaint is about restore that fails, not restore that is missing.
3. **Every tab explains itself**: why it is awake, why it was put to sleep, what it gave back.
4. **Pausing busy background tabs and a memory budget were added**, because processor use is a complaint of its own and a memory cap is what the battery article praised.
5. **An option for cookie notices was added**, and in 0.4 one that answers them.
6. **Workspaces were left out.** Few complaints ask for them, and tab search answers most of the same need.
