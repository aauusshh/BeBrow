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
// "Accept, or take a subscription" is no notice with a no. What refuses there leads to the till, so it is left alone.
const wall = (e) => ((text) => text.length < 8000 && /cookie|consent|tracking|einwillig|consenso/i.test(text) && /subscri|abonn|abbona|suscr|assine|\babo\b|pur-abo|ad.?free|werbefrei|[€£] ?\d|\d ?[€£]/i.test(text))(e.innerText || "");
if (self !== top ? wall(document.body) : [...document.querySelectorAll("body *")].some((e) => (/fixed|sticky/.test(getComputedStyle(e).position) || e.matches("dialog,[role=dialog]")) && e.checkVisibility() && wall(e))) return false;
