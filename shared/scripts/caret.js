// A text cursor on any page: the arrow keys walk through the text, with Shift they select it, Enter follows a link.
// It ends when Bebrow sends the event KEY-caret.
(() => {
  const s = getSelection();
  const bar = document.createElement("div");
  bar.style.cssText = "all:initial;position:fixed;width:2px;z-index:2147483647;pointer-events:none;background:#fff;mix-blend-mode:difference;display:none";
  document.documentElement.append(bar);
  const place = () => {
    if (!s.focusNode || !s.focusNode.isConnected) { bar.style.display = "none"; return null; }
    const r = document.createRange();
    try {
      r.setStart(s.focusNode, s.focusOffset);
      r.collapse(true);
    } catch { return null; }
    let box = r.getClientRects()[0];
    if (!box) {
      const el = s.focusNode.nodeType === 1 ? s.focusNode.childNodes[s.focusOffset] ?? s.focusNode : s.focusNode.parentElement;
      box = (el?.nodeType === 1 ? el : el?.parentElement)?.getBoundingClientRect();
    }
    if (!box) return null;
    bar.style.left = box.left - 1 + "px"; bar.style.top = box.top + "px"; bar.style.height = Math.max(12, Math.min(box.height, 60)) + "px";
    bar.style.display = "block";
    return box;
  };
  const start = () => {
    if (s.focusNode && document.body.contains(s.focusNode)) return;
    // The first text that can be seen.
    const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    const r = document.createRange();
    for (let n; (n = walk.nextNode());) {
      if (!n.data.trim() || !n.parentElement?.checkVisibility()) continue;
      r.selectNodeContents(n);
      const b = r.getBoundingClientRect();
      if (b.height && b.bottom > 0 && b.top < innerHeight) { s.collapse(n, n.data.length - n.data.trimStart().length); return; }
    }
  };
  const field = (el) => el && (el.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName));
  const key = (e) => {
    if (e.defaultPrevented || e.altKey || e.metaKey || field(document.activeElement)) { place(); return; }
    const way = { ArrowLeft: ["backward", e.ctrlKey ? "word" : "character"], ArrowRight: ["forward", e.ctrlKey ? "word" : "character"], ArrowUp: ["backward", e.ctrlKey ? "paragraph" : "line"], ArrowDown: ["forward", e.ctrlKey ? "paragraph" : "line"], Home: ["backward", e.ctrlKey ? "documentboundary" : "lineboundary"], End: ["forward", e.ctrlKey ? "documentboundary" : "lineboundary"] }[e.key];
    if (e.key === "Enter" && !e.ctrlKey) {
      const link = (s.focusNode?.nodeType === 1 ? s.focusNode : s.focusNode?.parentElement)?.closest("a[href],button,summary");
      if (link) { e.preventDefault(); link.click(); }
      return;
    }
    if (!way) return;
    e.preventDefault();
    start();
    s.modify(e.shiftKey ? "extend" : "move", way[0], way[1]);
    const box = place();
    if (box && (box.top < 40 || box.bottom > innerHeight - 40)) scrollBy({ top: box.top - innerHeight / 2 });
    // The link under the cursor gets the focus, so that it can be seen and a screen reader says it.
    const link = (s.focusNode?.nodeType === 1 ? s.focusNode : s.focusNode?.parentElement)?.closest("a[href]");
    if (link && document.activeElement !== link && !e.shiftKey) { const [n, o] = [s.focusNode, s.focusOffset]; link.focus({ preventScroll: true }); s.collapse(n, o); }
    place();
  };
  const later = () => requestAnimationFrame(place);
  const on = [["keydown", key, true], ["scroll", later, true], ["resize", later, true], ["mouseup", later, true]];
  for (const o of on) addEventListener(...o);
  addEventListener("KEY-caret", () => { for (const o of on) removeEventListener(...o); bar.remove(); }, { once: true });
  start();
  place();
  return true;
})()
