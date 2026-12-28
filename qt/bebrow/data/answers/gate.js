// Stands before the engine in the same script, so that a page without a notice, or with one that was answered before, does
// not have the engine compiled. RULES, SURE and ENGINE (names the engine itself knows) are filled in for each page.
const seen = (s) => [...document.querySelectorAll(s)].some((e) => e.checkVisibility());
const there = (x) => (x.startsWith("xpath/") ? document.evaluate(`boolean(${x.slice(6)})`, document).booleanValue : !!document.querySelector(x));
const holds = (steps) => steps.every((s) => {
  if (s.any) return s.any.some((x) => holds([x]));
  const way = s.exists ?? s.visible, what = Array.isArray(way) ? way[0] : way; // the first of several is outside any shadow
  if (typeof what !== "string" || s.optional || (what !== way && s.negated)) return true;
  if (s.visible && (s.check === "none" || what.startsWith("xpath/"))) return true;
  try { return (s.exists || what !== way ? there(what) : seen(what)) !== !!s.negated; } catch { return true; }
});
if (!(SURE || (ENGINE && seen(ENGINE)) || RULES.some((r) => (!r.runContext?.urlPattern || new RegExp(r.runContext.urlPattern).test(location.href)) && holds(r.detectCmp) && holds(r.detectPopup)))) return false;
