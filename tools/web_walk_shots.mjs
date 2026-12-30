#!/usr/bin/env node
// The web build's check (M12w, README "The web build"): Build/CampusWeb (WebGLBuild.Walk, then tools/package_web.py)
// served from here and opened in headless Chrome (hasu-web-reader's scripts/headless_chrome.mjs: the heavy lock, ANGLE on
// Metal). It waits for the walk's "[campus] ready", takes a picture, then walks (W held: forward) for a few seconds while
// it saves frames, and joins them into out/web-walk.mp4 with ffmpeg. The page's console goes to out/web-walk-console.txt.
//   node tools/web_walk_shots.mjs [seconds of walking, default 6]
// WALK_QUERY adds to the page's query (addlights=vertex: the URP asset's own additional lights, WebShaders); WALK_TAG
// names the outputs out/web-walk-<tag>…
// WALK_HIDDEN=1 loads it in a background tab (another tab in front, as when a link is opened in a new tab and left), and
// brings it to the front once the walk is ready: a hidden tab gets no animation frames, and the start has to go on
// without them (StartUp; Plugins/WebGL/HasuWeb.jslib). WALK_WAIT gives up after that many seconds (default 600).
// WALK_LATENCY=<ms> delays every request that long (DevTools' network emulation), to time the start as from the CDN.
// WALK_MBPS=<megabits/s> caps the page's downloads at that rate, all of them together (the same emulation), to time
// the start on a slower line than this machine's own (a local run reads at 85-100 MB/s and hides what's downloaded).
// With WALK_MBPS the small files (StreamingAssets but its bundles) go gzipped, as the bucket holds them (web_sync's -Z).
// WALK_BUILD=<folder> plays another build than Build/CampusWeb (one kept from before a change, to time both alike).
// WALK_START_CLIP=1 also films the start: a picture a second from the page's opening to the walk being up, joined into
// out/web-walk<tag>-start.mp4 at four times speed, stamped with the page's second.
// WALK_LATER=1 stays after the clip until the walk says the files for later are in (WebFiles.FetchLater), within WALK_WAIT.
// The page's own start clock (StartUp's "[campus] start: … at N s") goes into the check's numbers as `startUp`.
// WALK_TURN=<px> first drags the camera round by that many pixels (+ is to the right, turning the view right; FollowCamera),
// and WALK_KEY holds another letter than W (s walks her back towards the camera); give such a run its own WALK_TAG.
// WALK_CDN=<version> plays the bucket's copy instead (gs://hasu-archive-assets/campus-web/), as the beta's campus-full.html
// does (its source()): from the CDN on the signer's prefix signature, under v=<version>, or each file through the
// signer's redirect when there's none (since hasu-web-reader #753 the signer hands out an empty one and redirects to
// Cloudflare R2, which has a new build once its mirror has copied it: web_sync.mjs's syncR2). The CDN keys on path + v, so a version it hasn't
// seen yet fetches every file from the bucket afresh (tools/web_sync.mjs checks an upload so). WALK_FOLDER=<build id>
// plays the build in campus-web/<build id>/ (web_sync's folders, under the same campus-web/ signature) instead of the
// files at campus-web/'s top.
// The numbers go to out/web-walk-check.json, read from the start and end pictures: the share of Unity's error magenta,
// how much the ground below the horizon varies (a flat colour is the ground missing) and the sky's brightness. It exits 1
// when the walk crashes, stalls, throws, or a picture has magenta or no ground.
import { spawnSync } from "node:child_process";
import { createReadStream, existsSync, mkdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, extname, join, relative, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { createGzip } from "node:zlib";

const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { launchChrome, sleep } = await import(pathToFileURL(resolve(hasu, "scripts/headless_chrome.mjs")).href);

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const root = resolve(project, process.env.WALK_BUILD ?? join("Build", "CampusWeb"));
const out = join(project, "out");
const seconds = Number(process.argv[2] ?? 6);
const tag = process.env.WALK_TAG ? `-${process.env.WALK_TAG}` : "";
const cdn = process.env.WALK_CDN;
const hidden = process.env.WALK_HIDDEN === "1";
/** seconds to wait for the walk (WALK_WAIT, default 600) */
const wait = Number(process.env.WALK_WAIT ?? 600);
const folder = process.env.WALK_FOLDER ?? "";
if (folder && !/^[0-9a-f]{12}$/.test(folder)) {
  console.error(`WALK_FOLDER is a build's folder under campus-web/ (12 hex digits, tools/web_sync.mjs): ${folder}`);
  process.exit(2);
}
const turn = Number(process.env.WALK_TURN ?? 0), letter = (process.env.WALK_KEY ?? "w").toLowerCase();
if (!Number.isFinite(turn) || !/^[a-z]$/.test(letter)) {
  console.error("WALK_TURN is a number of pixels and WALK_KEY one letter");
  process.exit(2);
}
const signer = process.env.HASU_SIGNER ?? "https://hasu-asset-signer-396219585185.us-central1.run.app";
// (the bounds: magenta as CampusSmoke counts it, but a smaller share, so a part as small as the eyes' highlight (#123)
// fails; the start's ground at the gate varies by about 41, a missing one by nothing, 2026-12-28)
const MAX_MAGENTA = 1e-4, MIN_GROUND = 4;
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
  // (as the page's source() does: on the prefix signature straight from its base, else each file through the signer's
  // redirect, which an empty signature also means: the signer's r2 mode, hasu-web-reader #753)
  const sigs = await fetch(${JSON.stringify(signer)} + "/sign-prefixes", { credentials: "omit" }).then((r) => r.json()).catch(() => null);
  const sig = sigs?.prefixes?.["campus-web/"], dir = "campus-web/" + ${JSON.stringify(folder ? `${folder}/` : "")}, v = "v=" + ${JSON.stringify(cdn ?? "")};
  const base = sig ? sigs.base + "/" + dir : ${JSON.stringify(signer)} + "/" + dir, query = sig ? v + "&" + sig : v;
  console.log("[web-source] files from " + base + (sig ? " (the prefix signature)" : " (through the signer)"));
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
  const type = types[extname(path)] ?? "application/octet-stream";
  const rel = relative(root, path).split(/[\\/]/);
  if (process.env.WALK_MBPS && rel[0] === "StreamingAssets" && rel[1] !== "bundles") {
    res.writeHead(200, { "Content-Type": type, "Content-Encoding": "gzip" });
    createReadStream(path).pipe(createGzip()).pipe(res);
    return;
  }
  res.writeHead(200, { "Content-Type": type });
  createReadStream(path).pipe(res);
}).listen(0, "127.0.0.1");
await new Promise((r) => server.once("listening", r));

