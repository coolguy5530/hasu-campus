#!/usr/bin/env node
// Keeps the site's copy of the web build (gs://hasu-archive-assets/campus-web/, which hasu-web-reader's beta plays as
// campus-full.html) in step with this checkout (#138; README, "Keeping the site's copy in step"). Two steps, as the
// upload waits for the user's OK:
//   node tools/web_sync.mjs [--rebuild]   rebuild the player only if its sources changed since the last build (or
//       always, --rebuild), package the game data, check it in headless Chrome (web_walk_shots.mjs), and compare it with
//       the bucket: what would go up is printed and kept in out/web-sync-plan.json
//   node tools/web_sync.mjs --upload [--prune]   upload that plan's files, if the build is still the one checked (--prune
//       also deletes the bucket's files the build no longer has), check the bucket's copy through the CDN under the
//       version it now has, and write the handoff for hasu-web-reader (out/web-sync-handoff.md)
//   node tools/web_sync.mjs --status   the beta's version of the folder against the bucket's
// Only changed files go up: the small files go gzipped (gcloud's -Z), and gzip's header holds a time, so an unchanged one
// uploaded again gets a new MD5 and re-keys the whole folder for every visitor (hasu-web-reader's
// scripts/update_asset_versions.py). The beta serves the new files only once hasu-web-reader regenerates the folder's
// version and deploys the beta; that repo is changed from its own sessions, so this writes what to ask them.
// Run it with the sandbox off, as any Unity run.
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { constants, copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { gunzipSync } from "node:zlib";

const project = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const out = join(project, "out");
const build = join(project, "Build", "CampusWeb");
const BUCKET = "gs://hasu-archive-assets", FOLDER = "campus-web";
const statePath = join(out, "web-sync.json"), planPath = join(out, "web-sync-plan.json"), handoffPath = join(out, "web-sync-handoff.md");
// the editor with the WebGL module (README, "The WebGL editor"); WEBGL_EDITOR overrides it, not UNITY_EDITOR, which often
// names the usual editor
const webEditor = process.env.WEBGL_EDITOR ?? resolve(homedir(), ".cache/hasu-campus/unity-2022.3.62f2-webgl/Unity.app/Contents/MacOS/Unity");
const flags = new Set(process.argv.slice(2));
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
const mb = (bytes) => `${(bytes / 1e6).toFixed(bytes < 1e7 ? 1 : 0)} MB`;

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

/** The bucket's copy: each object's MD5 (or CRC32C, or generation) and whether it's stored gzipped. */
function bucketObjects() {
  const r = spawnSync("gcloud", ["storage", "objects", "list", `${BUCKET}/${FOLDER}/**`,
    "--format=value(name,md5_hash,crc32c_hash,generation,content_encoding)"], { maxBuffer: 1 << 30 });
  if (r.status !== 0 && !String(r.stderr).includes("matched no objects")) {
    console.error(`web_sync: listing ${BUCKET}/${FOLDER} failed: ${String(r.stderr).trim().slice(-500)}`);
    process.exit(1);
  }
  const objects = new Map();
  for (const line of String(r.stdout).split("\n")) {
    const [name, md5, crc, gen, enc] = (line.split("\t").concat(["", "", "", "", ""])).slice(0, 5);
    if (!name || name.endsWith("/")) continue;
    objects.set(name.slice(FOLDER.length + 1), { md5, fp: md5 || crc || gen, gz: enc === "gzip" });
  }
  return objects;
}

/** The folder's version as hasu-web-reader's update_asset_versions.py works it out (WHOLE_FOLDERS): the names and MD5s. */
const version = (objects) => sha1([...objects].map(([rel, o]) => `${FOLDER}/${rel}\t${o.fp}`).sort().join("\n")).slice(0, 8);

/** The bucket's files.json, as the player reads it (null when there's none). */
function bucketListing() {
  const r = spawnSync("gcloud", ["storage", "cat", `${BUCKET}/${FOLDER}/StreamingAssets/files.json`], { maxBuffer: 1 << 28 });
  if (r.status !== 0) return null;
  const raw = r.stdout[0] === 0x1f && r.stdout[1] === 0x8b ? gunzipSync(r.stdout) : r.stdout;
  return raw.toString("utf8");
}

/** The version the beta plays (hasu-web-reader's src/assetVersionsBeta.ts on its beta branch), or null. */
function betaVersion() {
  const r = spawnSync("gh", ["api", "repos/coolguy5530/hasu-web-reader/contents/src/assetVersionsBeta.ts?ref=beta", "-q", ".content"]);
  if (r.status !== 0) return null;
  return Buffer.from(String(r.stdout), "base64").toString("utf8").match(/"campus-web":\s*"(\w+)"/)?.[1] ?? null;
}

/** What differs from the bucket: the build's files to upload, and the bucket's the build no longer has. */
function compare(files, objects, unfinished = readJson(statePath, {}).uploading) {
  const remoteListing = bucketListing();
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

/**
 * web_walk_shots.mjs on the local build ("") or on the bucket's copy under a version, with none of the caller's WALK_
 * variables; its check, passed only if the script exited 0 having written a new one.
 */
function walkCheck(cdnVersion) {
  const tag = cdnVersion ? "cdn" : "";
  const file = join(out, `web-walk${tag ? `-${tag}` : ""}-check.json`);
  rmSync(file, { force: true });
  const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => !k.startsWith("WALK_")));
  if (cdnVersion) Object.assign(env, { WALK_CDN: cdnVersion, WALK_TAG: tag });
  const r = spawnSync("node", [join(project, "tools", "web_walk_shots.mjs")], { stdio: "inherit", cwd: project, env });
  const check = readJson(file, { pass: false, failures: [`no ${relative(project, file)}`] });
  if (r.status !== 0 && check.pass) Object.assign(check, { pass: false, failures: [`web_walk_shots.mjs exited ${r.status ?? r.signal}`] });
  return check;
}

