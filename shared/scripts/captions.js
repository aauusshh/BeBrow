// Switches captions on by themselves, for videos that bring some with them: in the language of the person if there is one.
(() => {
  const set = new WeakSet();
  const choose = (video) => {
    if (set.has(video)) return;
    const all = [...video.textTracks].filter((t) => t.kind === "captions" || t.kind === "subtitles");
    if (!all.length) return;
    set.add(video); // once: whoever switches them off again means it
    if (all.some((t) => t.mode === "showing")) return;
    const speaks = navigator.languages.map((l) => l.toLowerCase());
    const rank = (t) => { const l = t.language.toLowerCase(), i = speaks.findIndex((s) => s === l || s.split("-")[0] === l.split("-")[0]); return i < 0 ? 99 : i; };
    all.sort((a, b) => rank(a) - rank(b) || (a.kind === "captions" ? -1 : 0))[0].mode = "showing";
  };
  const see = (e) => { const v = e.target; if (!(v instanceof HTMLVideoElement)) return; choose(v); v.textTracks.addEventListener("addtrack", () => setTimeout(() => choose(v), 50)); };
  addEventListener("loadedmetadata", see, true);
})();
