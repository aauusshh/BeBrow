// Reads a page for an app that is connected to Bebrow, and aims its clicks. Runs in a world of its own beside the page: the page cannot see it, change
// it or call it. It only looks. Clicks and typing are done from outside, like a mouse and a keyboard would.
// Nothing here decides what is allowed: see Guard.cs. Text that a person cannot see is never handed on as text of the page.
(() => {
  if (globalThis.eyes) return;
  const SKIP = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEMPLATE', 'HEAD', 'META', 'LINK', 'OBJECT', 'EMBED', 'CANVAS', 'AUDIO', 'DATALIST', 'MAP', 'BEBROW-MARK']);
  const ROLES = { button: 'button', link: 'button', checkbox: 'check', radio: 'check', switch: 'check', tab: 'button', menuitem: 'button', menuitemcheckbox: 'check', menuitemradio: 'check', option: 'button', treeitem: 'button', combobox: 'field', textbox: 'field', searchbox: 'field', spinbutton: 'field', slider: 'field' };
  const doc = Math.random().toString(36).slice(2, 10), refs = new Map(), numbers = new WeakMap();
  let next = 1, changed = performance.now();

  // A form answers to the names of its own fields: with a field called “tagName”, form.tagName is that field. So the
  // questions below are put the long way round, which no page can bend.
  const get = (type, name) => { const g = Object.getOwnPropertyDescriptor(type.prototype, name).get; return n => g.call(n); };
  const tagOf = get(Element, 'tagName'), upOf = get(Node, 'parentElement'), hostOf = get(Node, 'parentNode'), kidsOf = get(Node, 'childNodes'), ownerOf = get(Node, 'ownerDocument'), alive = get(Node, 'isConnected'), fieldsOf = get(HTMLFormElement, 'elements');
  const attr = (e, name) => Element.prototype.getAttribute.call(e, name), boxOf = e => Element.prototype.getBoundingClientRect.call(e);
  const docOf = n => ownerOf(n) || n;
  const styleOf = e => docOf(e).defaultView.getComputedStyle(e);
  const squeeze = s => s.replace(/\s+/g, ' ');
  const cut = (s, n) => s.length > n ? s.slice(0, n - 1).trimEnd() + '…' : s;
  const isForm = n => n instanceof HTMLFormElement || (n.nodeType === 1 && tagOf(n) === 'FORM');
  const parent = n => (!isForm(n) && n.assignedSlot) || upOf(n) || (hostOf(n) && hostOf(n).host) || null;

  function number(e) {
    let n = numbers.get(e);
    if (!n) { numbers.set(e, n = next++); refs.set(n, new WeakRef(e)); }
    return n;
  }

  // -- what a person can see ----------------------------------------------------------------------------------------

  const colour = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
  const colours = new Map();
  function rgba(c) {
    let v = colours.get(c);
    if (v) return v;
    const m = /^rgba?\(([\d.]+), ([\d.]+), ([\d.]+)(?:, ([\d.]+))?\)$/.exec(c);
    if (m) v = [+m[1], +m[2], +m[3], m[4] === undefined ? 1 : +m[4]];
    else if (colour) {
      colour.canvas.width = colour.canvas.height = 1;
      colour.clearRect(0, 0, 1, 1); colour.fillStyle = '#000'; colour.fillStyle = c; colour.fillRect(0, 0, 1, 1);
      const d = colour.getImageData(0, 0, 1, 1).data; v = [d[0], d[1], d[2], d[3] / 255];
    } else v = [0, 0, 0, 1];
    if (colours.size > 500) colours.clear();
    colours.set(c, v);
    return v;
  }
  const light = c => { const f = x => (x /= 255) <= .03928 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4; return .2126 * f(c[0]) + .7152 * f(c[1]) + .0722 * f(c[2]); };
  const over = (a, b) => [0, 1, 2].map(i => a[i] * a[3] + b[i] * (1 - a[3])).concat(1);

  // The colour behind an element, or null when a picture is there and nobody can tell.
  function behind(e) {
    const layers = [];
    for (let n = e; n; n = parent(n)) {
      const s = styleOf(n);
      if (s.backgroundImage !== 'none') return null;
      const c = rgba(s.backgroundColor);
      if (c[3] > 0) layers.push(c);
      if (c[3] === 1) break;
      if (s.position === 'fixed' || s.position === 'absolute') return layers.length ? layers.reduceRight((b, a) => over(a, b), [255, 255, 255, 1]) : null;
    }
    return layers.reduceRight((b, a) => over(a, b), [255, 255, 255, 1]);
  }

  const readable = new WeakMap();
  let round = 0;
  function legible(e) { // letters large enough, and in another colour than what is behind them
    const known = readable.get(e);
    if (known && known.round === round) return known.yes;
    const s = styleOf(e);
    let yes = parseFloat(s.fontSize) >= 5 && s.webkitTextSecurity !== 'disc';
    if (yes) {
      const fill = rgba(s.webkitTextFillColor || s.color);
      if (fill[3] < .15) yes = s.webkitBackgroundClip === 'text' || s.backgroundClip === 'text';
      else {
        const back = behind(e);
        if (back) {
          const [a, b] = [light(over(fill, back)), light(back)].sort((x, y) => y - x);
          yes = (a + .05) / (b + .05) >= 1.15;
        }
      }
    }
    readable.set(e, { round, yes });
    return yes;
  }

  function shown(e, s) {
    if (s.display === 'contents') return true;
    if (!Element.prototype.checkVisibility.call(e, { opacityProperty: true })) return false;
    if (parseFloat(s.opacity) < .1) return false;
    const r = boxOf(e), v = docOf(e).defaultView;
    if (r.width > 0 || r.height > 0) {
      if (r.right + v.scrollX <= 0 || r.bottom + v.scrollY <= 0) return false; // pushed out of the page
      if (s.position === 'absolute' && r.left > Math.max(docOf(e).documentElement.scrollWidth, v.innerWidth)) return false;
    }
    const clips = s.overflowX !== 'visible' || s.overflowY !== 'visible' || s.clip !== 'auto' || (s.clipPath !== 'none' && /inset\((?:50|100)%|circle\(0/.test(s.clipPath));
    if (clips && (r.width <= 2 || r.height <= 2 || /rect\((?:0|1)px,? (?:0|1)px,? (?:0|1)px,? (?:0|1)px\)/.test(s.clip) || /inset\((?:50|100)%|circle\(0/.test(s.clipPath))) return false;
    return true;
  }

  // -- controls ---------------------------------------------------------------------------------------------------------

  function kindOf(e, s) {
    const t = e.tagName, role = (e.getAttribute('role') || '').split(' ')[0];
    if (t === 'INPUT') {
      if (e.type === 'hidden') return '';
      return ['button', 'submit', 'reset', 'image'].includes(e.type) ? 'button' : ['checkbox', 'radio'].includes(e.type) ? 'check' : e.type === 'file' ? 'file' : 'field';
    }
    if (t === 'BUTTON' || t === 'SUMMARY') return 'button';
    if (t === 'SELECT') return 'choice';
    if (t === 'TEXTAREA') return 'field';
    if (t === 'A' && e.hasAttribute('href')) return 'link';
    if (e.isContentEditable && !(e.parentElement && e.parentElement.isContentEditable)) return 'field';
    if (ROLES[role]) return ROLES[role];
    if (e.namespaceURI !== 'http://www.w3.org/1999/xhtml') return '';
    if (e.hasAttribute('onclick') || (s.cursor === 'pointer' && t !== 'LABEL' && t !== 'BODY' && (!e.parentElement || styleOf(e.parentElement).cursor !== 'pointer'))) return 'thing';
    return '';
  }

  // Text inside an element that a person can see.
  function seen(e, limit = 300) {
    let out = '';
    (function go(n) {
      if (out.length > limit) return;
      if (n.nodeType === 3) { if (n.data.trim() && n.parentElement && legible(n.parentElement) && styleOf(n.parentElement).visibility === 'visible') out += n.data; return; }
      if (isForm(n) || n.nodeType !== 1 || SKIP.has(n.tagName)) return;
      if (n !== e && (['INPUT', 'TEXTAREA', 'SELECT'].includes(n.tagName) || n.isContentEditable)) return; // what somebody typed is not a name
      const s = styleOf(n);
      if (!shown(n, s)) return;
      if (n.tagName === 'IMG') { if (n.alt) out += ' ' + n.alt + ' '; return; }
      const block = !s.display.startsWith('inline');
      if (block) out += ' ';
      for (const c of children(n)) go(c);
      if (block) out += ' ';
    })(e);
    return squeeze(out).trim();
  }

  const byId = (e, ids) => (ids || '').split(/\s+/).map(i => i && e.getRootNode().getElementById && e.getRootNode().getElementById(i)).filter(Boolean).map(x => squeeze(x.textContent).trim()).join(' ');

  function named(e, kind) {
    const extra = [e.getAttribute('aria-label'), byId(e, e.getAttribute('aria-labelledby')), e.getAttribute('title')];
    let text = '';
    if (kind === 'field' || kind === 'choice' || kind === 'check' || kind === 'file') {
      text = [...(e.labels || [])].map(l => seen(l)).join(' ').trim();
      if (!text && kind === 'check' && e.tagName !== 'INPUT') text = seen(e);
      extra.push(e.placeholder, e.getAttribute('data-placeholder'), e.name);
    } else if (e.tagName === 'INPUT') text = e.type === 'image' ? e.alt : e.value || (e.type === 'submit' ? 'Submit' : '');
    else text = seen(e);
    const other = extra.find(x => x && x.trim());
    if (text && other && !/[\p{L}\p{N}]/u.test(text) && /[\p{L}\p{N}]/u.test(other)) text = ''; // a cross or an arrow that is called “Close” or “Next month”
    if (text) return { n: cut(text, 160), a: other && squeeze(other).trim().toLowerCase() !== text.toLowerCase() ? cut(squeeze(other).trim(), 100) : '' };
    return { n: other ? cut(squeeze(other).trim(), 160) : '', made: true, a: '' };
  }

  const CARD = /card.?(num|no\b)|cc.?(num|exp|cvc|csc)|\bcvv|\bcvc|security.?code|expir|iban|account.?n(o|umber)|routing|sort.?code/i;
  const SECRET = /passw|passcode|\bpin\b|otp|one.?time|verification.?code|2fa|secret|social.?security|\bssn\b|passport|licen[cs]e.?n|national.?id|citizenship|aadhaar|\bpan\b|नागरिकता/i;
  function fieldType(e) {
    const auto = (e.getAttribute('autocomplete') || '').toLowerCase(), about = [e.name, e.id, e.placeholder, e.getAttribute('aria-label'), ...[...(e.labels || [])].map(l => l.textContent)].join(' ');
    if (e.type === 'password' || /current-password|new-password/.test(auto) || styleOf(e).webkitTextSecurity !== 'none') return 'password';
    if (/^cc-| cc-/.test(auto) || CARD.test(about)) return 'card';
    if (/one-time-code/.test(auto) || SECRET.test(about)) return 'secret';
    if (e.type === 'search' || e.getAttribute('role') === 'searchbox' || e.getAttribute('role') === 'search' || /^(q|query|search|s|keyword|keywords|k|field-keywords|search_query)$/i.test(e.name || '')) return 'search';
    if (e.tagName === 'TEXTAREA' || e.isContentEditable) return 'long';
    return ['date', 'time', 'datetime-local', 'month', 'week', 'color', 'range', 'number', 'email', 'tel', 'url'].includes(e.type) ? e.type : 'text';
  }

  const holds = e => e.isContentEditable ? squeeze(e.textContent).trim() : e.value || '';

  const PRIVATE = new Set(['password', 'card', 'secret']);
  const isInput = x => x.tagName === 'TEXTAREA' || (x.tagName === 'INPUT' && !['hidden', 'submit', 'button', 'reset', 'image', 'checkbox', 'radio'].includes(x.type));

  function describe(e, kind) {
    const c = { r: number(e), k: kind, ...named(e, kind) };
    if (kind === 'link') {
      const h = e.getAttribute('href').trim();
      if (!h || h.startsWith('#') || /^javascript:/i.test(h)) c.k = h.startsWith('#') && h.length > 1 ? 'jump' : 'button';
      else { c.h = e.href; if (e.target && e.target !== '_self') c.new = true; if (e.hasAttribute('download')) c.save = true; }
    }
    const form = e.form || (e.closest && e.closest('form'));
    if (form && c.k !== 'link' && c.k !== 'jump') {
      const fields = [...fieldsOf(form)].filter(isInput);
      c.f = (attr(form, 'method') || 'get').toLowerCase();
      if (c.k === 'button') c.s = e.type === 'submit' || e.type === 'image';
      if (c.k === 'field') c.alone = fields.length === 1;
      if (fields.some(x => PRIVATE.has(fieldType(x)) && shown(x, styleOf(x)))) c.own = true; // a form for a password, a card or a code
    }
    if (c.k === 'field') {
      c.t = fieldType(e);
      const v = holds(e);
      c.v = PRIVATE.has(c.t) ? (v ? '(filled in)' : '') : cut(squeeze(v), 200); // what stands in a private field never leaves the page
    }
    if (c.k === 'check') c.v = (e.checked ?? e.getAttribute('aria-checked') === 'true') ? 'on' : 'off';
    if (c.k === 'choice') {
      c.v = [...e.selectedOptions].map(o => squeeze(o.text).trim()).join(', ');
      c.o = [...e.options].slice(0, 60).map(o => cut(squeeze(o.text).trim(), 60));
      if (e.options.length > 60) c.more = e.options.length - 60;
    }
    if (e.disabled || e.getAttribute('aria-disabled') === 'true') c.d = true;
    if (e.readOnly) c.ro = true;
    if (e.getAttribute('aria-expanded')) c.open = e.getAttribute('aria-expanded') === 'true';
    if (e.getAttribute('aria-selected') === 'true' || e.getAttribute('aria-current')) c.now = true;
    if (e.closest && e.closest('dialog, [role=dialog], [role=alertdialog], [aria-modal=true]')) c.dlg = true;
    return c;
  }

  const children = e => isForm(e) ? kidsOf(e) : e.shadowRoot ? e.shadowRoot.childNodes : e.tagName === 'SLOT' && e.assignedNodes().length ? e.assignedNodes() : e.childNodes;

  function inside(f) { // the document of a frame, when it belongs to the same site as the page
    try { const d = f.contentDocument; return d && d.body && d.defaultView ? d : null; } catch { return null; }
  }

  // -- reading ------------------------------------------------------------------------------------------------------------

  function look(limit) {
    round++;
    const lines = [], frames = [], hidden = [], began = performance.now();
    let line = [], row = null, size = 0, dark = 0, full = false, zone = '';
    const page = { password: false, card: false, secret: false, loose: false };

    const flush = kind => {
      while (typeof line[0] === 'string' && !line[0].trim()) line.shift();
      while (typeof line.at(-1) === 'string' && !line.at(-1).trim()) line.pop();
      // The days of a calendar and the pages of a list stand side by side, each in a box of its own.
      const tiny = !kind && line.length > 0 && line.every(x => typeof x === 'string' ? !x.trim() : (x.k === 'thing' || x.k === 'button') && x.n.length > 0 && x.n.length <= 3);
      if (tiny && row && row.length < 14) row.push(' ', ...line);
      else if (line.length) { lines.push(kind || zone ? [{ is: kind || '', z: zone }, ...line] : line); row = tiny && !zone ? line : null; }
      line = [];
    };
    const say = text => {
      size += text.length;
      if (typeof line.at(-1) === 'string') line[line.length - 1] = squeeze(line.at(-1) + text); else line.push(squeeze(text));
    };
    const unseen = n => { // kept apart, only to notice text that was hidden for an AI to find
      if (dark > 20000) return;
      const t = squeeze(String(isForm(n) ? '' : n.textContent || '')).trim();
      if (t.length > 12) { hidden.push(t.slice(0, 4000)); dark += Math.min(t.length, 4000); }
    };

    // Menus and the foot of a page are marked, so that a reader can leave them out. Lists of pages and steps are no menus.
    const zoneOf = n => {
      const t = tagOf(n), role = attr(n, 'role');
      if ((t === 'NAV' || role === 'navigation') && !/pag|crumb|step/i.test((attr(n, 'aria-label') || '') + ' ' + (attr(n, 'class') || ''))) return 'menu';
      if ((t === 'FOOTER' || role === 'contentinfo') && !n.closest('article, main, [role=main], li, section')) return 'foot';
      return '';
    };

    function go(n, depth) {
      if (size > limit || depth > 400 || performance.now() - began > 2500) { full = true; return; }
      if (n.nodeType === 3) {
        if (!n.data.trim()) { if (line.length) say(' '); return; }
        const p = parent(n);
        if (p && (styleOf(p).visibility !== 'visible' || !legible(p))) unseen(n); else say(n.data);
        return;
      }
      if (n.nodeType === 8) { if (dark < 20000 && n.data.length > 12) { hidden.push(n.data.slice(0, 2000)); dark += Math.min(2000, n.data.length); } return; }
      if (n.nodeType !== 1 && !(n instanceof Element) || SKIP.has(tagOf(n))) return;
      const s = styleOf(n), t = tagOf(n);
      if (s.display === 'none' || !shown(n, s)) { unseen(n); return; }
      if (!zone && !isForm(n)) {
        const z = zoneOf(n);
        if (z) { flush(); zone = z; try { go(n, depth); flush(); } finally { zone = ''; } return; }
      }
      if (t === 'FORM') { flush(); for (const c of kidsOf(n)) go(c, depth + 1); flush(); return; }
      if (t === 'IMG' || t === 'VIDEO' || t === 'svg') { const a = n.alt || n.getAttribute('aria-label'); if (a && a.trim()) say(` (picture: ${cut(squeeze(a).trim(), 120)}) `); return; }
      if (t === 'BR') { flush(); return; }
      if (t === 'SUP' && /^\s*\[\s*\w{1,3}\s*\]\s*$/.test(n.textContent || '')) return; // the number of a footnote
      if (t === 'IFRAME' || t === 'FRAME') {
        const r = n.getBoundingClientRect(), d = inside(n);
        if (r.width < 40 || r.height < 20) return;
        flush();
        if (d) { go(d.body, depth + 1); flush(); }
        else { let h = ''; try { h = new URL(n.src).hostname; } catch { } frames.push(h); line.push({ frame: h }); flush(); }
        return;
      }
      const kind = kindOf(n, s);
      if (kind) {
        const holdsMore = n.querySelector && n.querySelector('a[href], button, input, select, textarea');
        const container = holdsMore && (kind === 'thing' || (kind === 'button' && t !== 'BUTTON') || t === 'LI');
        if (!container && s.visibility === 'visible') {
          const c = describe(n, kind);
          if (PRIVATE.has(c.t)) { page[c.t] = true; if (!c.own) page.loose = true; }
          if (c.n || c.k !== 'thing') {
            const block = !s.display.startsWith('inline') && c.k !== 'link';
            size += (c.n || '').length + 12;
            if (block && !['flex', 'table-cell'].includes(s.display) && t !== 'BUTTON' && t !== 'INPUT') flush();
            line.push(c);
          }
          return;
        }
      }
      if (t === 'LABEL' && n.control && !n.querySelector('a, button')) { if (!n.contains(n.control)) return; for (const c of children(n)) if (c.nodeType === 1) go(c, depth + 1); return; }
      const h = /^H([1-6])$/.exec(t) || (n.getAttribute('role') === 'heading' && [0, n.getAttribute('aria-level') || 2]);
      const cell = t === 'TD' || t === 'TH', block = !cell && !s.display.startsWith('inline') && s.display !== 'contents';
      if (block || h) flush();
      if (cell && line.length) say(' | ');
      for (const c of children(n)) go(c, depth + 1);
      if (h) flush('h' + h[1]); else if (t === 'LI') flush('li'); else if (block) flush();
    }
    go(document.body || document.documentElement, 0);
    flush();

    const picked = squeeze(String(getSelection() || '')).trim();
    return {
      doc, title: cut(document.title, 200), lang: document.documentElement.lang || '', lines, frames, hidden: hidden.join('\n'), full, picked: picked.slice(0, 4000),
      ...page, below: Math.round(room(1) / Math.max(1, innerHeight) * 10) / 10,
    };
  }

  // -- aiming ---------------------------------------------------------------------------------------------------------------

  const find = r => { const e = refs.get(r)?.deref(); return e && alive(e) ? e : null; };

  function corner(d) { // where a frame inside the page begins
    let x = 0, y = 0;
    for (let v = d.defaultView; v && v !== window && v.frameElement; v = v.parent) {
      const f = v.frameElement, r = f.getBoundingClientRect(), s = f.ownerDocument.defaultView.getComputedStyle(f);
      x += r.left + f.clientLeft + parseFloat(s.paddingLeft); y += r.top + f.clientTop + parseFloat(s.paddingTop);
    }
    return [x, y];
  }

  function deepest(d, x, y) {
    let e = d.elementFromPoint(x, y);
    while (e && e.shadowRoot) { const i = e.shadowRoot.elementFromPoint(x, y); if (!i || i === e) break; e = i; }
    return e;
  }

  const within = (inner, outer) => { for (let n = inner; n; n = parent(n)) if (n === outer) return true; return false; };

  function aim(r, move) {
    const e = find(r);
    if (!e) return { why: 'gone' };
    if (move) e.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' });
    const s = styleOf(e), c = describe(e, kindOf(e, s) || 'thing');
    if (!shown(e, s) || s.visibility !== 'visible') return { ...c, why: 'hidden' };
    const d = docOf(e), v = d.defaultView, [ox, oy] = corner(d);
    watch(d);
    for (const b of [...e.getClientRects(), e.getBoundingClientRect()]) {
      const l = Math.max(b.left, 0), t = Math.max(b.top, 0), right = Math.min(b.right, v.innerWidth), low = Math.min(b.bottom, v.innerHeight);
      if (right - l < 2 || low - t < 2) continue;
      for (const [fx, fy] of [[.5, .5], [.25, .5], [.75, .5], [.5, .25], [.5, .75]]) {
        const x = l + (right - l) * fx, y = t + (low - t) * fy, hit = deepest(d, x, y);
        if (hit && (within(hit, e) || (hit.tagName === 'LABEL' && hit.control === e))) return { ...c, x: x + ox, y: y + oy };
      }
    }
    return { ...c, why: 'covered' };
  }

  function at(x, y) { // what lies under a place on a picture of the page
    let d = document, e = deepest(d, x, y);
    for (let inner; e && (inner = (e.tagName === 'IFRAME' || e.tagName === 'FRAME') && inside(e)); d = inner) {
      const [ox, oy] = corner(inner), deeper = deepest(inner, x - ox, y - oy);
      if (!deeper) break;
      e = deeper;
    }
    if (!e) return { why: 'gone' };
    watch(docOf(e));
    for (let n = e; n; n = parent(n)) {
      const k = kindOf(n, styleOf(n));
      if (k) return describe(n, k);
      if (n.tagName === 'LABEL' && n.control) return describe(n.control, kindOf(n.control, styleOf(n.control)) || 'thing');
    }
    return { r: number(e), k: e.tagName === 'IFRAME' || e.tagName === 'FRAME' ? 'frame' : 'spot', n: '' };
  }

  function focused() { // the control that a key press goes to
    let a = document.activeElement;
    for (let d; a && ((a.shadowRoot && a.shadowRoot.activeElement) || (a.tagName === 'IFRAME' && (d = inside(a))));) a = a.shadowRoot ? a.shadowRoot.activeElement : d.activeElement;
    if (!a || a === docOf(a).body || a === docOf(a).documentElement) return null;
    return describe(a, kindOf(a, styleOf(a)) || 'thing');
  }

  // Where the mouse really arrived. Zoom and unusual screens can shift it, so it is checked before anything is pressed.
  let landed = null;
  const watched = new WeakSet();
  function watch(d) { // a frame inside the page has a mouse of its own
    if (watched.has(d)) return;
    watched.add(d);
    d.defaultView.addEventListener('mousemove', e => { const [ox, oy] = corner(d); landed = { x: e.clientX + ox, y: e.clientY + oy, at: e.composedPath()[0] }; }, true);
  }
  const arrived = r => {
    const e = find(r), l = landed;
    landed = null;
    if (!l) return { none: true };
    return { x: l.x, y: l.y, on: !!e && l.at && (within(l.at, e) || (l.at.tagName === 'LABEL' && l.at.control === e)) };
  };

  function ready(r) { // the field has the keyboard, and it is one that may be typed into
    const e = find(r);
    if (!e) return { why: 'gone' };
    let a = docOf(e).activeElement;
    while (a && a.shadowRoot && a.shadowRoot.activeElement) a = a.shadowRoot.activeElement;
    if (a !== e && !(e.isContentEditable && within(a, e))) { e.focus({ preventScroll: true }); a = e.getRootNode().activeElement; }
    if (a !== e && !(e.isContentEditable && a && within(a, e))) return { why: 'focus' };
    return { t: fieldType(e) };
  }

  function clear(r, keep) { // marks what is there, so that typing replaces it, or goes to its end
    const e = find(r);
    if (keep && e.select) { try { e.setSelectionRange(e.value.length, e.value.length); } catch { } return true; }
    if (e.select) e.select();
    else { const s = docOf(e).getSelection(), g = docOf(e).createRange(); g.selectNodeContents(e); if (keep) g.collapse(false); s.removeAllRanges(); s.addRange(g); }
    return true;
  }

  const told = e => { for (const n of ['input', 'change']) e.dispatchEvent(new Event(n, { bubbles: true, composed: true })); };
  const natural = (e, v) => Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e), 'value').set.call(e, v);

  function put(r, value) { // dates, numbers with a slider and the like, where typing letters does not work
    const e = find(r);
    if (!e) return false;
    natural(e, value); told(e);
    return e.value === value || e.value !== '';
  }

  function choose(r, text) {
    const e = find(r);
    if (!e || e.tagName !== 'SELECT') return false;
    const want = squeeze(text).trim().toLowerCase(), o = [...e.options], names = o.map(x => squeeze(x.text).trim().toLowerCase());
    let i = names.indexOf(want);
    if (i < 0) i = names.findIndex(n => n.startsWith(want));
    if (i < 0 || o[i].disabled) return false;
    e.selectedIndex = i; told(e);
    return true;
  }

  // A frame around the button that a question is about. A page could draw one too, so the words in Bebrow's own bar count.
  let mark = null;
  function point(r, x, y) { // with a place: nothing may move, because the click goes to that place
    unpoint();
    const e = find(r), spot = x !== undefined;
    if (!e) return false;
    if (!spot) e.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' });
    const nameless = spot && !kindOf(e, styleOf(e));
    mark = document.createElement('bebrow-mark');
    mark.style.cssText = 'all:initial;position:fixed;pointer-events:none;border:3px solid #d97b06;border-radius:8px;box-shadow:0 0 0 2px #fff,0 0 0 9999px rgba(0,0,0,.12);z-index:2147483647;margin:0;padding:0;background:none;inset:auto;box-sizing:border-box';
    document.documentElement.append(mark);
    const place = () => {
      if (!mark || !e.isConnected) return unpoint();
      const b = nameless ? { left: x - 14, top: y - 14, width: 28, height: 28 } : e.getBoundingClientRect(), [ox, oy] = nameless ? [0, 0] : corner(docOf(e));
      Object.assign(mark.style, { left: b.left + ox - 5 + 'px', top: b.top + oy - 5 + 'px', width: b.width + 10 + 'px', height: b.height + 10 + 'px' });
      mark.timer = requestAnimationFrame(place);
    };
    try { mark.popover = 'manual'; mark.showPopover(); } catch { }
    place();
    return true;
  }
  function unpoint() { if (mark) { cancelAnimationFrame(mark.timer); mark.remove(); mark = null; } return true; }

  new MutationObserver(l => { if (l.some(m => m.target.nodeName !== 'BEBROW-MARK' && ![...m.addedNodes, ...m.removedNodes].some(n => n.nodeName === 'BEBROW-MARK'))) changed = performance.now(); }).observe(document, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style', 'hidden', 'open', 'aria-expanded', 'aria-hidden', 'disabled'] });
  const calm = () => ({ ready: document.readyState !== 'loading', still: Math.round(performance.now() - changed) });
  // Many pages do not scroll themselves, but a large part inside them does.
  const left = (e, way) => way > 0 ? e.scrollHeight - e.clientHeight - e.scrollTop : e.scrollTop;
  function mover(way) {
    const page = document.scrollingElement || document.documentElement;
    if (left(page, way) > 4) return page;
    let best = page, size = 0;
    for (const e of document.querySelectorAll('main, div, section, ul, ol, table, [role=main], [role=list], [role=feed], [role=grid]')) {
      if (left(e, way) <= 4 || !/auto|scroll/.test(styleOf(e).overflowY)) continue;
      const b = boxOf(e), area = Math.max(0, Math.min(b.right, innerWidth) - Math.max(b.left, 0)) * Math.max(0, Math.min(b.bottom, innerHeight) - Math.max(b.top, 0));
      if (area > size) [best, size] = [e, area];
    }
    return best;
  }
  const room = way => Math.max(0, left(mover(way), way));
  const scroll = pages => { const e = mover(pages), before = e.scrollTop; e.scrollBy({ top: innerHeight * pages, behavior: 'instant' }); return Math.round(e.scrollTop - before); };

  function view(r) { // the part of the page that a picture is taken of
    const all = { x: 0, y: 0, w: innerWidth, h: innerHeight, sx: scrollX, sy: scrollY, dense: devicePixelRatio };
    const e = r && find(r);
    if (!r) return all;
    if (!e) return null;
    e.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' });
    const b = boxOf(e), [ox, oy] = corner(docOf(e)), x = Math.max(0, b.left + ox - 4), y = Math.max(0, b.top + oy - 4);
    return { ...all, x, y, w: Math.min(innerWidth, b.right + ox + 4) - x, h: Math.min(innerHeight, b.bottom + oy + 4) - y, sx: scrollX, sy: scrollY };
  }

  globalThis.eyes = { doc, look, aim, at, focused, arrived, ready, clear, put, choose, point, unpoint, calm, scroll, view };
})();
