// One small program for the pages that BeBrow draws as pages. It asks the browser through POST /api and is told about
// changes through bebrowPush. Titles and addresses come from the web, so they only ever go in as text.
"use strict";
const main = document.querySelector("main");
const ask = async (what, more = {}) => (await fetch("/api", { method: "POST", body: JSON.stringify({ do: what, ...more }) })).json();

function el(tag, more = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(more)) {
    if (k.startsWith("on")) e.addEventListener(k.slice(2), v);
    else if (k in e && k !== "list") e[k] = v;
    else if (v !== null && v !== false) e.setAttribute(k, v);
  }
  e.append(...kids.filter((k) => k !== null && k !== undefined));
  return e;
}

function icon(name, size) {
  const [box, path] = ICONS[name];
  const s = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  s.setAttribute("viewBox", `0 0 ${box} ${box}`);
  s.setAttribute("width", size ?? box);
  s.setAttribute("height", size ?? box);
  s.setAttribute("aria-hidden", "true");
  const p = document.createElementNS("http://www.w3.org/2000/svg", "path");
  p.setAttribute("d", path);
  s.append(p);
  return s;
}
const iconButton = (name, label, act) => el("button", { className: "icon", type: "button", title: label, "aria-label": label, onclick: act }, icon(name, 16));
const button = (text, act, cls = "") => el("button", { type: "button", className: cls, onclick: act }, text);
const plural = (n, one, many) => `${n.toLocaleString()} ${n === 1 ? one : many}`;
let ids = 0;

// -- settings ---------------------------------------------------------------------------------------------------------

let data;
const set = (name, value) => { data.values[name] = value; ask("set", { name, value }); };

const has = (name) => name in data.values; // the versions for other systems do not have every setting
const SECTIONS = [
  ["general", "General", general], ["tabs", "Tabs and memory", tabs], ["reading", "Reading and seeing", reading], ["privacy", "Privacy and protection", privacy], ["passwords", "Passwords and forms", passwords],
  ["extensions", "Extensions", extensions], ["connect", "Connected apps", connect], ["sites", "Sites", sites], ["computers", "Several computers", computers], ["keyboard", "Keyboard", keyboard], ["clear", "Clear browsing data", clear], ["about", "About", about],
];

function row(text, note, control, last) {
  const id = `c${++ids}`;
  if (control && "id" in control && !control.id) control.id = id;
  return el("div", { className: "row" + (last ? " last" : "") },
    el("div", { className: "text" }, el(control?.matches?.("select,input") ? "label" : "span", control?.matches?.("select,input") ? { htmlFor: control.id } : {}, text), note ? el("small", {}, note) : null), control);
}
function check(name, text, note = "", then) {
  const id = `c${++ids}`;
  const box = el("input", { type: "checkbox", id, checked: data.values[name], onchange: () => { set(name, box.checked); then?.(box.checked); } });
  return el("div", { className: "row check" }, box, el("label", { htmlFor: id }, el("span", {}, text), note ? el("small", {}, note) : null));
}
function choice(name, options, then) {
  const s = el("select", { onchange: () => { set(name, s.value); then?.(s.value); } }, ...options.map(([v, t]) => el("option", { value: v, selected: data.values[name] === v }, t)));
  return s;
}
function number(name, low, high, step = 1) {
  const n = el("input", { type: "number", min: low, max: high, step, value: data.values[name], onchange: () => { if (n.value !== "" && n.checkValidity()) set(name, +n.value); else n.value = data.values[name]; } });
  return n;
}
function liveTabs() {
  const own = data.values.live_tabs === "number";
  const mode = choice("live_tabs", [["auto", `Fits this computer: ${data.info.fits}`], ["number", "My own number"], ["all", "No limit"]], () => { n.hidden = mode.value !== "number"; });
  const n = number("live_tab_limit", 1, 500);
  n.setAttribute("aria-label", "My own number of tabs kept live");
  n.hidden = !own;
  return el("div", { className: "pair" }, mode, n);
}
const heading = (t) => el("h2", {}, t);

