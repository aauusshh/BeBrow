# Benchmark results

BeBrow against Chrome on the same machine, with the same pages, opened in the same order.

With 30 tabs, BeBrow used **545 MB** and Chrome **1,643 MB**, 67% less. With 10 tabs it was 530 against 897 MB, 41% less. Chrome starts faster: 0.21 against 0.42 seconds.

The saving comes from sleeping tabs and blocked ads, not from a leaner engine. With both switched off, BeBrow needs about as much as Chrome.

## Results

Machine: system Linux 6.18.44-fc-v5796, cpu Intel(R) Xeon(R) Processor, cores 4, ram_gb 16, python 3.13.18, graphics none (software drawing)
Versions: chrome Google Chrome for Testing 159.0.8154.112, bebrow BeBrow 0.1.0
Measured: 2026-12-27 15:31, 2026-12-27 15:40, 2026-12-27 15:45

### 10 tabs

| Browser | Memory | Private memory | Processes | Idle CPU |
|---|--:|--:|--:|--:|
| BeBrow | 530 MB | 370 MB | 9 | 0.3% |
| BeBrow, sleeping off | 700 MB | 533 MB | 14 | 0.8% |
| BeBrow, sleeping and blocking off | 784 MB | 614 MB | 18 | 2.2% |
| Chrome | 897 MB | 633 MB | 25 | 1.6% |
| Chrome with an add-on that keeps five tabs loaded | 870 MB | 610 MB | 24 | 0.8% |

### 30 tabs

| Browser | Memory | Private memory | Processes | Idle CPU |
|---|--:|--:|--:|--:|
| BeBrow | 545 MB | 380 MB | 9 | 0.5% |
| BeBrow, sleeping off | 1,403 MB | 1,231 MB | 34 | 1.5% |
| BeBrow, sleeping and blocking off | 1,585 MB | 1,407 MB | 38 | 5.9% |
| Chrome | 1,643 MB | 1,375 MB | 45 | 3.9% |
| Chrome with an add-on that keeps five tabs loaded | 1,589 MB | 1,321 MB | 44 | 2.4% |

### Start: everyday, with a used profile

| Browser | Median | Every run, in seconds |
|---|--:|---|
| BeBrow | 0.42 s | 0.43, 0.43, 0.42, 0.43, 0.41, 0.42, 0.41 |
| Chrome | 0.21 s | 0.25, 0.20, 0.21, 0.20, 0.23, 0.20, 0.21 |

### Start: the very first, with a new profile

| Browser | Median | Every run, in seconds |
|---|--:|---|
| BeBrow | 0.61 s | 0.60, 0.60, 0.60, 0.61, 0.64, 0.67, 0.63 |
| Chrome | 0.28 s | 0.29, 0.26, 0.27, 0.28, 0.28, 0.28, 0.28 |

### Version 0.2.0

The tables above are of version 0.1.0. On 28 December 2026, 0.2.0 was measured alone, without Chrome: 530 MB with 10 tabs and 542 MB with 30, as before. The machine was slower that day, so both versions were started again one after the other: an everyday start took 0.54 s with 0.2.0 and 0.59 s with 0.1.0, the very first one 0.91 s and 0.86 s.

## Where BeBrow loses

- **Start.** An everyday start takes 0.42 s, Chrome's 0.21 s. The very first start takes 0.61 s against 0.28 s, because BeBrow then prepares its filter lists. Python and Qt have to load first, and that is most of the difference.
- **The engine itself.** Without sleeping and blocking the lead is gone: 30 tabs take 1,585 MB in BeBrow and 1,643 MB in Chrome, and BeBrow uses more idle CPU, 5.9% against 3.9%.
- **Coming back.** A sleeping tab loads again when you open it. Chrome's tabs were still there at once. We did not time this.

## How it was measured

- **The pages are our own.** The machine could not reach real news sites or shops, so `testsite.py` plays thirty different sites: news, shops, dashboards, documentation, feeds and web apps. They carry real scripts and pictures, and ads that load from the addresses of real ad networks, all answered on this machine. Real pages are heavier, so expect other numbers there. We expect BeBrow to stay ahead with many tabs, but have not shown it.
- **Memory** is the proportional set size (PSS) of all processes of the browser: memory shared by several processes counts once. "Private memory" leaves shared memory out. Each figure is the middle one of three readings, 30 seconds after the last tab opened.
- **Idle CPU** is the processor time all processes used in the following 30 seconds. 100% is one core.
- **Start** runs from launch until the page reports that it has loaded. Seven runs each, taking turns, after one warm-up.
- **Every tab was opened from outside**, as when you click links in another program, so each one loaded and was in front for a moment.
- **Chrome** ran with its normal settings and a new profile. Its own Memory Saver waits much longer than this test lasts. To give Chrome the same rule as BeBrow, one row uses a small add-on that keeps the five latest tabs loaded and discards the rest (`chrome_limit_extension/`). Chrome then listed those tabs as discarded, but on this machine most of their processes stayed, and its memory hardly changed. We do not know whether Chrome would clean up later or on other systems.
- **No graphics processor.** Both browsers drew with the processor alone.
- One run per figure for memory and idle CPU, one browser after the other, with nothing else running. The figures move between runs. A complete run half an hour earlier, with the version after round 5, gave BeBrow 529 and 534 MB and Chrome 886 and 1,644 MB for 10 and 30 tabs. One run of BeBrow alone in between gave 561 and 573 MB, and we did not find out why it was higher.
- **Not measured:** Windows, macOS, real websites, battery life, page speed, video.

## Run it yourself

```
python bench/run_bench.py                         # built-in pages
python bench/run_bench.py --urls my-pages.txt     # your own list, one address per line
python bench/report.py bench/out/results.json     # the tables above
```

## What each round of fixes changed

| After | 10 tabs | 30 tabs | Idle CPU, 30 tabs | Everyday start |
|---|--:|--:|--:|--:|
| The first version | 591 MB | 611 MB | 0.6% | not measured |
| Round 1 | 536 MB | 548 MB | 0.6% | not measured |
| Round 2 | 530 MB | 545 MB | 0.7% | 0.47 s |
| Round 3 | 531 MB | 546 MB | 0.6% | 0.47 s |
| Round 4 | 533 MB | 539 MB | 0.5% | 0.44 s |
| Round 5 | 529 MB | 534 MB | 0.6% | 0.43 s |
| Round 6, final | 530 MB | 545 MB | 0.5% | 0.42 s |

The big step in round 1 is memory that BeBrow's own process now hands back when tabs sleep. The rounds after it were about safety and use, and the check here was that they cost nothing.
