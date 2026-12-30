#!/usr/bin/env node
// Keeps the site's copy of the web build (gs://hasu-archive-assets/campus-web/, which hasu-web-reader's beta plays as
// campus-full.html) in step with this checkout (#138; README, "Keeping the site's copy in step"). Two steps: a session's
// upload waits for the user's OK; tools/web_sync_auto.mjs uploads each new main on its own and leaves pointing the beta
// at it to the user (#188):
//   node tools/web_sync.mjs --at <commit> [--rebuild]   check the worktree out at that commit (origin/main, a branch, a
//       hash) and do the plain run below there, all under the checkout's lock (web_sync_lock.mjs, #187): never git
//       checkout in the web-sync worktree yourself, as another session's run may be using it
//   node tools/web_sync.mjs [--rebuild]   rebuild the player only if its sources changed since the last build or the
//       one in Build/CampusWeb isn't one to go up (Brotli, as WebGLBuild's Build/CampusWeb.json says; a build made here
//       directly isn't compressed), or always (--rebuild); package the game data, check it in headless Chrome (web_walk_shots.mjs), and compare it with
//       the folder the beta plays: what would go up is printed and kept in out/web-sync-plan.json (none if the checkout
//       moved during the run)
//   node tools/web_sync.mjs --upload <build id>   put that plan's build (the one shown the user: the plan must be for
//       that build id), if it's still the one checked, into a folder of its own,
//       campus-web/<build id>/, never the one the beta plays: the files it shares with the beta's folder are copied
//       inside the bucket, the rest uploaded. Then put that folder on R2 (syncR2), check it through the CDN and, if that passes, point the
//       beta at it (the pointer, below); the handoff for hasu-web-reader (out/web-sync-handoff.md) asks for the page's
//       switch to the pointer until it reads it, then only names the folders that can go. With --no-point it stops after
//       the CDN check, the beta left as it was. Its outcome goes to out/web-sync-upload.json
//   node tools/web_sync.mjs --status   which folder the beta plays, and its version of campus-web/ against the bucket's
//   node tools/web_sync.mjs --point <build id>   check a folder that's up through the CDN, then point the beta at it
//       (rolling back is pointing at an older one)
//   node tools/web_sync.mjs --remove-old   remove the build folders but the newest WEB_SYNC_KEEP (3), the beta's and the
//       one the pointer named before it (its rollback); a folder not holding its whole build (an upload going on) stays
//   --dry-run (alone or with --upload)   build, package and check nothing, write nothing: compare the build already in
//       Build/CampusWeb with the bucket and print what --upload would do and the handoff it would write
// Uploading into the folder the beta plays broke the beta (2026-12-28): until hasu-web-reader regenerated the folder's
// version and deployed, the CDN served one build's files with the other's. A folder per build can't mix: the beta keeps
// its folder until its page names the new one (the user, 2026-12-28). Old folders go with --remove-old, which
// web_sync_auto.mjs runs after each upload (the user, 2026-12-29); nothing else here deletes from the bucket.
// The pointer: campus-web/current.json names the folder the beta plays ({"folder": "campus-web/<build id>/", "build": …}),
// written after a folder's check through the CDN passes, so a release needs nothing from hasu-web-reader once its page
// reads it (the user, 2026-12-28; before that, FOLDER in its src/campus/full/main.ts names the folder, and the handoff
// asks for the switch). The page reads it through the signer, uncached: the CDN caches everything for a week
// (FORCE_CACHE_ALL), so it never serves the pointer. Since hasu-web-reader #753 (2026-12-30) the signer redirects to
// Cloudflare R2, filled from the bucket by its mirror job: --upload and --point run it over the folder before the check
// and over the pointer after writing it (syncR2), and Cloudflare keeps the pointer up to an hour, so a new one reaches
// the beta within the hour.
// Only changed files go up: the small files go gzipped (gcloud's -Z), and gzip's header holds a time, so an unchanged one
// uploaded again gets a new MD5. That repo is changed from its own sessions, so this writes what to ask them.
// One run at a time in a checkout: every form but --status takes the checkout's lock, and a second run exits 3 naming who
// holds it, or waits up to WEB_SYNC_WAIT_MIN minutes.
// Run it with the sandbox off, as any Unity run.
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { constants, copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { gunzipSync } from "node:zlib";
import { takeLock } from "./web_sync_lock.mjs";

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const out = join(project, "out");
const build = join(project, "Build", "CampusWeb");
// campus-web/ is the prefix the signer signs and hasu-web-reader versions as one (WHOLE_FOLDERS); each build goes in a
// folder of its own under it, named by its build id (buildId below). The files at campus-web/'s top are the build the
// beta played before there were build folders.
const BUCKET = "gs://hasu-archive-assets", ROOT = "campus-web";
const BUILD_DIR = /^[0-9a-f]{12}$/;
const POINTER = "current.json";
const statePath = join(out, "web-sync.json"), planPath = join(out, "web-sync-plan.json"), handoffPath = join(out, "web-sync-handoff.md");
// the editor with the WebGL module (README, "The WebGL editor"); WEBGL_EDITOR overrides it, not UNITY_EDITOR, which often
// names the usual editor
const webEditor = process.env.WEBGL_EDITOR ?? resolve(homedir(), ".cache/hasu-campus/unity-2022.3.62f2-webgl/Unity.app/Contents/MacOS/Unity");
const argv = process.argv.slice(2);
const valueOf = (flag) => (argv.includes(flag) ? argv[argv.indexOf(flag) + 1] ?? "" : null);
const pointAt = valueOf("--point"), atRef = valueOf("--at");
// --upload's build id, if given: the plan's must be that one
const uploadId = BUILD_DIR.test(valueOf("--upload") ?? "") ? valueOf("--upload") : null;
const flags = new Set(argv.filter((a) => a !== pointAt && a !== atRef && a !== uploadId));
for (const f of flags) {
  if (["--rebuild", "--upload", "--no-point", "--status", "--dry-run", "--point", "--at", "--remove-old"].includes(f)) continue;
  console.error(f === "--prune" ? "web_sync: --prune is gone: --upload fills a new folder, which gets only the build's files"
    : `web_sync: unknown option ${f} (--at <commit>, --rebuild, --upload <build id> [--no-point], --status, --dry-run, ` +
      "--point <build id>, --remove-old)");
  process.exit(2);
}
if (pointAt !== null && !BUILD_DIR.test(pointAt)) {
  console.error(`web_sync: --point takes a build id, a folder's name under campus-web/ (12 hex digits): ${pointAt}`);
  process.exit(2);
}
if (flags.has("--no-point") && !flags.has("--upload")) {
  console.error("web_sync: --no-point goes with --upload");
  process.exit(2);
}
if (flags.has("--remove-old") && [...flags].some((f) => f !== "--remove-old" && f !== "--dry-run")) {
  console.error("web_sync: --remove-old goes alone (or with --dry-run)");
  process.exit(2);
}
if (flags.has("--upload") && !uploadId && !flags.has("--dry-run")) {
  console.error("web_sync: --upload takes the build id of the plan the user saw (\"to upload, once the user says so: …\"): " +
    "another run may have written a newer plan since");
  process.exit(2);
}
if (atRef !== null && (!atRef || atRef.startsWith("-") || ["--upload", "--point", "--status", "--dry-run"].some((f) => flags.has(f)))) {
  console.error("web_sync: --at <commit> (origin/main, a branch, a hash) checks the worktree out for the plain run; it goes with --rebuild only");
  process.exit(2);
}
const dryRun = flags.has("--dry-run");
mkdirSync(out, { recursive: true });

const run = (cmd, args, opts = {}) => {
  const r = spawnSync(cmd, args, { stdio: "inherit", cwd: project, ...opts });
  if (r.status !== 0) {
    console.error(`web_sync: ${cmd} ${args.slice(0, 4).join(" ")}… failed (${r.status ?? r.signal})`);
    process.exit(r.status || 1);
  }
};
const capture = (cmd, args, opts = {}) => {
  const r = spawnSync(cmd, args, { cwd: project, maxBuffer: 1 << 30, ...opts });
  if (r.status !== 0) {
    console.error(`web_sync: ${cmd} ${args.slice(0, 4).join(" ")}… failed: ${String(r.stderr).trim().slice(-500)}`);
    process.exit(1);
  }
  return r.stdout;
};
const sha1 = (data) => createHash("sha1").update(data).digest("hex");
const readJson = (path, fallback) => (existsSync(path) ? JSON.parse(readFileSync(path, "utf8")) : fallback);
// what WebGLBuild says it built (Build/CampusWeb.json, beside the folder), against what goes up: Brotli, this run's switches
const builtAs = () => readJson(`${build}.json`, null);
const goesUp = (b = builtAs()) => !!b && b.compression === "brotli" && b.dev === (process.env.WEBGL_DEV === "1") &&
  b.gpuSkinning === (process.env.WEBGL_GPUSKIN !== "0");
const mb = (bytes) => (bytes >= 1e9 ? `${(bytes / 1e9).toFixed(1)} GB` : `${(bytes / 1e6).toFixed(bytes < 1e7 ? 1 : 0)} MB`);

/** The player's sources: what WebGLBuild.Walk compiles and bakes (committed, changed or new), and its switches. */
function sources() {
  const paths = ["Assets", "Packages", "ProjectSettings"];
  const h = createHash("sha1");
  h.update(capture("git", ["rev-parse", ...paths.map((p) => `HEAD:${p}`)]));
  h.update(capture("git", ["diff", "HEAD", "--binary", "--", ...paths]));
  for (const f of String(capture("git", ["ls-files", "-z", "--others", "--exclude-standard", "--", ...paths])).split("\0").filter(Boolean)) {
    const path = join(project, f);
    if (existsSync(path) && statSync(path).isFile()) h.update(f).update(readFileSync(path));
  }
  // MagicaCloth 2 is compiled in but git-ignored (paid): its files' names, sizes and times
  const walk = (dir) => {
    for (const e of existsSync(dir) ? readdirSync(dir, { withFileTypes: true }) : []) {
      const path = join(dir, e.name);
      if (e.isDirectory()) walk(path);
      else { const st = statSync(path); h.update(`${relative(project, path)} ${st.size} ${st.mtimeMs}`); }
    }
  };
  walk(join(project, "Assets", "MagicaCloth2"));
  h.update(`WEBGL_DEV=${process.env.WEBGL_DEV ?? ""} WEBGL_GPUSKIN=${process.env.WEBGL_GPUSKIN ?? ""}`);
  return h.digest("hex");
}

/** Whether the bucket stores this file gzipped (the small files the player copies in; not the bundles or the player). */
const gzipped = (rel) => rel.startsWith("StreamingAssets/") && !rel.startsWith("StreamingAssets/bundles/");

/**
 * Every file of the build with what it's compared by: a gzipped one by its content's hash in files.json (the bucket's MD5
 * is of the gzip), files.json itself by its content, the rest by the MD5 the bucket keeps (base64, as gcloud lists it).
 */
function localFiles() {
  const listing = JSON.parse(readFileSync(join(build, "StreamingAssets", "files.json"), "utf8"));
  const hashes = new Map(listing.files.map((e) => [`StreamingAssets/${e.path}`, e.hash]));
  const files = [];
  const walk = (dir) => {
    for (const e of readdirSync(dir, { withFileTypes: true })) {
      const path = join(dir, e.name);
      if (e.isDirectory()) { walk(path); continue; }
      const rel = relative(build, path).split("\\").join("/");
      const gz = gzipped(rel);
      const fp = !gz ? createHash("md5").update(readFileSync(path)).digest("base64")
        : hashes.get(rel) ?? `sha1:${sha1(readFileSync(path))}`;
      files.push({ rel, path, size: statSync(path).size, gz, fp });
    }
  };
  walk(build);
  return files.sort((a, b) => (a.rel < b.rel ? -1 : 1));
}

/**
 * Everything under campus-web/, every build's folder: each object's name, MD5 (or CRC32C, or generation) and whether it's
 * stored gzipped.
 */
function listBucket() {
  const r = spawnSync("gcloud", ["storage", "objects", "list", `${BUCKET}/${ROOT}/**`,
    "--format=value(name,md5_hash,crc32c_hash,generation,content_encoding)"], { maxBuffer: 1 << 30 });
  if (r.status !== 0 && !String(r.stderr).includes("matched no objects")) {
    console.error(`web_sync: listing ${BUCKET}/${ROOT} failed: ${String(r.stderr).trim().slice(-500)}`);
    process.exit(1);
  }
  const all = [];
  for (const line of String(r.stdout).split("\n")) {
    const [name, md5, crc, gen, enc] = (line.split("\t").concat(["", "", "", "", ""])).slice(0, 5);
    if (!name || name.endsWith("/")) continue;
    all.push({ name, md5, fp: md5 || crc || gen, gz: enc === "gzip" });
  }
  return all;
}

/**
 * A folder's files in that listing, by their path in the build (campus-web itself: the files at its top, not the build
 * folders nor the pointer).
 */
function folderObjects(all, folder) {
  const objects = new Map(), pre = `${folder}/`;
  for (const o of all) {
    if (!o.name.startsWith(pre)) continue;
    const rel = o.name.slice(pre.length), top = rel.split("/")[0];
    if (folder === ROOT && ((rel !== top && BUILD_DIR.test(top)) || rel === POINTER)) continue;
    objects.set(rel, o);
  }
  return objects;
}

/** campus-web's version as hasu-web-reader's update_asset_versions.py works it out (WHOLE_FOLDERS): all its names and MD5s. */
const version = (all) => sha1(all.map((o) => `${o.name}\t${o.fp}`).sort().join("\n")).slice(0, 8);

/** The build folders under campus-web/, from the listing. */
const buildFolders = (all) => [...new Set(all.map((o) => o.name.split("/"))
  .filter((p) => p.length > 2 && BUILD_DIR.test(p[1])).map((p) => `${ROOT}/${p[1]}`))].sort();

/** A folder's files.json, as the player reads it (null when there's none). */
function bucketListing(folder) {
  const r = spawnSync("gcloud", ["storage", "cat", `${BUCKET}/${folder}/StreamingAssets/files.json`], { maxBuffer: 1 << 28 });
  if (r.status !== 0) return null;
  const raw = r.stdout[0] === 0x1f && r.stdout[1] === 0x8b ? gunzipSync(r.stdout) : r.stdout;
  return raw.toString("utf8");
}

/** A file of hasu-web-reader's beta branch, or null. */
function betaFile(path) {
  const r = spawnSync("gh", ["api", `repos/coolguy5530/hasu-web-reader/contents/${path}?ref=beta`, "-q", ".content"]);
  return r.status === 0 ? Buffer.from(String(r.stdout), "base64").toString("utf8") : null;
}

/** The version the beta plays (hasu-web-reader's src/assetVersionsBeta.ts on its beta branch), or null. */
const betaVersion = () => betaFile("src/assetVersionsBeta.ts")?.match(/"campus-web":\s*"(\w+)"/)?.[1] ?? null;

const playable = (f) => (f === ROOT || (f?.startsWith(`${ROOT}/`) && BUILD_DIR.test(f.slice(ROOT.length + 1))) ? f : null);

/** The pointer as the bucket has it ({folder, build, commit, at}, or null) and its generation ("0": there's none). */
function readPointer() {
  const d = spawnSync("gcloud", ["storage", "objects", "describe", `${BUCKET}/${ROOT}/${POINTER}`, "--format=value(generation)"]);
  const generation = d.status === 0 ? String(d.stdout).trim() || "0" : "0";
  if (generation === "0") return { pointer: null, generation };
  const r = spawnSync("gcloud", ["storage", "cat", `${BUCKET}/${ROOT}/${POINTER}#${generation}`]);
  try { return { pointer: r.status === 0 ? JSON.parse(String(r.stdout)) : null, generation }; } catch { return { pointer: null, generation }; }
}

const pointerFolder = (pointer) => playable(pointer?.folder?.replace(/\/+$/, ""));

/**
 * Where the beta stands: whether its page (src/campus/full/main.ts on hasu-web-reader's beta branch) reads the pointer
 * (it declares `const POINTER = "campus-web/current.json"`, as it declared FOLDER before), the pointer and its
 * generation, and the folder the beta plays, "campus-web" or "campus-web/<build id>" without its slash: the pointer's when
 * the page reads it, else the page's FOLDER; null if it can't be read or names something else.
 */
function betaState() {
  const page = betaFile("src/campus/full/main.ts") ?? "";
  const literal = (name, value) => new RegExp(`\\bconst ${name}\\s*(?::\\s*string\\s*)?=\\s*["'\`]${value}["'\`]`);
  const pointed = literal("POINTER", `${ROOT}/${POINTER}`.replace(/\./g, "\\.")).test(page);
  const { pointer, generation } = readPointer();
  const live = pointed ? pointerFolder(pointer) : playable(page.match(literal("FOLDER", "([^\"'`]+)"))?.[1]?.replace(/\/+$/, ""));
  return { live, pointed, pointer, generation };
}

/**
 * Point the beta at a build's folder: campus-web/current.json (Cache-Control: no-store), only if the pointer is still at
 * the generation read before (gcloud's --if-generation-match; "0": there was none). -> false when it moved meanwhile (a
 * newer upload or a rollback from elsewhere), which this doesn't undo.
 */
function writePointer(folder, generation, fields = {}, was = null) {
  const file = join(out, "web-sync-pointer.json");
  // (previous: the folder it named before, the rollback, which --remove-old keeps)
  const previous = pointerFolder(was) && pointerFolder(was) !== folder ? `${pointerFolder(was)}/` : was?.previous;
  writeFileSync(file, `${JSON.stringify({ folder: `${folder}/`, build: folder.slice(ROOT.length + 1), ...fields,
    ...(previous ? { previous } : {}), at: new Date().toISOString() }, null, 2)}\n`);
  const r = spawnSync("gcloud", ["storage", "cp", file, `${BUCKET}/${ROOT}/${POINTER}`, "--cache-control=no-store",
    "--content-type=application/json", `--if-generation-match=${generation}`], { stdio: ["ignore", "inherit", "pipe"] });
  if (r.status === 0) return true;
  console.error(`web_sync: the pointer wasn't written (it changed since this run read it, or gcloud failed): ${String(r.stderr).trim().slice(-300)}`);
  return false;
}

/**
 * Bring Cloudflare R2 up to date with the bucket for a scope and wait (hasu-web-reader #753). Since 2026-12-30 the signer
 * links every file to R2's public domain, which gets the bucket's files from hasu-web-reader's mirror job (hasu-r2-sync,
 * its services/r2-sync/sync.py), hourly. A build checked before that gets R2's 404s, which Cloudflare then keeps under
 * the build's v= (8e77578cbdb1's framework and data, 2026-12-30), and a pointer written before it stays the old one on R2
 * for longer. So, as hasu-web-reader's update_asset_versions.py does, the job runs over the new folder before its check
 * (there's no skipping it: a check before it is what spoils a build), and over campus-web/'s own files (the pointer)
 * after the pointer's written. Even then the beta may play the old build for up to an hour: Cloudflare keeps
 * campus-web/current.json at its edge that long (its Cache Rules, hasu-web-reader's). scope: "--prefixes=campus-web/<id>/"
 * (the folder, all of it) or "--dirs=campus-web" (only the files directly in it). -> whether it succeeded
 */
function syncR2(scope) {
  console.log(`web_sync: syncing R2 (hasu-r2-sync ${scope}) and waiting`);
  const r = spawnSync("gcloud", ["run", "jobs", "execute", "hasu-r2-sync", "--project=hasu-archive", "--region=us-central1",
    "--wait", `--args=${scope}`], { stdio: "inherit" });
  if (r.status === 0) return true;
  console.error(`web_sync: the R2 sync failed (${r.status ?? r.signal}; its log: gcloud logging read ` +
    "'resource.labels.job_name=hasu-r2-sync' --project=hasu-archive --limit=50)");
  return false;
}

/** How long ago a build folder's files.json went up (an upload puts it last), in ms, or NaN. */
function upFor(folder) {
  const r = spawnSync("gcloud", ["storage", "objects", "describe", `${BUCKET}/${folder}/StreamingAssets/files.json`, "--format=value(creation_time)"]);
  return r.status === 0 ? Date.now() - Date.parse(String(r.stdout).trim().replace(/([+-]\d\d)(\d\d)$/, "$1:$2")) : NaN;
}

/** When the beta plays a new pointer: Cloudflare keeps the old one up to an hour, and the mirror's next run brings it to R2. */
const pointerLag = (onR2) => (onR2 ? "within the hour (Cloudflare keeps the old pointer up to an hour)"
  : "within two hours (the R2 sync failed: the mirror's next hourly run brings the pointer, then Cloudflare's hour)");

/**
 * The build id of what a folder in the bucket holds, worked out as buildId works it out from Build/CampusWeb: its name only
 * when it holds that whole build and nothing else (null without a files.json). A folder an upload stopped in has the seed
 * folder's files.json and some of the seed's files, so it isn't.
 */
function folderBuildId(all, folder) {
  const listing = bucketListing(folder);
  if (!listing) return null;
  const hashes = new Map(JSON.parse(listing).files.map((e) => [`StreamingAssets/${e.path}`, e.hash]));
  const files = [...folderObjects(all, folder)].map(([rel, o]) => ({
    rel, fp: rel === "StreamingAssets/files.json" ? hashes.get(rel) ?? `sha1:${sha1(listing)}` : o.gz ? hashes.get(rel) ?? "" : o.md5,
  }));
  return buildId(files.sort((a, b) => (a.rel < b.rel ? -1 : 1)));
}

/** Whether an upload into a folder stopped before its files.json (true: the old tool's, in place at campus-web's top). */
function unfinishedIn(folder) {
  const u = readJson(statePath, {}).uploading;
  return u === folder || (u === true && folder === ROOT);
}

/** What differs from a folder: the build's files to upload, and the folder's the build doesn't have. */
function compare(files, objects, folder, unfinished = unfinishedIn(folder)) {
  const remoteListing = objects.has("StreamingAssets/files.json") ? bucketListing(folder) : null;
  const remoteHashes = new Map(remoteListing ? JSON.parse(remoteListing).files.map((e) => [`StreamingAssets/${e.path}`, e.hash]) : []);
  const changed = files.filter((f) => {
    const o = objects.get(f.rel);
    if (!o || o.gz !== f.gz) return true;
    if (f.rel === "StreamingAssets/files.json") return readFileSync(f.path, "utf8") !== remoteListing;
    // (after an upload that stopped before files.json, the listing no longer says what the objects hold)
    if (f.gz) return unfinished || remoteHashes.get(f.rel) !== f.fp;
    return o.md5 !== f.fp;
  });
  const have = new Set(files.map((f) => f.rel));
  return { changed, stale: [...objects.keys()].filter((rel) => !have.has(rel)).sort() };
}

/** The plain run's build and check: rebuild if needed, package, play it in headless Chrome. -> the check */
function buildAndCheck() {
  const state = readJson(statePath, {});
  // the Android manifest is made from the iOS one (make_manifest.py): redone when it's older
  const ios = join(project, "campus_manifest.json"), android = join(project, "campus_manifest.android.json");
  if (!existsSync(android) || (existsSync(ios) && statSync(android).mtimeMs < statSync(ios).mtimeMs))
    run("uv", ["run", "--with", "lz4", "tools/make_manifest.py", "--platform", "android"]);

  const src = sources();
  if (flags.has("--rebuild") || state.sources !== src || !goesUp()) {
    // (beside Unity.app: <install>/PlaybackEngines/WebGLSupport)
    if (!existsSync(resolve(dirname(webEditor), "../../../PlaybackEngines/WebGLSupport"))) {
      console.error(`web_sync: no WebGL module beside ${webEditor} (README, "The WebGL editor"; WEBGL_EDITOR names another)`);
      process.exit(2);
    }
    console.log("web_sync: building the player (the WebGL editor, through the heavy lock)");
    const log = join(out, "web-build.log");
    const settingsClean = !String(capture("git", ["status", "--porcelain", "--", "ProjectSettings"])).trim();
    run("node", [join(project, "tools", "run_unity.mjs"), "-quit", "-buildTarget", "WebGL",
      "-executeMethod", "HasuCampus.WebGLBuild.Walk", "-logFile", log],
      { env: { ...process.env, UNITY_EDITOR: webEditor, WEBGL_COMPRESSION: "brotli" } });
    if (!readFileSync(log, "utf8").includes("[webgl] Succeeded")) {
      console.error(`web_sync: the build didn't succeed (${log})`);
      process.exit(1);
    }
    if (!goesUp()) {
      console.error(`web_sync: the build isn't one to go up (Build/CampusWeb.json: ${JSON.stringify(builtAs())}; ${log})`);
      process.exit(1);
    }
    // The build puts back the player settings it shares with the Mac app but leaves its WebGL-only ones in
    // ProjectSettings.asset; put back as committed when they were before, so the next run doesn't build again for nothing.
    if (settingsClean) run("git", ["checkout", "--", "ProjectSettings"]);
    if (sources() !== src) console.warn("web_sync: the build changed the player's sources (git status): commit or restore them");
    writeFileSync(statePath, JSON.stringify({ ...state, sources: src, built: commit(), builtAt: new Date().toISOString() }, null, 2));
  } else {
    console.log(`web_sync: the player is up to date (built from ${state.built})`);
  }


  run("uv", ["run", "--with", "UnityPy==1.25.4", "--with", "lz4", "python", "-I", "tools/package_web.py"]);
  return walkCheck("");
}

/**
 * web_walk_shots.mjs on the local build ("") or on a folder of the bucket under a version, with none of the caller's
 * WALK_ variables; its check, passed only if the script exited 0 having written a new one.
 */
function walkCheck(cdnVersion, folder = ROOT) {
  const tag = cdnVersion ? "cdn" : "";
  const file = join(out, `web-walk${tag ? `-${tag}` : ""}-check.json`);
  rmSync(file, { force: true });
  const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => !k.startsWith("WALK_")));
  if (cdnVersion) Object.assign(env, { WALK_CDN: cdnVersion, WALK_TAG: tag }, folder !== ROOT ? { WALK_FOLDER: folder.slice(ROOT.length + 1) } : {});
  const r = spawnSync("node", [join(project, "tools", "web_walk_shots.mjs")], { stdio: "inherit", cwd: project, env });
  const check = readJson(file, { pass: false, failures: [`no ${relative(project, file)}`] });
  if (r.status !== 0 && check.pass) Object.assign(check, { pass: false, failures: [`web_walk_shots.mjs exited ${r.status ?? r.signal}`] });
  return check;
}