function general() {
  const own = el("input", { type: "text", value: data.values.custom_search_url, placeholder: "https://example.org/search?q=%s", oninput: () => set("custom_search_url", own.value.trim()) });
  own.style.width = "300px";
  const ownRow = row("Search address", "%s stands for what you type", own);
  ownRow.hidden = data.values.search_engine !== "custom";
  const folder = el("small", { className: "path" }, data.info.downloads);
  return [
    row("Appearance", "", choice("theme", [["system", "Same as Windows"], ["light", "Light"], ["dark", "Dark"]].map(([a, b]) => [a, a === "system" && data.info.platform !== "windows" ? "Same as this computer" : b]))),
    row("Tabs", "", choice("tab_layout", [["top", "Along the top"], ["side", "Down the side"]])),
    check("bookmarks_bar", "Show bookmarks in a bar under the address", "Ctrl+Shift+B shows and hides it."),
    has("sidebar") ? row("Sidebar", "Your sites and lists beside the page. The + in it adds a site.", el("div", { className: "pair" }, choice("sidebar", [["always", "Shown"], ["never", "Hidden"]]), choice("sidebar_side", [["right", "On the right"], ["left", "On the left"]]))) : null,
    row("When BeBrow starts", "", choice("startup", [["restore", "Bring back the tabs from last time"], ["new_tab", "Open a new tab"]])),
    row("Search with", "", choice("search_engine", data.engines, (v) => { ownRow.hidden = v !== "custom"; })),
    ownRow,
    has("search_words") ? el("div", { className: "row stack" }, el("div", { className: "text" }, el("label", { htmlFor: "words" }, "Short words for searches"), el("small", {}, "“yt music” in the address field searches YouTube for music. One to a line: the word, then the address of the search with %s for what you type.")),
      el("textarea", { id: "words", rows: 4, spellcheck: false, value: data.values.search_words, onchange: (e) => set("search_words", e.target.value) })) : null,
    has("search_suggestions") ? check("search_suggestions", "Suggest searches while you type", "Sends what you type in the address field to the search engine you chose, before you press Enter. Not in private windows. Startpage and an address of your own are not asked.") : null,
    data.info.canDefault ? row("Default browser", data.info.isDefault ? "Links from other programs open in BeBrow." : "Windows asks you to choose in its own settings.", data.info.isDefault ? null : button("Choose in Windows", () => ask("default"))) : null,
    row("Another browser", "Bookmarks and history of Chrome, Edge, Firefox and others", button("Bring over…", () => ask("importBookmarks"))),
    data.info.canPin ? row("Taskbar", "", button("Pin to taskbar", () => ask("pin"))) : null,
    heading("Downloads"),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Folder"), folder), button("Change…", async () => { const r = await ask("pickFolder"); if (r.folder) folder.textContent = r.folder; })),
    check("ask_download_location", "Ask where to save each file"),
    heading("Typing"),
    check("spellcheck", "Check spelling while you type", data.info.platform === "windows" ? "Uses the languages set up in Windows. Takes effect after a restart of BeBrow." : ""),
  ];
}

function tabs() {
  return [
    check("show_tab_cost", "Show what each tab costs", "The line under a tab grows with the memory its page uses. The figure beside the title is in megabytes."),
    heading("Sleep"),
    check("sleep_enabled", "Put unused tabs to sleep", "First a tab is paused, which stops its scripts and costs nothing to undo. Later its memory is freed, and it reloads when you come back."),
    row("Tabs kept live", `How many may stay in memory at once. You can open as many as you like: beyond this number, the ones used longest ago go to sleep. A higher number means less reloading and more memory${data.info.liveCost ? `, about ${data.info.liveCost} for each live tab at the moment` : ""}.`, liveTabs()),
    row("Pause after", "Minutes without use. This time and the next one count beside the number above, also when there is no limit.", number("freeze_minutes", 0.1, 1440, "any")),
    row("Free memory after", "Minutes without use", number("discard_minutes", 0.1, 1440, "any")),
    row("Memory budget for all tabs", "In megabytes. 0 means none.", number("memory_budget_mb", 0, 262144)),
    check("quiet_busy_tabs", "Pause background tabs that keep the processor busy", "A hidden tab that uses more than 15% of a core for 20 seconds is paused."),
    row("Battery mode", "Pauses tabs after 30 seconds, frees them after 5 minutes, keeps at most 3 live.", choice("battery_mode", [["auto", "On when running on battery"], ["on", "Always on"], ["off", "Off"]])),
    el("p", { className: "soft" }, "Never put to sleep: the tab you are looking at, pinned tabs, and tabs that play sound, are in a call, download something, hold text you have not sent or files you gave them, or may notify you."),
  ];
}

function reading() {
  const voices = el("select", { "aria-label": "Voice", onchange: () => set("reading_voice", voices.value) });
  const say = () => {
    const all = window.speechSynthesis?.getVoices() ?? [];
    voices.replaceChildren(el("option", { value: "" }, "The one that fits the page's language"), ...all.map((v) => el("option", { value: v.name, selected: v.name === data.values.reading_voice }, `${v.name} (${v.lang})`)));
  };
  say();
  if (window.speechSynthesis) speechSynthesis.onvoiceschanged = say;
  const sizes = (name, all) => { const s = el("select", { onchange: () => set(name, +s.value) }, ...[...new Set([...all, data.values[name]])].sort((a, b) => a - b).map((n) => el("option", { value: n, selected: n === data.values[name] }, name === "minimum_text" ? (n ? `${n} pixels` : "As the site has it") : `${n}%`))); return s; };
  return [
    heading("Size"),
    row("Pages", "How large pages open. Ctrl and + changes it for one site.", sizes("page_zoom", [75, 90, 100, 110, 125, 150, 175, 200, 250, 300])),
    has("interface_size") ? row("BeBrow itself", "Tabs, buttons and menus. The text size set in Windows counts as well.", sizes("interface_size", [90, 100, 110, 125, 150, 175, 200, 250])) : null,
    row("Smallest text on pages", "Takes effect after a restart of BeBrow.", sizes("minimum_text", [0, 10, 12, 14, 16, 18, 20, 24])),
    heading("Text on pages"),
    row("Font", "", choice("page_font", [["", "As the site has it"], ...["Segoe UI", "Verdana", "Arial", "Georgia", "Times New Roman", "Comic Sans MS", "Consolas"].map((x) => [x, x])])),
    check("text_spacing", "More space between letters, words and lines", "In the measure the accessibility guidelines ask every site to bear."),
    check("underline_links", "Underline links"),
    heading("Seeing"),
    check("dark_pages", "Dark pages everywhere", "Also for sites that have no dark look of their own. The menu of the lock switches it off for a site where it goes wrong."),
    check("focus_highlight", "Show clearly where the keyboard is on a page"),
    check("less_motion", "Less movement", "Asks sites to do without animation, stops moving pictures after one round, and BeBrow itself stays still too. Windows' own switch for this counts as well."),
    has("message_time") ? row("Messages at the bottom", "", choice("message_time", [["normal", "Go away by themselves"], ["long", "Stay three times as long"], ["stay", "Stay until you close them"]])) : null,
    heading("Listening"),
    check("captions", "Show subtitles whenever a video has them", "BeBrow cannot make subtitles for a video that comes without."),
    row("Voice for reading aloud", "Ctrl+Shift+U reads the page or the marked text. The voices are those of this computer; more can be added in its settings for speech.", voices),
    row("Speed", "", choice2("reading_speed", [[0.5, "Half"], [0.75, "Slow"], [1, "Normal"], [1.25, "A little faster"], [1.5, "Fast"], [2, "Twice"], [3, "Three times"]])),
    heading("With the keyboard"),
    el("p", { className: "soft" }, "F1 finds any command and its shortcut. F6 goes from one part of the window to the next. F7 puts a text cursor on the page. Ctrl+Shift+L puts letters on everything that can be clicked. Ctrl+Shift+H lists the headings."),
  ];
}
function choice2(name, options) {
  const s = el("select", { onchange: () => set(name, +s.value) }, ...options.map(([v, t]) => el("option", { value: v, selected: data.values[name] === v }, t)));
  return s;
}

