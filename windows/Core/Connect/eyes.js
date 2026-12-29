// Reads a page for an app that is connected to BeBrow, and aims its clicks. Runs in a world of its own beside the page: the page cannot see it, change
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

  let round = 0;
  const once = f => { const known = new WeakMap(); return e => { const k = known.get(e); if (k && k.round === round) return k.is; const is = f(e); known.set(e, { round, is }); return is; }; };

  // The colour behind an element, or null when a picture is there and nobody can tell.
  const behind = once(e => {
    const s = styleOf(e), up = parent(e);
    if (s.backgroundImage !== 'none') return null;
    const c = rgba(s.backgroundColor);
    if (c[3] === 1) return c;
    const below = s.position === 'fixed' || s.position === 'absolute' ? null : up ? behind(up) : [255, 255, 255, 1];
    return below && c[3] > 0 ? over(c, below) : below;
  });

  // Whether something beside an element or its parents lies under it, such as the picture behind a headline. Then its colours say nothing.
  const painted = s => s.backgroundImage !== 'none' || rgba(s.backgroundColor)[3] > .1;
  const propped = once(e => {
    const g = ownerOf(e).createRange();
    g.selectNodeContents(e);
    const b = g.getBoundingClientRect(); // of the words, because a line of text is often a box as wide as the page
    for (let n = e, i = 0; n && i < 14; n = parent(n), i++) {
      for (const p of ['::before', '::after']) { const s = docOf(n).defaultView.getComputedStyle(n, p); if (s.content !== 'none' && s.content !== 'normal' && painted(s)) return true; }
      const up = parent(n);
      if (!up) break;
      let k = 0;
      for (const x of children(up)) {
        if (x === n || x.nodeType !== 1 || ++k > 60) continue;
        const o = boxOf(x);
        if (Math.min(o.right, b.right) - Math.max(o.left, b.left) < b.width / 2 || Math.min(o.bottom, b.bottom) - Math.max(o.top, b.top) < b.height / 2) continue;
        if (/^(IMG|VIDEO|CANVAS|PICTURE|IFRAME|svg)$/.test(tagOf(x)) || painted(styleOf(x)) || (!isForm(x) && x.querySelector('img, video, canvas, picture, svg, [style*=background]'))) return true;
      }
    }
    return false;
  });

  const legible = once(e => { // letters large enough, and in another colour than what is behind them
    const s = styleOf(e);
    let yes = parseFloat(s.fontSize) >= 5 && s.webkitTextSecurity !== 'disc';
    if (yes) {
      const fill = rgba(s.webkitTextFillColor || s.color);
      if (fill[3] < .15) yes = s.webkitBackgroundClip === 'text' || s.backgroundClip === 'text';
      else {
        const back = behind(e);
        if (back) {
          const [a, b] = [light(over(fill, back)), light(back)].sort((x, y) => y - x);
          yes = (a + .05) / (b + .05) >= 1.15 || propped(e);
        }
      }
    }
    return yes;
  });

  // The page draws it, whether or not there is room for it.
  const drawn = (e, s) => s.display === 'contents' || (Element.prototype.checkVisibility.call(e, { opacityProperty: true }) && parseFloat(s.opacity) >= .1);
  // Pushed out of the page. What is inside may still have been put somewhere else.
  const away = once(e => {
    const s = styleOf(e), r = boxOf(e), v = docOf(e).defaultView;
    if (s.display === 'contents' || r.width <= 0 || r.height <= 0) return false;
    if (r.right + v.scrollX <= 0 || r.bottom + v.scrollY <= 0) return true;
    if (s.position !== 'absolute' || r.left <= Math.max(docOf(e).documentElement.scrollWidth, v.innerWidth)) return false;
    for (let p = parent(e); p && p !== docOf(e).body; p = parent(p)) if (styleOf(p).overflowX !== 'visible') return false; // the next pictures of a row that can be moved
    return true;
  });
  // Cut down to nothing, as is done with words for screen readers.
  function cutOff(e, s) {
    if (s.display === 'contents') return false;
    const r = boxOf(e);
    if (/rect\((?:0|1)px,? (?:0|1)px,? (?:0|1)px,? (?:0|1)px\)/.test(s.clip) || /inset\((?:50|100)%|circle\(0/.test(s.clipPath)) return true;
    return (s.overflowX !== 'visible' || s.overflowY !== 'visible' || s.clip !== 'auto') && (r.width <= 2 || r.height <= 2);
  }
  const shown = (e, s) => drawn(e, s) && !away(e) && !cutOff(e, s);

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
    if (role === 'slider' || role === 'spinbutton') return 'field';
    if (ROLES[role] === 'field') return role === 'combobox' && !e.querySelector('input, textarea') ? 'button' : ''; // the field itself is inside
    if (ROLES[role]) return ROLES[role];
    if (e.namespaceURI !== 'http://www.w3.org/1999/xhtml') return '';
    if (e.hasAttribute('onclick') || (s.cursor === 'pointer' && t !== 'LABEL' && t !== 'BODY' && (!e.parentElement || styleOf(e.parentElement).cursor !== 'pointer'))) return 'thing';
    return '';
  }

  // What stands between two pieces of text: nothing, or a blank where they stand apart, on two lines or with a gap: “Pokhara” and
  // “Show on map”. Between digits it matters most. Shops draw $41.99 as a large 41 and a small raised 99 and hide the point, and
  // 4199 would be another price. 10⁶ is not 106. But 0.93 and a smaller 644006 on the same line are one number.
  let last = null;
  const POWER = /^\s*[-−+]?\d{1,4}\s*$/;
  function joint(n) { try { return seam(n); } catch { return ' '; } }
  const inTag = (n, tag) => { const p = parent(n); return !!p && !!p.closest(tag); };
  function seam(n) {
    const was = last;
    last = n;
    if (!was || !alive(was) || upOf(was) === upOf(n) || ownerOf(was) !== ownerOf(n)) return '';
    const g = ownerOf(n).createRange(), end = was.data.length, digits = /\d\s*$/.test(was.data) && /^\s*\d/.test(n.data);
    if (digits) {
      g.setStart(was, end); g.setEnd(n, 0);
      const hid = g.toString().trim();
      if (hid === '.' || hid === ',') return hid;
    }
    if (/\s$/.test(was.data) || /^\s/.test(n.data)) return '';
    g.setStart(was, end - 1); g.setEnd(was, end);
    const a = [...g.getClientRects()].at(-1);
    g.setStart(n, 0); g.setEnd(n, 1);
    const b = g.getClientRects()[0];
    if (!a || !b) return '';
    const size = Math.max(a.height, b.height), raised = b.height < a.height * .92 && a.bottom - b.bottom > size * .15;
    if (/\d[\dA-Fa-f]*$/.test(was.data) && /^\s*\d/.test(n.data) && inTag(n, 'sub') && !inTag(was, 'sub')) return '_'; // 92₁₀ is not 9210
    if (raised && POWER.test(n.data) && /[\p{L}\d)]$/u.test(was.data)) return inTag(n, 'sup') && !cents(n, n.data) ? '^' : digits ? ' ' : '';
    if (Math.max(a.top, b.top) > Math.min(a.bottom, b.bottom)) return ' ';
    return Math.max(b.left - a.right, a.left - b.right) > Math.max(1.5, size * (digits ? .2 : .1)) ? ' ' : ''; // large letters stand further apart
  }
  function cents(n, raised) { // $19 and a raised 99, but not 10¹²
    if (!/^\s*\d\d\s*$/.test(raised)) return false;
    let box = n;
    for (let i = 0; i < 3 && upOf(box); i++) box = upOf(box);
    const g = ownerOf(n).createRange();
    g.setStart(box, 0); g.setEnd(n, 0);
    return /([$€£¥₹]|\b(Rs|NPR|USD|EUR|GBP|INR)\.?)\s*\d[\d,]*\s*$/.test(g.toString());
  }

  // Every word inside an element that a person can see. Words that stand for a picture are none, so they only help out.
  const INSIDE = 'a[href], button, input:not([type=hidden]), select, textarea, summary, [role=button], [role=link], [role=checkbox], [role=switch], [role=radio], [role=tab], [role=menuitem], [role=option]';
  let letters = false;
  function seen(e, whole = true) {
    const out = [];
    let size = 0;
    [letters, last] = [false, null];
    (function go(n) {
      if (size > 8000) return;
      if (n.nodeType === 3) { const p = parent(n); if (n.data.trim() && p && legible(p) && !away(p) && styleOf(p).visibility === 'visible') { const j = joint(n); if (/[.,]/.test(j)) while (out.length && !String(out.at(-1)).trim()) out.pop(); out.push(j, n.data); size += n.data.length; letters = true; } else if (!n.data.trim()) out.push(' '); return; }
      if (isForm(n)) { for (const c of kidsOf(n)) go(c); return; }
      if (n.nodeType !== 1 || SKIP.has(n.tagName)) return;
      if (n !== e && (['INPUT', 'TEXTAREA', 'SELECT'].includes(n.tagName) || n.isContentEditable)) return; // what somebody typed is not a name
      if (n !== e && !whole && n.matches(INSIDE)) return; // it says its name itself
      const s = styleOf(n);
      if (!drawn(n, s) || cutOff(n, s)) return;
      const icon = pictured(n);
      if (icon) out.push([icon]);
      if (n.tagName === 'IMG') return;
      const block = !s.display.startsWith('inline') || n.tagName === 'BR' || n.namespaceURI !== 'http://www.w3.org/1999/xhtml';
      if (block) out.push(' ');
      for (const c of children(n)) go(c);
      if (block) out.push(' ');
    })(e);
    const text = squeeze(out.filter(x => typeof x === 'string').join('')).trim(), low = text.toLowerCase();
    return squeeze(out.map(x => typeof x === 'string' ? x : !letters || (x[0].length <= 60 && !low.includes(x[0].toLowerCase())) ? ` ${x[0]} ` : ' ').join('')).trim();
  }

  // What a picture is called.
  const pictured = n => {
    const t = tagOf(n);
    if (t === 'IMG') return squeeze(attr(n, 'alt') || '').trim().replace(/^(true|false|null|undefined|image|img)$/i, '');
    if (t === 'svg') { const own = [...kidsOf(n)].find(c => tagOf0(c) === 'title'); return squeeze(attr(n, 'aria-label') || (own && own.textContent) || '').trim(); }
    return attr(n, 'role') === 'img' ? squeeze(attr(n, 'aria-label') || '').trim() : '';
  };
  const tagOf0 = n => n.nodeType === 1 ? tagOf(n) : '';

  const byId = (e, ids) => (ids || '').split(/\s+/).map(i => i && e.getRootNode().getElementById && e.getRootNode().getElementById(i)).filter(Boolean).map(x => squeeze(x.textContent || slotted(x)).trim()).join(' ');
  const slotted = x => [...x.querySelectorAll('slot')].flatMap(s => [...s.assignedNodes({ flatten: true })]).map(n => n.textContent).join(' '); // words that stand in the page and are shown in a part of its own

  function named(e, kind, whole = true) {
    const digits = t => t.replace(/[^\p{L}\d]/gu, ''), extra = [e.getAttribute('aria-label'), byId(e, e.getAttribute('aria-labelledby')), e.getAttribute('title')];
    let text = '', made = false;
    if (kind === 'field' || kind === 'choice' || kind === 'check' || kind === 'file') {
      text = [...(e.labels || [])].map(l => seen(l)).join(' ').trim();
      if (!text && kind === 'check' && e.tagName !== 'INPUT') text = seen(e);
      extra.push(e.placeholder, e.getAttribute('data-placeholder'), e.name);
      if (kind === 'check' && (e.type === 'radio' || /radio/.test(attr(e, 'role') || ''))) { const g = group(e); if (g) extra.unshift(`${g} ${text || extra.find(x => x && x.trim()) || ''}`); }
    } else if (e.tagName === 'INPUT') text = e.type === 'image' ? e.alt : e.value || (e.type === 'submit' && !extra.some(x => x && x.trim()) ? 'Submit' : '');
    else { text = seen(e, whole); made = !letters; }
    if (/^\d{1,2}(\s|$)/.test(text) && text.length < 24 && !extra.some(x => x && x.trim())) { // a day, perhaps with its price, whose date stands inside it or on its box: 15, “Friday, January 15, 2027”
      const day = [...e.querySelectorAll('[aria-label]')].slice(0, 4).concat(e.closest('[role=gridcell], td') || []).map(x => attr(x, 'aria-label') || '').find(x => x.length < 60 && x.split(/\D+/).includes(parseInt(text, 10) + '') && /\p{L}/u.test(x));
      if (day) extra.push(day);
    }
    const other = extra.find(x => x && x.trim());
    if (text && other && !/[\p{L}\p{N}]/u.test(text) && /[\p{L}\p{N}]/u.test(other)) text = ''; // a cross or an arrow that is called “Close” or “Next month”
    if (text && made && other) text = squeeze(other).trim(); // the page's own word for a control goes before that for the picture in it
    // “(2,194)” beside five drawn stars is called “4.7 out of 5 stars, 2194 reviews”. A day of a calendar is clear enough.
    if (text && other && !/\p{L}/u.test(text) && !/^\d{1,2}$/.test(text) && /\p{L}/u.test(other) && digits(other).includes(digits(text))) text = squeeze(other).trim();
    if (text) return { n: cut(text, 8000), pic: made, a: other && squeeze(other).trim().toLowerCase() !== text.toLowerCase() ? cut(squeeze(other).trim(), 200) : '' };
    if (other) return { n: cut(squeeze(other).trim(), 160), pic: true, a: '' };
    const sign = kind === 'button' || kind === 'thing' ? iconName(e) : '';
    return { n: sign, pic: true, a: sign && 'a guess from its icon' };
  }

  // A cross, a loupe, a dustbin or three bars without a word: what the page's own code calls the icon, when that is plain.
  const SIGNS = [['Close', /\b(close|dismiss|times|xmark)\b/], ['Search', /\b(search|magnif\w*|loupe)\b/], ['Menu', /\b(hamburger|burger|bars|toggler)\b/], ['Next', /\bnext\b/], ['Previous', /\bprev(ious)?\b/], ['Delete', /\b(trash|delete|dustbin)\b/]];
  function iconName(e) {
    if (e.type === 'submit' && e.form) return '';
    const about = [e, ...[...e.querySelectorAll('*')].slice(0, 6)].map(x => ['class', 'id', 'alt', 'data-icon', 'data-lucide', 'data-testid', 'href', 'xlink:href'].map(k => attr(x, k) || '').join(' ')).join(' ');
    const words = about.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[^A-Za-z]+/g, ' ').toLowerCase(), found = SIGNS.filter(([, r]) => r.test(words));
    return found.length === 1 ? found[0][0] : '';
  }

  // What a set of round buttons is about: “Width” for Standard and Wide.
  function group(e) {
    const g = e.closest('fieldset, [role=radiogroup], [role=group]');
    if (!g) { // the words just above all of them
      const all = [...docOf(e).querySelectorAll('input[type=radio]')].filter(x => x.name === e.name && x.form === e.form);
      let box = parent(e);
      while (box && !all.every(x => box.contains(x))) box = parent(box);
      for (let i = 0; box && i < 6 && all.length > 1; i++, box = parent(box)) {
        const above = box.previousElementSibling;
        if (above && isSeen(above) && !above.querySelector(INSIDE)) { const w = seen(above); return w.length <= 60 ? w : ''; }
        if (above) return '';
      }
      return '';
    }
    const legend = tagOf(g) === 'FIELDSET' && [...kidsOf(g)].find(c => tagOf0(c) === 'LEGEND');
    return cut(squeeze(attr(g, 'aria-label') || byId(g, attr(g, 'aria-labelledby')) || (legend ? legend.textContent : '')).trim(), 80);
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
    if (/^(slider|spinbutton)$/.test(attr(e, 'role') || '') && e.tagName !== 'INPUT') return 'range';
    return ['date', 'time', 'datetime-local', 'month', 'week', 'color', 'range', 'number', 'email', 'tel', 'url'].includes(e.type) ? e.type : 'text';
  }

  const holds = e => e.isContentEditable ? squeeze(e.innerText).trim() : e.value || attr(e, 'aria-valuetext') || attr(e, 'aria-valuenow') || '';

  const PRIVATE = new Set(['password', 'card', 'secret']);
  const isInput = x => x.tagName === 'TEXTAREA' || (x.tagName === 'INPUT' && !['hidden', 'submit', 'button', 'reset', 'image', 'checkbox', 'radio'].includes(x.type));

  function describe(e, kind, whole = true) {
    const c = { r: number(e), k: kind, ...named(e, kind, whole) }, role = attr(e, 'role') || '';
    if ((kind === 'button' || kind === 'link') && glass(e)) { // the person reads the words of the drawn button below, so they belong to its name
      const words = seen(parent(e), false), own = c.n.toLowerCase(), low = words.toLowerCase();
      if (!own.includes(low)) c.n = !own || low.includes(own) ? words : cut(`${c.n} (${words})`, 8000);
    }
    if (kind === 'link') {
      const h = e.getAttribute('href').trim();
      if (h.startsWith('#') && h.length > 1) [c.k, c.h] = ['jump', e.href];
      else if (!h || h.startsWith('#') || /^javascript:/i.test(h)) c.k = 'button';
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
      c.v = PRIVATE.has(c.t) ? (v ? '(filled in)' : '') : cut(squeeze(v), 8000); // what stands in a private field never leaves the page
      if (role === 'combobox' && attr(e, 'aria-expanded') === 'true') c.list = true;
      const hint = squeeze(e.placeholder || attr(e, 'data-placeholder') || '').trim();
      if (hint && !v && !c.n.toLowerCase().includes(hint.toLowerCase())) c.hint = cut(hint, 200);
      if (c.t === 'range' && (attr(e, 'max') || attr(e, 'aria-valuemax'))) c.v += ` (${attr(e, 'min') || attr(e, 'aria-valuemin') || 0} to ${attr(e, 'max') || attr(e, 'aria-valuemax')})`;
    }
    if (c.k === 'file') c.v = [...(e.files || [])].map(f => f.name).join(', ');
    if (c.k === 'check') {
      c.v = e.indeterminate || attr(e, 'aria-checked') === 'mixed' ? 'partly' : (e.checked ?? attr(e, 'aria-checked') === 'true') ? 'on' : 'off';
      if (e.type === 'radio' || /radio/.test(role)) c.t = 'radio';
      if (e.type === 'radio' && e.value && e.value !== 'on' && !c.n.toLowerCase().includes(e.value.toLowerCase())) {
        const same = [...docOf(e).querySelectorAll('input[type=radio]')].find(x => x !== e && x.name === e.name && x.form === e.form);
        if (same && squeeze([...(same.labels || [])].map(l => l.textContent).join(' ')).trim() === squeeze([...(e.labels || [])].map(l => l.textContent).join(' ')).trim()) c.n = `${c.n} ${cut(e.value, 40)}`.trim();
      }
    }
    if (c.k === 'button' && attr(e, 'aria-pressed')) c.v = attr(e, 'aria-pressed') === 'true' ? 'on' : 'off';
    if (c.k === 'choice') {
      c.v = [...e.selectedOptions].map(o => squeeze(o.text).trim()).join(', ');
      c.o = [...e.options].slice(0, 60).map(o => cut(squeeze(o.text).trim(), 60));
      if (e.options.length > 60) c.more = e.options.length - 60;
    }
    if (e.disabled || e.getAttribute('aria-disabled') === 'true' || (/^\d{1,2}\b/.test(c.n) && attr(e.closest('[role=gridcell], td') || e, 'aria-disabled') === 'true')) c.d = true;
    if (e.readOnly) c.ro = true;
    if (e.getAttribute('aria-expanded')) c.open = e.getAttribute('aria-expanded') === 'true';
    else if (tagOf(e) === 'SUMMARY' && upOf(e) && tagOf(upOf(e)) === 'DETAILS') c.open = upOf(e).open;
    if (attr(e, 'aria-selected') === 'true' || /^(true|page|step|date|time|location)$/.test(attr(e, 'aria-current') || '')) c.now = true;
    if (c.k === 'field' || c.k === 'choice' || c.k === 'check' || c.k === 'file') {
      if (e.required || attr(e, 'aria-required') === 'true') c.must = true;
      if (attr(e, 'aria-invalid') === 'true') c.bad = true;
    }
    return c;
  }

  // Pages draw boxes and lists of their own. The real one then lies over them, clear as glass, or it is out of sight and only its label is there to press.
  const isSeen = e => { const s = styleOf(e); return shown(e, s) && s.visibility === 'visible'; };
  function glass(e) {
    const s = styleOf(e), up = parent(e);
    if (!/^(INPUT|SELECT|BUTTON|A)$/.test(tagOf(e)) || parseFloat(s.opacity) >= .1 || s.visibility !== 'visible' || s.pointerEvents === 'none') return false;
    const r = boxOf(e);
    if (r.width <= 3 || r.height <= 3 || !up || !isSeen(up)) return false;
    // A button of glass lies over the drawn one and fills it. Others only show up when the mouse comes near.
    return tagOf(e) === 'SELECT' || /^(checkbox|radio|file|range)$/.test(e.type) || (fills(e, up) && seen(up, false).length > 0);
  }
  const fills = (e, box) => { const a = boxOf(e), b = boxOf(box), w = Math.min(a.right, b.right) - Math.max(a.left, b.left), h = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top); return w > 0 && h > 0 && w * h >= .7 * b.width * b.height; };
  const labelOf = e => [...(e.labels || [])].find(l => { const b = boxOf(l); return b.width > 3 && b.height > 3 && isSeen(l); });
  const standIn = e => isSeen(e) || glass(e) ? e : labelOf(e) || e;

  const children = e => isForm(e) ? kidsOf(e) : e.shadowRoot ? e.shadowRoot.childNodes : e.tagName === 'SLOT' && e.assignedNodes().length ? e.assignedNodes() : e.childNodes;

  function inside(f) { // the document of a frame, when it belongs to the same site as the page
    try { const d = f.contentDocument; return d && d.body && d.defaultView ? d : null; } catch { return null; }
  }

  // -- reading ------------------------------------------------------------------------------------------------------------

  const NAMED = new Set(['field', 'choice', 'check', 'file']); // their labels are their names

  function look(limit) {
    round++;
    const told = new Set();
    const lines = [], frames = [], hidden = [], torn = [], began = performance.now();
    let line = [], pad = 0, broke = -1, row = null, few = null, size = 0, dark = 0, full = false, zone = '', cage = false, aside = null;
    const page = { password: false, card: false, secret: false, loose: false };

    const flush = kind => {
      while (typeof line[0] === 'string' && !line[0].trim()) line.shift();
      while (typeof line.at(-1) === 'string' && !line.at(-1).trim()) line.pop();
      // The days of a calendar and the pages of a list stand side by side, each in a box of its own.
      const tiny = !kind && line.length > 0 && line.every(x => typeof x === 'string' ? !x.trim() : (x.k === 'thing' || x.k === 'button') && x.n.length > 0 && x.n.length <= 3);
      const wee = !kind && !pad && !zone && line.length === 1 && typeof line[0] === 'string' && line[0].trim().length <= 2; // a word drawn letter by letter, each in a box of its own
      if (tiny && row && row.length < 14) row.push(' ', ...line);
      else if (wee && few && few[0].length < 90) few[0] = `${few[0].trimEnd()} ${line[0].trim()}`;
      else if (line.length) { lines.push(kind || zone || pad ? [{ is: kind || '', z: zone, pad: Math.min(pad, 60) }, ...line] : line); row = tiny && !zone ? line : null; }
      if (line.length) few = wee ? few || line : null;
      [line, pad, broke] = [[], 0, -1];
    };
    const say = text => {
      size += text.length;
      if (typeof line.at(-1) === 'string') line[line.length - 1] = squeeze(line.at(-1) + text); else line.push(squeeze(text));
    };
    // In program code, poems and many messages the line breaks of the text itself are shown, and in code the blanks in front count too.
    const lined = s => /^(pre|break)/.test(s.whiteSpace) || /preserve|break/.test(s.whiteSpaceCollapse || '');
    const wide = text => /^[ \t\u00a0]*/.exec(text)[0].replace(/\t/g, '    ').length;
    const onward = () => { if (broke < 0) return; const p = broke; flush(); pad = p; last = null; }; // the break is made when something follows it
    const sayLines = text => text.split(/\r?\n/).forEach((part, i) => {
      if (i) broke = 0;
      if (!part.trim()) { if (broke >= 0) broke += wide(part); else if (part && line.length) say(' '); return; }
      if (broke >= 0) { broke += wide(part); onward(); } else if (!line.length) pad = wide(part);
      say(part);
    });
    const unseen = n => { // kept apart, only to notice text that was hidden for an AI to find
      if (dark > 20000) return;
      const t = squeeze(String(isForm(n) ? '' : n.textContent || '')).trim();
      if (t.length > 12) { hidden.push(t.slice(0, 4000)); dark += Math.min(t.length, 4000); }
    };

    // A control takes its place in the line.
    const put = (n, s, kind, whole = true, large = false, at = n) => {
      if (told.has(n)) return;
      last = null;
      told.add(n);
      const c = describe(n, kind, whole);
      if (PRIVATE.has(c.t)) { page[c.t] = true; if (!c.own) page.loose = true; }
      if (c.k === 'thing' && !c.n && !small(n)) return;
      if (large) { c.large = true; c.n = cut(c.n, 160); }
      const block = !s.display.startsWith('inline') && c.k !== 'link';
      onward();
      size += (c.n || '').length + 12;
      if (large || (block && !['flex', 'table-cell'].includes(s.display) && !/^(BUTTON|INPUT|LABEL)$/.test(tagOf(at)))) flush();
      line.push(c);
      last = lastWords(n);
    };
    const lastWords = n => { if (isForm(n) || /^(INPUT|SELECT|TEXTAREA)$/.test(tagOf(n))) return null; const w = docOf(n).createTreeWalker(n, 4); let l = null; for (let x = w.lastChild(); x; x = w.lastChild()) l = x; while (l && !l.data.trim()) l = w.previousNode(); return l && l.nodeType === 3 ? l : null; };
    // What is drawn as a button around the one real button in it: only the real one counts, with the words that are drawn.
    const drawnAround = n => {
      const all = n.querySelectorAll(INSIDE);
      if (all.length !== 1 || !fills(all[0], n) || /^(field|choice)$/.test(kindOf(all[0], styleOf(all[0])))) return null;
      return isSeen(all[0]) || glass(all[0]) ? all[0] : null;
    };
    // Something without a name that reacts to the mouse is a button when it is as large as one.
    const small = n => { const b = boxOf(n); return b.width >= 12 && b.width <= 90 && b.height >= 12 && b.height <= 90 && !!(n.querySelector('svg, img, i') || styleOf(n).backgroundImage !== 'none' || tagOf(n) === 'IMG'); };
    const nested = (x, top) => { for (let p = parent(x); p && p !== top; p = parent(p)) if (p.matches && !isForm(p) && p.matches(INSIDE)) return true; return false; };

    // Menus and the foot of a page are marked, so that a reader can leave them out. Lists of pages and steps are no menus.
    const zoneOf = n => {
      const t = tagOf(n), role = attr(n, 'role');
      if ((t === 'NAV' || role === 'navigation') && !/pag|crumb|step/i.test((attr(n, 'aria-label') || '') + ' ' + (attr(n, 'class') || ''))) return 'menu';
      if ((t === 'FOOTER' || role === 'contentinfo') && !n.closest('article, main, [role=main], li, section')) return 'foot';
      return '';
    };

    // One odd part of a page must not cost all of it. It is said that something is missing there.
    function go(n, depth) {
      try { walk(n, depth); } catch (e) {
        torn.push(String(e && e.message || e).slice(0, 200));
        try { unseen(n); } catch { }
        flush(); lines.push(['(a part of the page that could not be read)']);
      }
    }
    function walk(n, depth) {
      if (size > limit || depth > 400 || performance.now() - began > 15000) { full = true; return; }
      if (n.nodeType === 3) {
        const p = parent(n), rows = p && (broke >= 0 || /\n/.test(n.data) || !line.length) && lined(styleOf(p));
        if (!n.data.trim()) { if (rows) sayLines(n.data); else if (line.length) say(' '); return; }
        if (cage || (p && (styleOf(p).visibility !== 'visible' || away(p) || !legible(p)))) unseen(n); else { const j = joint(n), at = line.length - 1; if (/[.,]/.test(j) && typeof line[at] === 'string') line[at] = line[at].trimEnd(); if (j && !/\^$/.test(line[at])) say(j); if (rows) sayLines(n.data); else say(n.data); }
        return;
      }
      if (n.nodeType === 8) { if (dark < 20000 && n.data.length > 12) { hidden.push(n.data.slice(0, 2000)); dark += Math.min(2000, n.data.length); } return; }
      if (n.nodeType !== 1 && !(n instanceof Element) || SKIP.has(tagOf(n)) || n === aside) return;
      const s = styleOf(n), t = tagOf(n);
      if (s.display === 'none' || !drawn(n, s)) { if (s.display !== 'none' && glass(n)) put(n, s, kindOf(n, s)); else unseen(n); return; }
      // What is cut off by a box is gone, except parts that are placed by another box further up.
      if (cage && /absolute|fixed/.test(s.position)) { const was = cage; cage = false; try { go(n, depth); } finally { cage = was; } return; }
      if (!cage && cutOff(n, s)) {
        if (s.position !== 'static' || s.clipPath !== 'none' || !n.firstElementChild) { unseen(n); return; }
        cage = true;
        try { for (const c of children(n)) go(c, depth + 1); } finally { cage = false; }
        return;
      }
      if ((cage || away(n)) && (kindOf(n, s) || /^(IMG|VIDEO|svg|IFRAME)$/.test(t))) { unseen(n); return; }
      if (!zone && !isForm(n)) {
        const z = zoneOf(n);
        if (z) { flush(); zone = z; try { go(n, depth); flush(); } finally { zone = ''; } return; }
      }
      if (t === 'FORM') { flush(); for (const c of kidsOf(n)) go(c, depth + 1); flush(); return; }
      const kind = kindOf(n, s);
      if (!kind && (t === 'IMG' || t === 'VIDEO' || t === 'svg')) {
        const a = t === 'VIDEO' ? attr(n, 'aria-label') || attr(n, 'title') : pictured(n);
        if (a && a.trim()) say(` (picture: ${cut(squeeze(a).trim(), 120)}) `);
        if (t === 'svg') { say(' '); for (const c of kidsOf(n)) go(c, depth + 1); say(' '); } // a chart has words too
        return;
      }
      if (t === 'BR') { flush(); return; }
      if (t === 'SUP') {
        const w = squeeze(n.textContent || '').trim(), note = /^\[?\s*(\w{1,4}|\W)\s*\]?$/.exec(w), a = note && n.querySelector('a[href]');
        if (a && isSeen(a)) { const c = describe(a, 'link'); c.n = '^' + note[1]; size += 6; line.push(c); return; } // the number of a footnote
        if (POWER.test(w) && line.length && !cents(n, w)) say('^'); // 10⁶ is not 106
      }
      if (t === 'IFRAME' || t === 'FRAME') {
        const r = n.getBoundingClientRect(), d = inside(n);
        if (r.width < 40 || r.height < 20) return;
        flush();
        if (d) { go(d.body, depth + 1); flush(); }
        else { const h = siteOf(n); frames.push(h); line.push({ frame: h }); flush(); }
        return;
      }
      const real = kind === 'thing' ? drawnAround(n) : null;
      if (real) {
        put(real, s, kindOf(real, styleOf(real)));
        const words = seen(n, false), c = line.at(-1);
        if (words && !(c && c.n && c.n.toLowerCase().includes(words.toLowerCase()))) say(' ' + words);
        return;
      }
      if (kind) {
        const more = !isForm(n) && n.querySelector(INSIDE), native = /^(A|BUTTON|INPUT|SELECT|TEXTAREA|SUMMARY)$/.test(t);
        if (s.visibility === 'visible') {
          // A card or a row that is a button as a whole: it gets a number, and what is in it is said like the rest of the page.
          const words = native && t !== 'A' && t !== 'BUTTON' ? 0 : (n.textContent || '').length;
          const brief = more && !native && seen(n).length <= 60 && ![...n.querySelectorAll('input:not([type=hidden]), select, textarea')].some(x => isSeen(x) || glass(x)) ? seen(n) : '';
          if (brief) {
            const inner = [...n.querySelectorAll(INSIDE)].filter(x => !nested(x, n));
            if (inner.some(x => isSeen(x) && seen(x).toLowerCase() === brief.toLowerCase())) { for (const c of children(n)) go(c, depth + 1); return; } // the box around a link is no button of its own
            put(n, s, kind);
            for (const x of inner) go(x, depth + 1);
            return;
          }
          const large = !NAMED.has(kind) && ((more && !native) || (words > (native ? 400 : 120) && !!n.querySelector('p, h1, h2, h3, h4, h5, h6, li, table, div')));
          put(n, s, kind, !more, large);
          if (!large) { if (more && !NAMED.has(kind)) for (const x of n.querySelectorAll(INSIDE)) if (!nested(x, n)) go(x, depth + 1); return; }
        }
      }
      if (t === 'LABEL' && n.control && NAMED.has(kindOf(n.control, styleOf(n.control)))) { // its words are the name of the control
        if (!isSeen(n.control) && !glass(n.control)) put(n.control, s, kindOf(n.control, styleOf(n.control)), true, false, n); // only the label can be seen, so it stands for the box
        for (const x of n.querySelectorAll(INSIDE)) if (!nested(x, n) && !told.has(x)) go(x, depth + 1);
        return;
      }
      const h = /^H([1-6])$/.exec(t) || (n.getAttribute('role') === 'heading' && [0, n.getAttribute('aria-level') || 2]);
      const cell = t === 'TD' || t === 'TH', block = !cell && !s.display.startsWith('inline') && s.display !== 'contents' && !(/absolute|fixed/.test(s.position) && away(n));
      if (block || h) flush();
      if (cell && line.length) say(' | ');
      for (const c of children(n)) go(c, depth + 1);
      if (/^(TIME|RELATIVE-TIME)$/.test(t)) { // “last week” is worth more with its date
        const at = /^\d{4}-\d\d-\d\d/.exec(attr(n, 'datetime') || ''), said = n.shadowRoot ? n.shadowRoot.textContent : n.textContent;
        if (at && !/\d{4}|\b\d{1,2}[ .\/]+\p{L}{3}|\p{L}{3,}\.? \d{1,2}\b/u.test(said || '')) say(` (${at[0]})`);
      }
      if (h) flush('h' + h[1]); else if (t === 'LI') flush('li'); else if (block) flush();
    }
    // What lies over the whole page, such as a notice or a dialog, comes first: nothing below it can be pressed before.
    const over = front();
    if (over) { lines.push(['(this lies in front of the page:)']); go(over, 0); flush(); lines.push(['(and behind it:)']); aside = over; }
    go(document.body || document.documentElement, 0);
    flush();

    // Words in a field are often marked by the page or by typing, so that says nothing about the person.
    const picked = isInput(document.activeElement || document.body) ? '' : squeeze(String(getSelection() || '')).trim();
    return {
      doc, title: cut(document.title, 200), lang: document.documentElement.lang || '', lines, frames, hidden: hidden.join('\n'), torn: torn.join('\n'), full, half: document.readyState === 'loading', picked: picked.slice(0, 4000),
      ...page, below: Math.round(room(1) / Math.max(1, innerHeight) * 10) / 10,
    };
  }

  // A dialog or a notice behind which nothing can be reached.
  function front() {
    const w = innerWidth, h = innerHeight, hit = (x, y) => deepest(document, x, y);
    const fixed = e => { let f = null; for (let n = e; n && n !== document.body; n = parent(n)) if (styleOf(n).position === 'fixed' || (tagOf(n) === 'DIALOG' && n.matches(':modal'))) f = n; return f; };
    // Where the page itself would be: near the four corners and in the middle. All of them belong to the same few boxes, or some of the page is free.
    const spots = [[.5, .5], [.04, .3], [.96, .3], [.04, .9], [.96, .9]].map(([x, y]) => hit(w * x, h * y));
    if (!spots.every(e => e && fixed(e))) return null;
    const said = [...document.querySelectorAll('dialog[open], [aria-modal="true"], [role=dialog], [role=alertdialog]')].filter(e => { if (!isSeen(e)) return false; const b = boxOf(e); return b.width > 60 && b.height > 40 && b.right > 0 && b.bottom > 0 && b.left < w && b.top < h; });
    const all = (document.body.textContent || '').length;
    // Of dialogs in dialogs the outer one, and of two beside each other the one that can be reached.
    const top = said.filter(e => !said.some(o => o !== e && o.contains(e))).filter(e => { const b = boxOf(e), x = Math.min(w - 2, Math.max(1, b.left + b.width / 2)), y = Math.min(h - 2, Math.max(1, b.top + Math.min(b.height, h) / 2)); return within(hit(x, y), e); }).at(-1) || fixed(spots[0]);
    return top && (top.textContent || '').trim() && (top.matches('dialog, [aria-modal="true"]') || (top.textContent || '').length * 2 < all) ? top : null;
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

  // Whether a place belongs to a control. A press on its label counts, but not on a link in the label.
  const reaches = (hit, e) => within(hit, e) || [...(e.labels || [])].some(l => within(hit, l) && !(hit.closest('a[href], button') && within(hit.closest('a[href], button'), l)));

  const aimed = new Map(); // where each control was last
  const siteOf = frame => { try { return new URL(frame.src).hostname; } catch { return ''; } };
  function aim(r, move) {
    round++;
    const e = find(r);
    if (!e) return { why: 'gone' };
    const t = standIn(e), s = styleOf(e), c = describe(e, kindOf(e, s) || 'thing', !e.querySelector(INSIDE));
    if (move) { const b = boxOf(t), v = docOf(t).defaultView; if (typeof move === 'string' || b.top < 0 || b.left < 0 || b.bottom > v.innerHeight || b.right > v.innerWidth || docOf(t) !== document) t.scrollIntoView({ block: move === 'high' ? 'start' : 'center', inline: 'nearest', behavior: 'instant' }); if (move === 'high' && boxOf(t).top < 140) docOf(t).defaultView.scrollBy({ top: -140, behavior: 'instant' }); }
    if (!isSeen(t) && !glass(t)) return { ...c, why: 'hidden' };
    const d = docOf(t), v = d.defaultView, [ox, oy] = corner(d);
    watch(d);
    for (const b of [...t.getClientRects(), boxOf(t)]) {
      const l = Math.max(b.left, 0), t = Math.max(b.top, 0), right = Math.min(b.right, v.innerWidth), low = Math.min(b.bottom, v.innerHeight);
      if (right - l < 2 || low - t < 2) continue;
      for (const [fx, fy] of [[.5, .5], [.25, .5], [.75, .5], [.5, .25], [.5, .75]]) {
        const x = l + (right - l) * fx, y = t + (low - t) * fy, hit = deepest(d, x, y);
        if (hit && reaches(hit, e)) { aimed.set(r, [x + ox, y + oy]); return { ...c, x: x + ox, y: y + oy }; }
      }
    }
    // What lies over it, by its first words and its buttons.
    const b = boxOf(t), hit = deepest(document, Math.min(innerWidth - 1, Math.max(0, b.left + b.width / 2 + ox)), Math.min(innerHeight - 1, Math.max(0, b.top + b.height / 2 + oy)));
    let box = front();
    for (let n = hit; !box && n && n !== document.body && !within(t, n); n = parent(n)) if (/fixed|absolute|sticky/.test(styleOf(n).position)) box = n;
    return { ...c, why: 'covered', by: box ? { n: cut(seen(box, false), 160), rs: pressable(box).slice(0, 6).map(number), f: strange(hit) } : null };
  }

  // A part from another site that lies in front: right here, or as a box in the middle of a darkened page.
  function strange(hit) {
    const top = f => { const b = boxOf(f); return b.width > 150 && b.height > 80 && deepest(document, b.left + b.width / 2, b.top + b.height / 2) === f; };
    const f = [hit, ...(hit ? [...document.querySelectorAll('iframe, frame')].slice(0, 50).filter(x => /fixed|absolute/.test(styleOf(x).position + (parent(x) ? styleOf(parent(x)).position : '')) && top(x)) : [])].find(x => x && /^I?FRAME$/.test(tagOf(x)) && !inside(x));
    return f ? siteOf(f) || '?' : '';
  }

  // The buttons in a notice, also those that are only a drawn cross.
  const pressable = box => { const all = [...box.querySelectorAll('*')].slice(0, 600).filter(x => !isForm(x) && kindOf(x, styleOf(x)) && isSeen(x)); return all.filter(x => !all.some(y => y !== x && x.contains(y))); };

  // What a person sees around a control: its dialog or its form, or else the smallest part of the page that says more than the
  // control does. And which buttons the Enter key may stand for.
  function around(r) {
    round++;
    const e = find(r);
    if (!e) return null;
    const said = n => seen(n, false), up = (n, what) => Element.prototype.closest.call(n, what);
    const presses = n => /^(submit|image)$/.test(n.type || '') && /^(BUTTON|INPUT)$/.test(tagOf(n));
    const label = n => { const b = describe(n, 'button'); return `${b.n} ${b.a || ''}`.trim(); };
    const form = e.form || (e.closest && e.closest('form'));
    let box = null, own = seen(standIn(e), false).length;
    for (let n = parent(e), last = null; n && n !== document.body && n !== docOf(e).body; last = n, n = parent(n)) {
      if (n === form || /^(dialog|alertdialog)$/.test(attr(n, 'role') || '') || tagOf(n) === 'DIALOG' || attr(n, 'aria-modal') === 'true') { box = n; break; }
      const long = squeeze((!isForm(n) && n.textContent) || '').length;
      if (long > 20000 || (!form && last && said(n).length > 1500)) { box = box || last; break; }
      if (!form && !box && said(n).length > own + 20 && !up(n, '[role=dialog], [role=alertdialog], [aria-modal="true"], dialog')) box = n;
    }
    box = box || form || parent(e) || e;
    const go = form && [...fieldsOf(form)].find(presses);
    const near = go ? [go] : [...Element.prototype.querySelectorAll.call(box, 'button, input, [role=button]')].filter(x => kindOf(x, styleOf(x)) === 'button' && isSeen(x)).slice(0, 12);
    return { t: said(box), b: near.map(label), sure: !!go };
  }

  // What a field for files takes: one, several or a whole folder.
  const takes = r => { const e = find(r); return !e || e.type !== 'file' ? null : e.webkitdirectory ? 'folder' : e.multiple ? 'several' : 'one'; };
  const element = r => find(r);

  // Some fields open a larger one over themselves as soon as they are clicked. The keyboard is then there, and the words belong there.
  function instead(r) {
    const f = focused(), p = aimed.get(r);
    if (!f || f.k !== 'field' || f.r === r || !p) return null;
    const e = find(f.r), b = boxOf(e), [ox, oy] = corner(docOf(e));
    return p[0] > b.left + ox - 24 && p[0] < b.right + ox + 24 && p[1] > b.top + oy - 24 && p[1] < b.bottom + oy + 24 ? f : null;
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
      if (k) return describe(n, k, !n.querySelector(INSIDE));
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
    if (!e || !l.at || l.at.nodeType !== 1 || !reaches(l.at, e)) return { x: l.x, y: l.y, on: false };
    const [ox, oy] = corner(docOf(e)), now = deepest(docOf(e), l.x - ox, l.y - oy); // some things run away as soon as the mouse is there
    return { x: l.x, y: l.y, on: !!now && reaches(now, e) };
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

  // Whether a field holds what was typed. Many fields give it another form, such as a phone number, so it only has to hold something.
  const kept = (r, text) => { const e = find(r); return !!e && (text.trim() ? !!holds(e).trim() : true); };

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
    if (i < 0) i = names.findIndex(n => n.startsWith(want.replace(/…$/, '').trim()));
    if (i < 0 || o[i].disabled) return false;
    e.selectedIndex = i; told(e);
    return true;
  }

  // A frame around the button that a question is about. A page could draw one too, so the words in BeBrow's own bar count.
  let mark = null;
  function point(r, x, y) { // with a place: nothing may move, because the click goes to that place
    unpoint();
    const e = find(r), spot = x !== undefined;
    if (!e) return false;
    if (!spot) standIn(e).scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' });
    const nameless = spot && !kindOf(e, styleOf(e));
    mark = document.createElement('bebrow-mark');
    mark.style.cssText = 'all:initial;position:fixed;pointer-events:none;border:3px solid #d97b06;border-radius:8px;box-shadow:0 0 0 2px #fff,0 0 0 9999px rgba(0,0,0,.12);z-index:2147483647;margin:0;padding:0;background:none;inset:auto;box-sizing:border-box';
    document.documentElement.append(mark);
    const place = () => {
      if (!mark || !e.isConnected) return unpoint();
      const b = nameless ? { left: x - 14, top: y - 14, width: 28, height: 28 } : boxOf(standIn(e)), [ox, oy] = nameless ? [0, 0] : corner(docOf(e));
      Object.assign(mark.style, { left: b.left + ox - 5 + 'px', top: b.top + oy - 5 + 'px', width: b.width + 10 + 'px', height: b.height + 10 + 'px' });
      mark.timer = requestAnimationFrame(place);
    };
    try { mark.popover = 'manual'; mark.showPopover(); } catch { }
    place();
    return true;
  }
  function unpoint() { if (mark) { cancelAnimationFrame(mark.timer); mark.remove(); mark = null; } return true; }

  new MutationObserver(l => { if (l.some(m => m.target.nodeName !== 'BEBROW-MARK' && ![...m.addedNodes, ...m.removedNodes].some(n => n.nodeName === 'BEBROW-MARK'))) changed = performance.now(); }).observe(document, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style', 'hidden', 'open', 'aria-expanded', 'aria-hidden', 'disabled'] });
  const calm = () => { const ready = document.readyState !== 'loading', still = Math.round(performance.now() - changed); return { ready, still, busy: ready && still >= 300 && busy(), bare: ready && still >= 300 && performance.now() < 9000 && bare() }; };
  // Below the menu there is nothing yet: a page that builds itself has only its frame so far.
  function bare() {
    if (![...document.scripts].some(s => s.src)) return false;
    const whole = e => { const b = boxOf(e); return !/^(IMG|VIDEO|CANVAS|IFRAME|FRAME|OBJECT|EMBED|SVG|INPUT|TEXTAREA|PICTURE)$/i.test(tagOf(e)) && b.width > innerWidth * .7 && b.height > innerHeight * .4 && styleOf(e).backgroundImage === 'none' && ![...kidsOf(e)].some(n => n.nodeType === 3 && n.data.trim()); };
    return [.35, .5, .65, .8].every(y => [.2, .35, .5, .65, .8].every(x => { const e = deepest(document, innerWidth * x, innerHeight * y); return !e || e === document.body || e === document.documentElement || whole(e); }));
  }
  // Something on the screen turns or shimmers in the place of what is still to come.
  function busy() {
    const near = e => { const b = boxOf(e); return b.width > 4 && b.height > 4 && b.bottom > 0 && b.top < innerHeight * 1.5 && b.right > 0 && b.left < innerWidth && isSeen(e); };
    if ([...document.querySelectorAll('[aria-busy="true"], include-fragment[src]')].some(near)) return true;
    return document.getAnimations().some(a => { const e = a.effect && a.effect.target; return e && a.playState === 'running' && a.effect.getTiming().iterations === Infinity && /spin|skelet|shimmer|load|placeholder|pulse/i.test(`${attr(e, 'class') || ''} ${a.animationName || ''}`) && near(e); });
  }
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
    const t = standIn(e);
    t.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' });
    const b = boxOf(t), [ox, oy] = corner(docOf(t)), x = Math.max(0, b.left + ox - 4), y = Math.max(0, b.top + oy - 4);
    return { ...all, x, y, w: Math.min(innerWidth, b.right + ox + 4) - x, h: Math.min(innerHeight, b.bottom + oy + 4) - y, sx: scrollX, sy: scrollY };
  }

  const has = e => numbers.has(e);

  globalThis.eyes = { doc, has, look, aim, at, around, takes, element, focused, instead, arrived, ready, kept, clear, put, choose, point, unpoint, calm, scroll, view };
})();
