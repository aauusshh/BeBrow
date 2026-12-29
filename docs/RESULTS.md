# BeBrow and Chrome on Windows, measured

BeBrow 0.2.0 beside Chrome 159 on the same machine, started and read from the outside in the same way by [bench.py](../windows/bench/bench.py). Measured on 28 December 2026, with five tabs kept live, which was the starting value of 0.2.0. Since 0.2.1 it follows the memory of the computer and would be eight on these machines with 8 GB, so more tabs stay loaded and BeBrow takes more memory with many tabs open. The Mac and Linux version has [figures of its own](../qt/bench/RESULTS.md).

**In short:** BeBrow's window is there within 0.1 s when warm and in about half of Chrome's time when cold. The first page comes at about the same time as Chrome's. With 30 real sites open and five of them live, BeBrow takes a fifth of Chrome's memory. **Chrome is ahead** with the first page after a cold start on one of four machines, with the evenness of cold starts, and with the first text of pages without ads.

## Start

Ten warm and ten cold starts of each program. The middle one counts, the fastest and slowest are in brackets.

The finished program:

| Middle of ten | BeBrow | Chrome |
|---|--:|--:|
| Warm, window | **89 ms** (88 to 107) | 744 ms (629 to 862) |
| Warm, first page | **874 ms** (851 to 914) | 930 ms (834 to 1,022) |
| Cold, window | **3.4 s** (3.0 to 19.8) | 6.9 s (6.0 to 10.2) |
| Cold, first page | 8.0 s (7.4 to 25.7) | **7.2 s** (6.5 to 10.5) |

Test machines differ a lot, above all in how fast they read from the disk. So these are the builds before it on three other machines:

| Middle value | BeBrow | Chrome |
|---|--:|--:|
| Second machine, 10 warm: window | **73 ms** | 491 ms |
| Second machine, 10 warm: first page | 572 ms | **564 ms** |
| Second machine, 10 cold: window | **6.0 s** | 15.5 s |
| Second machine, 10 cold: first page | **13.3 s** | 15.7 s |
| Third machine, 22 cold: window | **7.3 s** | 15.3 s |
| Third machine, 22 cold: first page | **14.4 s** | 16.0 s |
| Fourth machine, 27 December, 10 warm: window | **88 ms** | 688 ms |
| Fourth machine, 10 warm: first page | **876 ms** | 954 ms |
| Fourth machine, 10 cold: window | **2.6 s** | 6.8 s |
| Fourth machine, 10 cold: first page | **7.1 s** | 7.3 s |

**Two cold starts of 52 went badly:** one on the first machine took 20 seconds until the window was there, and one on the second machine had no window after 40 seconds, which counts as the slowest here. Chrome had no such start in 52. The first one may have been the disk of the machine, because Chrome's next start was its slowest too. For the second one the cause is not known.

*Window* is the time until the window is on the screen with its toolbar drawn, and answers Windows. *First page* is the time until a page of our own has loaded and been drawn; the page itself reports it. *Warm* means that the program ran a moment ago, but no process of it is left. *Cold* means that Windows had to read every file from the disk again, as after switching the computer on.

The goals were a warm window within 300 ms and a first page no later than Chrome's. The window is well within its goal on every machine. The first page is earlier than Chrome's in five of seven comparisons, 8 ms later in one, and 0.8 s later in one, a cold start. So this goal is met most of the time, not always. There is no splash screen, and nothing keeps running after BeBrow is closed.

**Where the time of a warm start goes** (middle values, counted from the start of the program):

| | ms |
|---|--:|
| Program running | 16 |
| First picture of the window | 69 |
| Window finished | 76 |
| Engine asked for, history and tabs read | 85 |
| Filter lists ready | 95 |
| Engine has made the first page | 585 to 665 |
| Page asked for | 690 to 830 |
| Page arrives | 860 to 900 |

Nearly all of the wait for the first page is the WebView2 Runtime starting its own processes. BeBrow can hardly do anything about that part.

## Memory and idle processor use

Memory is what the processes of a program have for themselves ("private bytes"), added up, 20 seconds after the last tab was opened. Idle CPU is the processor time over the next 20 seconds with nobody touching anything, where 100% is one core.

### Real sites
<a name="real-sites"></a>
Thirty sites that many people know, among them YouTube, Amazon, Reddit, GitHub, the BBC, Netflix and LinkedIn, all signed out. [The list](../windows/bench/sites.txt). Middle of three machines, lowest and highest in brackets.