function privacy() {
  const state = el("small", {}, data.info.listState);
  data.listLabel = state;
  return [
    heading("Ads and trackers"),
    check("blocking", "Block ads and trackers", `${data.info.rules.toLocaleString()} rules in use.`),
    row("Cookie notices", "Saying no presses the button that refuses, or switches off all that can be, and never a yes: a notice without a choice is left alone, closed or hidden. Hiding downloads one more list, answers nothing, and a few sites stop scrolling with it.", choice("cookie_notices", [["", "Leave them"], ["no", "Say no to them"], ["hide", "Hide them"]])),
    check("block_third_party_cookies", "Block cookies from other sites", "Stops most tracking from site to site. Some embedded log-ins need it off." + (data.info.platform === "windows" ? " Takes effect after a restart of BeBrow." : "")),
    check("auto_update_lists", "Keep the ad blocker's lists fresh", "Every four days, straight from the people who make them."),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "The ad blocker's lists"), state, el("small", {}, "This is about ads only. A new version of BeBrow itself is under ", el("a", { href: "#", onclick: open("bebrow://settings/about") }, "About"), ".")), button("Refresh lists", () => ask("updateLists"))),
    data.info.smartscreen ? heading("Dangerous sites and files") : null,
    data.info.smartscreen ? check("smartscreen", "Warn with Microsoft Defender SmartScreen", "Checks pages and downloads against Microsoft's lists of known scams and malware. To do that, addresses of pages you open and details of files you download are sent to Microsoft. With this off, BeBrow gives no such warnings. Applies to pages you open from now on.") : null,
    has("own_rules") ? el("div", { className: "row stack" }, el("div", { className: "text" }, el("label", { htmlFor: "own" }, "Rules of your own"), el("small", {}, "One to a line, in the form EasyList uses. “Hide something on this page” in the menu adds one for you.")),
      el("textarea", { id: "own", rows: 4, spellcheck: false, value: data.values.own_rules, placeholder: "example.org##.banner", onchange: (e) => set("own_rules", e.target.value) })) : null,
    heading("Pages"),
    has("https_only") ? check("https_only", "Open sites only with encryption", "Where a site has none, BeBrow asks first. Computers in your own network are left out.") : null,
    check("javascript", "Allow JavaScript", "Turning this off breaks many sites. You can allow it for single sites from the lock beside the address."),
    check("sound_needs_click", "No sound before you click or type on a page", data.info.platform === "windows" ? "Takes effect after a restart of BeBrow." : "Applies to pages you open from now on."),
    check("lite_mode", "Lite mode", "No autoplay, no web fonts, and large pictures load only when you click them."),
    row("Large pictures are over", "In kilobytes", number("lite_image_kb", 10, 10000)),
    row("Hardware acceleration", "Takes effect after a restart of BeBrow.", choice("hardware_acceleration", [["auto", "Automatic"], ["on", "On"], ["off", "Off"]])),
  ];
}

function passwords() {
  if (!data.info.passwords) return [el("p", {}, "This version of BeBrow does not save passwords. The engine it uses here has no store for them, and BeBrow does not build one of its own. A password manager's own app works beside it.")];
  return [
    check("save_passwords", "Offer to save passwords", "The WebView2 Runtime keeps them on this computer, encrypted for your Windows account. Anyone who can use your Windows account can use them. Never in private windows."),
    check("save_addresses", "Offer to save addresses and other form entries", "Kept on this computer in the same way."),
    el("p", { className: "soft" }, "The runtime has no list of saved passwords that BeBrow could show. You can delete them all under Clear browsing data."),
    el("div", { className: "buttons" }, button("Delete saved passwords…", () => show("clear"))),
  ];
}

