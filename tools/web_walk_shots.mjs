#!/usr/bin/env node
// The web build's check (M12w, README "The web build"): Build/CampusWeb (WebGLBuild.Walk, then tools/package_web.py)
// served from here and opened in headless Chrome (hasu-web-reader's scripts/headless_chrome.mjs: the heavy lock, ANGLE on
// Metal). It waits for the walk's "[campus] ready", takes a picture, then walks forward (W held) for a few seconds while
// it saves frames, and joins them into out/web-walk.mp4 with ffmpeg. The page's console goes to out/web-walk-console.txt.
//   node tools/web_walk_shots.mjs [seconds of walking, default 6]
// WALK_QUERY adds to the page's query (addlights=vertex: the URP asset's own additional lights, WebShaders); WALK_TAG
// names the outputs out/web-walk-<tag>…
import { spawnSync } from "node:child_process";
import { createReadStream, existsSync, mkdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { launchChrome, sleep } = await import(pathToFileURL(resolve(hasu, "scripts/headless_chrome.mjs")).href);

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const root = join(project, "Build", "CampusWeb");
const out = join(project, "out");
const seconds = Number(process.argv[2] ?? 6);
const tag = process.env.WALK_TAG ? `-${process.env.WALK_TAG}` : "";
if (!existsSync(join(root, "StreamingAssets", "files.json"))) {
  console.error("no Build/CampusWeb/StreamingAssets/files.json: build (WebGLBuild.Walk) and package (tools/package_web.py) first");
  process.exit(2);
}
mkdirSync(out, { recursive: true });

const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const server = createServer((req, res) => {
  const path = join(root, decodeURIComponent(new URL(req.url, "http://x").pathname));
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream" });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));

const chrome = await launchChrome({ width: 1280, height: 720 });
const frames = join(out, `web-walk${tag}-frames`);
try {
  // the page's console, kept for this script (Unity's default page doesn't keep it)
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: `window.__log = [];
    for (const k of ["log", "warn", "error"]) { const was = console[k]; console[k] = (...a) => { window.__log.push(k + ": " + a.join(" ")); was(...a); }; }` });
  const t0 = Date.now();
  await chrome.send("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/index.html${process.env.WALK_QUERY ? "?" + process.env.WALK_QUERY : ""}` });
  let log = [], shown = 0;
  for (let i = 0; i < 600 && !log.some((l) => l.includes("[campus] ready") || l.startsWith("error: [campus]") || /out of memory|RuntimeError|Aborted/.test(l)); i++) {
    await sleep(1000);
    log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
    // (as they come: what the walk says, and errors)
    for (; shown < log.length; shown++)
      if (log[shown].includes("[campus]") || log[shown].startsWith("error")) console.log(`  ${((Date.now() - t0) / 1000).toFixed(0)} s ${log[shown].slice(0, 240)}`);
  }
  console.log(`after ${((Date.now() - t0) / 1000).toFixed(0)} s`);
  writeFileSync(join(out, `web-walk${tag}-console.txt`), log.join("\n"));
  const shot = async (file) => writeFileSync(file, Buffer.from((await chrome.send("Page.captureScreenshot", { format: "png" })).data, "base64"));
  if (log.some((l) => l.includes("[campus] ready"))) {
    await sleep(2000);
    await shot(join(out, `web-walk${tag}-start.png`));
    // focus the canvas, then hold W
    await chrome.send("Input.dispatchMouseEvent", { type: "mousePressed", x: 640, y: 360, button: "left", clickCount: 1 });
    await chrome.send("Input.dispatchMouseEvent", { type: "mouseReleased", x: 640, y: 360, button: "left", clickCount: 1 });
    rmSync(frames, { recursive: true, force: true });
    mkdirSync(frames, { recursive: true });
    const key = { key: "w", code: "KeyW", windowsVirtualKeyCode: 87, nativeVirtualKeyCode: 87 };
    await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key });
    const start = Date.now();
    let n = 0;
    while (Date.now() - start < seconds * 1000) {
      await shot(join(frames, `${String(n++).padStart(4, "0")}.png`));
      if (n % 10 === 0) await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key, autoRepeat: true });
    }
    await chrome.send("Input.dispatchKeyEvent", { type: "keyUp", ...key });
    await shot(join(out, `web-walk${tag}-end.png`));
    const fps = n / seconds;
    const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-framerate", fps.toFixed(2), "-i", join(frames, "%04d.png"),
      "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "scale=1280:-2", join(out, `web-walk${tag}.mp4`)], { stdio: "inherit" });
    console.log(`${n} frames (${fps.toFixed(1)} fps captured)${r.status === 0 ? " → out/web-walk.mp4" : ", ffmpeg failed"}`);
  } else {
    await shot(join(out, `web-walk${tag}-stalled.png`));
  }
  log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
  writeFileSync(join(out, `web-walk${tag}-console.txt`), log.join("\n"));
} finally {
  chrome.cleanup();
  server.close();
}
