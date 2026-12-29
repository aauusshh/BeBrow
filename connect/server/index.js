// Connects an AI app on this computer to BeBrow. The app starts this program and talks to it over its input and output, in the
// Model Context Protocol. Each step goes on to the running BeBrow through a pipe that no other computer can reach. Nothing is
// decided here: BeBrow asks the person and keeps the rules. windows/Core/Connect/Bridge.cs does the same for apps that bring no Node.
'use strict';
const fs = require('node:fs'), net = require('node:net'), os = require('node:os'), path = require('node:path'), readline = require('node:readline');

const serverInfo = { name: 'bebrow', title: 'BeBrow', version: require('../manifest.json').version };
const OLD = ['2025-11-25', '2025-06-18', '2025-03-26', '2024-11-05'], NEW = ['2026-07-28'];
const META = 'io.modelcontextprotocol/';
const where = process.env.BEBROW_CONNECT || path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'Bebrow', 'Data', 'connect.json');

// BeBrow updates itself, and this extension stays as it was installed. So BeBrow puts its own list of tools beside that file,
// and the one in here is for the time before.
const list = file => { const l = JSON.parse(fs.readFileSync(file, 'utf8')); if (typeof l.instructions !== 'string' || !l.tools.length || !l.tools.every(t => t.name && t.inputSchema)) throw new Error('no list'); return l; };
const offer = () => { try { return list(path.join(path.dirname(where), 'connect-tools.json')); } catch { return list(path.join(__dirname, 'tools.json')); } };

const CLOSED = 'BeBrow is not open, or connected apps are switched off there. Ask the person to open BeBrow and to switch on “Let AI apps on this computer use BeBrow” in its settings, under Connected apps.';
let client = '', line = null, next = 1;
const waiting = new Map(), calls = new Map();

const send = m => process.stdout.write(JSON.stringify({ jsonrpc: '2.0', ...m }) + '\n');
process.stdout.on('error', () => process.exit(0)); // the app is gone
const words = (text, isError) => ({ content: [{ type: 'text', text }], ...(isError ? { isError } : {}) });

// -- BeBrow -----------------------------------------------------------------------------------------------------------

// Opened with the first step, not with the app: an app that only starts leaves BeBrow in peace. BeBrow may be starting just now,
// or a new version is being put in, so it gets a few seconds.
function connect() {
  return line ??= (async () => {
    for (const until = Date.now() + 4000; ; await new Promise(on => setTimeout(on, 250)))
      try { return await enter(); } catch (e) { if (e.message !== CLOSED || Date.now() > until) throw e; }
  })().catch(e => { line = null; throw e; });
}

function enter() {
  return new Promise((done, fail) => {
    let door, open = false;
    try { door = JSON.parse(fs.readFileSync(where, 'utf8')); } catch { throw new Error(CLOSED); }
    const socket = net.connect(door.pipe), end = why => {
      socket.destroy();
      if (!open) return fail(new Error(why));
      open = false;
      line = null;
      for (const answer of waiting.values()) answer(words(why, true));
      waiting.clear();
    };
    socket.setEncoding('utf8');
    socket.on('error', () => end(CLOSED));
    socket.on('close', () => end('BeBrow was closed, or the connection was ended there.'));
    socket.on('connect', () => socket.write(JSON.stringify({ hello: 1, secret: door.secret, client }) + '\n'));
    // The reader of lines passes the socket's errors on, and one that nobody listens to would end this program.
    readline.createInterface({ input: socket, crlfDelay: Infinity }).on('error', () => {}).on('line', l => {
      const m = JSON.parse(l);
      if (m.ok) { open = true; done(socket); }
      else if (m.no) end(m.no);
      else if (waiting.has(m.id)) {
        const answer = waiting.get(m.id);
        waiting.delete(m.id);
        answer({ content: [...(m.picture ? [{ type: 'image', data: m.picture, mimeType: 'image/jpeg' }] : []), { type: 'text', text: m.text }], ...(m.failed ? { isError: true } : {}) });
      }
    });
  });
}

async function step(asked, tool, input) {
  let socket;
  try { socket = await connect(); } catch (e) { return words(e.message, true); }
  const id = next++;
  calls.set(asked, () => socket.write(JSON.stringify({ cancel: id }) + '\n'));
  try { return await new Promise(answer => { waiting.set(id, answer); socket.write(JSON.stringify({ id, tool, with: input }) + '\n'); }); }
  finally { calls.delete(asked); }
}

// -- the app ------------------------------------------------------------------------------------------------------------

async function answer({ id, method, params = {} }) {
  const version = params._meta?.[META + 'protocolVersion'];
  if (version && !NEW.includes(version)) return { id, error: { code: -32022, message: 'Unsupported protocol version', data: { supported: NEW, requested: version } } };
  client = [params.clientInfo, params._meta?.[META + 'clientInfo']].filter(Boolean).map(c => `${c.title || c.name || ''} ${c.version || ''}`.trim())[0] || client;
  // The newer protocol has no greeting: each request says what it speaks, and each answer says that it is whole.
  const whole = r => ({ id, result: version ? { resultType: 'complete', ...r } : r });
  switch (method) {
    case 'initialize': return { id, result: { protocolVersion: OLD.includes(params.protocolVersion) ? params.protocolVersion : OLD[0], capabilities: { tools: {} }, serverInfo, instructions: offer().instructions } };
    case 'server/discover': return { id, result: { resultType: 'complete', supportedVersions: NEW, capabilities: { tools: {} }, instructions: offer().instructions, ttlMs: 3600000, cacheScope: 'public', _meta: { [META + 'serverInfo']: serverInfo } } };
    case 'ping': return whole({});
    case 'tools/list': return whole({ tools: offer().tools, ...(version ? { ttlMs: 3600000, cacheScope: 'public' } : {}) });
    case 'tools/call':
      if (!offer().tools.some(t => t.name === params.name)) return { id, error: { code: -32602, message: `Unknown tool: ${params.name}` } };
      return whole(await step(id, params.name, params.arguments || {}));
    default: return { id, error: { code: -32601, message: `Method not found: ${method}` } };
  }
}

readline.createInterface({ input: process.stdin, crlfDelay: Infinity }).on('line', async l => {
  if (!l.trim()) return;
  let m;
  try { m = JSON.parse(l); } catch { return send({ id: null, error: { code: -32700, message: 'Parse error' } }); }
  if (m.method === 'notifications/cancelled') calls.get(m.params?.requestId)?.();
  else if (m.method && m.id !== undefined) send(await answer(m));
}).on('close', () => process.exit(0));
