// Looks whether a page may hold a cookie notice: the names it uses, and whether a button plainly refuses one. Runs only
// while "Say no to them" is chosen, a few times in the first seconds of a page.
(() => {
  const all = new Set(), roots = [], doc = document, every = doc.getElementsByTagName("*"), many = every.length;
  if (many === LAST) return null; // nothing came or went since the last look
  // A notice stands at the start or at the end of a page, so the middle of a very long one is left out.
  for (let i = 0; i < many; i++) {
    if (i === 3000 && many > 6000) i = many - 3000;
    const el = every[i];
    if (el.shadowRoot && roots.length < 200) roots.push(el.shadowRoot); // a part of the page that keeps to itself
    if (el.id && typeof el.id === "string") all.add("#" + el.id);
    for (const c of el.classList) all.add("." + c);
    if (el.localName.includes("-")) all.add("<" + el.localName);
    for (const a of el.attributes) if (a.name.includes("-")) all.add("[" + a.name);
  }
  const no = /^\W*(?:(?:i |no,? )*(?:reject|decline|refuse|deny|disagree|do not accept|don.?t accept)|continue without|(?:only )?(?:(?:use|accept|allow|keep) )?(?:only )?(?:strictly )?(?:necessary|essential|required)\b|.{0,20}(?:ablehnen|refuser|sans accepter|rechazar|rifiuta|senza accettare|rejeitar|recusar|weiger|odrzu|odm[ií]t|avvisa|afvis|avslå|hylkää|отклон|拒))|nur (?:notwendige|erforderliche|essenzielle)/i;
  const about = /cookie|consent|gdpr|dsgvo|tracking|datenschutz|クッキー/i;
  let refuses = false;
  for (const root of roots) for (const el of root.querySelectorAll("*")) if (el.shadowRoot && roots.length < 200) roots.push(el.shadowRoot);
  const buttons = "button,[role=button],a[href='#'],a:not([href])";
  for (const b of [doc, ...roots].flatMap((r) => [...r.querySelectorAll(buttons)])) {
    const says = b.textContent.trim();
    if (says.length > 60 || !no.test(says) || !b.checkVisibility()) continue;
    for (let up = b.parentNode, i = 0; up && up !== doc.body && i < 9 && !refuses; up = up.parentNode ?? up.host, i++) {
      const text = up.textContent;
      if (text.length > 6000) break;
      refuses = about.test(text);
    }
    if (refuses) break;
  }
  const hint = [...all].some((x) => /cookie|consent|gdpr|dsgvo|cmp|privacy/i.test(x));
  return { names: [...all], refuses, hint, many };
})()
