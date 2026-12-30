#!/usr/bin/env node
// The web build's check of a bundle that doesn't load (README "The web build"): Build/CampusWeb served from here and
// opened in headless Chrome (hasu-web-reader's scripts/headless_chrome.mjs, as web_walk_shots.mjs) with a bundle blocked
// (DevTools' Network.setBlockedURLs), its frames, pictures and console in out/web-fail-<mode>/.
//   node tools/web_fail_shots.mjs stage    one of stage 38's own bundles blocked: the start stops with its message
//   node tools/web_fail_shots.mjs member [s]  Ginko's costume blocked (she's built first, near the start): no pin and a
//                                         retry; unblocked after s seconds (default 30, between the 20 s retries), she's built at the next one
import { createReadStream, existsSync, mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { spawnSync } from "node:child_process";
import { homedir } from "node:os";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { launchChrome, sleep } = await import(pathToFileURL(resolve(hasu, "scripts/headless_chrome.mjs")).href);
const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const [mode, unblockS] = [process.argv[2], Number(process.argv[3] ?? 30)];
if ((mode !== "stage" && mode !== "member") || !(unblockS >= 0)) { console.error("node tools/web_fail_shots.mjs stage|member [seconds]"); process.exit(2); }
const root = join(project, "Build", "CampusWeb");
const out = join(project, "out", `web-fail-${mode}`);
rmSync(join(out, "frames"), { recursive: true, force: true });
mkdirSync(join(out, "frames"), { recursive: true });
const man = JSON.parse(readFileSync(join(root, "StreamingAssets", "project", "campus_manifest.json"), "utf8"));
const group = (n) => man.groups.find((g) => g.name === n);
// stage: a bundle of stage 38's that's only its own (no member or motion shares it); member: Ginko's costume's own bundle
const stage = group("3d_stage_38");
const blocked = mode === "stage" ? [stage?.files.find((f) => f !== stage.main && !man.groups.some((g) => g.name !== "3d_stage_38" && g.files.includes(f)))]
  : [group("3d_costume_1006104101")?.main];
if (!blocked[0]) { console.error(`no bundle to block for ${mode}: every one of the group's is shared or it's missing from the manifest`); process.exit(2); }
console.log("blocking", blocked);
const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const server = createServer((req, res) => {
  const path = join(root, decodeURIComponent(new URL(req.url, "http://x").pathname));
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream" });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));
const chrome = await launchChrome({ width: 1280, height: 720 });
let n = 0;
const shot = async (name) => {
  const data = Buffer.from((await chrome.send("Page.captureScreenshot", { format: "jpeg", quality: 80 })).data, "base64");
  writeFileSync(join(out, "frames", `${String(n++).padStart(4, "0")}.jpg`), data);
  if (name) writeFileSync(join(out, name), data);
};
try {
  await chrome.send("Network.enable", {});
  await chrome.send("Network.setBlockedURLs", { urls: blocked.map((f) => `*${f}*`) });
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: `window.__log = [];
    for (const k of ["log", "warn", "error"]) { const was = console[k]; console[k] = (...a) => { window.__log.push(((performance.now()/1000)|0) + "s " + k + ": " + a.join(" ")); was(...a); }; }` });
  await chrome.send("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/index.html` });
  let log = [];
  const has = (re) => log.some((l) => re.test(l));
  const t0 = Date.now();
  const until = async (re, s) => { for (let i = 0; i < s && !has(re); i++) { await sleep(1000); log = await chrome.evaluate("window.__log || []", 15000).catch(() => log); } return has(re); };
  if (mode === "stage") {
    const ok = await until(/start failed|\[campus\] ready/, 900);
    console.log(`after ${((Date.now() - t0) / 1000) | 0} s: ${ok ? (has(/start failed/) ? "start failed" : "READY (wrong)") : "neither"}`);
    await sleep(2000);
    for (let i = 0; i < 20; i++) { await shot(i === 0 ? "stage-failed.jpg" : null); await sleep(200); }
  } else {
    await until(/\[campus\] ready|start failed/, 900);
    console.log(`ready after ${((Date.now() - t0) / 1000) | 0} s`);
    const failed = await until(/Ginko: .* didn't load; tried again/, 120);
    console.log("Ginko's failure logged:", failed);
    await sleep(1500);
    await shot("member-failed.jpg");
    const tFail = Date.now();
    while (Date.now() - tFail < unblockS * 1000) { await shot(); await sleep(500); }
    await chrome.send("Network.setBlockedURLs", { urls: [] });
    console.log("unblocked");
    const built = await until(/built Ginko/, 120);
    console.log("Ginko built after the retry:", built);
    await sleep(2500);
    await shot("member-built.jpg");
    for (let i = 0; i < 10; i++) { await shot(); await sleep(300); }
  }
  log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
  writeFileSync(join(out, "console.txt"), log.join("\n"));
} finally { chrome.cleanup(); server.close(); }
const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-framerate", "4", "-i", join(out, "frames", "%04d.jpg"),
  "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "scale=1280:-2", join(out, `web-fail-${mode}.mp4`)], { stdio: "inherit" });
console.log(r.status === 0 ? `-> out/web-fail-${mode}/web-fail-${mode}.mp4` : "ffmpeg failed");