const buildId = (files) => sha1(files.map((f) => `${f.rel}\t${f.fp}`).join("\n")).slice(0, 12);
const commit = () => String(capture("git", ["rev-parse", "--short", "HEAD"])).trim() +
  (String(capture("git", ["status", "--porcelain", "--", "Assets", "Packages", "ProjectSettings", "data", "tools"])).trim() ? "+changes" : "");
const where = (rel) => (rel.startsWith("StreamingAssets/bundles/") ? "bundles" : rel.startsWith("StreamingAssets/") ? "small files" : "player");
const size = (fs) => mb(fs.reduce((s, f) => s + f.size, 0));

/** "3 player (14 MB), 10 small files (1.3 MB)", or "nothing" */
function kinds(changed) {
  const by = {};
  for (const f of changed) (by[where(f.rel)] ??= []).push(f);
  return changed.length ? Object.entries(by).map(([k, fs]) => `${fs.length} ${k} (${size(fs)})`).join(", ") : "nothing";
}

/** Every folder that holds a build: campus-web's top (if anything's there) and the build folders. */
const folders = (all) => (folderObjects(all, ROOT).size ? [ROOT] : []).concat(buildFolders(all));

/**
 * Where a build goes and what that takes: its folder (campus-web/<build id>), the folder its unchanged files are copied
 * from (the beta's, else the last one uploaded from here, else campus-web's top), what differs from that one, and what
 * the build's own folder still lacks if it's there already (null if it isn't).
 */