function extensions() {
  if (!data.info.extensions) return [el("p", {}, "Extensions do not work in this version of BeBrow yet.")];
  const list = el("div"), known = el("div");
  const act = (what, more = {}) => ask("extension", { act: what, ...more });
  const fill = async () => {
    const r = await ask("extensions");
    if (r.waiting) { setTimeout(fill, 300); return; }
    list.replaceChildren(...(r.items.length ? r.items.map((x) => {
      const id = `c${++ids}`;
      const box = el("input", { type: "checkbox", id, checked: x.on, onchange: () => act("switch", { id: x.id, name: x.name, on: box.checked }) });
      const pin = el("input", { type: "checkbox", checked: x.pinned, onchange: () => act("pin", { id: x.id, on: pin.checked }) });
      return el("div", { className: "row check" }, box, el("div", { className: "text" },
        el("label", { htmlFor: id }, x.version ? `${x.name} ${x.version}` : x.name), x.about ? el("small", {}, x.about) : null, el("small", {}, `From ${x.from}.${x.update ? ` Version ${x.update} is there.` : ""}`),
        x.rights.length ? el("details", {}, el("summary", {}, "What it may do"), el("ul", {}, ...x.rights.map((t) => el("li", {}, t)))) : null,
        x.popup && x.on ? el("label", { className: "small" }, pin, "Show its button beside the address") : null),
        el("div", { className: "buttons side" }, x.update ? button("Update", () => act("known", { key: x.key }), "main") : null, x.popup && x.on ? button("Open", () => act("open", { id: x.id })) : null,
          x.options ? button("Options", () => act("options", { id: x.id })) : null, button("Remove", () => act("remove", { id: x.id }))));
    }) : [el("p", { className: "empty" }, "No extensions yet.")]));
    known.replaceChildren(...r.known.map((k) => row(k.name, k.about, k.busy ? el("span", { className: "soft" }, "Fetching…") : button("Add", () => act("known", { key: k.key })))));
    known.previousSibling.hidden = !r.known.length;
    look.hidden = !r.checked;
  };
  const look = button("Look for updates", () => act("check"));
  look.hidden = true;
  pushed.extensions = fill;
  fill();
  return [
    list,
    el("div", { className: "buttons" }, button("Add from a file…", () => act("file")), button("Add from a folder…", () => act("folder")), look),
    heading("Straight from their makers"), known,
    el("p", { className: "soft" }, "An extension can see what its rights allow, often every page you visit, so add only ones you trust. BeBrow asks before each and shows what it will be able to do. Switching one off also clears what it saved. The engine has no side panels and does not tell extensions about tab groups or windows, so those that live from that do not work. The Chrome Web Store cannot install into BeBrow, because Microsoft left that out of the engine."),
  ];
}

function connect() {
  if (data.info.platform !== "windows") return [el("p", {}, "AI apps can use BeBrow in the Windows version only.")];
  const apps = el("div"), ways = el("div", { className: "part" });
  const copy = (text, what) => { const b = button(text, async () => { await ask("copyForApp", { what }); b.textContent = "Copied"; setTimeout(() => { b.textContent = text; }, 1500); }); return b; };
  const add = (text, app) => button(text, () => ask("addToApp", { app }));
  const fill = async () => {
    const s = await ask("connect");
    ways.hidden = !data.values.connect_on;
    apps.replaceChildren(...(s.apps.length ? [...s.apps.flatMap(allowed), 
      row("Files that apps may upload", s.folder ? `${s.gone ? "This folder is gone: " : ""}${s.folder}` : "No folder yet. An app can give a site only files that lie directly in the folder you choose here, by their names.",
        el("div", { className: "pair" }, button(s.folder ? "Change…" : "Choose a folder…", () => ask("appFolder", {})), s.folder ? button("Remove", () => ask("appFolder", { none: true })) : "")),
      el("p", { className: "soft" }, "Whatever you choose, BeBrow asks before an app deletes something, agrees to something for you, installs, books or calls, and on government sites, addresses in your home network and pages that give orders to AI programs. Paying, passwords, codes, new accounts and banks stay closed to it. With the first three choices it also asks before the app sends, posts, uploads or downloads anything.")]
      : [el("p", { className: "soft" }, "None yet. BeBrow asks you the first time an app wants in.")]));
  };
  const allowed = (a) => {
    const may = el("select", { "aria-label": `What ${a.name} may do`, onchange: () => ask("trustApp", { key: a.key, trust: may.value }) },
      ...[["ask", "Ask for each site"], ["read", "Read any site, ask before clicking and typing"], ["use", "Read, click and type on ordinary sites without asking"], ["all", "Do everything without asking"]].map(([v, t]) => el("option", { value: v, selected: a.trust === v }, t)));
    return [
      row(a.name, [a.maker ? `Signed by ${a.maker}` : "Not signed", a.here ? "connected now" : ""].filter(Boolean).join(", "), button("Remove", () => ask("forgetApp", { key: a.key }))),
      el("div", { className: "row under" }, el("div", { className: "text" }, may, a.trust === "all" ? el("small", {}, "It types, sends, posts, fills in forms, uploads and downloads on ordinary sites without a question. You do not see the words before they leave, and a web page can try to talk an AI into sending something. Stop is above the page.") : "")),
      ...a.sites.map((site) => el("div", { className: "row under" }, el("div", { className: "text" }, el("span", {}, site), el("small", {}, "Always allowed: reading, clicking and typing")), button("Remove", () => ask("forgetAppSite", { key: a.key, site })))),
    ];
  };
  pushed.connect = fill;
  ways.append(
    heading("Add BeBrow to an app"),
    row("Claude", "The desktop app, on every plan. It opens and asks whether to install the extension BeBrow.", el("div", { className: "pair" }, add("Add to Claude", "claude"), button("Show the file", () => ask("addToApp", { app: "claude", folder: true })))),
    row("ChatGPT", "The desktop app, not the website. There, open Settings, MCP servers, Add server, and choose STDIO. Name it BeBrow, paste the command, and put --mcp in the field for arguments. Then restart it.", copy("Copy the command", "command")),
    row("Cursor", "It opens and asks whether to install BeBrow.", add("Add to Cursor", "cursor")),
    row("Visual Studio Code", "For the agent in its chat. It opens and asks whether to install BeBrow.", add("Add to VS Code", "vscode")),
    row("Antigravity and others", "Any app that can start an MCP server on this computer. Paste this into its list of servers.", copy("Copy the entry", "entry")),
    heading("Allowed apps"), apps);
  fill();
  return [
    check("connect_on", "Let AI apps on this computer use BeBrow", "An app you allow gets a window of its own, where it opens pages, reads them, clicks and types with your sign-ins. It does not see your other tabs. A line above the page says what it does and has a Stop button.", () => setTimeout(fill, 50)),
    el("p", { className: "soft" }, "At first BeBrow asks you before an app uses a site, and before it sends, posts, deletes or agrees to anything. Below you choose for each app how much it asks. Paying, passwords and new accounts stay yours. It cannot make an app safe altogether: what the app reads here goes to the company behind it, and a page can try to talk an AI into things you did not ask for. Watch it on sites that matter."),
    ways,
  ];
}

