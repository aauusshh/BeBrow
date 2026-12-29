# Filter lists and spelling

`easylist.txt.gz` and `easyprivacy.txt.gz` are EasyList and EasyPrivacy, version 202612210702 (21 December 2026), by the EasyList authors, https://easylist.to/.

Licence: GPL-3.0-or-later or CC BY-SA 3.0-or-later, at your choice. See https://easylist.to/pages/licence.html.

They were taken unmodified from the npm package `@eyeo/filterlists` 1.0.112, which eyeo publishes, because the build machine could not reach easylist.to. They are the starting point only: BeBrow replaces them with fresh copies from easylist.to, unless you switch that off.

`answers/` holds what says no to cookie notices, for those who switch that on. They come from DuckDuckGo's [autoconsent](https://github.com/duckduckgo/autoconsent) 19.6.0, MPL-2.0. `shared/tools/make_answers.py` makes them from its npm package.

`dictionaries/en-US.bdic` is the Hunspell dictionary en_US 2020.12.07 as Debian ships it, converted with Qt's `qwebengine_convert_dict`. It comes from SCOWL by Kevin Atkinson and others, whose notice is in `licenses/SCOWL.txt`.