function placement(files, all, live) {
  const id = buildId(files), target = `${ROOT}/${id}`;
  const seed = [live, readJson(statePath, {}).uploaded?.folder, ROOT].find((f) => f && f !== target && folderObjects(all, f).size) ?? null;
  const fromSeed = seed ? compare(files, folderObjects(all, seed), seed) : { changed: files, stale: [] };
  const there = folderObjects(all, target);
  const left = there.size ? compare(files, there, target) : null;
  // (the beta's folder holding this build already, as campus-web's top holds the build from before the build folders)
  const inBeta = seed !== null && seed === live && !fromSeed.changed.length;
  return { id, target, seed, fromSeed, left, complete: !!left && !left.changed.length, inBeta };
}

/** What a placement takes, for the plan and --upload --dry-run. */
function describe(files, p, live) {
  const lines = [`web_sync: the build is ${p.id}; its folder is ${p.target}/`];
  if (p.inBeta) return `${lines[0]}\n  the beta's ${live}/ holds this build already: nothing to upload`;
  if (p.complete) lines.push(p.target === live ? "  the beta already plays it: nothing to upload" : "  it's up already, all of it; the beta isn't pointed at it yet");
  else if (p.left) lines.push(`  it's partly up: ${kinds(p.left.changed)} still to go`);
  if (!p.complete) {
    const up = new Set(p.fromSeed.changed), same = files.filter((f) => !up.has(f));
    lines.push(p.seed
      ? `  against ${p.seed}/${p.seed === live ? " (the beta's)" : ""}: ${kinds(p.fromSeed.changed)} to upload; ` +
        `${same.length} file(s) (${size(same)}) copied inside the bucket` +
        (p.fromSeed.stale.length ? `; ${p.fromSeed.stale.length} there the build doesn't have, left out` : "")
      : `  nothing in the bucket to copy from: all ${files.length} file(s) (${size(files)}) to upload`);
    lines.push(`  ${live ?? "the beta's folder"}/ isn't written to: the beta plays it until its page names ${p.target}/`);
  }
  return lines.join("\n");
}