const RIGHTS = { microphone: "microphone", camera: "camera", location: "location", notifications: "notifications", sensors: "motion sensors", clipboard: "clipboard", downloads: "several downloads in a row", files: "changing files", fonts: "list of fonts", midi: "music devices", windows: "placing windows", storage: "more storage", network: "devices in your network", programs: "programs on this computer" };

function sites() {
  const kept = Object.entries(data.permissions ?? {}).flatMap(([origin, all]) => Object.entries(all).map(([right, yes]) => [origin, right, yes]));
  const words = { dark: "dark page", javascript: "JavaScript", blocking: "blocking", lite: "lite mode", never_sleep: "stays awake", zoom: "zoom" };
  const all = Object.entries(data.sites).sort(([a], [b]) => a.localeCompare(b));
  if (!all.length && !kept.length) return [el("p", { className: "empty" }, "No choices for single sites yet. The lock beside the address has them for the site you are on.")];
  return [
    el("p", { className: "soft" }, "What you chose for single sites. Removing an entry brings back the ordinary settings there."),
    ...all.map(([host, c]) => {
      const r = el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, host),
        el("small", {}, Object.entries(c).map(([k, v]) => k === "zoom" ? `zoom ${Math.round(v * 100)}%` : k === "never_sleep" && v ? words[k] : `${words[k]} ${v ? "on" : "off"}`).join(", "))),
        button("Remove", () => { ask("forgetSite", { host }); delete data.sites[host]; r.remove(); }));
      return r;
    }),
    kept.length ? heading("What sites may do") : null,
    ...kept.map(([origin, right, yes]) => {
      const r = row(origin, `${yes ? "Always" : "Never"}: ${RIGHTS[right] ?? right}`, button("Ask again", () => { ask("forgetRight", { origin, right }); delete data.permissions[origin][right]; r.remove(); }));
      return r;
    }),
  ];
}

function keyboard() {
  const box = el("div"), said = el("p", { className: "note", hidden: true, role: "status" });
  let waits = null;
  const act = async (what, id) => fill(await ask("keys", { act: what, id }));
  const say = (t) => { said.hidden = !t; said.textContent = t ?? ""; };
  const stop = () => { if (waits) { waits = null; act("stop"); } };
  const fill = (r) => {
    const at = document.activeElement?.dataset?.id;
    box.replaceChildren(...r.all.map((c) => {
      const keys = button(waits === c.id ? "Press the keys…" : c.keys || "None", () => { if (waits === c.id) stop(); else { say(); waits = c.id; act("listen", c.id); } }, waits === c.id ? "main" : "");
      keys.dataset.id = c.id;
      keys.setAttribute("aria-label", waits === c.id ? "Press the keys" : `${c.name}: ${c.keys || "no keys"}. Change`);
      return el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, c.name)),
        c.changed ? button("Usual", () => { say(); act("usual", c.id); }) : c.keys ? iconButton("close", `No keys for ${c.name}`, () => { say(); act("none", c.id); }) : null, keys);
    }));
    if (at) box.querySelector(`[data-id="${at}"]`)?.focus();
  };
  box.addEventListener("keydown", (e) => {
    if (!waits) return;
    if (e.key === "Escape" || e.key === "Tab") { stop(); return; }
    if (["Control", "Alt", "Shift", "Meta"].includes(e.key)) return;
    e.preventDefault();
    if (!e.ctrlKey && !e.altKey && !/^F\d+$/.test(e.key)) say("Take Ctrl or Alt with it, or one of the keys F1 to F12.");
  });
  addEventListener("blur", stop);
  addEventListener("pagehide", () => { if (waits) ask("keys", { act: "stop" }); });
  pushed.keys = async (why) => { waits = null; say(why); fill(await ask("keys")); };
  ask("keys").then(fill);
  return [
    el("p", {}, "Press the button beside a command, then the keys you want for it. Esc leaves it as it was."),
    said, box,
    el("div", { className: "buttons" }, button("All as they were", () => { say(); act("allUsual"); })),
    el("p", { className: "soft" }, "Ctrl and a number from 1 to 9 goes to a tab. Keys that text needs, such as Ctrl+C, stay as they are."),
  ];
}