const buildId = (files) => sha1(files.map((f) => `${f.rel}\t${f.fp}`).join("\n")).slice(0, 12);
const commit = () => String(capture("git", ["rev-parse", "--short", "HEAD"])).trim() +
  (String(capture("git", ["status", "--porcelain", "--", "Assets", "Packages", "ProjectSettings", "data", "tools"])).trim() ? "+changes" : "");
const where = (rel) => (rel.startsWith("StreamingAssets/bundles/") ? "bundles" : rel.startsWith("StreamingAssets/") ? "small files" : "player");

function summary(changed, stale) {
  const kinds = {};
  for (const f of changed) (kinds[where(f.rel)] ??= []).push(f);
  const parts = Object.entries(kinds).map(([k, fs]) => `${fs.length} ${k} (${mb(fs.reduce((s, f) => s + f.size, 0))})`);
  return `${changed.length ? parts.join(", ") : "nothing"} to upload` +
    (stale.length ? `; ${stale.length} file(s) in the bucket the build no longer has (deleted only with --prune)` : "");
}

function handoff({ v, beta, uploaded, cdnCheck }) {
  const text = `# The campus walk's web build: campus-web/ is at version ${v}

From hasu-campus ${commit()}, ${new Date().toISOString().slice(0, 16)}Z (tools/web_sync.mjs).
${uploaded ? `${uploaded}\n` : ""}The bucket's folder now fingerprints to **${v}**; the beta plays **${beta ?? "(couldn't read)"}**.
${cdnCheck ? `Checked through the CDN under v=${v}: ${cdnCheck}\n` : ""}
For a hasu-web-reader session (docs/asset-server.md, "The campus walk's web build"):

    uv run scripts/update_asset_versions.py

then check that \`src/assetVersionsBeta.ts\` has \`"campus-web": "${v}"\`, commit it to \`beta\`, and deploy the beta.
${uploaded ? "Do it right away: until then the beta's old version can get the CDN's old copies of some player files and the\nbucket's new ones of others, and a player mixed from two builds doesn't start.\n" : ""}`;
  writeFileSync(handoffPath, text);
  return text;
}