/** The commands that remove a folder: a build folder whole, campus-web's top file by file (not the build folders under it). */
function removal(all, folder) {
  if (folder !== ROOT) return `gcloud storage rm -r ${BUCKET}/${folder}/`;
  const tops = [...new Set([...folderObjects(all, ROOT).keys()].map((rel) => (rel.includes("/") ? `${rel.split("/")[0]}/` : rel)))].sort();
  return `gcloud storage rm -r ${tops.map((t) => `${BUCKET}/${ROOT}/${t}`).join(" ")}`;
}

/**
 * The handoff for hasu-web-reader (out/web-sync-handoff.md, unless --dry-run). Until its page reads the pointer, and once
 * the pointer names a folder: switch the page to it, once. After that: only the older folders, which may go.
 */
function handoff({ all, target, live, pointed, pointer, uploaded, cdnCheck, pointedNow }) {
  const named = pointedNow ? target : pointerFolder(pointer);
  const head = `# The campus walk's web build: ${target}/
From hasu-campus ${commit()}, ${new Date().toISOString().slice(0, 16)}Z (tools/web_sync.mjs).
${uploaded ? `${uploaded}\n` : ""}${cdnCheck ? `Checked through the CDN from \`${target}/\` under v=${target.slice(ROOT.length + 1)}: ${cdnCheck}\n` : ""}`;
  let text;
  if (pointed) {
    // the folder the pointer named before stays: it's the rollback, and tabs that loaded before still read from it
    const others = folders(all).filter((f) => f !== named && f !== live);
    text = `${head}
