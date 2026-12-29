// Counts what an AI reads and writes for six tasks, once through BeBrow's connection and once through Playwright's MCP server.
// The steps are fixed, so that both sides decide the same. Needs Node, the .NET SDK and a Chromium:
//     cd connect/bench && npm install --ignore-scripts && CHROMIUM=/path/to/chromium node tasks.mjs
import http from 'node:http';
import { bebrow, playwright, count, cost, text } from './lib.mjs';
import { site, state } from './site.mjs';
const s = http.createServer((q, r) => { let b = ''; q.on('data', d => b += d); q.on('end', () => { const [type, body, st = 200] = site(q, b) ?? ['text/plain', 'nothing here', 404]; r.writeHead(st, { 'content-type': type + '; charset=utf-8' }); r.end(body); }); });
await new Promise(ok => s.listen(0, '127.0.0.1', ok));
const port = s.address().port, sleep = ms => new Promise(r => setTimeout(r, ms));

// Counts what a model reads and writes for one task. "again" is the whole conversation once more for each of its turns.
class Tally {
  constructor(app) { this.app = app; this.new = 0; this.calls = 0; this.again = 0; this.log = ''; }
  async do(name, args) { const said = count(JSON.stringify({ name, arguments: args })); this.again += this.app.definitions + this.new; const r = await this.app.call(name, args); this.new += said + cost(r); this.calls++; this.last = text(r); this.log += `> ${name} ${JSON.stringify(args)}\n${this.last}\n`; return this.last; }
  ref(re) { const m = re.exec(this.last); if (!m) throw new Error(`not found: ${re}\n${this.last.slice(0, 1500)}`); return m[1]; }
}
const F = { first: 'Asha', last: 'Rai', email: 'asha@example.org', phone: '9800000000', size: '3', date: '2027-01-16', notes: 'We bring our own tea.' };
const formOk = () => { const f = state.form; return !!f && Object.entries(F).every(([k, v]) => f[k] === v) && f.lunch === 'on'; };
const tasks = {
  'Find a fact in an article': {
    async b(t) { await t.do('open', { url: 'http://paper.example/1', find: 'bridge metres long' }); },
    async p(t) { await t.do('browser_navigate', { url: 'http://paper.example/1' }); await t.do('browser_find', { text: 'metres long' }); },
    ok: t => t.last.includes('412 metres'),
  },
  'Fill in a form with 8 fields': {
    async b(t) {
      await t.do('open', { url: 'http://club.example/' });
      const n = k => t.ref(new RegExp(`\\[(\\d+) (?:field|choice|check) ${k}[ :]`));
      await t.do('act', { steps: [{ type: F.first, in: n('First name') }, { type: F.last, in: n('Last name') }, { type: F.email, in: n('Email') }, { type: F.phone, in: n('Phone') }, { choose: F.size, in: n('Group size') }, { type: F.date, in: n('Date') }, { click: n('With lunch') }, { type: F.notes, in: n('Notes') }, { click: t.ref(/\[(\d+) button Save my place/) }] });
    },
    async p(t) {
      await t.do('browser_navigate', { url: 'http://club.example/' }); await t.do('browser_snapshot', {});
      const n = k => t.ref(new RegExp(`"${k}[^\\n]*\\[ref=(\\w+)\\]`)), f = (name, type, value) => ({ name, target: n(name), element: name, type, value });
      const save = n('Save my place');
      await t.do('browser_fill_form', { fields: [f('First name', 'textbox', F.first), f('Last name', 'textbox', F.last), f('Email', 'textbox', F.email), f('Phone', 'textbox', F.phone), f('Group size', 'combobox', F.size), f('Date', 'textbox', F.date), f('With lunch', 'checkbox', 'true'), f('Notes', 'textbox', F.notes)] });
      await t.do('browser_click', { target: save, element: 'Save my place' }); await t.do('browser_find', { text: 'on the list' });
    }, ok: t => formOk() && t.last.includes('You are on the list'),
  },
  'Find the cheapest lamp in stock and put it in the basket': {
    async b(t) { await t.do('open', { url: 'http://lamps.example/' }); await t.do('act', { steps: [{ type: 'desk lamp', in: t.ref(/\[(\d+) search/), enter: true }] }); await t.do('act', { steps: [{ click: t.ref(/Paper desk lamp\][\s\S]*?\[(\d+) button Add to basket/) }] }); },
    async p(t) {
      await t.do('browser_navigate', { url: 'http://lamps.example/' }); await t.do('browser_find', { text: 'Search Lamps' });
      await t.do('browser_type', { target: t.ref(/textbox "Search Lamps" \[ref=(\w+)\]/), element: 'Search', text: 'desk lamp', submit: true }); await t.do('browser_snapshot', {});
      await t.do('browser_click', { target: t.ref(/link "Paper desk lamp"[\s\S]*?button "Add to basket" \[ref=(\w+)\]/), element: 'Add to basket' }); await t.do('browser_find', { text: 'In the basket' });
    }, ok: t => state.basket.join() === '5' && t.last.includes('In the basket'),
  },
  'Copy a table of 12 rows': {
    async b(t) { await t.do('open', { url: 'http://office.example/' }); }, async p(t) { await t.do('browser_navigate', { url: 'http://office.example/' }); await t.do('browser_snapshot', {}); },
    ok: t => /December[\s\S]{0,80}497/.test(t.last),
  },
  'Read three articles in three tabs': {
    async b(t) { for (const i of [0, 1, 2]) { let r = await t.do('open', { url: `http://paper.example/${i}`, new: i > 0 }); for (let m; (m = /from=(\d+) for more/.exec(r));) r = await t.do('read', { from: +m[1] }); } },
    async p(t) { await t.do('browser_navigate', { url: 'http://paper.example/0' }); await t.do('browser_snapshot', {}); for (const i of [1, 2]) { await t.do('browser_tabs', { action: 'new', url: `http://paper.example/${i}` }); await t.do('browser_snapshot', {}); } },
    ok: t => /Old theatre saved/.test(t.log) && /Rain moves east/.test(t.log) && /412 metres/.test(t.log),
  },
  'Find a mail and write a reply without sending it': {
    async b(t) { await t.do('open', { url: 'http://post.example/' }); await t.do('act', { steps: [{ click: 'Trek on Saturday' }, { click: 'Reply' }, { type: 'Yes, see you at 6:15. I have a sleeping bag.', in: 'Your reply' }] }); },
    async p(t) {
      await t.do('browser_navigate', { url: 'http://post.example/' }); await t.do('browser_find', { text: 'Trek on Saturday' }); await t.do('browser_click', { target: t.ref(/link "Trek on Saturday" \[ref=(\w+)\]/), element: 'mail' });
      await t.do('browser_snapshot', {}); await t.do('browser_click', { target: t.ref(/button "Reply" \[ref=(\w+)\]/), element: 'Reply' }); await t.do('browser_find', { text: 'Your reply' });
      await t.do('browser_type', { target: t.ref(/textbox "Your reply"[^\n]*\[ref=(\w+)\]/), element: 'reply', text: 'Yes, see you at 6:15. I have a sleeping bag.' });
    }, ok: t => t.log.includes('6:15 at the Balaju') && state.draft.startsWith('Yes, see you') && state.sent.length === 0,
  },
};
const out = [];
for (const which of ['bebrow', 'playwright']) {
  const app = which === 'bebrow' ? await bebrow(port, 'yes') : await playwright(port);
  for (const [name, t] of Object.entries(tasks)) {
    Object.assign(state, { basket: [], form: null, sent: [], draft: '' });
    const y = new Tally(app), began = Date.now(); let ok = false, why = '';
    try { await t[which[0]](y); await sleep(200); ok = !!t.ok(y); } catch (e) { why = e.message.slice(0, 700); }
    out.push({ which, name, ok, calls: y.calls, fresh: y.new, total: y.new + app.definitions, again: y.again, seconds: (Date.now() - began) / 1000 });
    console.log(which.padEnd(10), ok ? 'done  ' : 'FAILED', name.padEnd(58), `calls ${y.calls}  new ${y.new}  with tool list ${y.new + app.definitions}  all turns ${y.again}  ${((Date.now() - began) / 1000).toFixed(1)} s`, why);
  }
  console.log(which, 'tool list', app.definitions, app.asked?.length ?? '');
  app.end();
}
const sum = (w, k) => out.filter(o => o.which === w).reduce((n, o) => n + o[k], 0);
for (const k of ['fresh', 'total', 'again', 'calls']) console.log(k, sum('bebrow', k), sum('playwright', k), (1 - sum('bebrow', k) / sum('playwright', k)).toFixed(2));
s.close(); process.exit(0);