function computers() {
  const box = el("div");
  const act = (what, more = {}) => ask("share", { act: what, ...more });
  const fill = (r) => {
    const name = el("input", { type: "text", maxLength: 40, value: data.values.share_name, placeholder: r.name, onchange: () => set("share_name", name.value.trim()) });
    box.replaceChildren(...[
      el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Folder"), el("small", { className: "path" }, r.folder || "None chosen, so nothing is shared.")),
        button(r.folder ? "Change…" : "Choose…", () => act("pick"), r.folder ? "" : "main"), r.folder ? button("Stop", async () => fill(await act("stop"))) : null),
      ...(r.folder ? [
        row("Name of this computer", "", name),
        check("share_tabs", "Show the tabs open here to your other computers", "Never those of private windows."),
        el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "State"), el("small", {}, r.status)), button("Look now", () => act("look"))),
        heading("Your other computers"),
        ...(r.others.length ? r.others.map((o) => row(o.name || "A computer", `${plural(o.bookmarks, "bookmark", "bookmarks")}, ${plural(o.tabs, "open tab", "open tabs")}, last change ${new Date(o.when * 1000).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" })}`, button("Remove", () => act("forget", { id: o.id })))) :
          [el("p", { className: "empty" }, "None yet. Choose the same folder in BeBrow on another computer.")]),
        el("p", { className: "soft" }, "Remove takes a computer you no longer use out of the list. Its bookmarks stay."),
      ] : []),
    ].filter(Boolean));
  };
  pushed.share = async () => { const r = await ask("share"); if (!document.activeElement?.matches("input[type=text]")) fill(r); };
  pushed.share();
  return [
    el("p", {}, "The same bookmarks and pages kept for later on all your computers, their open tabs in the menu, and a way to send a page from one to the other. Without an account: you choose a folder that all of them see, such as one in OneDrive, Dropbox or Syncthing, a network drive, or a USB stick."),
    box,
    el("p", { className: "soft" }, "BeBrow writes one file for each computer into it. The files are not encrypted, so whoever can open the folder can read your bookmarks and, if you leave that on, your open tabs. History, passwords, cookies and settings are never in it."),
  ];
}

function clear() {
  const since = el("select", {}, ...[["0", "All time"], ["3600", "Last hour"], ["86400", "Last day"], ["604800", "Last week"]].map(([v, t]) => el("option", { value: v }, t)));
  const box = (key, text, note, on) => { const id = `c${++ids}`; return [key, el("input", { type: "checkbox", id, checked: on }), id, text, note]; };
  const boxes = [
    box("history", "History, list of downloads and earlier sessions", "", true), box("cookies", "Cookies and other site data", "Signs you out of most sites.", false), box("cache", "Cached files", "", true),
    data.info.passwords ? box("passwords", "Saved passwords and form entries", "", false) : null,
  ].filter(Boolean);
  const done = el("p", { className: "note", hidden: true }, "Browsing data cleared.");
  const go = button("Clear", async () => {
    go.disabled = true;
    done.hidden = true;
    await ask("clear", { since: +since.value, ...Object.fromEntries(boxes.map(([k, b]) => [k, b.checked])) });
  }, "main");
  data.cleared = (all) => {
    go.disabled = false;
    done.hidden = false;
    done.textContent = all === false ? "The history could not be cleared. The disk may be full." : "Browsing data cleared.";
  };
  return [
    row("Time range", "", since),
    ...boxes.map(([, b, id, text, note]) => el("div", { className: "row check" }, b, el("label", { htmlFor: id }, el("span", {}, text), note ? el("small", {}, note) : null))),
    el("p", { className: "soft" }, "Bookmarks, settings and downloaded files stay. This cannot be undone."),
    el("div", { className: "buttons" }, go), done,
  ];
}

