#!/usr/bin/env node
// The web build's concert check (#139, README "The web build"): Build/CampusWeb (WebGLBuild.Walk, then
// tools/package_web.py) served from here and opened in headless Chrome with livecheck=1 (WebLiveCheck: a song at stage
// 38, in each music hall and at the dome, each left after a while), its concerts' recordings and audio coming from the
// archive's real bucket as on the site: the page's window.hasuAssetUrl signs each bucket path with the signer's live/
// prefix signature (GET <signer>/sign-prefixes, which allows a page on 127.0.0.1) and the directory's version from
// hasu-web-reader's src/assetVersions.ts (its origin/main, read only), the link the site's own pages build
// (hasu-web-reader's assetUrl). The CDN serves them direct.
//
// Each run writes into a folder of its own, out/web-live/<time>/ (nothing earlier is overwritten): while each song plays
// it saves the screen a few times a second (frames/<venue>/), and joins them into <venue>.mp4 and all.mp4 with ffmpeg;
// the page's console goes to console.txt; the download sizes (the browser's resource timing: the start's, and each
// show's from its start to its end, the recording's files, its audio, its bundles) to sizes.json and the terminal, with
// the page's frame rate over each show (fps). The page counts as focused from the start (DevTools' focus emulation):
// headless, the click that lets the audio play would otherwise turn the page hidden, and Chrome may throttle a hidden
// page (#150 measured 3–4 frames a second).
//   node tools/web_live_shots.mjs            (HASU_ASSET_SIGNER: the signer, else hasu-web-reader's .env.local's)
import { execFileSync, spawnSync } from "node:child_process";
import { createReadStream, existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { launchChrome, sleep } = await import(pathToFileURL(resolve(hasu, "scripts/headless_chrome.mjs")).href);

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const root = join(project, "Build", "CampusWeb");
const out = join(project, "out", "web-live", new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19));
if (!existsSync(join(root, "StreamingAssets", "files.json"))) {
  console.error("no Build/CampusWeb/StreamingAssets/files.json: build (WebGLBuild.Walk) and package (tools/package_web.py) first");
  process.exit(2);
}
mkdirSync(out, { recursive: true });

// the signer (the site's VITE_ASSET_BASE_URL) and the bucket's directory versions, both read from hasu-web-reader
const signer = (process.env.HASU_ASSET_SIGNER ??
  /^VITE_ASSET_BASE_URL=(.*)$/m.exec(readFileSync(join(hasu, ".env.local"), "utf8"))?.[1] ?? "").trim().replace(/\/+$/, "");