The beta's page reads \`${ROOT}/${POINTER}\`. ${pointedNow ? `It now names \`${target}/\`: the beta plays it from its next load, nothing to deploy.${live && live !== target
      ? ` \`${live}/\`, which it named before, stays as the rollback (\`node tools/web_sync.mjs --point ${live.slice(ROOT.length + 1)}\`).` : ""}`
      : `It still names \`${live ?? "(couldn't read it)"}/\`: the beta plays that.`}
${pointedNow && others.length ? `
Older folders in the bucket: ${others.map((f) => `\`${f}/\``).join(", ")}. hasu-campus removes the old ones itself
(\`node tools/web_sync.mjs --remove-old\`, after each automatic upload: it keeps the newest 3, the beta's and its rollback).
` : ""}`;
  } else if (!named) {
    text = `${head}
The beta plays \`${live ?? "(couldn't read its folder)"}/\` (FOLDER in \`src/campus/full/main.ts\` on beta). \`${ROOT}/${POINTER}\` names no folder
that passed its check yet, so there's nothing to ask hasu-web-reader: don't switch the page to the pointer until it does.
`;
  } else {
    const id = named.slice(ROOT.length + 1);
    text = `${head}
The beta plays \`${live ?? "(couldn't read its folder)"}/\` (FOLDER in \`src/campus/full/main.ts\` on beta); that folder wasn't touched.
\`${ROOT}/${POINTER}\` names \`${named}/\`, checked through the CDN: switch the page to it, once, and later builds need nothing
from hasu-web-reader.

For a hasu-web-reader session (docs/asset-server.md, "The campus walk's web build"):

1. In \`src/campus/full/main.ts\`, read the folder from the pointer instead of \`const FOLDER\`, before the player loads:

       const POINTER = "${ROOT}/${POINTER}";
       fetch(\`\${SIGNER}/\${POINTER}\`, { credentials: "omit", cache: "no-store" })

   -> \`{ "folder": "${named}/", "build": "${id}", "commit": …, "at": … }\`. Check \`folder\` is \`${ROOT}/\`, 12 hex digits
   and a slash, and \`build\` those digits; if the pointer can't be read, say so as when the signer can't be reached (no
   fallback folder: one would need keeping in step again). Through the signer, not the CDN: the CDN's \`FORCE_CACHE_ALL\`
   keeps everything a week whatever its Cache-Control. \`${ROOT}/\` is on \`ALLOWED_PREFIXES\`; without a version the
   signer sends the request to the bucket itself, so the object's \`no-store\` holds (check the bucket's CORS answers the beta).
2. Version the folder's files by \`build\` (\`v=<build>&<the ${ROOT}/ prefix signature>\`) instead of
   \`BETA_ASSET_VERSIONS["${ROOT}"]\`: a build's folder is never written again, so its id versions every file in it. Then
   \`"${ROOT}"\` can leave \`WHOLE_FOLDERS\` (each pointer write changes the folder's fingerprint, as each new build folder
   does), and nothing needs regenerating per release.
3. Keep \`const POINTER = "${ROOT}/${POINTER}";\` that one declaration: hasu-campus's \`tools/web_sync.mjs\` reads main.ts on
   \`beta\` and takes it as the sign that the page follows the pointer (then it reads the pointer for the folder the beta
   plays, and never uploads into that one).
4. Update main.ts's header comment and docs/asset-server.md's "The campus walk's web build" (the pointer, the signer
   path, no deploy per release), commit to \`beta\` and deploy the beta. From then on \`web_sync.mjs --upload\` repoints the
   beta after its CDN check, and \`--point <build id>\` points it at an older folder to roll back.
${live && live !== named ? `5. Once the deployed beta plays \`${named}/\`, the folder it played can go (or hasu-campus's \`--remove-old\` takes it later):

       ${removal(all, live)}
` : ""}`;
  }
  if (!dryRun) writeFileSync(handoffPath, text);
  return text;
}

const head = () => String(capture("git", ["rev-parse", "HEAD"])).trim();

/** The commit a name stands for (origin/main, a branch, a hash), fetching it by name if a fetch of origin didn't bring it. */
function resolveCommit(ref) {
  const sha = () => String(spawnSync("git", ["rev-parse", "--verify", "-q", `${ref}^{commit}`], { cwd: project }).stdout).trim();
  run("git", ["fetch", "-q", "origin"]);
  if (!sha()) spawnSync("git", ["fetch", "-q", "origin", ref], { cwd: project, stdio: "inherit" });
  if (!sha()) {
    console.error(`web_sync: --at ${ref}: no such commit here or on origin`);
    process.exit(2);
  }
  return sha();
}

// One run at a time in this checkout (#187, tools/web_sync_lock.mjs), from its checkout until its plan is written, and for
// --upload and --point; --status only reads. --at names its commit once it has the lock, so a run that waited builds
// the ref as it is then.
const waitMin = Number(process.env.WEB_SYNC_WAIT_MIN || 0);
if (!(waitMin >= 0)) {
  console.error(`web_sync: WEB_SYNC_WAIT_MIN is minutes, a number: ${process.env.WEB_SYNC_WAIT_MIN}`);
  process.exit(2);
}
const lockToken = flags.has("--status") ? null
  : await takeLock(project, { commit: atRef !== null ? `(--at ${atRef})` : commit(), args: argv.join(" "), waitMin });
const atCommit = atRef !== null ? resolveCommit(atRef) : null;

// --at: check the worktree out at that commit under the lock, then run that commit's own web_sync.mjs, which holds it on
// (its token in WEB_SYNC_LOCK_TOKEN) and writes the plan; a copy from before the lock doesn't check where the checkout
// went meanwhile, so this checks it again after.
if (atCommit) {
  run("git", ["checkout", "-q", "--detach", atCommit]);
  const rest = argv.filter((a, i) => a !== "--at" && argv[i - 1] !== "--at");
  const r = spawnSync(process.execPath, [join(project, "tools", "web_sync.mjs"), ...rest],
    { stdio: "inherit", cwd: project, env: { ...process.env, WEB_SYNC_LOCK_TOKEN: lockToken } });
  if (head() !== atCommit) {
    rmSync(planPath, { force: true });
    console.error(`web_sync: the checkout moved from ${atCommit.slice(0, 7)} to ${head().slice(0, 7)} during the run: its plan is removed. Run it again`);
    process.exit(1);
  }
  process.exit(r.status ?? 1);
}

if (flags.has("--status")) {
  const all = listBucket(), v = version(all), { live, pointed, pointer } = betaState(), beta = pointed ? null : betaVersion();
  const last = readJson(statePath, {}).uploaded;
  console.log(`web_sync: the beta plays ${live ? `${live}/` : "(couldn't read its folder: gh api, gcloud)"}` +
    (pointed ? `, the folder ${ROOT}/${POINTER} names` : ` (its page's FOLDER) under v=${beta ?? "(couldn't read it)"}`) + `; campus-web/ is at ${v}`);
  console.log(`  in the bucket: ${folders(all).map((f) => `${f}/${f === live ? " (the beta's)" : ""}`).join(", ") || "nothing"}`);
  console.log(`  ${ROOT}/${POINTER}: ${pointer ? `${pointer.folder} (${pointer.commit ?? "no commit"}, ${pointer.at})` : "none"}; ` +
    `the beta's page ${pointed ? "reads it" : "doesn't read it yet"}`);
  // (no handoff from here: another checkout may have uploaded a newer build since; its own run wrote that one)
  if (live && last?.folder && last.folder !== live && folders(all).includes(last.folder)) {
    console.log(`  the last upload from this checkout, ${last.folder}/ (${last.commit}), isn't the beta's (its handoff: ${handoffPath})`);
  } else if (!pointed && beta && v !== beta) console.log("  campus-web/ changed since the beta's version: a folder or the pointer came or went (regenerate the versions with the next deploy)");
  process.exit(live && (pointed || beta) ? 0 : 1);
}

