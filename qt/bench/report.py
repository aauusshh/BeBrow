"""Turns the JSON files of run_bench.py into a table. Usage: python bench/report.py result.json [more.json]"""

import json
import sys
from pathlib import Path

NAMES = {
    "bebrow": "Bebrow",
    "bebrow-no-sleep": "Bebrow, sleeping off",
    "bebrow-plain": "Bebrow, sleeping and blocking off",
    "bebrow-lite": "Bebrow, lite mode",
    "chrome": "Chrome",
    "chrome-limit": "Chrome with an add-on that keeps five tabs loaded",
}


def main() -> None:
    files = [json.loads(Path(p).read_text("utf-8")) for p in sys.argv[1:]]
    for key, title in (("machine", "Machine"), ("versions", "Versions")):
        print(f"{title}: " + ", ".join(f"{k} {v}" for k, v in files[0][key].items()))
    print("Measured: " + ", ".join(dict.fromkeys(f["when"] for f in files)) + "\n")
    rows = [r for f in files for r in f["tabs"]]
    for tabs in dict.fromkeys(r["tabs"] for r in rows):
        print(f"### {tabs} tabs\n\n| Browser | Memory | Private memory | Processes | Idle CPU |\n|---|--:|--:|--:|--:|")
        for r in sorted((r for r in rows if r["tabs"] == tabs), key=lambda r: list(NAMES).index(r["config"])):
            name, cpu = NAMES[r["config"]], r["idle_cpu_percent"]
            print(f"| {name} | {r['memory_mb']:,} MB | {r['private_mb']:,} MB | {r['processes']} | {cpu}% |")
            if r["loaded"] != tabs:
                print(f"\nOnly {r['loaded']} pages reported that they had loaded.")
        print()
    for key, title in (
        ("start", "everyday, with a used profile"),
        ("start_new_profile", "the very first, with a new profile"),
    ):
        starts = {c: s for f in files for c, s in f.get(key, {}).items()}
        if starts:
            print(f"### Start: {title}\n\n| Browser | Median | Every run, in seconds |\n|---|--:|---|")
            for c, s in starts.items():
                print(f"| {NAMES[c]} | {s['median_s']} s | {', '.join(f'{t:.2f}' for t in s['all_s'])} |")
            print()


if __name__ == "__main__":
    main()
