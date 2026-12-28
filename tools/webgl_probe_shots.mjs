#!/usr/bin/env node
// The M12w spike's "after": the WebGL probe player (Editor/WebGLBuild.cs → Build/WebGLProbe) in headless Chrome on one
// folder of bundles (tools/webgl_probe.py), served from here. It waits for the probe's report, takes the three views
// into out/webgl-spike-<folder>-view<i>.png, and prints the report with the page's heap. Chrome comes from
// hasu-web-reader's scripts/headless_chrome.mjs (the heavy lock, ANGLE on Metal).
//   node tools/webgl_probe_shots.mjs bundles-android [bundles-android-target20 …]
// PROBE_QUERY adds to the page's query (preload=1: WebGLProbe loads the bundles' assets before the scene).
import { createReadStream, existsSync, mkdirSync, readdirSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { launchChrome, sleep } = await import(pathToFileURL(resolve(hasu, "scripts/headless_chrome.mjs")).href);

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const root = join(project, "Build", "WebGLProbe");
const out = join(project, "out");
const folders = process.argv.slice(2);
if (!folders.length || !existsSync(join(root, "Build"))) {
  console.error("usage: node tools/webgl_probe_shots.mjs <bundles folder in Build/WebGLProbe>… (build the player first)");
  process.exit(2);
}
mkdirSync(out, { recursive: true });

// the player's files, whatever its compression named them
const built = readdirSync(join(root, "Build"));
const file = (part) => built.find((f) => f.includes(part));
writeFileSync(join(root, "probe.html"), `<!doctype html><html><body style="margin:0;background:#000">
<canvas id="c" width="1280" height="720" style="width:1280px;height:720px"></canvas>
<script>
window.__probeLog = [];
window.__pageLog = [];
for (const k of ["log", "warn", "error"]) {
  const was = console[k];
  console[k] = (...a) => { const s = a.join(" "); window.__pageLog.push(k + ": " + s); if (s.includes("[probe]")) window.__probeLog.push(s); was(...a); };
}
</script>
<script src="Build/${file("loader.js")}"></script>
<script>
createUnityInstance(document.getElementById("c"), {
  dataUrl: "Build/${file(".data")}", frameworkUrl: "Build/${file("framework.js")}", codeUrl: "Build/${file(".wasm")}",
  streamingAssetsUrl: "StreamingAssets", companyName: "hasu-campus", productName: "WebGLProbe", productVersion: "0",
}).then((u) => { window.unity = u; }).catch((e) => console.log("[probe] failed to start: " + e));
</script></body></html>`);

const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json" };
const server = createServer((req, res) => {
  const path = join(root, decodeURIComponent(new URL(req.url, "http://x").pathname));
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  const br = path.endsWith(".br");
  res.writeHead(200, {
    "Content-Type": types[extname(br ? path.slice(0, -3) : path)] ?? "application/octet-stream",
    ...(br ? { "Content-Encoding": "br" } : {}),
  });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));
const base = `http://127.0.0.1:${server.address().port}`;

const chrome = await launchChrome({ width: 1280, height: 720 });
try {
  for (const folder of folders) {
    const t0 = Date.now();
    await chrome.send("Page.navigate", { url: `${base}/probe.html?bundles=${encodeURIComponent(folder)}${process.env.PROBE_QUERY ? "&" + process.env.PROBE_QUERY : ""}` });
    let lines = [];
    for (let i = 0; i < 600 && !lines.some((l) => l.includes("[probe] report") || l.includes("failed to start")); i++) {
      await sleep(1000);
      lines = await chrome.evaluate("window.__probeLog || []", 15000).catch(() => [...lines, "[probe] (the page didn't answer)"]);
    }
    writeFileSync(join(out, `webgl-spike-${folder}${process.env.PROBE_TAG ? "-" + process.env.PROBE_TAG : ""}-console.txt`), (await chrome.evaluate("window.__pageLog || []")).join("\n"));
    const heapMB = await chrome.evaluate("window.unity && unity.Module && unity.Module.HEAPU8 ? unity.Module.HEAPU8.length / 1048576 : null");
    console.log(`== ${folder} (${((Date.now() - t0) / 1000).toFixed(0)} s, wasm heap ${heapMB} MB)`);
    for (const l of lines) console.log(l.slice(0, 6000));
    if (!lines.some((l) => l.includes("[probe] report"))) {
      // what it shows where it stopped
      const { data } = await chrome.send("Page.captureScreenshot", { format: "png" });
      writeFileSync(join(out, `webgl-spike-${folder}-stalled.png`), Buffer.from(data, "base64"));
      continue;
    }
    for (let v = 0; v < 3; v++) {
      await chrome.evaluate(`unity.SendMessage("WebGLProbe", "ShowView", "${v}")`);
      await sleep(1500);
      const { data } = await chrome.send("Page.captureScreenshot", { format: "png" });
      const png = join(out, `webgl-spike-${folder}${process.env.PROBE_TAG ? "-" + process.env.PROBE_TAG : ""}-view${v}.png`);
      writeFileSync(png, Buffer.from(data, "base64"));
      console.log("wrote", png);
    }
  }
} finally {
  chrome.cleanup();
  server.close();
}