// --point: a whole build's folder, checked through the CDN, then named by the pointer (rolling back is pointing at an
// older one)
if (pointAt !== null) {
  const all = listBucket(), target = `${ROOT}/${pointAt}`, holds = folderBuildId(all, target);
  if (holds !== pointAt) {
    console.error(`web_sync: ${target}/ doesn't hold its whole build (${holds ? `its files make build ${holds}` : "no files.json"}: ` +
      `an upload that stopped, or not a build folder): ${folders(all).join(", ")}`);
    process.exit(1);
  }
  const { pointed, pointer, generation } = betaState(), was = pointer?.folder ?? "nothing";
  const prior = readJson(statePath, {}).uploaded;
  // (R2 has the folder before its check: its upload from here synced it, or the job runs over it now, copying nothing if
  // the mirror got there; if the job fails, a folder up for two hours has had two of the mirror's hourly runs, so a
  // rollback isn't held up by the job)
  const synced = prior?.folder === target && prior.r2Synced;
  if (dryRun) {
    console.log(`web_sync: would ${synced ? "" : "sync it onto R2 (hasu-r2-sync), "}check ${target}/ through the CDN, point ` +
      `${ROOT}/${POINTER} at it (it names ${was}) and sync the pointer onto R2`);
    process.exit(0);
  }
  if (!synced && !syncR2(`--prefixes=${target}/`)) {
    const up = upFor(target);
    if (!(up > 2 * 3600e3)) {
      console.error(`web_sync: ${target}/ may not be on R2 yet (up ${up >= 0 ? `${Math.round(up / 60e3)} min` : "for how long unknown"}): ` +
        `not checked, the pointer stays on ${was}`);
      process.exit(1);
    }
    console.warn(`web_sync: ${target}/ has been up ${(up / 3600e3).toFixed(1)} h, so the mirror's hourly runs have put it on R2: checking it`);
  }
  const check = walkCheck(pointAt, target);
  if (!check.pass) {
    console.error(`web_sync: ${target}/ failed its check through the CDN (${check.failures.join("; ")}): the pointer stays on ${was}`);
    process.exit(1);
  }
  if (!writePointer(target, generation, prior?.folder === target ? { commit: prior.commit } : {}, pointer)) process.exit(1);
  const onR2 = syncR2(`--dirs=${ROOT}`);
  console.log(`web_sync: ${ROOT}/${POINTER} names ${target}/ (it named ${was}); ` +
    (!pointed ? "the beta's page doesn't read it yet (its FOLDER)" : `the beta plays it ${pointerLag(onR2)}`));
  process.exit(0);
}

// --remove-old: the build folders but the newest WEB_SYNC_KEEP, the beta's and the pointer's rollback (the user,
// 2026-12-29: the automatic run keeps the last few). Only folders that hold their whole build count (folderBuildId, as
// --point checks), newest by when their files.json went up, which an upload puts last. One that doesn't is an upload
// going on or one that stopped: its files.json may be the seed's, copied in first, so its time says nothing, and it stays.
// campus-web's top isn't a build folder.
if (flags.has("--remove-old")) {
  const keepN = Number(process.env.WEB_SYNC_KEEP || 3);
  if (!(keepN >= 1)) {
    console.error(`web_sync: WEB_SYNC_KEEP is how many of the newest folders stay, at least 1: ${process.env.WEB_SYNC_KEEP}`);
    process.exit(2);
  }
  const all = listBucket(), { live, pointer } = betaState();
  if (!live) {
    console.error("web_sync: can't tell which folder the beta plays (gh api, gcloud): nothing removed");
    process.exit(1);
  }
  const r = spawnSync("gcloud", ["storage", "objects", "list", `${BUCKET}/${ROOT}/*/StreamingAssets/files.json`,
    "--format=value(name,creation_time)"], { maxBuffer: 1 << 26 });
  if (r.status !== 0 && !String(r.stderr).includes("matched no objects")) {
    console.error(`web_sync: listing the folders' files.json failed: ${String(r.stderr).trim().slice(-300)}`);
    process.exit(1);
  }
  const upAt = new Map(String(r.stdout).split("\n").map((l) => l.split("\t"))
    .map(([name, at]) => [name?.split("/").slice(0, 2).join("/"), Date.parse(String(at).replace(/([+-]\d\d)(\d\d)$/, "$1:$2"))])
    .filter(([folder, t]) => folder && Number.isFinite(t)));
  const whole = (f) => upAt.has(f) && folderBuildId(all, f) === f.slice(ROOT.length + 1);
  const done = buildFolders(all).filter(whole).sort((a, b) => upAt.get(b) - upAt.get(a));
  const rollback = playable(pointer?.previous?.replace(/\/+$/, ""));
  const keep = new Set([live, pointerFolder(pointer), rollback, ...done.slice(0, keepN)].filter(Boolean));
  const gone = done.filter((f) => !keep.has(f));
  const partial = buildFolders(all).filter((f) => !done.includes(f));
  console.log(`web_sync: keeping ${[...keep].map((f) => `${f}/${f === live ? " (the beta's)" : f === rollback ? " (its rollback)" : ""}`).join(", ")}` +
    (partial.length ? `; left, not holding a whole build (an upload going on or stopped): ${partial.map((f) => `${f}/`).join(", ")}` : ""));
  if (!gone.length) {
    console.log("  nothing to remove");
    process.exit(0);
  }
  for (const f of gone) {
    console.log(`  ${dryRun ? "would remove" : "removing"} ${f}/ (up ${new Date(upAt.get(f)).toISOString().slice(0, 16)}Z)`);
    if (!dryRun) run("gcloud", ["storage", "rm", "-r", "-q", `${BUCKET}/${f}/`]);
  }
  process.exit(0);
}