if (flags.has("--status")) {
  const v = version(bucketObjects()), beta = betaVersion();
  console.log(`web_sync: the bucket's ${FOLDER}/ is at ${v}, the beta plays ${beta ?? "(couldn't read it: gh api)"}` +
    (!beta ? "" : v === beta ? ": in step" : ": the beta is behind (out/web-sync-handoff.md)"));
  if (beta && v !== beta) handoff({ v, beta });
  process.exit(beta ? 0 : 1);
}

if (!flags.has("--upload")) {
  const state = readJson(statePath, {});
  // the Android manifest is made from the iOS one (make_manifest.py): redone when it's older
  const ios = join(project, "campus_manifest.json"), android = join(project, "campus_manifest.android.json");
  if (!existsSync(android) || (existsSync(ios) && statSync(android).mtimeMs < statSync(ios).mtimeMs))
    run("uv", ["run", "--with", "lz4", "tools/make_manifest.py", "--platform", "android"]);

  const src = sources();
  if (flags.has("--rebuild") || state.sources !== src || !existsSync(join(build, "Build", "CampusWeb.loader.js"))) {
    // (beside Unity.app: <install>/PlaybackEngines/WebGLSupport)
    if (!existsSync(resolve(dirname(webEditor), "../../../PlaybackEngines/WebGLSupport"))) {
      console.error(`web_sync: no WebGL module beside ${webEditor} (README, "The WebGL editor"; WEBGL_EDITOR names another)`);
      process.exit(2);
    }
    console.log("web_sync: building the player (the WebGL editor, through the heavy lock)");
    const log = join(out, "web-build.log");
    const settingsClean = !String(capture("git", ["status", "--porcelain", "--", "ProjectSettings"])).trim();
    run("node", [join(project, "tools", "run_unity.mjs"), "-quit", "-buildTarget", "WebGL",
      "-executeMethod", "HasuCampus.WebGLBuild.Walk", "-logFile", log], { env: { ...process.env, UNITY_EDITOR: webEditor } });
    if (!readFileSync(log, "utf8").includes("[webgl] Succeeded")) {
      console.error(`web_sync: the build didn't succeed (${log})`);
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
  const check = walkCheck("");

  const files = localFiles(), objects = bucketObjects();
  const { changed, stale } = compare(files, objects);
  const beta = betaVersion(), v = version(objects);
  writeFileSync(planPath, JSON.stringify({
    buildId: buildId(files), commit: commit(), at: new Date().toISOString(), check, bucketVersion: v, betaVersion: beta,
    changed: changed.map(({ rel, size, gz, fp }) => ({ rel, size, gz, fp })), stale,
  }, null, 2));
  console.log(`\nweb_sync: ${summary(changed, stale)}`);
  console.log(`  the bucket's ${FOLDER}/ is at ${v}; the beta plays ${beta ?? "(couldn't read it: gh api)"}${beta && v !== beta ? " (behind the bucket)" : ""}`);
  if (!check.pass) {
    console.error(`web_sync: the browser check failed (${(check.failures ?? []).join("; ")}): nothing should go up`);
    process.exit(1);
  }
  console.log("  the browser check passed: out/web-walk.mp4, out/web-walk-check.json");
  if (changed.length || stale.length) console.log(`  to upload, once the user says so: node tools/web_sync.mjs --upload${stale.length ? " [--prune]" : ""}`);
  else if (beta && v !== beta) {
    handoff({ v, beta });
    console.log(`  nothing to upload, but the beta is behind: ${handoffPath}`);
  }
  process.exit(0);
}

// --upload: the plan's build, if it's still the one checked
const plan = readJson(planPath, null);
if (!plan) {
  console.error("web_sync: no out/web-sync-plan.json: run node tools/web_sync.mjs first");
  process.exit(2);
}
if (!plan.check?.pass) {
  console.error("web_sync: the plan's browser check failed: nothing goes up");
  process.exit(1);
}
// only main goes on the site: a merged commit, nothing uncommitted (a PR's plan is for its check)
spawnSync("git", ["fetch", "-q", "origin", "main"], { cwd: project, stdio: "inherit" });
const onMain = spawnSync("git", ["merge-base", "--is-ancestor", "HEAD", "origin/main"], { cwd: project }).status === 0;
if (plan.commit.endsWith("+changes") || !onMain || commit() !== plan.commit) {
  console.error(`web_sync: the plan is from ${plan.commit}, the checkout at ${commit()}: only a commit on origin/main, ` +
    "with nothing uncommitted, goes up (run node tools/web_sync.mjs again from a worktree on main)");
  process.exit(1);
}
const files = localFiles();
if (buildId(files) !== plan.buildId) {
  console.error("web_sync: Build/CampusWeb changed since its check: run node tools/web_sync.mjs again");
  process.exit(1);
}
// compared again, in case the bucket changed since
const before = bucketObjects();
const { changed, stale } = compare(files, before);
console.log(`web_sync: ${summary(changed, stale)}`);

// Staged as APFS clones in the build's layout, in four passes: the bundles, then the small files (gzipped), then the
// player, then files.json, so the listing that names the new files goes up last.
const stageRoot = join(out, "web-sync-stage");
rmSync(stageRoot, { recursive: true, force: true });
const passes = [
  ["bundles", (f) => where(f.rel) === "bundles"],
  ["small", (f) => f.gz && f.rel !== "StreamingAssets/files.json"],
  ["player", (f) => where(f.rel) === "player"],
  ["listing", (f) => f.rel === "StreamingAssets/files.json"],
];
// files.json names the small files' hashes, which compare() goes by: until it's up, they're all taken as changed
const setUploading = (uploading) => writeFileSync(statePath, JSON.stringify({ ...readJson(statePath, {}), uploading }, null, 2));
if (changed.some((f) => f.gz)) setUploading(true);
for (const [name, pick] of passes) {
  const fs = changed.filter(pick);
  if (!fs.length) continue;
  const stage = join(stageRoot, name);
  for (const f of fs) {
    mkdirSync(dirname(join(stage, f.rel)), { recursive: true });
    copyFileSync(f.path, join(stage, f.rel), constants.COPYFILE_FICLONE);
  }
  console.log(`web_sync: uploading ${fs.length} ${name} file(s) (${mb(fs.reduce((s, f) => s + f.size, 0))})`);
  const gz = fs[0].gz ? ["-Z"] : [];
  run("gcloud", ["storage", "cp", "-r", ...gz, ...readdirSync(stage).map((e) => join(stage, e)), `${BUCKET}/${FOLDER}/`]);
}
rmSync(stageRoot, { recursive: true, force: true });
setUploading(false);
if (stale.length && flags.has("--prune")) {
  console.log(`web_sync: deleting ${stale.length} file(s) the build no longer has`);
  run("gcloud", ["storage", "rm", "-I"], { input: stale.map((rel) => `${BUCKET}/${FOLDER}/${rel}`).join("\n"), stdio: ["pipe", "inherit", "inherit"] });
}

const after = bucketObjects();
const v = version(after);
const left = compare(files, after, false);
if (left.changed.length) {
  console.error(`web_sync: ${left.changed.length} file(s) still differ after the upload, the first ${left.changed[0].rel}`);
  process.exit(1);
}
const state = readJson(statePath, {});
writeFileSync(statePath, JSON.stringify({ ...state, uploaded: { buildId: plan.buildId, commit: plan.commit, version: v, at: new Date().toISOString() } }, null, 2));
const uploaded = `Uploaded ${changed.length} file(s) (${mb(changed.reduce((s, f) => s + f.size, 0))})` +
  (stale.length ? (flags.has("--prune") ? `, deleted ${stale.length}` : `; ${stale.length} the build no longer has are still there`) : "") +
  `: the folder went from ${version(before)} to ${v}.`;
console.log(`web_sync: ${uploaded}`);

// the bucket's copy through the CDN, under the version the beta will get (a version the CDN hasn't seen: every file fresh)
const cdnCheck = walkCheck(v);
const said = cdnCheck.pass ? `passed, ready in ${cdnCheck.readySeconds} s (out/web-walk-cdn.mp4)` : `FAILED: ${cdnCheck.failures.join("; ")}`;
console.log(`\n${handoff({ v, beta: betaVersion(), uploaded, cdnCheck: said })}`);
process.exit(cdnCheck.pass ? 0 : 1);