function about() {
  const i = data.info;
  const state = el("small", {}, i.updateState);
  const act = el("span");
  data.update = (s) => {
    state.textContent = s.text;
    act.replaceChildren(s.ready ? button("Update and restart", () => ask("installUpdate"), "main") : button("Look for a new version", () => ask("checkUpdate")));
    act.firstChild.disabled = !!s.busy;
  };
  data.update({ text: i.updateState, ready: i.updateReady, busy: i.updateBusy });
  return [
    el("div", { className: "name" }, el("img", { src: "/logo.svg", alt: "" }), el("p", {}, "BeBrow")),
    el("p", { className: "soft" }, "Experimental software under the MIT licence. Please do not use it for banking or anything you cannot afford to have go wrong."),
    heading("Updates of BeBrow"),
    i.canUpdate ? el("div", { className: "row", id: "update" }, el("div", { className: "text" }, el("span", {}, "BeBrow itself"), state, el("small", {}, el("a", { href: i.news, onclick: open(i.news) }, "What is new"))), act)
      : row("BeBrow itself", `You have version ${i.version}. This copy does not look for newer ones. Download the newest from BeBrow's page and open it over this one. Your tabs, bookmarks and settings stay.`, button("Open BeBrow's page", () => ask("open", { url: i.page }))),
    i.canUpdate ? check("check_updates", "Look for a new version once a day", "Asks BeBrow's page on GitHub, and downloads the new version when there is one. Nothing is installed until you press “Update and restart”. GitHub sees your internet address and the version you have, and nothing else.") : null,
    row("Web engine", i.engine, i.engineWaiting ? button("Restart to update", () => ask("restart")) : null),
    ...i.lists.map(([t, v]) => row(`Ad blocker: ${t}`, v || "the version that came with BeBrow", null)),
    heading("Your data"),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Folder"), el("small", { className: "path" }, i.folder)), button("Open", () => ask("openFolder"))),
    el("p", { className: "soft" }, "BeBrow has no accounts and sends no usage data."),
    i.canRemove ? heading("Remove BeBrow") : null,
    i.canRemove ? row("Remove BeBrow completely", "Shows everything BeBrow has put on this computer, then deletes it after you confirm.", button("Open…", () => ask("remove")), true) : null,
  ].filter(Boolean);
}

async function settings(name) {
  data = await ask("settings");
  const at = SECTIONS.find(([k]) => k === name) ?? SECTIONS[0];
  document.title = "Settings";
  const find = searchBox("Search settings", (t) => findSetting(t.trim().toLowerCase(), at));
  const nav = el("nav", { "aria-label": "Settings" }, find, ...SECTIONS.filter(([k]) => k !== "reading" || has("page_zoom")).map(([k, t]) => el("a", { href: `/${k}`, "aria-current": k === at[0] ? "page" : null, onclick: (e) => { e.preventDefault(); history.pushState(null, "", `/${k}`); show(k); } }, t)));
  main.className = "settings";
  main.replaceChildren(nav, el("section", {}, el("h1", {}, at[1]), ...at[2]().filter(Boolean)));
}

/** Every setting whose words hold what was typed, from all sections, each in its place under the section's name. */
function findSetting(text, at) {
  const section = main.querySelector("section");
  if (!text) { section.replaceChildren(el("h1", {}, at[1]), ...at[2]().filter(Boolean)); return; }
  const out = [];
  for (const [k, title, make] of SECTIONS) {
    if (["clear", "extensions", "computers", "keyboard"].includes(k) || (k === "reading" && !has("page_zoom"))) { if (title.toLowerCase().includes(text)) out.push(row(title, "", button("Open", () => show(k)))); continue; }
    const rows = make().filter((e) => e?.classList?.contains("row") && !e.hidden && ` ${e.textContent.toLowerCase()} ${title.toLowerCase()}`.includes(" " + text));
    if (rows.length) out.push(heading(title), ...rows);
  }
  section.replaceChildren(el("h1", {}, "Found"), ...(out.length ? out : [el("p", { className: "empty" }, "No setting has these words.")]));
}

function show(name) {
  if (location.pathname.slice(1) !== name) history.pushState(null, "", `/${name}`);
  settings(name).then(() => scrollTo(0, 0));
}
addEventListener("popstate", () => start());

// -- lists --------------------------------------------------------------------------------------------------------------

const open = (url) => (e) => { e.preventDefault(); ask("open", { url, background: e.ctrlKey || e.button === 1 }); };
function link(x, ...before) {
  const a = el("a", { href: x.url, onclick: open(x.url), onauxclick: (e) => { if (e.button === 1) open(x.url)(e); } }, el("b", {}, x.title || x.shown), el("small", {}, x.shown));
  const mark = icon("globe", 16);
  mark.dataset.host = x.host ?? "";
  return el("div", { className: "item", role: "listitem" }, ...before, mark, a);
}
/** Puts the pictures of the sites into rows that are there already. */
async function pictures(list) {
  const marks = [...list.querySelectorAll("svg[data-host]")].filter((m) => m.dataset.host);
  const all = marks.length ? await ask("icons", { hosts: [...new Set(marks.map((m) => m.dataset.host))] }) : {};
  for (const m of marks) if (all?.[m.dataset.host]) m.replaceWith(el("img", { src: "data:image/png;base64," + all[m.dataset.host], width: 16, height: 16, alt: "" }));
}
function searchBox(label, then) {
  let t;
  const b = el("input", { type: "search", placeholder: label, "aria-label": label, oninput: () => { clearTimeout(t); t = setTimeout(() => then(b.value), 120); } });
  return b;
}

