# Licences of the work Bebrow builds on

Bebrow's own code is under the MIT licence, see [LICENSE](LICENSE). The parts below keep their own licences. The full texts are in [licenses/](licenses).

| Part | What it does here | Licence | Where it comes from |
|---|---|---|---|
| Qt 6 | Window toolkit and networking | LGPL-3.0 (also offered under GPL and commercially) | https://www.qt.io/ |
| Qt WebEngine | Shows web pages | LGPL-3.0; contains Chromium, which is BSD-3-Clause with parts under other licences | https://doc.qt.io/qt-6/qtwebengine-licensing.html |
| PySide6 and Shiboken6 | Python access to Qt | LGPL-3.0 (also offered under GPL and commercially) | https://pyside.org/ |
| EasyList and EasyPrivacy | The filter lists in `bebrow/data` | GPL-3.0-or-later **or** CC BY-SA 3.0-or-later, your choice | https://easylist.to/ |
| EasyList Cookie List | Optional, downloaded only if you switch it on | Same as EasyList | https://easylist.to/ |
| adblock 0.6.0 | Python access to Brave's filter engine | MIT or Apache-2.0 | https://github.com/ArniDagur/python-adblock |
| adblock-rust | The filter engine itself, inside the package above | MPL-2.0 | https://github.com/brave/adblock-rust |
| autoconsent 19.6.0 | Answers cookie notices, when switched on, `bebrow/data/answers-*`. Unchanged, put into one file with its rules sorted by site | MPL-2.0, © DuckDuckGo | https://github.com/duckduckgo/autoconsent |
| SCOWL word lists, through the Hunspell dictionary en_US | American English spelling, `bebrow/data/dictionaries` | Free to use, copy, modify and sell with its notice, see [SCOWL.txt](licenses/SCOWL.txt) | http://wordlist.sourceforge.net/ |
| Fluent UI System Icons | All icons, `bebrow/ui/tokens.py` | MIT, © 2020 Microsoft Corporation | https://github.com/microsoft/fluentui-system-icons |
| Readability 0.6.0 | Reader view, `bebrow/scripts/Readability.js` | Apache-2.0, © 2010 Arc90 Inc | https://github.com/mozilla/readability |
| psutil | Memory and processor figures | BSD-3-Clause | https://github.com/giampaolo/psutil |

## Notes

**Qt and PySide6 (LGPL).** Bebrow uses them unchanged, as separate library files. In the packaged builds they stay separate files in the program folder, so you can replace them with your own build of the same version. You may modify Qt and PySide6 for your own use and reverse-engineer Bebrow to debug such changes.

**Filter lists.** They are data that Bebrow reads, not part of its code. The bundled copies are unmodified apart from compression. If you pass the lists on in changed form, one of their two licences applies to your version.

**Filter engine (MPL).** The package on PyPI is used unchanged. Its source is at the two addresses in the table. Which engine version it contains is written in its `Cargo.toml`.

**Benchmark.** Chrome is not part of this project. The benchmark starts a copy you already have.