| | BeBrow | Chrome |
|---|--:|--:|
| Memory, 10 tabs | **1,091 MB** (892 to 1,091) | 1,850 MB (1,716 to 2,496) |
| Memory, 30 tabs | **865 MB** (692 to 1,035) | 4,290 MB (4,010 to 4,712) |
| Idle CPU, 10 tabs | **76%** (56 to 84) | 114% (104 to 168) |
| Idle CPU, 30 tabs | **4%** (3 to 5) | 161% (160 to 164) |

How much depends on the number of tabs you keep live. The same thirty sites in one window of version 0.2.1, one run on one machine with 8 GB, as BeBrow's own list of costs counts it. That is another way of counting than in the table above, so compare these figures only with each other:

| Tabs kept live | Memory of all of BeBrow | Processor while idle |
|---|--:|--:|
| 5 | 681 MB | 0% |
| 8, the starting value with 8 GB | 1,254 MB | 0% |
| 16 | 2,224 MB | 11% |
| No limit | 3,056 MB | 20% |

Why 30 tabs take less than 10: a tab goes to sleep only after 15 seconds out of sight, and the sites are opened one after another. With 30, the first ones have been asleep for a while.

### Thirty real sites left alone for hours
<a name="left"></a>
The same thirty sites, opened one after another and then not touched, on 28 December 2026 with a test build of version 0.4. Each browser ran once, on a machine of its own at GitHub with 16 GB. BeBrow, Brave and Edge stood as they are after installing, and Chrome's Memory Saver was set to "Maximum". Reserved memory ("private bytes") of all processes of the program:

| After | BeBrow | Chrome, Maximum | Brave | Edge |
|---|--:|--:|--:|--:|
| 1 minute | **2,025 MB** | 6,052 MB | 3,565 MB | 5,559 MB |
| 15 minutes | **663 MB** | 5,888 MB | 3,429 MB | 5,336 MB |
| 1 hour | **382 MB** | 6,117 MB | 3,604 MB | 5,366 MB |
| 2 hours 10 minutes | **383 MB** | 701 MB | 3,615 MB | 5,371 MB |
| 2 hours 30 minutes | **383 MB** | 702 MB | 3,594 MB | 5,374 MB |

And what Windows' Task Manager shows:

| After | BeBrow | Chrome, Maximum | Brave | Edge |
|---|--:|--:|--:|--:|
| 1 minute | **1,245 MB** | 4,963 MB | 3,189 MB | 4,686 MB |
| 15 minutes | **206 MB** | 1,575 MB | 711 MB | 639 MB |
| 1 hour | **100 MB** | 1,953 MB | 1,212 MB | 508 MB |
| 2 hours 10 minutes | **93 MB** | 380 MB | 710 MB | 422 MB |
| 2 hours 30 minutes | **118 MB** | 326 MB | 716 MB | 433 MB |

What to keep in mind: Chrome's Memory Saver does the same as BeBrow, only later, somewhere between one and two hours, and then most of the difference is gone. In BeBrow and Chrome a sleeping tab has to load again when you go back to it. Brave and Edge kept nearly all pages ready, so there every tab would have been there at once. Edge has sleeping tabs as well, but what it had reserved did not come down in this run. One run each, so differences of a few percent mean nothing.

### What a page costs to open

The sites of the list once more, one after another in one tab, in turns with Chrome, on two machines. What arrived from the network was counted until 8 seconds after the page was there. *Loaded* is when the page itself says that everything is there; a page that did not say so counts with 30 seconds. Six of the forty sites are left out, because one of the browsers or both got a question for humans instead of the page: Reddit, eBay, The New York Times, Etsy, npm and Stack Overflow.

| | BeBrow | Chrome |
|---|--:|--:|
| All 34 sites: data | **138 and 139 MB** | 155 and 157 MB |
| All 34 sites: requests | **5,000 and 5,610** | 7,443 and 7,921 |
| All 34 sites: loaded, added up | **56 and 56 s** | 116 and 121 s |
| The site in the middle: loaded | 1.2 and 1.1 s | 1.1 and 1.1 s |
| The site in the middle: first text or picture | 486 and 508 ms | 490 and 484 ms |

The difference comes from pages with many ads:

