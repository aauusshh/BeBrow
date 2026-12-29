// A small made-up web, with the frame that real sites have around their content: menus, side columns and long feet.
const words = 'river market window garden quiet signal copper lantern harbor engine paper morning ticket bridge weather corner silver village kitchen thread winter orange station letter forest button summer pocket candle meadow planet travel music number colour simple answer second island bottle family'.split(' ');
let seed = 7; const rnd = n => (seed = (seed * 1103515245 + 12345) % 2147483648) % n;
const say = n => { const w = Array.from({ length: n }, () => words[rnd(words.length)]); w[0] = w[0][0].toUpperCase() + w[0].slice(1); return w.join(' ') + '.'; };
const title = () => say(2).slice(0, -1);
const css = `body{font:15px system-ui;margin:0}header nav{display:flex;flex-wrap:wrap;gap:10px;background:#234;padding:12px}header a{color:#fff}main{padding:20px;display:grid;grid-template-columns:1fr 260px;gap:24px}footer{background:#eee;padding:20px;columns:4}.card{border:1px solid #ccc;padding:10px;margin:8px;display:inline-block;width:240px;vertical-align:top}table{border-collapse:collapse}td,th{border:1px solid #bbb;padding:4px 8px}`;
const frame = (site, t, main, side = '') => `<!doctype html><html lang=en><head><meta charset=utf-8><title>${t} - ${site}</title><style>${css}</style></head><body><header><a href=/>${site}</a><form action=/search><input name=q placeholder="Search ${site}"><button>Search</button></form><nav>${Array.from({ length: 36 }, (_, i) => `<a href=/c/${i}>${NAV[i]}</a>`).join('')}</nav></header><main><div>${main}</div><aside><h3>Popular</h3><ul>${Array.from({ length: 12 }, (_, i) => `<li><a href=/p/${i}>${NAV[i + 40]}</a>`).join('')}</ul>${side}</aside></main><footer>${Array.from({ length: 48 }, (_, i) => `<div><a href=/f/${i}>${NAV[i + 60]}</a></div>`).join('')}<p>${LEGAL}</p></footer></body></html>`;
const NAV = Array.from({ length: 120 }, () => title()), LEGAL = say(60);
const names = ['Walnut desk lamp', 'Brass desk lamp', 'Clip desk lamp', 'Tall desk lamp', 'Folding desk lamp', 'Paper desk lamp', 'Clay desk lamp', 'Solar desk lamp', 'Reading desk lamp', 'Globe desk lamp', 'Swing desk lamp', 'Mini desk lamp'];
const price = [3490, 2850, 990, 4200, 1650, 1240, 2100, 1890, 2750, 3100, 3900, 1120], stock = [1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 0];
const people = ['Maya', 'Bikash', 'Sunita', 'Ramesh', 'Anil', 'Priya', 'Dev', 'Leela', 'Hari', 'Nima', 'Sita', 'Kiran', 'Gita', 'Om', 'Rita', 'Tara', 'Uma', 'Jeevan', 'Asha', 'Milan', 'Rupa', 'Suman', 'Dipa', 'Bina'];
const mails = people.map((p, i) => ({ from: p, about: i === 9 ? 'Trek on Saturday' : title(), text: i === 9 ? 'Hi, are you still coming on Saturday? We meet at 6:15 at the Balaju bus park. Tell me whether you need a sleeping bag.' : say(40) }));
const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
export const state = { basket: [], form: null, sent: [], draft: '' };
const J = (path, js) => `fetch('${path}',{method:'POST',body:JSON.stringify(${js})})`;
export function site(q, body) {
  const u = new URL(q.url, 'http://x'), host = q.headers.host, H = (...a) => ['text/html', frame(...a)];
  if (host === 'lamps.example') {
    if (u.pathname === '/basket') { state.basket.push(JSON.parse(body).id); return ['text/plain', 'ok']; }
    if (u.pathname === '/search') return H('Lamps', 'Results', `<h1>Results for ${u.searchParams.get('q')}</h1><p>12 lamps</p>` + names.map((n, i) => `<div class=card><a href=/lamp/${i}><img alt="${n}" width=200 height=120></a><h3><a href=/lamp/${i}>${n}</a></h3><p>Rs ${price[i]}</p><p>${stock[i] ? 'In stock' : 'Sold out'}</p><p>${4 - i % 3}.${i % 10} of 5, ${20 + i * 7} reviews</p><button ${stock[i] ? '' : 'disabled'} onclick="${J('/basket', `{id:${i}}`)};this.textContent='In the basket'">Add to basket</button></div>`).join(''));
    const m = /^\/lamp\/(\d+)/.exec(u.pathname);
    if (m) { const i = +m[1]; return H('Lamps', names[i], `<h1>${names[i]}</h1><p>Rs ${price[i]}</p><p>${stock[i] ? 'In stock' : 'Sold out'}</p><p>${say(80)}</p><button onclick="${J('/basket', `{id:${i}}`)};this.textContent='In the basket'">Add to basket</button><h2>Reviews</h2>` + people.slice(0, 8).map(p => `<h3>${p}</h3><p>${say(35)}</p>`).join('')); }
    return H('Lamps', 'Home', `<h1>Lamps for every room</h1>` + Array.from({ length: 10 }, () => `<div class=card><h3><a href=/x>${title()}</a></h3><p>${say(12)}</p></div>`).join(''));
  }
  if (host === 'club.example') {
    if (u.pathname === '/join') { state.form = JSON.parse(body); return ['text/plain', 'ok']; }
    return H('Hill Club', 'Event sign-up', `<h1>Saturday walk</h1><p>${say(30)}</p><form onsubmit="event.preventDefault();${J('/join', 'Object.fromEntries(new FormData(this))')};out.textContent='You are on the list.'"><p><label>First name <input name=first></label><p><label>Last name <input name=last></label><p><label>Email <input type=email name=email></label><p><label>Phone <input type=tel name=phone></label><p><label>Group size <select name=size><option>1<option>2<option>3<option>4</select></label><p><label>Date <input type=date name=date></label><p><label><input type=checkbox name=lunch> With lunch</label><p><label>Notes <textarea name=notes></textarea></label><p><button>Save my place</button></form><p id=out></p>`);
  }
  if (host === 'office.example') return H('Office', 'Sales by month', `<h1>Sales by month</h1><p>${say(20)}</p><table><tr><th>Month<th>Orders<th>Revenue<th>Returns</tr>${months.map((m, i) => `<tr><td>${m}<td>${310 + i * 17}<td>Rs ${(84 + i * 6) * 1000}<td>${9 + i % 5}</tr>`).join('')}</table>`);
  if (host === 'post.example') {
    if (u.pathname === '/send') { state.sent.push(JSON.parse(body)); return ['text/plain', 'ok']; }
    if (u.pathname === '/draft') { state.draft = JSON.parse(body).t; return ['text/plain', 'ok']; }
    const m = /^\/m\/(\d+)/.exec(u.pathname);
    if (m) { const x = mails[+m[1]]; return H('Post', x.about, `<h1>${x.about}</h1><p>From ${x.from}</p><p>${x.text}</p><button onclick="r.hidden=false;t.focus()">Reply</button><div id=r hidden><label>Your reply <textarea id=t oninput="${J('/draft', '{t:this.value}')}"></textarea></label><button onclick="${J('/send', '{t:t.value}')};r.textContent='Sent'">Send</button></div>`); }
    return H('Post', 'Inbox', `<h1>Inbox</h1><ul>${mails.map((x, i) => `<li><b>${x.from}</b> <a href=/m/${i}>${x.about}</a> <span>${x.text.slice(0, 60)}…</span> <time>${1 + i} Dec</time> <button aria-label="Archive ${x.about}">×</button></li>`).join('')}</ul>`);
  }
  if (host === 'paper.example') { const i = +u.pathname.slice(1) || 0; return H('Paper', ['Rain moves east', 'New bridge opens', 'Old theatre saved'][i % 3], `<h1>${['Rain moves east', 'New bridge opens', 'Old theatre saved'][i % 3]}</h1>` + Array.from({ length: 24 }, (_, k) => `<p>${say(70)}${k === 5 && i === 1 ? ' The bridge is 412 metres long.' : ''}</p>`).join('')); }
}
export const answers = { cheapest: names[5], total: months.map((_, i) => 310 + i * 17).reduce((a, b) => a + b) };
