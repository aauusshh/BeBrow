// Keeps the five most recently used tabs loaded and discards the rest with chrome.tabs.discard,
// the same call Chrome's own Memory Saver leads to. Runs after every tab event, without a grace
// period, because Chrome may stop this script before a timer fires.
const KEEP = 5;
async function limit() {
  const loaded = (await chrome.tabs.query({})).filter((t) => !t.discarded && t.status === "complete");
  loaded.sort((a, b) => b.active - a.active || b.lastAccessed - a.lastAccessed);
  for (const t of loaded.slice(KEEP)) await chrome.tabs.discard(t.id).catch(() => {});
}
chrome.tabs.onActivated.addListener(limit);
chrome.tabs.onUpdated.addListener((_id, change) => { if (change.status === "complete") return limit(); });
