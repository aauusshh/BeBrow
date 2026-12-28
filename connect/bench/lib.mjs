// Starts both ways to connect an AI to a browser, and counts what an AI would read and write.
import { spawn } from 'node:child_process';
import http from 'node:http';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import readline from 'node:readline';
import { fileURLToPath } from 'node:url';
import { encode } from 'gpt-tokenizer/encoding/o200k_base';
const root = fileURLToPath(new URL('../../', import.meta.url)), CHROMIUM = process.env.CHROMIUM ?? 'chromium';
export const count = s => encode(typeof s === 'string' ? s : JSON.stringify(s), { allowedSpecial: 'all' }).length;
// A picture counts by its size: width × height / 750.
export function jpegSize(b64) { const b = Buffer.from(b64, 'base64'); if (b[0] === 0x89) return [b.readUInt32BE(16), b.readUInt32BE(20)]; for (let i = 2; i < b.length;) { const m = b[i + 1], l = b.readUInt16BE(i + 2); if (m >= 0xC0 && m <= 0xC3) return [b.readUInt16BE(i + 7), b.readUInt16BE(i + 5)]; i += 2 + l; } }
export const cost = r => r.content.reduce((n, c) => { if (c.type === 'text') return n + count(c.text); const [w, h] = jpegSize(c.data); return n + Math.ceil(w * h / 750); }, 0);
export const text = r => r.content.filter(c => c.type === 'text').map(c => c.text).join('\n');

export class App {
  constructor(cmd, args, env = {}) {
    this.p = spawn(cmd, args, { env: { ...process.env, ...env }, stdio: ['pipe', 'pipe', 'inherit'] });
    this.n = 0; this.w = new Map();
    readline.createInterface({ input: this.p.stdout }).on('line', l => { const m = JSON.parse(l); this.w.get(m.id)?.(m); this.w.delete(m.id); });
  }
  ask(method, params = {}) { const id = ++this.n; return new Promise((ok, no) => { this.w.set(id, m => m.error ? no(new Error(JSON.stringify(m.error))) : ok(m.result)); this.p.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n'); }); }
  async start() { this.hi = await this.ask('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'measure', version: '1' } }); this.p.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n'); this.tools = (await this.ask('tools/list')).tools; return this; }
  call(name, args) { return this.ask('tools/call', { name, arguments: args }); }
  // What a model is shown of a tool: its name, what it is for and what it takes.
  get definitions() { return count((this.hi.instructions || '') + this.tools.map(t => JSON.stringify({ name: t.name, description: t.description, input_schema: strip(t.inputSchema) })).join('\n')); }
  end() { this.p.kill(); }
}
const strip = s => { const { $schema, ...r } = s; return r; };

export async function bebrow(port, person = 'yes') {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'bebrow-bench-'));
  const p = spawn('dotnet', ['run', '-c', 'Release', '--project', root + 'windows/Tests/Connect', '--', '--server=' + root + 'shared/testsite.py', '--serve=' + dir, '--browser=' + CHROMIUM, '--port=' + port, '--person=' + person], { stdio: ['ignore', 'pipe', 'inherit'] });
  const asked = [];
  await new Promise(ok => readline.createInterface({ input: p.stdout }).on('line', l => { if (l.startsWith('ready')) ok(); if (l.startsWith('asked')) asked.push(l); }));
  const app = await new App('node', [root + 'connect/server/index.js'], { BEBROW_CONNECT: dir + '/connect.json' }).start();
  app.asked = asked;
  const end = app.end.bind(app); app.end = () => { end(); p.kill('SIGTERM'); };
  return app;
}
export async function playwright(port) {
  const cfg = path.join(os.tmpdir(), `bebrow-bench-${process.pid}.json`);
  fs.writeFileSync(cfg, JSON.stringify({ browser: { browserName: 'chromium', isolated: true, launchOptions: { headless: true, executablePath: CHROMIUM, chromiumSandbox: false, args: ['--no-proxy-server', `--host-resolver-rules=MAP * 127.0.0.1:${port}, EXCLUDE 127.0.0.1`] }, contextOptions: { viewport: { width: 1240, height: 820 } } }, outputDir: path.join(os.tmpdir(), 'bebrow-bench-out') }));
  return await new App('node', ['node_modules/@playwright/mcp/cli.js', '--config', cfg]).start();
}