| Middle of two visits | BeBrow | Chrome |
|---|--:|--:|
| weather.com | 6.0 MB, 193 requests | 11.6 MB, 812 requests |
| yahoo.com | 3.2 MB, 207 requests | 7.0 MB, 697 requests |
| theguardian.com | 1.5 MB, 132 requests | 3.0 MB, 317 requests |
| bbc.com | 2.5 MB, 117 requests | 4.2 MB, 413 requests |
| imdb.com | 3.2 MB, 85 requests | 4.8 MB, 383 requests |

On pages without ads there is nothing to save, and BeBrow is no faster than Chrome there. Compared site by site, the first text or picture came 20 and 44 ms later in BeBrow (the middle value on each machine).

### Do the sites look right?

Forty popular sites were opened in BeBrow and in Chrome on the same machine and compared by picture, length of the page and number of pictures.

| | Sites |
|---|---|
| The same in both, apart from ads | 32 |
| Refused GitHub's machine in both | Reddit, eBay |
| Asked for a proof of being human in BeBrow only | The New York Times, Etsy |
| Asked for it in Chrome only | Medium, npm |
| Did not answer the measuring program in time | CNN in Chrome, and IMDb in BeBrow. IMDb was the same in both on a second try |

Who gets such a question changes from visit to visit. It came in BeBrow with blocking on and off.

### Do films play?

