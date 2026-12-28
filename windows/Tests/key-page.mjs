// Uses tools/update-key.html the way a person does, in the Edge that comes with Windows: a double-click on the file, then the buttons.
// Then the two halves have to sign and check an update. For a machine that can be thrown away. The key is never printed.
//
//     node windows/Tests/key-page.mjs results
import { spawn, execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const out = path.resolve(process.argv[2] ?? "results");
fs.mkdirSync(out, { recursive: true });
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const clipboard = () => execFileSync("powershell", ["-NoProfile", "-Command", "Get-Clipboard -Raw"]).toString().trim();
function check(ok, what) { console.log(`${ok ? "ok  " : "FAIL"}  ${what}`); if (!ok) { edge.kill(); process.exit(1); } }

const program = ["C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe", "C:/Program Files/Microsoft/Edge/Application/msedge.exe"].find(fs.existsSync);
const edge = spawn(program, ["--remote-debugging-port=9333", `--user-data-dir=${fs.mkdtempSync(path.join(os.tmpdir(), "edge-"))}`, "--no-first-run", "--window-size=820,900", pathToFileURL(path.join(root, "tools/update-key.html")).href]);
let page;
for (let i = 0; i < 100 && !page; i++) { await wait(300); try { page = (await (await fetch("http://127.0.0.1:9333/json")).json()).find((t) => t.type === "page" && t.url.includes("update-key")); } catch { /* not yet */ } }
check(page, "Edge shows the page from a file");
const socket = new WebSocket(page.webSocketDebuggerUrl);
await new Promise((r) => { socket.onopen = r; });
let n = 0;
const waiting = new Map(), asked = [];
socket.onmessage = (m) => { const a = JSON.parse(m.data); if (a.id) { waiting.get(a.id)?.(a.result ?? a.error); waiting.delete(a.id); } else if (a.method === "Network.requestWillBeSent") asked.push(a.params.request.url); };
const cdp = (method, params = {}) => new Promise((r) => { waiting.set(++n, r); socket.send(JSON.stringify({ id: n, method, params })); });
const js = async (expression) => (await cdp("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })).result?.value;
const picture = async (name) => fs.writeFileSync(path.join(out, name), Buffer.from((await cdp("Page.captureScreenshot")).data, "base64"));
async function press(id) {
  const r = await js(`(() => { const r = document.getElementById("${id}").getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
  for (const type of ["mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, ...r, button: "left", clickCount: 1 });
  await wait(900);
}
await cdp("Network.enable");
await cdp("Page.bringToFront");
await wait(500);
await picture("key-1.png");
await press("make");
const secret = clipboard();
check(/^SECRET-FOR-GITHUB-ONLY:[A-Za-z0-9+/=]{150,}$/.test(secret), `the secret half is on the clipboard, ${secret.length} letters`);
check(!(await js("document.documentElement.outerHTML")).includes(secret.slice(30, 60)), "it is not on the page");
await picture("key-2.png");
execFileSync("powershell", ["-NoProfile", "-Command", "Set-Clipboard x"]);
await press("again");
check(clipboard() === secret, "it can be copied again");
await press("saved");
const open = clipboard();
check(/^Bebrow update key, public half: [A-Za-z0-9+/=]{120,130}$/.test(open), `then the public half: ${open}`);
check(await js("secret === '' && document.getElementById('again').disabled"), "and the page has forgotten the secret");
check((await js("fetch('https://example.com/').then(() => 'sent', () => 'refused')")) === "refused", "the page cannot send anything");
check(asked.every((u) => u.startsWith("file:") || u === "https://example.com/"), `it asked for nothing else: ${asked.join(", ")}`);
await picture("key-3.png");
edge.kill();

// Both halves in use, with the tool that signs updates and the check that Bebrow makes.
const at = fs.mkdtempSync(path.join(os.tmpdir(), "key-")), file = (name) => path.join(at, name);
fs.writeFileSync(file("setup.exe"), "a file");
fs.writeFileSync(file("notes.md"), "**New things.**\n\nMore.");
fs.writeFileSync(file("open.txt"), open.split(": ")[1]);
const said = execFileSync("dotnet", ["run", "--project", path.join(root, "windows/tools/Sign"), "-c", "Release", "--", "sign", file("setup.exe"), "9.9.9", "https://example.com/setup.exe", file("notes.md"), file("open.txt"), file("update.json")], { env: { ...process.env, UPDATE_KEY: secret } }).toString();
check(said.includes("Version 9.9.9") && said.includes("New: New things."), "the key signs an update that Bebrow takes");
execFileSync("powershell", ["-NoProfile", "-Command", "Set-Clipboard x"]);
fs.rmSync(at, { recursive: true });
process.exit(0);
