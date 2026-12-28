// Letters on everything that can be pressed. Typing them presses it, so no mouse is needed. With Shift a link opens in a
// new tab. The answer is the address for a new tab, or an empty text.
new Promise((done) => {
  const seen = (el) => {
    const r = el.getBoundingClientRect();
    if (r.width < 4 || r.height < 4 || r.bottom < 0 || r.right < 0 || r.top > innerHeight || r.left > innerWidth) return null;
    if (el.checkVisibility && !el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return null;
    const x = Math.min(Math.max(r.left + r.width / 2, 1), innerWidth - 1), y = Math.min(Math.max(r.top + r.height / 2, 1), innerHeight - 1);
    const top = document.elementFromPoint(x, y), corner = document.elementFromPoint(Math.max(r.left + 3, 1), Math.max(r.top + 3, 1));
    return [top, corner].some((t) => t && (el === t || el.contains(t) || t.contains(el) || el.getRootNode() !== document)) ? r : null;
  };
  const what = "a[href],button,input:not([type=hidden]),select,textarea,summary,video,audio[controls],[contenteditable=''],[contenteditable=true],[role=button],[role=link],[role=tab],[role=menuitem],[role=option],[role=checkbox],[role=radio],[role=switch],[onclick],[tabindex]:not([tabindex='-1'])";
  const all = [];
  const look = (root) => {
    for (const el of root.querySelectorAll("*")) {
      if (el.shadowRoot) look(el.shadowRoot);
      if (all.length < 600 && el.matches(what) && !el.disabled) { const r = seen(el); if (r) all.push({ el, r }); }
    }
  };
  look(document);
  // A link around a button would get two marks in one place.
  const some = all.filter((a, i) => !all.some((b, j) => j !== i && a.el !== b.el && b.el.contains(a.el) && Math.abs(a.r.left - b.r.left) < 6 && Math.abs(a.r.top - b.r.top) < 6 && Math.abs(a.r.width - b.r.width) < 12));
  if (!some.length) return done("none");
  const letters = "fjdkslaghrueiwoncmv", deep = Math.max(1, Math.ceil(Math.log(some.length) / Math.log(letters.length)));
  const name = (i) => { let s = ""; for (let k = 0; k < deep; k++) { s = letters[i % letters.length] + s; i = Math.floor(i / letters.length); } return s; };
  const host = document.createElement("div");
  host.style.cssText = "all:initial;position:fixed;inset:0;z-index:2147483647;pointer-events:none";
  const root = host.attachShadow({ mode: "closed" });
  const sheet = new CSSStyleSheet();
  sheet.replaceSync("b{position:fixed;font:600 13px/18px 'Segoe UI',system-ui,sans-serif;padding:0 5px;border-radius:3px;background:#1b1b1b;color:#fff;border:1px solid #fff;text-transform:uppercase;letter-spacing:.04em;white-space:nowrap}b i{font-style:normal;opacity:.45}");
  root.adoptedStyleSheets = [sheet];
  some.forEach((h, i) => {
    h.name = name(i);
    h.mark = document.createElement("b");
    h.mark.textContent = h.name;
    h.mark.style.left = Math.max(0, Math.min(h.r.left, innerWidth - 40)) + "px";
    h.mark.style.top = Math.max(0, Math.min(h.r.top, innerHeight - 20)) + "px";
    root.append(h.mark);
  });
  document.documentElement.append(host);
  let typed = "";
  const end = (answer) => {
    host.remove();
    removeEventListener("keydown", key, true);
    for (const e of ["scroll", "resize", "pointerdown", "blur"]) removeEventListener(e, off, true);
    done(answer);
  };
  const off = (e) => { if (e.type !== "blur" || e.target === window) end(""); };
  const press = (h, apart) => {
    const link = h.el.closest("a[href]");
    if (apart && link && /^https?:/.test(link.href)) return end(link.href);
    end("");
    h.el.focus({ preventScroll: true });
    if (!h.el.matches("input:not([type=checkbox],[type=radio],[type=button],[type=submit],[type=reset],[type=image],[type=file]),textarea,select,[contenteditable=''],[contenteditable=true]")) h.el.click();
  };
  const key = (e) => {
    if (["Shift", "Control", "Alt", "Meta"].includes(e.key)) return;
    e.preventDefault(); e.stopImmediatePropagation();
    if (e.key === "Escape" || e.ctrlKey || e.altKey || e.metaKey) return end("");
    if (e.key === "Backspace") typed = typed.slice(0, -1);
    else if (e.key.length === 1 && letters.includes(e.key.toLowerCase())) typed += e.key.toLowerCase();
    else return end("");
    const left = some.filter((h) => h.name.startsWith(typed));
    if (!left.length) { typed = typed.slice(0, -1); return; }
    if (left.length === 1 && left[0].name === typed) return press(left[0], e.shiftKey);
    for (const h of some) {
      h.mark.hidden = !h.name.startsWith(typed);
      h.mark.style.display = h.mark.hidden ? "none" : "";
      const i = document.createElement("i"); i.textContent = typed;
      h.mark.replaceChildren(i, h.name.slice(typed.length));
    }
  };
  addEventListener("keydown", key, true);
  for (const e of ["scroll", "resize", "pointerdown", "blur"]) addEventListener(e, off, true);
})