const chrome = await launchChrome({ width: 1280, height: 720 });
const frames = join(out, `web-walk${tag}-frames`);
const check = { source: cdn ? `cdn campus-web/${folder ? `${folder}/` : ""} v=${cdn}` : relative(project, root), hidden, readySeconds: null, errors: [], shots: {}, failures: [] };
const crashed = (l) => l.startsWith("error: [campus]") || l.includes("[web-check]") || /out of memory|RuntimeError|Aborted/.test(l);
try {
  // the page's console, kept for this script (Unity's default page doesn't keep it)
  // WALK_LATENCY=<ms>: each request that long in coming (DevTools' network emulation), as from the CDN rather than this machine
  // WALK_MBPS=<megabits/s>: all of its downloads together no faster than that
  if (process.env.WALK_LATENCY || process.env.WALK_MBPS) {
    const latency = Number(process.env.WALK_LATENCY ?? 0), mbps = Number(process.env.WALK_MBPS ?? 0);
    if (!(latency >= 0)) throw new Error(`WALK_LATENCY is milliseconds, a number: ${process.env.WALK_LATENCY}`);
    if (!(mbps >= 0)) throw new Error(`WALK_MBPS is megabits a second, a number: ${process.env.WALK_MBPS}`);
    await chrome.send("Network.enable");
    await chrome.send("Network.emulateNetworkConditions", { offline: false, latency, downloadThroughput: mbps ? mbps * 1e6 / 8 : -1, uploadThroughput: -1 });
    check.network = { latencyMs: latency, mbps: mbps || null };
  }
  // (the resource timings of every download, for WALK_LATER's progress: the browser keeps 250 by default)
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: "performance.setResourceTimingBufferSize(100000);" });
  await chrome.send("Page.addScriptToEvaluateOnNewDocument", { source: `window.__log = [];
    for (const k of ["log", "warn", "error"]) { const was = console[k]; console[k] = (...a) => { window.__log.push(k + ": " + a.join(" ")); was(...a); }; }` });
  // (another tab in front: this one's document.hidden, and its animation frames stop)
  let walkTab = null;
  if (hidden) {
    walkTab = (await chrome.send("Target.getTargets")).targetInfos.find((t) => t.type === "page" && t.attached)?.targetId;
    if (!walkTab) throw new Error("WALK_HIDDEN: the walk's tab wasn't found");
    const front = await chrome.send("Target.createTarget", { url: "about:blank" });
    await chrome.send("Target.activateTarget", { targetId: front.targetId });
    await sleep(500);
    console.log(`  the walk's tab is ${await chrome.evaluate("document.visibilityState")}`);
  }
  // (focused, as a page the user is looking at: the clip's clicks and keys left headless Chrome's page unfocused, and an
  // unfocused headless page gets no animation frames, so the walk, its loop running on them, stood still after the clip;
  // a hidden tab's is turned on once it's brought to the front)
  if (!hidden) await chrome.send("Emulation.setFocusEmulationEnabled", { enabled: true });
  const t0 = Date.now();
  await chrome.send("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/index.html${process.env.WALK_QUERY ? "?" + process.env.WALK_QUERY : ""}` });
  let log = [], shown = 0;
  const startFrames = join(out, `web-walk${tag}-start-frames`);
  const filmed = []; // (each picture and its second since the page was asked for: a picture takes a while, so not one a second exactly)
  if (process.env.WALK_START_CLIP === "1") { rmSync(startFrames, { recursive: true, force: true }); mkdirSync(startFrames, { recursive: true }); }
  for (let i = 0; i < wait && !log.some((l) => l.includes("[campus] ready") || crashed(l)); i++) {
    await sleep(1000);
    if (process.env.WALK_START_CLIP === "1") {
      const data = (await chrome.send("Page.captureScreenshot", { format: "jpeg", quality: 70 }).catch(() => null))?.data;
      if (data) {
        const file = join(startFrames, `${String(i).padStart(4, "0")}.jpg`);
        writeFileSync(file, Buffer.from(data, "base64"));
        filmed.push({ file, at: (Date.now() - t0) / 1000 });
      }
    }
    log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
    // (as they come: what the walk says, and errors)
    for (; shown < log.length; shown++)
      if (log[shown].includes("[campus]") || log[shown].startsWith("error")) console.log(`  ${((Date.now() - t0) / 1000).toFixed(0)} s ${log[shown].slice(0, 240)}`);
  }
  console.log(`after ${((Date.now() - t0) / 1000).toFixed(0)} s`);
  if (process.env.WALK_START_CLIP === "1" && filmed.length) {
    // each picture held until the next, at four times speed, stamped with the page's second (the first's plus 4 × the clip's)
    const list = join(startFrames, "list.txt");
    writeFileSync(list, filmed.map((f, k) => `file '${f.file}'\nduration ${(((filmed[k + 1]?.at ?? f.at + 1) - f.at) / 4).toFixed(4)}\n`).join("") +
      `file '${filmed.at(-1).file}'\n`);
    const stamp = `drawtext=fontfile=/System/Library/Fonts/Supplemental/Arial.ttf:text='%{eif\\:${filmed[0].at.toFixed(2)}+t*4\\:d} s':x=24:y=24:fontsize=44:fontcolor=white:box=1:boxcolor=black@0.6:boxborderw=10`;
    const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-f", "concat", "-safe", "0", "-i", list,
      "-vf", `fps=8,${stamp},scale=1280:-2`, "-c:v", "libx264", "-pix_fmt", "yuv420p", join(out, `web-walk${tag}-start.mp4`)], { stdio: "inherit" });
    console.log(r.status === 0 ? `the start filmed → out/web-walk${tag}-start.mp4` : "the start's film: ffmpeg failed");
  }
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
    if (hidden) {
      check.hiddenAtReady = await chrome.evaluate("document.hidden");
      if (!check.hiddenAtReady) check.failures.push("the walk's tab wasn't hidden when the walk was ready");
      await chrome.send("Target.activateTarget", { targetId: walkTab });
      await chrome.send("Emulation.setFocusEmulationEnabled", { enabled: true });
      await sleep(500);
      if (await chrome.evaluate("document.hidden")) check.failures.push("the walk's tab didn't come to the front");
    }
    await sleep(2000);
    // focus the canvas (dragging by WALK_TURN pixels on the way), then hold the key
    await chrome.send("Input.dispatchMouseEvent", { type: "mousePressed", x: 640, y: 360, button: "left", buttons: 1, clickCount: 1 });
    for (let dx = 0; Math.abs(dx) < Math.abs(turn); dx += Math.sign(turn) * 10) {
      await chrome.send("Input.dispatchMouseEvent", { type: "mouseMoved", x: 640 + dx, y: 360, button: "left", buttons: 1 });
      await sleep(50);
    }
    await chrome.send("Input.dispatchMouseEvent", { type: "mouseReleased", x: 640 + turn, y: 360, button: "left", clickCount: 1 });
    if (turn) await sleep(1000);
    await judge("start", await shot(join(out, `web-walk${tag}-start.png`)));
    rmSync(frames, { recursive: true, force: true });
    mkdirSync(frames, { recursive: true });
    const upper = letter.toUpperCase().charCodeAt(0);
    const key = { key: letter, code: `Key${letter.toUpperCase()}`, windowsVirtualKeyCode: upper, nativeVirtualKeyCode: upper };
    await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key });
    const start = Date.now();
    let n = 0;
    while (Date.now() - start < seconds * 1000) {
      await shot(join(frames, `${String(n++).padStart(4, "0")}.png`));
      if (n % 10 === 0) await chrome.send("Input.dispatchKeyEvent", { type: "keyDown", ...key, autoRepeat: true });
    }
    await chrome.send("Input.dispatchKeyEvent", { type: "keyUp", ...key });
    await judge("end", await shot(join(out, `web-walk${tag}-end.png`)));
    const fps = n / seconds;
    const r = spawnSync("ffmpeg", ["-loglevel", "error", "-y", "-framerate", fps.toFixed(2), "-i", join(frames, "%04d.png"),
      "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "scale=1280:-2", join(out, `web-walk${tag}.mp4`)], { stdio: "inherit" });
    console.log(`${n} frames (${fps.toFixed(1)} fps captured)${r.status === 0 ? ` → out/web-walk${tag}.mp4` : ", ffmpeg failed"}`);
    // WALK_LATER=1: until the files for later are in (or WALK_WAIT runs out)
    const laterIn = (l) => l.includes("[campus] web files: the ") && l.includes(" for later in");
    // (every 10 s: the small files and bundles downloaded so far, and whether the page still draws: the walk's loop and
    // its downloads' callbacks run on animation frames)
    const progress = `(async () => {
      const r = performance.getEntriesByType("resource").filter((e) => e.name.includes("/StreamingAssets/"));
      const bundles = r.filter((e) => e.name.includes("/StreamingAssets/bundles/"));
      const drawing = await new Promise((ok) => { const t = setTimeout(() => ok(false), 2000); requestAnimationFrame(() => { clearTimeout(t); ok(true); }); });
      return \`\${r.length - bundles.length} small files, \${bundles.length} bundles downloaded; \${drawing ? "drawing" : "NOT drawing"}\`;
    })()`;
    if (process.env.WALK_LATER === "1") {
      for (let i = 0; (Date.now() - t0) / 1000 < wait && !log.some(laterIn); i++, await sleep(1000)) {
        log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
        if (i % 10 === 0) console.log(`  ${((Date.now() - t0) / 1000).toFixed(0)} s ${await chrome.evaluate(progress, 15000).catch((e) => `(${e.message})`)}`);
      }
      const said = log.find(laterIn);
      if (!said) check.failures.push(`the files for later weren't in after ${wait} s`);
      else if (/ failed/.test(said)) check.failures.push(`some files for later failed: ${said.slice(said.indexOf("the "), 200)}`);
    }
  } else {
    await shot(join(out, `web-walk${tag}-stalled.png`));
    check.failures.push(log.some(crashed) ? "the walk crashed" : `the walk wasn't ready after ${wait} s`);
  }
  log = await chrome.evaluate("window.__log || []", 15000).catch(() => log);
  writeFileSync(join(out, `web-walk${tag}-console.txt`), log.join("\n"));
  check.errors = log.filter((l) => l.startsWith("error")).map((l) => l.slice(0, 300));
  // the page's start clock: each step's time (s since the page opened), and when the files for later were in
  check.startUp = Object.fromEntries(log.map((l) => l.match(/\[campus\] start: (.+?) at ([\d.]+) s/)).filter(Boolean).map((m) => [m[1], Number(m[2])]));
  const later = log.map((l) => l.match(/\[campus\] web files: the (\d+) for later in at ([\d.]+) s \((\d+) MB/)).find(Boolean);
  if (later) check.startUp["the files for later in"] = Number(later[2]);
  const thrown = log.filter((l) => /Exception|RuntimeError/.test(l));
  if (thrown.length) check.failures.push(`${thrown.length} exception(s), the first: ${thrown[0].slice(0, 200)}`);
} finally {
  chrome.cleanup();
  server.close();
}
check.pass = check.failures.length === 0;
writeFileSync(join(out, `web-walk${tag}-check.json`), JSON.stringify(check, null, 2));
console.log(`web check (${check.source}): ${check.pass ? "passed" : "FAILED: " + check.failures.join("; ")}`);
for (const step of ["the start's files in", "the walk up", "the files for later in"])
  if (check.startUp?.[step] != null) console.log(`  ${step} at ${check.startUp[step]} s (the page's clock)`);
for (const [name, m] of Object.entries(check.shots))
  console.log(`  ${name}: magenta ${(m.magenta * 100).toFixed(3)}%, ground varies by ${m.groundSd}, sky ${m.skyMean}`);
if (check.errors.length) console.log(`  ${check.errors.length} console error(s): out/web-walk${tag}-console.txt`);
process.exit(check.pass ? 0 : 1);