if (!flags.has("--upload")) {
  if (!dryRun) rmSync(planPath, { force: true }); // (a plan stays only for the run that wrote it)
  const startHead = head();
  const check = dryRun ? null : buildAndCheck();
  if (!existsSync(join(build, "StreamingAssets", "files.json"))) {
    console.error("web_sync: no Build/CampusWeb/StreamingAssets/files.json (--dry-run takes the build as it is: build and package first)");
    process.exit(2);
  }
  const files = localFiles(), all = listBucket(), { live, pointed } = betaState(), beta = pointed ? null : betaVersion(), v = version(all);
  const p = placement(files, all, live);
  if (!dryRun && head() !== startHead) {
    console.error(`web_sync: the checkout moved from ${startHead.slice(0, 7)} to ${head().slice(0, 7)} during the run (a git ` +
      "checkout outside web_sync's lock?): its build and check can't be trusted, so no plan. Run it again (--at <commit>)");
    process.exit(1);
  }
  if (!dryRun) {
    writeFileSync(planPath, JSON.stringify({
      buildId: p.id, commit: commit(), head: startHead, at: new Date().toISOString(), check, folder: p.target, betaFolder: live, against: p.seed,
      bucketVersion: v, betaVersion: beta, changed: p.fromSeed.changed.map(({ rel, size, gz, fp }) => ({ rel, size, gz, fp })), stale: p.fromSeed.stale,
    }, null, 2));
  }
  console.log(`\n${describe(files, p, live)}`);
  console.log(`  the beta plays ${live ? `${live}/` : "(couldn't read its folder: gh api, gcloud)"}` +
    (pointed ? `, the folder ${ROOT}/${POINTER} names` : ` under v=${beta ?? "(couldn't read it)"}`) + `; campus-web/ is at ${v}`);
  if (dryRun) {
    console.log("  (--dry-run: Build/CampusWeb as it is, nothing built, checked or written)");
    if (!goesUp()) console.log(`  (it isn't a build to go up: ${JSON.stringify(builtAs())}; the plain run would build it again)`);
    process.exit(0);
  }
  if (!check.pass) {
    console.error(`web_sync: the browser check failed (${(check.failures ?? []).join("; ")}): nothing should go up`);
    process.exit(1);
  }
  console.log("  the browser check passed: out/web-walk.mp4, out/web-walk-check.json");
  if (!p.complete && !p.inBeta) console.log(`  to upload, once the user says so: node tools/web_sync.mjs --upload ${p.id}`);
  else if (p.complete && !p.inBeta && p.target !== live) {
    // (up already: --upload checks it through the CDN and points the beta at it, uploading nothing)
    console.log(`  it's up already: node tools/web_sync.mjs --upload ${p.id} checks it through the CDN and points the beta at it, once the user says so`);
  }
  process.exit(0);
}

// --upload: the plan's build, if it's still the one checked, into its own folder (--dry-run: say what it would do)
const refuse = (why, code = 1) => {
  if (dryRun) return console.log(`web_sync: --upload would refuse: ${why}`);
  console.error(`web_sync: ${why}`);
  process.exit(code);
};
// what this --upload did, for web_sync_auto.mjs: {buildId, commit, folder, outcome, …}
const resultPath = join(out, "web-sync-upload.json");
const result = (fields) => writeFileSync(resultPath, `${JSON.stringify({ buildId: plan.buildId, commit: plan.commit, ...fields,
  at: new Date().toISOString() }, null, 2)}\n`);
if (!dryRun) rmSync(resultPath, { force: true });
const plan = readJson(planPath, null);
if (!plan) refuse("no out/web-sync-plan.json: run node tools/web_sync.mjs first", 2);
else if (!plan.check?.pass) refuse("the plan's browser check failed: nothing goes up");
else if (uploadId && plan.buildId !== uploadId) {
  refuse(`the plan is for build ${plan.buildId} (${plan.commit}), not ${uploadId}: a later run replaced the one shown; show the user this one`);
}
// only main goes on the site: a merged commit, nothing uncommitted (a PR's plan is for its check)
spawnSync("git", ["fetch", "-q", "origin", "main"], { cwd: project, stdio: "inherit" });
const onMain = spawnSync("git", ["merge-base", "--is-ancestor", "HEAD", "origin/main"], { cwd: project }).status === 0;
if (plan && (plan.commit.endsWith("+changes") || !onMain || commit() !== plan.commit || (plan.head && plan.head !== head()))) {
  refuse(`the plan is from ${plan.commit}, the checkout at ${commit()}: only a commit on origin/main, ` +
    "with nothing uncommitted, goes up (run node tools/web_sync.mjs again from a worktree on main)");
}
const files = localFiles();
if (plan && buildId(files) !== plan.buildId) refuse("Build/CampusWeb changed since its check: run node tools/web_sync.mjs again");
else if (plan && !goesUp()) refuse(`Build/CampusWeb isn't a build to go up (${JSON.stringify(builtAs())}): run node tools/web_sync.mjs again`);
// (the pointer's generation now: it's written at the end only if nothing moved it meanwhile)
const before = listBucket(), { live, pointed, pointer, generation } = betaState();
// never into the folder the beta plays, nor while it's unknown which that is
if (!live) refuse(`can't tell which folder the beta plays (${pointed ? `${ROOT}/${POINTER}` : "FOLDER in hasu-web-reader's src/campus/full/main.ts on beta"}: gh api, gcloud)`);
const p = placement(files, before, live);
console.log(describe(files, p, live));
if (p.inBeta || (p.target === live && p.complete)) {
  if (!dryRun) result({ folder: live, outcome: "the beta's" });
  process.exit(0);
}
if (p.target === live) {
  refuse(`the beta plays ${p.target}/ and it differs from the build: nothing is written into the beta's folder`);
  process.exit(0);
}
const into = `${BUCKET}/${p.target}/`;

/**
 * rsync's --exclude for copying a folder into a build's: the build folders when it's campus-web's top, then the files the
 * build doesn't have, then the ones it uploads anyway (but files.json), as many as fit in a command line (macOS's is 1 MB). gcloud splits
 * the flag at commas, so a path with one is copied anyway. -> the flag(s), and how many of those files it leaves in
 */
function exclude(seed, fromSeed) {
  const esc = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const parts = seed === ROOT ? ["[0-9a-f]{12}/.*", esc(POINTER)] : [];
  let length = 0, missed = 0;
  // (not files.json: the seed's says what the copied small files hold, which compare() goes by until the build's goes up)
  for (const rel of [...fromSeed.stale, ...fromSeed.changed.map((f) => f.rel).filter((rel) => rel !== "StreamingAssets/files.json")]) {
    if (rel.includes(",") || length + rel.length > 400_000) { missed++; continue; }
    parts.push(esc(rel));
    length += rel.length + 1;
  }
  return { flags: parts.length ? [`--exclude=^(?:${parts.join("|")})$`] : [], missed };
}

