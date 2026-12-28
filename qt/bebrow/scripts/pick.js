// Lets the person point at something on the page that should be hidden from now on. The answer is a style selector for it, or
// an empty text. Arrow up takes what is around it, arrow down goes back in.
new Promise((done) => {
  const box = document.createElement("div");
  box.style.cssText = "all:initial;position:fixed;z-index:2147483647;pointer-events:none;border:2px solid #b3261e;background:#b3261e33;box-sizing:border-box";
  document.documentElement.append(box);
  let on = null;
  const inside = [];
  const show = (el) => { on = el; const r = el.getBoundingClientRect(); Object.assign(box.style, { left: r.left + "px", top: r.top + "px", width: r.width + "px", height: r.height + "px" }); };
  const esc = (s) => CSS.escape(s);
  const plain = (s) => s.length < 40 && !/\d{3,}|^[a-z]{0,3}\d|--?[A-Za-z0-9]{5,}$/.test(s); // names made by a machine change with the next visit
  const one = (el) => {
    if (el.id && plain(el.id) && document.querySelectorAll("#" + esc(el.id)).length === 1) return "#" + esc(el.id);
    const names = [...el.classList].filter(plain).slice(0, 3).map((c) => "." + esc(c)).join("");
    return el.localName + names;
  };
  const selector = (el) => {
    let s = one(el);
    for (let up = el; document.querySelectorAll(s).length > 1 && up.parentElement && up !== document.body;) {
      if (s.startsWith("#")) break;
      const like = [...up.parentElement.children].filter((c) => c.localName === up.localName);
      const step = like.length > 1 && up === el ? `${one(up)}:nth-of-type(${like.indexOf(up) + 1})` : one(up);
      s = up === el ? step : `${step}>${s}`;
      up = up.parentElement;
      if (document.querySelectorAll(s).length === 1) break;
      if (up === document.body) break;
      s = `${one(up)}>${s}`;
      if (one(up).startsWith("#")) break;
    }
    return s;
  };
  const end = (answer) => { box.remove(); for (const [n, f] of all) removeEventListener(n, f, true); done(answer); };
  const stop = (e) => { e.preventDefault(); e.stopImmediatePropagation(); };
  const all = [
    ["pointermove", (e) => { inside.length = 0; if (e.target !== document.documentElement && e.target !== document.body) show(e.target); }],
    ["pointerdown", stop], ["pointerup", stop], ["mousedown", stop], ["mouseup", stop],
    ["click", (e) => { stop(e); end(on ? selector(on) : ""); }],
    ["keydown", (e) => {
      if (["Shift", "Control", "Alt", "Meta"].includes(e.key)) return;
      stop(e);
      if (e.key === "Escape") end("");
      else if (e.key === "Enter" && on) end(selector(on));
      else if (e.key === "ArrowUp" && on?.parentElement && on.parentElement !== document.body) { inside.push(on); show(on.parentElement); }
      else if (e.key === "ArrowDown" && inside.length) show(inside.pop());
    }],
    ["scroll", () => on && show(on)],
  ];
  for (const [n, f] of all) addEventListener(n, f, true);
})