async function historyPage() {
  document.title = "History";
  main.className = "list";
  const list = el("div", { role: "list" });
  let limit = 200, text = "";
  const day = new Intl.DateTimeFormat(undefined, { weekday: "long", day: "numeric", month: "long" }), time = new Intl.DateTimeFormat(undefined, { hour: "2-digit", minute: "2-digit", hour12: false });
  const fill = async () => {
    const items = await ask("history", { search: text, limit });
    let last = "";
    const out = [];
    const today = day.format(new Date()), yesterday = day.format(new Date(Date.now() - 864e5));
    for (const x of items) {
      const d = day.format(new Date(x.when * 1000));
      if (d !== last) { out.push(el("h2", {}, d === today ? "Today" : d === yesterday ? "Yesterday" : d)); last = d; }
      const r = link(x, el("time", {}, time.format(new Date(x.when * 1000))));
      r.append(iconButton("close", "Remove from history", async () => { await ask("forget", { url: x.url }); r.remove(); }));
      out.push(r);
    }
    if (!items.length) out.push(el("p", { className: "empty" }, text ? "Nothing in your history matches." : "Pages you visit will be listed here."));
    if (items.length === limit) out.push(el("div", { className: "buttons" }, button("Show more", () => { limit += 400; fill(); })));
    list.replaceChildren(...out);
    pictures(list);
  };
  const box = searchBox("Search history", (t) => { text = t; limit = 200; fill(); });
  main.replaceChildren(el("div", { className: "top" }, el("h1", {}, "History"), box, button("Clear…", () => ask("open", { url: "bebrow://settings/clear" }))), list);
  await fill();
  box.focus();
}

async function bookmarksPage() {
  document.title = "Bookmarks";
  main.className = "list";
  const list = el("div", { role: "list" }), said = el("div");
  let text = "";
  const fill = async () => {
    const items = await ask("bookmarks", { search: text });
    let last = "";
    const out = [];
    for (const x of items) {
      if (x.folder !== last) { out.push(el("h2", {}, x.folder)); last = x.folder; }
      const r = link(x);
      r.append(iconButton("edit", "Edit bookmark", () => ask("editBookmark", { url: x.url })), iconButton("delete", "Remove bookmark", async () => { await ask("removeBookmark", { url: x.url }); r.remove(); }));
      out.push(r);
    }
    if (!items.length) out.push(el("p", { className: "empty" }, text ? "No bookmark matches." : "No bookmarks yet. The star beside the address keeps a page here."));
    list.replaceChildren(...out);
    pictures(list);
  };
  pushed.bookmarks = fill;
  const say = async (what) => { const r = await ask(what); if (r.said) said.replaceChildren(el("p", { className: "note" + (r.bad ? " bad" : "") }, r.said)); fill(); };
  const box = searchBox("Search bookmarks", (t) => { text = t; fill(); });
  main.replaceChildren(el("div", { className: "top" }, el("h1", {}, "Bookmarks"), box, button("Import…", () => say("importBookmarks")), button("Export…", () => say("exportBookmarks"))), said, list);
  await fill();
  box.focus();
}

async function downloadsPage() {
  document.title = "Downloads";
  main.className = "list";
  const list = el("div", { role: "list" });
  const fill = async () => {
    const items = await ask("downloads");
    const act = (id, a) => () => ask("download", { id, act: a });
    list.replaceChildren(...(items.length ? items.map((d) => el("div", { className: "file", role: "listitem" }, icon("document"),
      el("div", { className: "name" }, d.exists ? el("a", { href: "#", onclick: (e) => { e.preventDefault(); ask("download", { id: d.id, act: "open" }); } }, d.name) : d.name),
      el("small", { className: "state" + (d.state === "failed" ? " danger" : "") }, [d.progress, d.from].filter(Boolean).join(" · ")),
      d.active && d.size > 0 ? el("div", { className: "bar", role: "progressbar", "aria-valuenow": Math.round(d.received / d.size * 100) }, Object.assign(el("i"), { style: `width:${d.received / d.size * 100}%` })) : null,
      el("div", { className: "buttons" },
        d.active ? iconButton(d.state === "paused" ? "play" : "pause", d.state === "paused" ? "Resume" : "Pause", act(d.id, "pause")) : null,
        d.active ? iconButton("close", "Cancel", act(d.id, "cancel")) : null,
        d.exists ? iconButton("folder", "Show in folder", act(d.id, "folder")) : null,
        !d.active && !d.exists ? iconButton("reload", "Download again", act(d.id, "again")) : null,
        !d.active ? iconButton("close", "Remove from list", act(d.id, "remove")) : null))) : [el("p", { className: "empty" }, "Files you download will be listed here.")]));
  };
  pushed.downloads = fill;
  main.replaceChildren(el("div", { className: "top" }, el("h1", {}, "Downloads"), button("Open folder", () => ask("openFolder", { what: "downloads" })), button("Clear list", () => ask("clearDownloads"))), list);
  await fill();
}

// -- news from the browser --------------------------------------------------------------------------------------------------

const pushed = {
  lists: (s) => { if (data?.listLabel) data.listLabel.textContent = s; },
  cleared: (all) => data?.cleared?.(all),
  update: (s) => data?.update?.(s),
  settings: () => { if (main.className === "settings" && !main.contains(document.activeElement)) start(); },
};
let soon = 0;
window.bebrowPush = (kind, value) => {
  if (kind !== "downloads") return void pushed[kind]?.(value);
  if (!soon) soon = setTimeout(() => { soon = 0; pushed.downloads?.(); }, 250);
};

function start() {
  const page = location.host || location.pathname.split("/")[2];
  const rest = location.pathname.split("/").filter(Boolean).at(-1) ?? "";
  ({ settings: () => settings(rest), history: historyPage, bookmarks: bookmarksPage, downloads: downloadsPage }[page] ?? (() => settings("general")))();
}
start();