// 1. the files the build shares with the seed folder, copied inside the bucket (never overwriting what's there: an
// interrupted run goes on where it stopped)
if (!p.complete && p.seed) {
  const ex = exclude(p.seed, p.fromSeed);
  const args = ["storage", "rsync", `${BUCKET}/${p.seed}/`, into, "--recursive", "--no-clobber", ...ex.flags];
  console.log(`web_sync: copying ${p.seed}/ into ${p.target}/ inside the bucket` +
    (ex.missed ? ` (${ex.missed} file(s) it shouldn't copy didn't fit in the command: copied anyway, overwritten or left over)` : ""));
  if (!dryRun) run("gcloud", args);
  else {
    // gcloud's own dry run of the copy: which objects its --exclude leaves in
    const r = spawnSync("gcloud", [...args, "--dry-run"], { maxBuffer: 1 << 30 });
    if (r.status !== 0) console.log(`  (gcloud storage rsync --dry-run failed: ${String(r.stderr).trim().slice(-300)})`);
    const would = `${r.stdout}\n${r.stderr}`.split("\n").filter((l) => l.startsWith("Would copy "));
    const nested = would.filter((l) => BUILD_DIR.test(l.split(`${BUCKET}/${p.seed}/`)[1]?.split("/")[0] ?? ""));
    console.log(`  (gcloud storage rsync --dry-run: it would copy ${would.length} file(s)${nested.length ? `, ${nested.length} of them from other build folders: WRONG` : ""})`);
  }
}
// 2. the rest uploaded, staged as APFS clones in the build's layout, in four passes: the bundles, then the small files
// (gzipped), then the player, then files.json, so the listing that names the new files goes up last
const seeded = dryRun ? null : folderObjects(listBucket(), p.target);
const changed = seeded ? compare(files, seeded, p.target).changed : p.left?.changed ?? p.fromSeed.changed;
if (dryRun) {
  console.log(`web_sync: would upload ${kinds(changed)} into ${p.target}/, files.json last, then sync it onto R2 and play it through the CDN`);
  console.log(`\n(--dry-run: the handoff it would write)\n\n${handoff({ all: before, target: p.target, live, pointed, pointer })}`);
  process.exit(0);
}
const stageRoot = join(out, "web-sync-stage");
rmSync(stageRoot, { recursive: true, force: true });
const passes = [
  ["bundles", (f) => where(f.rel) === "bundles"],
  ["small", (f) => f.gz && f.rel !== "StreamingAssets/files.json"],
  ["player", (f) => where(f.rel) === "player"],
  ["listing", (f) => f.rel === "StreamingAssets/files.json"],
];
// files.json names the small files' hashes, which compare() goes by: until it's up, the folder's are all taken as changed
const setUploading = (uploading) => writeFileSync(statePath, JSON.stringify({ ...readJson(statePath, {}), uploading }, null, 2));
if (changed.some((f) => f.gz)) setUploading(p.target);
for (const [name, pick] of passes) {
  const fs = changed.filter(pick);
  if (!fs.length) continue;
  const stage = join(stageRoot, name);
  for (const f of fs) {
    mkdirSync(dirname(join(stage, f.rel)), { recursive: true });
    copyFileSync(f.path, join(stage, f.rel), constants.COPYFILE_FICLONE);
  }
  console.log(`web_sync: uploading ${fs.length} ${name} file(s) (${size(fs)})`);
  const gz = fs[0].gz ? ["-Z"] : [];
  run("gcloud", ["storage", "cp", "-r", ...gz, ...readdirSync(stage).map((e) => join(stage, e)), into]);
}
rmSync(stageRoot, { recursive: true, force: true });
setUploading(false);

const after = listBucket();
const v = version(after);
const left = compare(files, folderObjects(after, p.target), p.target, false);
if (left.changed.length) {
  console.error(`web_sync: ${left.changed.length} file(s) still differ in ${p.target}/ after the upload, the first ${left.changed[0].rel}`);
  process.exit(1);
}
if (left.stale.length) console.warn(`web_sync: ${left.stale.length} file(s) in ${p.target}/ the build doesn't have (the player reads only what files.json lists), the first ${left.stale[0]}`);
const state = readJson(statePath, {});
writeFileSync(statePath, JSON.stringify({ ...state, uploaded: { buildId: plan.buildId, commit: plan.commit, folder: p.target, version: v, at: new Date().toISOString() } }, null, 2));
const uploaded = p.complete ? `\`${into}\` was up already, all of it.`
  : `Into \`${into}\`: ${changed.length} file(s) uploaded (${size(changed)}), the other ${files.length - changed.length} ` +
    `${p.seed ? `copied inside the bucket from \`${p.seed}/\`` : "there"}${p.left ? " or there from an earlier run" : ""}; campus-web/ went from ${version(before)} to ${v}.`;
console.log(`web_sync: ${uploaded}`);

// the new folder onto R2 (syncR2: nothing may fetch it there before, or Cloudflare keeps the 404s under its version),
// then through the CDN, under its build id (the version the page gives a folder's files once it reads the pointer; a new
// folder has nothing cached under any), then the pointer, if that passed and nothing moved it meanwhile (--no-point: not
// at all, the user points it later), and the pointer onto R2
const onR2 = syncR2(`--prefixes=${p.target}/`);
// (so --point doesn't run the job over it again)
if (onR2) {
  const now = readJson(statePath, {});
  writeFileSync(statePath, JSON.stringify({ ...now, uploaded: { ...now.uploaded, r2Synced: true } }, null, 2));
}
const cdnCheck = onR2 ? walkCheck(p.id, p.target) : null;
const said = !cdnCheck ? "not checked: the R2 sync failed (hasu-r2-sync)"
  : cdnCheck.pass ? `passed, ready in ${cdnCheck.readySeconds} s (out/web-walk-cdn.mp4)` : `FAILED: ${cdnCheck.failures.join("; ")}`;
const noPoint = flags.has("--no-point");
const pointedNow = !!cdnCheck?.pass && !noPoint && writePointer(p.target, generation, { commit: plan.commit }, pointer);
const pointerOnR2 = pointedNow ? syncR2(`--dirs=${ROOT}`) : undefined;
if (pointedNow) console.log(`web_sync: the beta plays ${p.target}/ ${pointerLag(pointerOnR2)}`);
if (noPoint && cdnCheck?.pass) console.log(`web_sync: not pointed (--no-point): once the user says so, node tools/web_sync.mjs --point ${p.id}`);
else if (!pointedNow) console.error(`web_sync: the pointer stays on ${readPointer().pointer?.folder ?? "nothing"}`);
result({ folder: p.target, outcome: !onR2 ? "r2 sync failed" : pointedNow ? "pointed" : cdnCheck.pass ? "up" : "cdn check failed",
  uploaded: changed.length, uploadedBytes: changed.reduce((s, f) => s + f.size, 0), r2Synced: onR2, pointerOnR2,
  cdnCheck: cdnCheck ? { pass: cdnCheck.pass, readySeconds: cdnCheck.readySeconds, failures: cdnCheck.failures } : undefined });
console.log(`\n${handoff({ all: after, target: p.target, live, pointed, pointer, uploaded, cdnCheck: said, pointedNow })}`);
process.exit(cdnCheck?.pass && (pointedNow || noPoint) ? 0 : 1);