One of the tests opens real pages on Windows. A film in H.264 with AAC sound played, and so did the public [Widevine sample of dash.js](https://reference.dashif.org/dash.js/latest/samples/drm/widevine.html), with its keys. Netflix and Spotify were tried by hand on 28 December 2026, on one PC with one account each, and both worked, as did signing in to Google. Other services with an account, YouTube among them, were not tried.

### Made-up pages

Thirty pages from [testsite.py](../shared/testsite.py) that play news sites, shops, dashboards and documentation, with ads that ask for the addresses of real ad networks. They are lighter than real sites and the same every time.

| | BeBrow | Chrome |
|---|--:|--:|
| Memory, 10 tabs | **313 MB** | 808 MB |
| Memory, 30 tabs | **383 MB** | 1,575 MB |
| Idle CPU, 10 tabs | **1.1%** | 3.1% |
| Idle CPU, 30 tabs | **2.8%** | 5.8% |

### While music plays
<a name="music"></a>
Version 0.3.0 beside 0.2.2, Chrome 159, Edge and Brave 1.101, on two of GitHub's Windows machines with 16 GB. One page plays a song over and over and keeps changing, as a music site does. It was made for this. The figure is the one that Windows' Task Manager shows, the private working set of all processes of the program, after 100 seconds in each state. Both machines are given.

| | BeBrow 0.3.0 | BeBrow 0.2.2 | Brave | Edge | Chrome |
|---|--:|--:|--:|--:|--:|
| In front | 211, 217 MB | **210, 212 MB** | 258, 259 MB | 239, 239 MB | 244, 246 MB |
| Another program is in use | **136, 126 MB** | 156, 159 MB | 185, 198 MB | 173, 175 MB | 213, 206 MB |
| Behind another tab | **146, 143 MB** | 185, 188 MB | 187, 187 MB | 177, 177 MB | 213, 211 MB |
| Window minimised | **83, 84 MB** | 124, 128 MB | 152, 154 MB | 136, 137 MB | 169, 165 MB |

The song went on in all of them, all the time. What 0.3 saves is memory in use: the engine hands back what a page does not need at the moment, and Windows moves the rest out of the way. What the pages have reserved ("private bytes") stays the same between 0.2.2 and 0.3.0: 191 to 197 MB with the page behind another tab, 222 to 225 MB in Brave.

**Spotify's own page**, signed out and playing nothing, the same way:

| | BeBrow 0.3.0 | BeBrow 0.2.2 | Brave | Edge | Chrome |
|---|--:|--:|--:|--:|--:|
| In front | 426, 424 MB | 425, 421 MB | **335, 330 MB** | 393, 389 MB | 386, 392 MB |
| Another program is in use | **30, 23 MB** | 224, 198 MB | 206, 196 MB | 227, 226 MB | 252, 243 MB |
| Behind another tab | **132, 183 MB** | 190, 215 MB | 197, 227 MB | 228, 224 MB | 262, 257 MB |
| Window minimised | **31, 32 MB** | 87, 85 MB | 199, 180 MB | 191, 169 MB | 224, 198 MB |

In front, Brave is ahead by about 90 MB. 71 MB of that is Widevine, the copy protection without which Spotify plays nothing. BeBrow, Edge and Chrome start it as soon as the page asks. Brave asks the person first, and nobody answered here. The rest is the page itself, which takes more in WebView2 than in Chrome or Brave. No setting of BeBrow changed that: not blocking, lite mode, cookie notices or SmartScreen.

**Not measured:** Spotify with an account and a song playing.

### A page in front, new in 0.4
<a name="front"></a>
Version 0.4 asks the engine for less half a minute after a page has loaded: what was needed only for loading is given back, and the page goes on with what it uses. Measured on GitHub's Windows machines with 16 GB, one for each page, signed out, 80 seconds after opening the page and again a minute later. Task Manager's figure, all processes of the program:

| Page in front | BeBrow 0.4 | BeBrow 0.3 | Brave | Edge | Chrome |
|---|--:|--:|--:|--:|--:|
| Spotify | **270, then 245 MB** | 416, then 390 MB | 325, then 287 MB | 386, then 304 MB | 385, then 329 MB |
| YouTube | **225, then 199 MB** | 319, then 293 MB | 325, then 275 MB | 300, then 266 MB | 303, then 265 MB |
| Wikipedia, "Moon" | **192, then 160 MB** | 282, then 222 MB | 297, then 227 MB | 275, then 208 MB | 281, then 228 MB |
| The song made for the test | **208, then 191 MB** | 209, then 208 MB | 255, then 222 MB | 232, then 206 MB | 247, then 212 MB |

**What this is and what it is not.** Windows takes back the parts of a page's memory that nobody has touched, and other programs can have them. The figure stayed low in the second look, so the pages did not need them again. What the pages have *reserved* does not change: for Spotify 382 to 385 MB in both versions of BeBrow and 361 to 363 MB in Edge, 380 MB in Chrome, and 316 MB in Brave, which does not start the copy protection before somebody allows it. Where memory is really short, that second figure counts too, and there Brave is still ahead with Spotify. With the other pages BeBrow reserves less than Brave: 299 MB beside 317 for YouTube, 219 beside 255 for Wikipedia.

The page that plays music also counted the longest gap between two pictures of an animation while the memory went back: 21 thousandths of a second, against 18 without. Seven switches of the engine were tried on top, and none of them helped enough to be worth its side effects.

### The sidebar, new in 1.1

One run on 29 December 2026, with one small made-up page in the tab in front. BeBrow with all its processes took 134 MB with the sidebar closed, 159 MB with a second small page open in its panel, and 134 MB again once that page slept. A real site takes there what it takes in a tab.

## Where BeBrow loses

- **What a heavy page reserves**, such as Spotify's: 385 MB, against 316 MB in Brave. What it takes in Task Manager is lower than in Brave since 0.4, see [above](#front).

- **A sleeping tab has to load again** when you come back to it. That takes as long as opening the page, and what you had typed into a search field is gone. (Tabs with unsent text do not sleep.) In Chrome, the tab is there at once.
- **Chrome can sleep tabs too.** In the comparisons above its Memory Saver was left as it is after installing. Set to "Maximum" and left alone for two hours, Chrome came down to 702 MB with thirty tabs, against 383 MB in BeBrow, see [above](#left).
- **The engine is the same family.** A single page costs about as much in BeBrow as in Chrome. What BeBrow saves comes from sleeping tabs and blocked ads.
- **The very first start after switching on** varies a lot in both programs: see the brackets.

## What these numbers are not

- The machines are virtual ones at GitHub (Windows Server 2025, 2 processor cores, no graphics card). An ordinary PC is faster, and Windows 11 may behave differently in details.
- Real sites change from hour to hour and show different ads and questions to different visitors. That is why there are three machines and brackets.
- Nobody was signed in anywhere, and no video was playing.

## Run it yourself

On a Windows computer that can be thrown away, because it changes the hosts file, as administrator:

```
python -m pip install psutil pillow
python windows\bench\bench.py start --bebrow path\to\Bebrow.exe --out results
python windows\bench\bench.py memory --bebrow path\to\Bebrow.exe --out results
python windows\bench\bench.py real --bebrow path\to\Bebrow.exe --out results
python windows\bench\bench.py music --bebrow path\to\Bebrow.exe --older path\to\an\older\Bebrow.exe --out results
```
