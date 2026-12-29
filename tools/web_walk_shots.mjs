#!/usr/bin/env node
// The web build's check (M12w, README "The web build"): Build/CampusWeb (WebGLBuild.Walk, then tools/package_web.py)
// served from here and opened in headless Chrome (hasu-web-reader's scripts/headless_chrome.mjs: the heavy lock, ANGLE on
// Metal). It waits for the walk's "[campus] ready", takes a picture, then walks forward (W held) for a few seconds while
// it saves frames, and joins them into out/web-walk.mp4 with ffmpeg. The page's console goes to out/web-walk-console.txt.
//   node tools/web_walk_shots.mjs [seconds of walking, default 6]
// WALK_QUERY adds to the page's query (addlights=vertex: the URP asset's own additional lights, WebShaders); WALK_TAG
// names the outputs out/web-walk-<tag>…
// WALK_LATENCY=<ms> delays every request that long (DevTools' network emulation), to time the start as from the CDN.
// WALK_CDN=<version> plays the bucket's copy instead (gs://hasu-archive-assets/campus-web/), as the beta's campus-full.html
// does: from the CDN on the signer's prefix signature, under v=<version>. The CDN keys on path + v, so a version it hasn't
// seen yet fetches every file from the bucket afresh (tools/web_sync.mjs checks an upload so).
// The numbers go to out/web-walk-check.json, read from the start and end pictures: the share of Unity's error magenta,
// how much the ground below the horizon varies (a flat colour is the ground missing) and the sky's brightness; and the
// page's frame rate during the walk. It exits 1 when the walk crashes, stalls, throws, runs throttled, or a picture has
// magenta or no ground.
// The page counts as focused from the start (DevTools' focus emulation): headless, a page that has taken the keyboard's
// focus turns hidden without it, and Chrome may throttle a hidden page (#150 measured 3–4 frames a second).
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
const cdn = process.env.WALK_CDN;
const signer = process.env.HASU_SIGNER ?? "https://hasu-asset-signer-396219585185.us-central1.run.app";
// (the bounds: magenta as CampusSmoke counts it, but a smaller share, so a part as small as the eyes' highlight (#123)
// fails; the start's ground at the gate varies by about 41, a missing one by nothing, 2026-12-28)
const MAX_MAGENTA = 1e-4, MIN_GROUND = 4;
// (a throttled page ran at 3–4 frames a second in #150, an unthrottled one at about 60 here, 2026-12-28)
const MIN_FPS = 20;
if (!cdn && !existsSync(join(root, "StreamingAssets", "files.json"))) {
  console.error("no Build/CampusWeb/StreamingAssets/files.json: build (WebGLBuild.Walk) and package (tools/package_web.py) first");
  process.exit(2);
}
mkdirSync(out, { recursive: true });

// the bucket's copy, loaded as campus-full.html loads it (hasu-web-reader's src/campus/full/main.ts)
const cdnPage = `<!doctype html><html><body style="margin:0;background:#000;overflow:hidden">
<canvas id="unity-canvas" width="1280" height="720" style="width:100vw;height:100vh;display:block" tabindex="-1"></canvas>
<script>
(async () => {
  const sigs = await (await fetch(${JSON.stringify(signer)} + "/sign-prefixes", { credentials: "omit" })).json();
  if (!sigs.prefixes || !sigs.prefixes["campus-web/"]) throw new Error("the signer signs no campus-web/");
  const base = sigs.base + "/campus-web/", query = "v=" + ${JSON.stringify(cdn ?? "")} + "&" + sigs.prefixes["campus-web/"];
  window.hasuAssetQuery = query;
  const url = (p) => base + p + "?" + query;
  const s = document.createElement("script");
  s.src = url("Build/CampusWeb.loader.js");
  s.onerror = () => console.error("[web-check] the loader didn't load");
  s.onload = () => createUnityInstance(document.getElementById("unity-canvas"), {
    dataUrl: url("Build/CampusWeb.data.unityweb"), frameworkUrl: url("Build/CampusWeb.framework.js.unityweb"),
    codeUrl: url("Build/CampusWeb.wasm.unityweb"), streamingAssetsUrl: base + "StreamingAssets",
    companyName: "DefaultCompany", productName: "Hasunosora Campus Walk", productVersion: "1.0",
  }).catch((e) => console.error("[web-check] " + e));
  document.body.appendChild(s);
})().catch((e) => console.error("[web-check] " + e));
</script></body></html>`;

