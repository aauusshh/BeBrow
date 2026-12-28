// Runs in every document and frame before the page's own scripts. It answers Bebrow's questions: would closing or
// sleeping lose something, which names does the page use, and it puts style rules in.
// It leaves nothing on the page's window. Bebrow asks through an event whose name (KEY) is new at every start.
(() => {
  const doc = document, on = addEventListener.bind(window), parse = JSON.stringify, Sheet = CSSStyleSheet;
  const touched = new Map(); // field -> what it held before the person typed
  const typedIn = new WeakSet();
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
    if (el) typedIn.add(el);
  };
  const sent = (e) => { for (const el of touched.keys()) if (e.target.contains(el)) touched.delete(el); };
  let password = false;
  on("focusin", (e) => { if (e.composedPath()[0]?.type === "password") password = true; before(e); }, true);
  on("beforeinput", before, true);
  on("input", typed, true);
  on("change", typed, true);
  on("submit", sent, true);
  on("reset", sent, true);

  // An upload cannot be seen from here, but the files going in can. Such a page is left alone.
  let files = false;
  on("change", (e) => { if (e.isTrusted && e.composedPath()[0]?.files?.length) files = true; }, true);
  on("drop", (e) => { if (e.isTrusted && e.dataTransfer?.files?.length) files = true; }, true);

  // A click from outside the page into a field of a frame: the engine gives the frame the keyboard twice, and in between
  // the field loses it, so what the person types goes nowhere. The field gets it back.
  if (self !== top) {
    let clicked = -1e4, field = null;
    const has = doc.hasFocus.bind(doc), now = performance.now.bind(performance), later = setTimeout.bind(window);
    const back = () => {
      if (field?.isConnected && now() - clicked < 400 && (!doc.activeElement || doc.activeElement === doc.body)) field.focus({ preventScroll: true });
      field = null;
    };
    on("pointerdown", (e) => { if (e.isTrusted && !has()) { clicked = now(); field = null; later(back, 300); } }, true);
    on("focusin", (e) => { if (now() - clicked < 60) field = e.composedPath()[0]; }, true);
    on("focus", (e) => { if (e.target === window && field) back(); }, true);
  }

  // Counts open calls and changes nothing about them.
  let calls = 0;
  const Real = window.RTCPeerConnection;
  if (Real) window.RTCPeerConnection = new Proxy(Real, {
    construct(target, args, self) {
      const pc = Reflect.construct(target, args, self);
      let open = false;
      const count = (now) => { if (now !== open) { open = now; calls += now ? 1 : -1; } };
      pc.addEventListener("connectionstatechange", () => count(pc.connectionState === "connected"));
      const close = pc.close;
      pc.close = function () { const r = close.apply(this, arguments); count(false); return r; };
      return pc;
    },
  });

  // The request to sites not to sell or share data, for scripts that ask. The same goes out with every request.
  if (GPC && !("globalPrivacyControl" in navigator)) Object.defineProperty(Navigator.prototype, "globalPrivacyControl", { get: () => true, enumerable: true, configurable: true });

  const sheets = new Map();
  const style = (name, css) => {
    let sheet = sheets.get(name);
    if (!sheet) {
      sheet = new Sheet();
      sheets.set(name, sheet);
      doc.adoptedStyleSheets = [...doc.adoptedStyleSheets, sheet];
    }
    sheet.replaceSync(css);
  };

  // Lite mode: a large picture becomes a button that says what it would cost.
  const same = (img, url) => img.currentSrc === url || img.src === url;
  const find = (url) => [...doc.images].filter((i) => same(i, url));
  const again = (img) => { const s = img.srcset, u = img.src; img.srcset = ""; img.src = ""; if (s) img.srcset = s; img.src = u; };
  const tell = window.chrome?.webview?.postMessage?.bind(window.chrome.webview);

  const answers = {
    state() {
      let form = false;
      for (const [el, was] of touched) {
        if (!el.isConnected) { touched.delete(el); continue; }
        const now = read(el);
        if (typedIn.has(el) && now !== was && now.trim() !== "") form = true;
      }
      const all = { form, files, call: calls > 0, small: !!doc.pictureInPictureElement, password, x: scrollX, y: scrollY, others: 0 };
      // Frames of the same site can be asked from here, frames of other sites cannot.
      for (let i = 0; i < self.length; i++) {
        const d = { q: "state", a: [] };
        try { self[i].dispatchEvent(new self[i].CustomEvent("KEY", { detail: d })); } catch { all.others++; continue; }
        for (const k of ["form", "files", "call", "small", "password"]) all[k] ||= !!d.r?.[k];
        all.others += d.r?.others ?? 0;
      }
      return all;
    },
    style(name, css) { style(name, css); return true; },
    /** Puts the video that matters most into a small window over everything else, or back. Needs a click, so Bebrow calls it as one. */
    small() {
      if (doc.pictureInPictureElement) { doc.exitPictureInPicture(); return "back"; }
      const size = (v) => { const r = v.getBoundingClientRect(); return r.width * r.height * (v.paused ? 1 : 1000); };
      const all = [...doc.querySelectorAll("video")].filter((v) => v.readyState > 0 && v.videoWidth > 0).sort((a, b) => size(b) - size(a));
      if (!all.length) return doc.querySelector("iframe") ? "frame" : "none";
      if (all[0].disablePictureInPicture || !doc.pictureInPictureEnabled) return "no";
      return all[0].requestPictureInPicture().then(() => "out", () => "no");
    },
    names() {
      const classes = new Set(), ids = new Set();
      for (const el of doc.querySelectorAll("[class],[id]")) {
        for (const c of el.classList) classes.add(c);
        if (el.id) ids.add(el.id);
      }
      return { classes: [...classes].slice(0, 5000), ids: [...ids].slice(0, 5000) };
    },
    show(url) { find(url).forEach(again); },
    hold(url, label) {
      if (!sheets.has("lite")) style("lite", `.bebrow-picture{display:inline-flex!important;align-items:center;justify-content:center;box-sizing:border-box;
        min-width:120px;min-height:40px;max-width:100%;padding:6px 12px;border:1px solid #8a8f92;border-radius:4px;background:#8a8f9222;color:inherit;font:13px "Segoe UI",system-ui,sans-serif;cursor:pointer}
        .bebrow-picture:hover{background:#8a8f9244}`);
      for (const img of find(url)) {
        if (img.previousElementSibling?.classList.contains("bebrow-picture")) continue;
        const box = doc.createElement("button");
        box.type = "button";
        box.className = "bebrow-picture";
        const r = img.getBoundingClientRect();
        const w = +img.getAttribute("width") || r.width, h = +img.getAttribute("height") || r.height;
        if (w > 40) box.style.width = w + "px";
        if (h > 40) box.style.height = Math.min(h, 220) + "px";
        box.textContent = `Show picture (${label})`;
        box.title = img.alt || url;
        box.addEventListener("click", (e) => {
          if (!e.isTrusted) return;
          e.preventDefault(); e.stopPropagation();
          img.style.removeProperty("display"); box.remove();
          tell?.({ key: "KEY", show: url });
        }, true);
        img.style.setProperty("display", "none", "important");
        img.before(box);
      }
    },
  };
  on("KEY", (e) => {
    e.stopImmediatePropagation();
    const d = e.detail;
    if (d && Object.hasOwn(answers, d.q)) d.r = answers[d.q](...(d.a ?? []));
  }, true);
})();