if (!signer) { console.error("no signer: set HASU_ASSET_SIGNER"); process.exit(2); }
const versionsTs = execFileSync("git", ["-C", hasu, "show", "origin/main:src/assetVersions.ts"], { encoding: "utf8", maxBuffer: 1 << 26 });
const versions = Object.fromEntries([...versionsTs.matchAll(/^\s*"([^"]+)": "([0-9a-f]+)",?$/gm)].map((m) => [m[1], m[2]]));

const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const server = createServer((req, res) => {
  const path = join(root, decodeURIComponent(new URL(req.url, "http://x").pathname));
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream" });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));
const origin = `http://127.0.0.1:${server.address().port}`;

// (curl: it goes through the session's HTTPS_PROXY, as Chrome does here, where node's fetch wouldn't)
const sigs = JSON.parse(execFileSync("curl", ["-sf", "-m", "30", "-H", `Origin: ${origin}`, `${signer}/sign-prefixes`], { encoding: "utf8" }));
if (!sigs?.prefixes?.["live/"]) { console.error("the signer gave no live/ signature", sigs); process.exit(1); }
console.log(`signatures from ${signer}: CDN ${sigs.base}, expires ${new Date(sigs.expires * 1000).toISOString()}; ${Object.keys(versions).length} versions`);

const chrome = await launchChrome({ width: 1280, height: 720 });
const frameRoot = join(out, "frames");
mkdirSync(frameRoot, { recursive: true });
console.log(`writing to ${out}`);
const report = { startup: null, shows: {}, sync: {}, census: {}, magenta: {}, timings: {}, fps: {} };
try {
  await chrome.send("Emulation.setFocusEmulationEnabled", { enabled: true });
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: `window.__log = []; window.__logAt = []; window.__frames = 0;
    for (const k of ["log", "warn", "error"]) { const was = console[k]; console[k] = (...a) => { window.__log.push(k + ": " + a.join(" ")); window.__logAt.push(performance.now()); was(...a); }; }
    const tick = () => { window.__frames++; requestAnimationFrame(tick); }; requestAnimationFrame(tick);
    performance.setResourceTimingBufferSize(1000000);
    // as the site's assetUrl builds a bucket file's direct link: <cdn>/<path>?v=<its directory's version>&<prefix signature>
    const sigs = ${JSON.stringify(sigs)}, versions = ${JSON.stringify(versions)};
    window.hasuAssetUrl = (path) => {
      const prefix = Object.keys(sigs.prefixes).find((p) => path.startsWith(p));
      if (!prefix) return "";
      const v = versions[path.slice(0, path.lastIndexOf("/"))];
      return sigs.base + "/" + path.split("/").map(encodeURIComponent).join("/") + "?" + (v ? "v=" + v + "&" : "") + sigs.prefixes[prefix];
    };` });
  const t0 = Date.now();
  const at = () => ((Date.now() - t0) / 1000).toFixed(1);
  await chrome.send("Page.navigate", { url: `${origin}/index.html?livecheck=1` });
  const resources = () => chrome.evaluate(`performance.getEntriesByType("resource").map((e) => [e.name, e.initiatorType, e.transferSize, e.encodedBodySize, e.decodedBodySize, e.startTime])`, 30000);
  // what a stretch of the run downloaded, by kind: the resource entries that started within [from, to) (page ms)
  const take = (all, from, to) => {
    const part = all.filter((e) => e[5] >= from && e[5] < to);
    const sum = {};
    for (const [name, initiator, transfer, encoded, decoded] of part) {
      const u = new URL(name);
      const kind = u.origin === origin
        ? (u.pathname.includes("/bundles/") ? "bundles (campus-web/)" : u.pathname.includes("/StreamingAssets/") ? "small files (campus-web/)" : "player (campus-web/)")
        : u.pathname.endsWith("audio.m4a") ? "audio (live/)" : u.pathname.startsWith("/live/screen/") ? "projection video (live/screen/)"
        : u.pathname.startsWith("/live/") ? "recording (live/)" : u.host;
      const s = (sum[kind] ??= { files: 0, transferMB: 0, decodedMB: 0 });
      s.files++;
      s.transferMB += (transfer || encoded) / 1e6;
      s.decodedMB += decoded / 1e6;
      if (initiator === "audio" || initiator === "video") s.media = true;
    }
    for (const s of Object.values(sum)) { s.transferMB = +s.transferMB.toFixed(2); s.decodedMB = +s.decodedMB.toFixed(2); }
    return sum;
  };

  let log = [], logAt = [], shown = 0, capturing = null, frameNo = 0, startedAt = {}, playingFrom = null;
  // the page's animation frames so far, its time and its visibility
  const page = () => chrome.evaluate("({ frames: window.__frames, at: performance.now(), visibility: document.visibilityState })", 30000);
  // the page's time of each venue's start and leaving, and of the walk's being ready
  const marks = {};
  const shot = async (file) => writeFileSync(file, Buffer.from((await chrome.send("Page.captureScreenshot", { format: "jpeg", quality: 70 })).data, "base64"));
  const finished = (l) => l.includes("[campus] livecheck done") || l.includes("[campus] livecheck failed") || /out of memory|RuntimeError|Aborted\(/.test(l);
  let clicked = false;
  for (let i = 0; i < 20000 && !log.some(finished); i++) {
    if (capturing) {
      await shot(join(frameRoot, capturing, `${String(frameNo++).padStart(5, "0")}.jpg`)).catch(() => {});
    } else await sleep(500);
    [log, logAt] = await chrome.evaluate("[window.__log || [], window.__logAt || []]", 30000).catch(() => [log, logAt]);
    for (; shown < log.length; shown++) {
      const l = log[shown];
      if (!(l.includes("[campus]") || l.startsWith("error"))) continue;
      console.log(`  ${at()} s ${l.slice(0, 300)}`);
      let m;
      if (l.includes("[campus] ready") && !marks.ready) {
        marks.ready = logAt[shown];
        report.timings.ready = +at();
        await shot(join(out, "ready.jpg"));
        if (!clicked) {
          // a click on the page: the user's gesture that lets the audio play
          clicked = true;
          for (const type of ["mousePressed", "mouseReleased"]) await chrome.send("Input.dispatchMouseEvent", { type, x: 640, y: 700, button: "left", clickCount: 1 });
        }
      } else if ((m = /livecheck (\w+) start /.exec(l))) {
        marks[`${m[1]} start`] = logAt[shown];
        startedAt[m[1]] = +at();
      } else if ((m = /livecheck (\w+) playing after/.exec(l))) {
        capturing = m[1];
        frameNo = 0;
        playingFrom = await page().catch(() => null);
        mkdirSync(join(frameRoot, capturing), { recursive: true });
        report.timings[`${m[1]} prepared`] = +(+at() - (startedAt[m[1]] ?? 0)).toFixed(1);
      } else if ((m = /livecheck (\w+) census at [\d.]+ s: (.*)/.exec(l))) report.census[m[1]] = m[2];
      else if ((m = /livecheck (\w+) magenta ([\d.]+)%/.exec(l))) report.magenta[m[1]] = +m[2];
      else if ((m = /livecheck (\w+) played/.exec(l))) {
        await shot(join(out, `${m[1]}.jpg`));
        const now = await page().catch(() => null);
        if (playingFrom && now) {
          const fps = +((now.frames - playingFrom.frames) / ((now.at - playingFrom.at) / 1000)).toFixed(1);
          report.fps[m[1]] = { fps, visibility: now.visibility };
          // (as the walk's check: below 20, or hidden, the show came from a throttled page)
          if (fps < 20 || now.visibility !== "visible") console.log(`  ${m[1]}: THROTTLED, ${fps} frames a second, ${now.visibility}`);
        }
        capturing = null;
        playingFrom = null;
        report.timings[`${m[1]} frames`] = frameNo;
        report.timings[`${m[1]} seconds`] = +(+at() - (startedAt[m[1]] ?? 0)).toFixed(1);
      } else if ((m = /livecheck (\w+) left/.exec(l))) marks[`${m[1]} left`] = logAt[shown];
      else if ((m = /\[campus\] audio (\S+) at ([\d.]+) s: (.*)/.exec(l))) report.sync[`${m[1]} at ${m[2]} s`] = m[3];
    }
  }
  console.log(`after ${at()} s`);
  const all = await resources();
  report.startup = take(all, 0, marks.ready ?? Infinity);
  for (const tag of ["buds", "hall1", "hall2", "dome"])
    if (marks[`${tag} start`] !== undefined) report.shows[tag] = take(all, marks[`${tag} start`], marks[`${tag} left`] ?? Infinity);
  writeFileSync(join(out, "console.txt"), log.join("\n"));
  writeFileSync(join(out, "sizes.json"), JSON.stringify(report, null, 2));
  console.log(JSON.stringify(report, null, 2));
  // each venue's frames as a clip (at the rate they were taken), then all of them
  const clips = [];
  for (const tag of ["buds", "hall1", "hall2", "dome"]) {
    const dir = join(frameRoot, tag), n = report.timings[`${tag} frames`];
    if (!n || !existsSync(dir)) continue;
    const secs = report.timings[`${tag} seconds`] - report.timings[`${tag} prepared`];
    const fps = Math.max(1, n / Math.max(1, secs)).toFixed(2);
    const file = join(out, `${tag}.mp4`);
    const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-framerate", fps, "-i", join(dir, "%05d.jpg"), "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "scale=1280:-2", file], { stdio: "inherit" });
    if (r.status === 0) clips.push(file);
    console.log(`${tag}: ${n} frames at ${fps} fps${r.status === 0 ? ` → ${file}` : ", ffmpeg failed"}`);
  }
  if (clips.length) {
    writeFileSync(join(out, "clips.txt"), clips.map((c) => `file '${c}'`).join("\n"));
    spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-f", "concat", "-safe", "0", "-i", join(out, "clips.txt"), "-c", "copy", join(out, "all.mp4")], { stdio: "inherit" });
  }
} finally {
  chrome.cleanup();
  server.close();
}