const types = { ".html": "text/html", ".js": "application/javascript", ".wasm": "application/wasm", ".json": "application/json", ".css": "text/css" };
const server = createServer((req, res) => {
  const pathname = decodeURIComponent(new URL(req.url, "http://x").pathname);
  if (cdn) {
    if (pathname === "/index.html") res.writeHead(200, { "Content-Type": "text/html" }).end(cdnPage);
    else res.writeHead(404).end();
    return;
  }
  const path = join(root, pathname);
  if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) { res.writeHead(404).end(); return; }
  res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream" });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));

const chrome = await launchChrome({ width: 1280, height: 720 });
const frames = join(out, `web-walk${tag}-frames`);
const check = { source: cdn ? `cdn v=${cdn}` : "Build/CampusWeb", readySeconds: null, errors: [], shots: {}, failures: [] };
const crashed = (l) => l.startsWith("error: [campus]") || l.includes("[web-check]") || /out of memory|RuntimeError|Aborted/.test(l);
try {
  // the page's console, kept for this script (Unity's default page doesn't keep it)
  // WALK_LATENCY=<ms>: each request that long in coming (DevTools' network emulation), as from the CDN rather than this machine
  if (process.env.WALK_LATENCY) {
    if (!(Number(process.env.WALK_LATENCY) >= 0)) throw new Error(`WALK_LATENCY is milliseconds, a number: ${process.env.WALK_LATENCY}`);
    await chrome.send("Network.enable");
    await chrome.send("Network.emulateNetworkConditions", { offline: false, latency: Number(process.env.WALK_LATENCY), downloadThroughput: -1, uploadThroughput: -1 });
  }
  await chrome.send("Emulation.setFocusEmulationEnabled", { enabled: true });
  // (and the page's animation frames, counted, for its frame rate, and how often it turned hidden)
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: `window.__log = []; window.__frames = 0; window.__hidden = 0;
    for (const k of ["log", "warn", "error"]) { const was = console[k]; console[k] = (...a) => { window.__log.push(k + ": " + a.join(" ")); was(...a); }; }
    const tick = () => { window.__frames++; requestAnimationFrame(tick); }; requestAnimationFrame(tick);
    document.addEventListener("visibilitychange", () => { if (document.visibilityState === "hidden") window.__hidden++; });` });
  // (hasFocus() is always true under the emulation: whether the canvas holds the keyboard's focus is what tells)
  const page = () => chrome.evaluate(`({ frames: window.__frames, at: performance.now(), hidden: window.__hidden,
    visibility: document.visibilityState, canvasFocused: document.activeElement === document.getElementById("unity-canvas") })`, 15000).catch(() => null);
  const t0 = Date.now();
  await chrome.send("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/index.html${process.env.WALK_QUERY ? "?" + process.env.WALK_QUERY : ""}` });
  let log = [], shown = 0;
  for (let i = 0; i < 600 && !log.some((l) => l.includes("[campus] ready") || crashed(l)); i++) {
    await sleep(1000);
    log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
    // (as they come: what the walk says, and errors)
    for (; shown < log.length; shown++)
      if (log[shown].includes("[campus]") || log[shown].startsWith("error")) console.log(`  ${((Date.now() - t0) / 1000).toFixed(0)} s ${log[shown].slice(0, 240)}`);
  }
  console.log(`after ${((Date.now() - t0) / 1000).toFixed(0)} s`);
  writeFileSync(join(out, `web-walk${tag}-console.txt`), log.join("\n"));
  const shot = async (file) => {
    const data = (await chrome.send("Page.captureScreenshot", { format: "png" })).data;
    writeFileSync(file, Buffer.from(data, "base64"));
    return data;
  };
  // A picture's numbers, worked out in the page: the share of error-magenta pixels; the ground's spread of brightness
  // below the horizon, either side of the member in the middle; the sky's mean brightness above it, clear of the HUD.
  const measure = (png) => chrome.evaluate(`(async () => {
    const bmp = await createImageBitmap(await (await fetch("data:image/png;base64,${png}")).blob());
    const c = new OffscreenCanvas(bmp.width, bmp.height), g = c.getContext("2d");
    g.drawImage(bmp, 0, 0);
    const { data, width: w, height: h } = g.getImageData(0, 0, bmp.width, bmp.height);
    const lum = (i) => 0.2126 * data[i] + 0.7152 * data[i + 1] + 0.0722 * data[i + 2];
    let magenta = 0;
    for (let i = 0; i < data.length; i += 4) if (data[i] > 230 && data[i + 1] < 30 && data[i + 2] > 230) magenta++;
    const stats = (x0, x1, y0, y1, skip) => {
      let n = 0, s = 0, s2 = 0;
      for (let y = Math.floor(y0 * h); y < y1 * h; y++)
        for (let x = Math.floor(x0 * w); x < x1 * w; x++) {
          if (skip && x > 0.35 * w && x < 0.65 * w) continue;
          const v = lum((y * w + x) * 4); n++; s += v; s2 += v * v;
        }
      const mean = s / n;
      return { mean, sd: Math.sqrt(Math.max(0, s2 / n - mean * mean)) };
    };
    const ground = stats(0.05, 0.95, 0.75, 0.97, true), sky = stats(0.25, 0.7, 0.08, 0.22, false);
    return { magenta: magenta / (w * h), groundSd: ground.sd, groundMean: ground.mean, skyMean: sky.mean };
  })()`, 60000);
  const judge = async (name, png) => {
    const m = await measure(png);
    check.shots[name] = Object.fromEntries(Object.entries(m).map(([k, v]) => [k, Number(v.toPrecision(3))]));
    if (m.magenta > MAX_MAGENTA) check.failures.push(`${name}: ${(m.magenta * 100).toFixed(3)}% error magenta`);
    if (m.groundSd < MIN_GROUND) check.failures.push(`${name}: no ground (its brightness varies by ${m.groundSd.toFixed(1)})`);
  };
  if (log.some((l) => l.includes("[campus] ready"))) {
    check.readySeconds = Math.round((Date.now() - t0) / 1000);
    await sleep(2000);
    await judge("start", await shot(join(out, `web-walk${tag}-start.png`)));
    // focus the canvas (not a click, #150), then hold W
    await chrome.evaluate(`document.getElementById("unity-canvas").focus()`, 15000);
    rmSync(frames, { recursive: true, force: true });
    mkdirSync(frames, { recursive: true });
    const key = { key: "w", code: "KeyW", windowsVirtualKeyCode: 87, nativeVirtualKeyCode: 87 };
    await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key });
    const before = await page(), start = Date.now();
    let n = 0;
    while (Date.now() - start < seconds * 1000) {
      await shot(join(frames, `${String(n++).padStart(4, "0")}.png`));
      if (n % 10 === 0) await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key, autoRepeat: true });
    }
    await chrome.send("Input.dispatchKeyEvent", { type: "keyUp", ...key });
    // the page's frame rate over the walk, whether it ever turned hidden, and whether the canvas held the keyboard's focus
    const after = await page();
    if (!before || !after) check.failures.push("the page's frame rate couldn't be read");
    else {
      check.walk = { fps: +((after.frames - before.frames) / ((after.at - before.at) / 1000)).toFixed(1), timesHidden: after.hidden, canvasFocused: after.canvasFocused };
      if (check.walk.fps < MIN_FPS || after.hidden > 0)
        check.failures.push(`the page ran throttled (${check.walk.fps} frames a second, hidden ${after.hidden} time(s))`);
    }
    await judge("end", await shot(join(out, `web-walk${tag}-end.png`)));
    const fps = n / seconds;
    const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-framerate", fps.toFixed(2), "-i", join(frames, "%04d.png"),
      "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "scale=1280:-2", join(out, `web-walk${tag}.mp4`)], { stdio: "inherit" });
    console.log(`${n} frames (${fps.toFixed(1)} fps captured)${r.status === 0 ? ` → out/web-walk${tag}.mp4` : ", ffmpeg failed"}`);
  } else {
    await shot(join(out, `web-walk${tag}-stalled.png`));
    check.failures.push(log.some(crashed) ? "the walk crashed" : "the walk wasn't ready after 600 s");
  }
  log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
  writeFileSync(join(out, `web-walk${tag}-console.txt`), log.join("\n"));
  check.errors = log.filter((l) => l.startsWith("error")).map((l) => l.slice(0, 300));
  const thrown = log.filter((l) => /Exception|RuntimeError/.test(l));
  if (thrown.length) check.failures.push(`${thrown.length} exception(s), the first: ${thrown[0].slice(0, 200)}`);
} finally {
  chrome.cleanup();
  server.close();
}
check.pass = check.failures.length === 0;
writeFileSync(join(out, `web-walk${tag}-check.json`), JSON.stringify(check, null, 2));
console.log(`web check (${check.source}): ${check.pass ? "passed" : "FAILED: " + check.failures.join("; ")}`);
if (check.walk) console.log(`  walk: ${check.walk.fps} frames a second, hidden ${check.walk.timesHidden} time(s), canvas ${check.walk.canvasFocused ? "" : "not "}focused`);
for (const [name, m] of Object.entries(check.shots))
  console.log(`  ${name}: magenta ${(m.magenta * 100).toFixed(3)}%, ground varies by ${m.groundSd}, sky ${m.skyMean}`);
if (check.errors.length) console.log(`  ${check.errors.length} console error(s): out/web-walk${tag}-console.txt`);
process.exit(check.pass ? 0 : 1);
