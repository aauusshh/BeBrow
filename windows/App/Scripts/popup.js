// Runs in the small window behind an extension's button, before the extension's own scripts. Such a window asks which
// tab is in front. WebView2 knows no tab in front, so the question is answered with the tab the button was pressed on.
(() => {
  const tabs = globalThis.chrome?.tabs;
  if (location.protocol !== "chrome-extension:" || !tabs?.query) return;
  const query = tabs.query.bind(tabs);
  const front = async () => {
    const own = await tabs.getCurrent?.().catch(() => null);
    const all = (await query({})).filter((t) => t.id !== own?.id && !t.url?.startsWith(location.origin));
    return all.find((t) => t.url === URL_IN_FRONT)
      ?? all.filter((t) => t.active).sort((a, b) => (b.lastAccessed ?? 0) - (a.lastAccessed ?? 0))[0]
      ?? all.sort((a, b) => (b.lastAccessed ?? 0) - (a.lastAccessed ?? 0))[0];
  };
  const ask = (how, then) => {
    const answer = how?.active || how?.highlighted ? front().then((t) => (t ? [{ ...t, active: true, highlighted: true }] : [])) : query(how ?? {});
    if (typeof then !== "function") return answer;
    answer.then(then);
  };
  try { Object.defineProperty(tabs, "query", { value: ask, configurable: true, writable: true }); } catch {}
})();
