#!/usr/bin/env node
// #119's diagnostic: where the WebGL probe player hangs opening a game scene. It serves Build/WebGLProbe (a development
// build: WEBGL_DEV=1, for the wasm's function names), opens probe.html?bundles=<folder>&sync=1 (the scene loaded at once,
// so the page spins where it stops), and once the probe says it's opening the scene, pauses the page through DevTools
// a few times and prints the call stacks. Playwright and the heavy lock come from hasu-web-reader's checkout.
//   node tools/webgl_probe_stack.mjs bundles-android-target20
import { createReadStream, existsSync, statSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { holdHeavyLock } = await import(pathToFileURL(resolve(hasu, "scripts/heavy_lock.mjs")).href);
const { chromium } = await import(pathToFileURL(resolve(hasu, "node_modules/playwright-core/index.mjs")).href);

const root = join(resolve(dirname(fileURLToPath(import.meta.url)), ".."), "Build", "WebGLProbe");
const folder = process.argv[2] ?? "bundles-android-target20";
if (!existsSync(join(root, "probe.html"))) {
  console.error("no Build/WebGLProbe/probe.html: run tools/webgl_probe_shots.mjs once first (it writes the page)");
  process.exit(2);
}
const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json" };
const server = createServer((req, res) => {
  const path = join(root, decodeURIComponent(new URL(req.url, "http://x").pathname));
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  const br = path.endsWith(".br");
  res.writeHead(200, { "Content-Type": types[extname(br ? path.slice(0, -3) : path)] ?? "application/octet-stream", ...(br ? { "Content-Encoding": "br" } : {}) });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));

await holdHeavyLock("webgl_probe_stack.mjs");
const browser = await chromium.launch({
  executablePath: "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
  headless: true,
  args: ["--use-angle=metal", "--enable-gpu", "--ignore-gpu-blocklist", "--mute-audio", "--no-sandbox"],
});
try {
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  let opening = false;
  page.on("console", (m) => {
    const t = m.text();
    if (t.includes("[probe]")) console.log(t.slice(0, 300));
    if (t.includes("[probe] opening")) opening = true;
  });
  const cdp = await page.context().newCDPSession(page);
  await cdp.send("Debugger.enable");
  const stacks = [];
  cdp.on("Debugger.paused", async (e) => {
    stacks.push(e.callFrames.slice(0, 40).map((f) => f.functionName || `(anonymous ${f.url.split("/").pop()}:${f.location.lineNumber})`));
    await cdp.send("Debugger.resume").catch(() => {});
  });
  await page.goto(`http://127.0.0.1:${server.address().port}/probe.html?bundles=${encodeURIComponent(folder)}&sync=1`);
  for (let i = 0; i < 300 && !opening; i++) await new Promise((r) => setTimeout(r, 1000));
  if (!opening) throw new Error("the probe never got to the scene");
  await new Promise((r) => setTimeout(r, 15000));
  for (let i = 0; i < 4; i++) {
    await cdp.send("Debugger.pause");
    await new Promise((r) => setTimeout(r, 3000));
  }
  stacks.forEach((s, i) => console.log(`\n== pause ${i + 1}\n` + s.join("\n")));
  if (!stacks.length) console.log("no pause landed (the page wasn't running script)");
} finally {
  await browser.close();
  server.close();
}
