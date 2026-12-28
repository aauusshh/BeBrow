// One small program for the pages that Bebrow draws as pages. It asks the browser through POST /api and is told about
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

const SECTIONS = [
  ["general", "General", general], ["tabs", "Tabs and memory", tabs], ["privacy", "Privacy and protection", privacy], ["passwords", "Passwords and forms", passwords],
  ["extensions", "Extensions", extensions], ["connect", "Connected apps", connect], ["sites", "Sites", sites], ["clear", "Clear browsing data", clear], ["about", "About", about],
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
    row("When Bebrow starts", "", choice("startup", [["restore", "Bring back the tabs from last time"], ["new_tab", "Open a new tab"]])),
    row("Search with", "", choice("search_engine", data.engines, (v) => { ownRow.hidden = v !== "custom"; })),
    ownRow,
    data.info.canDefault ? row("Default browser", data.info.isDefault ? "Links from other programs open in Bebrow." : "Windows asks you to choose in its own settings.", data.info.isDefault ? null : button("Choose in Windows", () => ask("default"))) : null,
    row("Another browser", "Bookmarks and history of Chrome, Edge, Firefox and others", button("Bring over…", () => ask("importBookmarks"))),
    data.info.canPin ? row("Taskbar", "", button("Pin to taskbar", () => ask("pin"))) : null,
    heading("Downloads"),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Folder"), folder), button("Change…", async () => { const r = await ask("pickFolder"); if (r.folder) folder.textContent = r.folder; })),
    check("ask_download_location", "Ask where to save each file"),
    heading("Text"),
    check("spellcheck", "Check spelling while you type", data.info.platform === "windows" ? "Uses the languages set up in Windows. Takes effect after a restart of Bebrow." : ""),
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

function privacy() {
  const state = el("small", {}, data.info.listState);
  data.listLabel = state;
  return [
    heading("Ads and trackers"),
    check("blocking", "Block ads and trackers", `${data.info.rules.toLocaleString()} rules in use.`),
    check("block_cookie_notices", "Also hide cookie notices", "Downloads one more list. Hiding a notice does not answer it, and a few sites stop scrolling without it."),
    check("block_third_party_cookies", "Block cookies from other sites", "Stops most tracking from site to site. Some embedded log-ins need it off." + (data.info.platform === "windows" ? " Takes effect after a restart of Bebrow." : "")),
    check("auto_update_lists", "Update the lists by themselves", "Every four days, straight from the people who make them."),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Lists"), state), button("Update now", () => ask("updateLists"))),
    data.info.smartscreen ? heading("Dangerous sites and files") : null,
    data.info.smartscreen ? check("smartscreen", "Warn with Microsoft Defender SmartScreen", "Checks pages and downloads against Microsoft's lists of known scams and malware. To do that, addresses of pages you open and details of files you download are sent to Microsoft. With this off, Bebrow gives no such warnings. Applies to pages you open from now on.") : null,
    heading("Pages"),
    check("javascript", "Allow JavaScript", "Turning this off breaks many sites. You can allow it for single sites from the lock beside the address."),
    check("sound_needs_click", "No sound before you click or type on a page", data.info.platform === "windows" ? "Takes effect after a restart of Bebrow." : "Applies to pages you open from now on."),
    check("lite_mode", "Lite mode", "No autoplay, no web fonts, and large pictures load only when you click them."),
    row("Large pictures are over", "In kilobytes", number("lite_image_kb", 10, 10000)),
    row("Hardware acceleration", "Takes effect after a restart of Bebrow.", choice("hardware_acceleration", [["auto", "Automatic"], ["on", "On"], ["off", "Off"]])),
  ];
}

function passwords() {
  if (!data.info.passwords) return [el("p", {}, "This version of Bebrow does not save passwords. The engine it uses here has no store for them, and Bebrow does not build one of its own. A password manager's own app works beside it.")];
  return [
    check("save_passwords", "Offer to save passwords", "The WebView2 Runtime keeps them on this computer, encrypted for your Windows account. Anyone who can use your Windows account can use them. Never in private windows."),
    check("save_addresses", "Offer to save addresses and other form entries", "Kept on this computer in the same way."),
    el("p", { className: "soft" }, "The runtime has no list of saved passwords that Bebrow could show. You can delete them all under Clear browsing data."),
    el("div", { className: "buttons" }, button("Delete saved passwords…", () => show("clear"))),
  ];
}

function extensions() {
  const list = el("div");
  const note = el("div");
  const fill = async () => {
    const r = await ask("extensions");
    if (r.waiting) { setTimeout(fill, 300); return; }
    list.replaceChildren(...(r.items.length ? r.items.map((x) => {
      const id = `c${++ids}`;
      const box = el("input", { type: "checkbox", id, checked: x.on, onchange: async () => { await ask("extension", { id: x.id, name: x.name, on: box.checked }); } });
      return el("div", { className: "row check" }, box, el("label", { htmlFor: id }, el("span", {}, x.name), el("small", {}, x.id)),
        x.popup ? button("Open", () => ask("extensionPage", { id: x.id })) : null, x.options ? button("Options", () => ask("extensionPage", { id: x.id, options: true })) : null, button("Remove", async () => { await ask("extension", { id: x.id, remove: true }); setTimeout(fill, 300); }));
    }) : [el("p", { className: "empty" }, "No extensions.")]));
  };
  if (!data.info.extensions) return [el("p", {}, "Extensions work in the Windows version only. The engine used here does not load them.")];
  pushed.extensions = fill;
  fill();
  return [
    el("p", {}, "Bebrow runs extensions from a folder on this computer, the way developers load them. The Chrome and Edge stores cannot install into Bebrow."),
    el("p", { className: "soft" }, "Extensions that work inside pages or block requests work. There is no toolbar button for them: Open shows what is behind that button in a tab. Those that need tab groups or open their own window do not work. Switching one off also clears what it saved. An extension can read the pages you visit, so add only ones you trust."),
    note, list,
    el("div", { className: "buttons" }, button("Add from folder…", async () => {
      const r = await ask("addExtension");
      if (r.said) note.replaceChildren(el("p", { className: "note" + (r.bad ? " bad" : "") }, r.said));
      setTimeout(fill, 500);
    })),
  ];
}

function connect() {
  if (data.info.platform !== "windows") return [el("p", {}, "AI apps can use Bebrow in the Windows version only.")];
  const apps = el("div"), ways = el("div", { className: "part" });
  const copy = (text, what) => { const b = button(text, async () => { await ask("copyForApp", { what }); b.textContent = "Copied"; setTimeout(() => { b.textContent = text; }, 1500); }); return b; };
  const add = (text, app) => button(text, () => ask("addToApp", { app }));
  const fill = async () => {
    const s = await ask("connect");
    ways.hidden = !data.values.connect_on;
    apps.replaceChildren(...(s.apps.length ? s.apps.map((a) => row(a.name, [a.maker ? `Signed by ${a.maker}` : "Not signed", a.here ? "connected now" : ""].filter(Boolean).join(", "), button("Remove", () => ask("forgetApp", { key: a.key }))))
      : [el("p", { className: "soft" }, "None yet. Bebrow asks you the first time an app wants in.")]));
  };
  pushed.connect = fill;
  ways.append(
    heading("Add Bebrow to an app"),
    row("Claude", "The desktop app, on every plan. It opens and asks whether to install the extension Bebrow.", el("div", { className: "pair" }, add("Add to Claude", "claude"), button("Show the file", () => ask("addToApp", { app: "claude", folder: true })))),
    row("ChatGPT", "The desktop app, not the website. There, open Settings, MCP servers, Add server, and choose STDIO. Name it Bebrow, paste the command, and put --mcp in the field for arguments. Then restart it.", copy("Copy the command", "command")),
    row("Cursor", "It opens and asks whether to install Bebrow.", add("Add to Cursor", "cursor")),
    row("Visual Studio Code", "For the agent in its chat. It opens and asks whether to install Bebrow.", add("Add to VS Code", "vscode")),
    row("Antigravity and others", "Any app that can start an MCP server on this computer. Paste this into its list of servers.", copy("Copy the entry", "entry")),
    heading("Allowed apps"), apps);
  fill();
  return [
    check("connect_on", "Let AI apps on this computer use Bebrow", "An app you allow gets a window of its own, where it opens pages, reads them, clicks and types with your sign-ins. It does not see your other tabs. A line above the page says what it does and has a Stop button.", () => setTimeout(fill, 50)),
    el("p", { className: "soft" }, "Bebrow asks you before an app sends, posts, deletes or agrees to anything, and leaves paying, passwords and new accounts to you. It cannot make an app safe altogether: what the app reads here goes to the company behind it, and a page can try to talk an AI into things you did not ask for. Watch it on sites that matter."),
    ways,
  ];
}

function sites() {
  const words = { javascript: "JavaScript", blocking: "blocking", lite: "lite mode", never_sleep: "stays awake", zoom: "zoom" };
  const all = Object.entries(data.sites).sort(([a], [b]) => a.localeCompare(b));
  if (!all.length) return [el("p", { className: "empty" }, "No choices for single sites yet. The lock beside the address has them for the site you are on.")];
  return [
    el("p", { className: "soft" }, "What you chose for single sites. Removing an entry brings back the ordinary settings there."),
    ...all.map(([host, c]) => {
      const r = el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, host),
        el("small", {}, Object.entries(c).map(([k, v]) => k === "zoom" ? `zoom ${Math.round(v * 100)}%` : k === "never_sleep" && v ? words[k] : `${words[k]} ${v ? "on" : "off"}`).join(", "))),
        button("Remove", () => { ask("forgetSite", { host }); delete data.sites[host]; r.remove(); }));
      return r;
    }),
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
  data.update = (s) => { state.textContent = s.text; act.replaceChildren(...(s.ready ? [button("Update and restart", () => ask("installUpdate"), "main")] : [button("Check now", () => ask("checkUpdate"))])); };
  data.update({ text: i.updateState, ready: i.updateReady });
  return [
    el("div", { className: "name" }, el("img", { src: "/logo.svg", alt: "" }), el("p", {}, `Bebrow ${i.version}`)),
    el("p", { className: "soft" }, "Experimental software under the MIT licence. Please do not use it for banking or anything you cannot afford to have go wrong."),
    heading("Versions"),
    row("Engine", i.engine, i.engineWaiting ? button("Restart to update", () => ask("restart")) : null),
    i.canUpdate ? el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Bebrow updates"), state), act) : null,
    i.canUpdate ? check("check_updates", "Look for updates once a day", "Asks one server for the newest version number and sends nothing about you.") : null,
    ...i.lists.map(([t, v]) => row(t, v || "the version that came with Bebrow", null)),
    heading("Your data"),
    el("div", { className: "row" }, el("div", { className: "text" }, el("span", {}, "Folder"), el("small", { className: "path" }, i.folder)), button("Open", () => ask("openFolder"))),
    el("p", { className: "soft" }, "Bebrow has no accounts and sends no usage data."),
    i.canRemove ? heading("Remove Bebrow") : null,
    i.canRemove ? row("Remove Bebrow completely", "Shows everything Bebrow has put on this computer, then deletes it after you confirm.", button("Open…", () => ask("remove")), true) : null,
  ].filter(Boolean);
}

async function settings(name) {
  data = await ask("settings");
  const at = SECTIONS.find(([k]) => k === name) ?? SECTIONS[0];
  document.title = "Settings";
  const nav = el("nav", { "aria-label": "Settings" }, ...SECTIONS.map(([k, t]) => el("a", { href: `/${k}`, "aria-current": k === at[0] ? "page" : null, onclick: (e) => { e.preventDefault(); history.pushState(null, "", `/${k}`); show(k); } }, t)));
  main.className = "settings";
  main.replaceChildren(nav, el("section", {}, el("h1", {}, at[1]), ...at[2]().filter(Boolean)));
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
