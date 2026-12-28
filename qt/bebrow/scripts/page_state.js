// Runs in every frame, in a world the page cannot see or change.
// Answers one question for the sleep manager: would sleeping lose anything?
(() => {
  if (window.__bebrow) return;
  const touched = new Map(); // field -> what it held before the person typed
  const NOT_WORK = new Set(["file", "search", "submit", "button", "reset", "hidden", "image", "password"]);
  const read = (el) =>
    el.isContentEditable ? el.textContent
    : el.type === "checkbox" || el.type === "radio" ? String(el.checked)
    : el.value ?? "";
  const field = (event) => {
    let el = event.composedPath()[0];
    if (el?.nodeType !== 1) return null;
    if (el.isContentEditable) { while (el.parentElement?.isContentEditable) el = el.parentElement; return el; }
    if (!("value" in el) || NOT_WORK.has(el.type)) return null;
    // A search box is not work in progress.
    if (el.name === "q" || el.getAttribute("role") === "searchbox" || el.closest('[role="search"]')) return null;
    return el;
  };
  const before = (event) => { const el = field(event); if (el && !touched.has(el)) touched.set(el, read(el)); };
  const typed = (event) => {
    if (!event.isTrusted) return;
    const el = field(event);
    if (el && !touched.has(el)) touched.set(el, el.type === "checkbox" || el.type === "radio" ? String(!el.checked) : "");
    if (el) el.__bebrowTyped = true;
  };
  addEventListener("focusin", before, true);
  addEventListener("beforeinput", before, true);
  addEventListener("input", typed, true);
  addEventListener("change", typed, true);
  addEventListener("submit", (e) => { for (const el of touched.keys()) if (e.target.contains(el)) touched.delete(el); }, true);
  addEventListener("reset", (e) => { for (const el of touched.keys()) if (e.target.contains(el)) touched.delete(el); }, true);

  // An upload cannot be seen from here, but the files going in can. Such a page is left alone.
  let files = false;
  addEventListener("change", (e) => { if (e.isTrusted && e.composedPath()[0]?.files?.length) files = true; }, true);
  addEventListener("drop", (e) => { if (e.isTrusted && e.dataTransfer?.files?.length) files = true; }, true);

  let calls = 0;
  addEventListener("__bebrow_call_open", () => calls++, true);
  addEventListener("__bebrow_call_closed", () => (calls = Math.max(0, calls - 1)), true);

  const sheets = new Map();
  // Answers are JSON text, because plain objects do not survive the trip to Python.
  window.__bebrow = {
    state() {
      let form = false;
      for (const [el, was] of touched) {
        if (!el.isConnected) { touched.delete(el); continue; }
        const now = read(el);
        if (el.__bebrowTyped && now !== was && now.trim() !== "") form = true;
      }
      return JSON.stringify({ form, files, call: calls > 0 });
    },
    // Style goes in as a constructed sheet: no element for the page to find, no CSP conflict.
    style(name, css) {
      let sheet = sheets.get(name);
      if (!sheet) {
        sheet = new CSSStyleSheet();
        sheets.set(name, sheet);
        document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
      }
      sheet.replaceSync(css);
    },
    names() {
      const classes = new Set(), ids = new Set();
      for (const el of document.querySelectorAll("[class],[id]")) {
        for (const c of el.classList) classes.add(c);
        if (el.id) ids.add(el.id);
      }
      return JSON.stringify({ classes: [...classes].slice(0, 5000), ids: [...ids].slice(0, 5000) });
    },
  };
})();
