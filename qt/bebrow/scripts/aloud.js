// Reads the page aloud with a voice of this computer: from the selected text on, or from the start of the article. The part
// being read is marked. The answer comes at the end: "end", "stopped", or "voice" when this computer has none.
// BeBrow steers with the event KEY-aloud: pause, stop, next, back.
new Promise((done) => {
  const talk = speechSynthesis;
  const blocks = "p,li,h1,h2,h3,h4,h5,h6,blockquote,figcaption,dd,dt,td,th,caption,pre,summary";
  const chosen = getSelection();
  const begin = chosen.rangeCount && !chosen.isCollapsed ? chosen.getRangeAt(0).cloneRange() : null;
  const only = begin && begin.toString().trim().length > 200; // a long selection is what should be read, a short one is where to begin
  const home = document.querySelector("article,main,[role=main]") ?? document.body;
  const side = "nav,aside,footer,header nav,[role=navigation],[role=complementary],[aria-hidden=true],script,style,noscript";
  let parts = [...(begin ? document.body : home).querySelectorAll(blocks)].filter((e) => !e.querySelector(blocks) && !e.closest(side) && e.checkVisibility() && e.innerText.trim());
  if (!parts.length) parts = [home];
  if (begin) parts = parts.filter((e) => begin.intersectsNode(e) || (!only && begin.startContainer.compareDocumentPosition(e) & 4));
  if (!parts.length) return done("end");
  const lang = (document.documentElement.lang || navigator.language).toLowerCase();
  const voice = () => {
    const mine = talk.getVoices().filter((v) => v.localService); // others would send the text away
    return mine.find((v) => v.name === VOICE) ?? mine.find((v) => v.lang.toLowerCase() === lang) ?? mine.find((v) => v.lang.slice(0, 2).toLowerCase() === lang.slice(0, 2)) ?? mine.find((v) => v.default) ?? mine[0];
  };
  const sheet = new CSSStyleSheet();
  sheet.replaceSync("::highlight(bebrow-aloud){background:#ffd54a;color:#1b1b1b}::highlight(bebrow-word){background:#0c7672;color:#fff}");
  document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  const mark = (name, range) => { if (window.Highlight) range ? CSS.highlights.set(name, new Highlight(range)) : CSS.highlights.delete(name); };
  /** The place in the block that belongs to a letter of its text. */
  const texts = (el) => { const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT), all = []; for (let n; (n = w.nextNode());) if (n.parentElement.checkVisibility()) all.push(n); return all; };
  let at = 0, turn = 0, over = false;
  const end = (why) => {
    if (over) return;
    over = true; turn++;
    talk.cancel();
    mark("bebrow-aloud"); mark("bebrow-word");
    document.adoptedStyleSheets = document.adoptedStyleSheets.filter((s) => s !== sheet);
    removeEventListener("KEY-aloud", steer);
    done(why);
  };
  const say = () => {
    const mine = ++turn;
    talk.cancel();
    if (at >= parts.length) return end("end");
    const el = parts[at], nodes = texts(el);
    const text = nodes.map((n) => n.data).join("");
    if (!text.trim()) { at++; return say(); }
    const all = document.createRange(); all.selectNodeContents(el); mark("bebrow-aloud", all);
    const r = el.getBoundingClientRect();
    if (r.top < 60 || r.bottom > innerHeight - 60) el.scrollIntoView({ block: "center" });
    // Voices lose the thread in long texts, so a block goes sentence by sentence.
    const bits = [];
    for (const m of text.matchAll(/[^.!?。！？]+[.!?。！？]*\s*/g)) for (let i = 0; i < m[0].length; i += 240) bits.push([m.index + i, m[0].slice(i, i + 240)]);
    let i = 0;
    const next = () => {
      if (mine !== turn) return;
      if (i >= bits.length) { at++; return say(); }
      const [from, bit] = bits[i++];
      if (!bit.trim()) return next();
      const u = new SpeechSynthesisUtterance(bit);
      const v = voice();
      u.voice = v; u.lang = v.lang; u.rate = RATE;
      u.onboundary = (e) => {
        if (mine !== turn || e.name === "sentence") return;
        const start = from + e.charIndex, stop = start + (e.charLength || (/^\S+/.exec(bit.slice(e.charIndex))?.[0].length ?? 1));
        const w = document.createRange();
        let n = 0, set = 0;
        for (const t of nodes) {
          if (!set && start < n + t.data.length) { w.setStart(t, start - n); set = 1; }
          if (set && stop <= n + t.data.length) { w.setEnd(t, stop - n); set = 2; break; }
          n += t.data.length;
        }
        if (set === 2) mark("bebrow-word", w);
      };
      u.onend = next;
      u.onerror = (e) => { if (mine === turn && e.error !== "interrupted" && e.error !== "canceled") end("voice"); };
      talk.speak(u);
    };
    next();
  };
  const steer = (e) => {
    if (e.detail === "pause") talk.paused ? talk.resume() : talk.pause();
    else if (e.detail === "stop") end("stopped");
    else if (e.detail === "next") { at++; talk.resume(); say(); }
    else if (e.detail === "back") { at = Math.max(0, at - 1); talk.resume(); say(); }
  };
  addEventListener("KEY-aloud", steer);
  addEventListener("pagehide", () => end("stopped"), { once: true });
  let tries = 0;
  const wait = () => (voice() ? say() : ++tries > 20 ? end("voice") : setTimeout(wait, 100)); // the list of voices comes late
  wait();
})
