#!/usr/bin/env node
// Builds, checks and uploads each new main on the Mac on its own, in batches (#188; README, "Keeping the site's copy in
// step"). Before it the beta's web build lagged main by hand: on 2026-12-29 it played eda1a52 while six PRs merged after
// it, the campus by day among them, and testers looked for that in vain. Not per PR on GitHub: the build needs the game's
// bundles (only on the Mac) and Unity with its license, a self-hosted runner on this public repo would let fork PRs run
// code on the Mac, and each run holds a Unity place for its build and the Mac for its Chrome check. Merges come in bursts
// (7 between 14:21 and 20:15 PT that day), so this builds only the newest main, at most once every WEB_SYNC_EVERY_H hours
// (3, the user 2026-12-29):
//   node tools/web_sync_auto.mjs [--now]   one pass. When origin/main has moved past the last main a run took, the last
//       run started WEB_SYNC_EVERY_H hours ago or more (--now: whenever), no Unity run waits in the heavy lock's line (for
//       up to an hour; then it joins the line) and no other web_sync run has the web-sync worktree: it takes the
//       worktree's lock for the whole run and runs web_sync.mjs --at <that main> there, then, if its check passed,
//       --upload <build id> --no-point and --remove-old, each holding the lock on. The upload puts the build in a new
//       folder and leaves the beta as it is: pointing the beta at it waits for the user's OK (the user, 2026-12-29),
//       `node tools/web_sync.mjs --point <build id>` in that worktree. --remove-old keeps the newest few folders, the
//       beta's and its rollback (the user, 2026-12-29). A main whose run failed, or stopped partway (the Mac
//       restarting), goes again, up to 3 times in all; a failed one waits out the hours first.
//   node tools/web_sync_auto.mjs --status      the last run (its main, build, checks, upload, what it removed, its log)
//       and the build waiting for the OK, if the pointer doesn't name it yet
//   node tools/web_sync_auto.mjs --install     a launchd agent of this user making a pass every 15 minutes, from
//       Terminal.app (a session's agent would be sandboxed) and the main checkout, whose copy it runs: the web-sync
//       worktree's copy changes with each checkout there, and a branch from before this has none
//   node tools/web_sync_auto.mjs --uninstall   stop the agent and remove it
// ~/.cache/hasu-campus/web-sync-auto/ holds status.json, a log per run (runs/, the last 30) and the agent's own log. A
// notification says when a run fails and when a build is up waiting for the OK. Run it with the sandbox off.
import { spawnSync } from "node:child_process";
import { closeSync, existsSync, mkdirSync, openSync, readdirSync, readFileSync, realpathSync, rmSync, writeFileSync, writeSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { sandboxed } from "./unity_runner.mjs";
import { describeHolder, lockHolder, takeLock } from "./web_sync_lock.mjs";

const here = resolve(dirname(fileURLToPath(import.meta.url)), "..");
// (HASU_WEB_SYNC_AUTO_DIR, WEB_SYNC_WORKTREE, HASU_HEAVY_QUEUE_DIR: others, for testing beside the real ones)
const DIR = resolve(process.env.HASU_WEB_SYNC_AUTO_DIR || join(homedir(), ".cache", "hasu-campus", "web-sync-auto"));
const STATUS = join(DIR, "status.json"), RUNS = join(DIR, "runs");
const LABEL = "com.hasu-campus.web-sync-auto";
const plist = join(homedir(), "Library", "LaunchAgents", `${LABEL}.plist`);
const HEAVY_QUEUE = resolve(process.env.HASU_HEAVY_QUEUE_DIR || join(homedir(), ".cache", "hasu-web-reader", "heavy-queue"));
const POINTER = "gs://hasu-archive-assets/campus-web/current.json";
// how long a run that's due gives way to Unity runs waiting in the heavy lock's line before it joins the line anyway: at
// 21:00 PT on 2026-12-29 three were waiting, and on a busy day the line may never be empty
const YIELD_MS = 3600e3;
const ATTEMPTS = 3, KEEP_LOGS = 30;

const mainCheckout = () => {
  const r = spawnSync("git", ["-C", here, "rev-parse", "--path-format=absolute", "--git-common-dir"], { encoding: "utf8" });
  return realpathSync(dirname(r.status === 0 ? r.stdout.trim() : join(here, ".git")));
};
const worktree = () => resolve(process.env.WEB_SYNC_WORKTREE || join(mainCheckout(), ".claude", "worktrees", "web-sync"));
const readJson = (path, fallback = null) => {
  try {
    return JSON.parse(readFileSync(path, "utf8"));
  } catch {
    return fallback;
  }
};
const writeStatus = (s) => {
  mkdirSync(DIR, { recursive: true });
  writeFileSync(STATUS, `${JSON.stringify(s, null, 2)}\n`);
};
const say = (line) => console.log(`${new Date().toISOString().slice(0, 19)}Z web_sync_auto: ${line}`);
const everyH = () => Number(process.env.WEB_SYNC_EVERY_H || 3);

/** A notification on the Mac (the agent runs in the user's session). */
function notify(text) {
  const q = (s) => `"${s.replace(/[\\"]/g, "\\$&")}"`;
  spawnSync("osascript", ["-e", `display notification ${q(text)} with title ${q("Campus web build")}`]);
}

/**
 * The Unity runs waiting in hasu-web-reader's heavy lock's line (its heavy-queue/ tickets: {pid, what, kind, …}), read
 * only. A ticket's pid is taken as there while kill(pid, 0) finds it: its `started` is ps's in the heavy lock's own time
 * zone, so it can't be checked here, and the heavy lock sweeps tickets whose pid was used again.
 */
function unityWaiting() {
  const there = (pid) => {
    try {
      process.kill(pid, 0);
      return true;
    } catch (e) {
      return e.code === "EPERM";
    }
  };
  let names = [];
  try {
    names = readdirSync(HEAVY_QUEUE).filter((n) => n.endsWith(".json"));
  } catch {}
  return names.map((n) => readJson(join(HEAVY_QUEUE, n)))
    .filter((t) => t?.pid && there(t.pid) && (t.kind === "unity" || t.kind === "exclusive" || /^Unity\b/.test(t.what ?? "")));
}

/** One pass (the agent's every 15 minutes). */
async function pass(now) {
  const project = worktree(), status = readJson(STATUS, {});
  if (!existsSync(join(project, "tools", "web_sync.mjs"))) return say(`no web-sync worktree at ${project}`);
  if (lockHolder(project)) return; // a run has the worktree (a session's, or a pass by hand): the next pass looks again
  if (spawnSync("git", ["-C", project, "fetch", "-q", "origin", "main"], { stdio: "inherit" }).status !== 0) {
    return say("git fetch origin main failed: next pass");
  }
  const main = String(spawnSync("git", ["-C", project, "rev-parse", "origin/main"], { encoding: "utf8" }).stdout).trim();
  if (!main) return;
  // (state "running" with nobody holding the lock: that run was stopped partway, the Mac restarting say; it goes again at
  // once, a failed one after the hours, each up to ATTEMPTS times in all)
  const same = main === status.main, stopped = status.state === "running";
  const again = same && (stopped || status.state === "failed");
  if (same && (!again || (status.attempts ?? 1) >= ATTEMPTS)) return;
  if (!(everyH() > 0)) return say(`WEB_SYNC_EVERY_H is hours, more than 0: ${process.env.WEB_SYNC_EVERY_H}`);
  const sinceH = (Date.now() - (Date.parse(status.startedAt) || 0)) / 3600e3;
  if (!now && !stopped && sinceH < everyH()) return;
  const waiting = unityWaiting();
  if (waiting.length && !(Date.now() - Date.parse(status.dueSince) > YIELD_MS)) {
    if (!status.dueSince) writeStatus({ ...status, dueSince: new Date().toISOString() });
    return say(`main is at ${main.slice(0, 7)}; ${waiting.length} Unity run(s) wait in the heavy lock's line: next pass`);
  }

  // the worktree's lock for the whole run (exits 3 if a session took it since the look above); each step holds it on
  const token = await takeLock(project, { commit: `${main.slice(0, 7)} (web_sync_auto)`, args: "web_sync_auto.mjs", log: say });
  mkdirSync(RUNS, { recursive: true });
  const startedAt = new Date().toISOString();
  const log = join(RUNS, `${startedAt.replace(/[:.]/g, "-")}-${main.slice(0, 7)}.log`);
  const fd = openSync(log, "a");
  const base = { main, commit: main.slice(0, 7), attempts: again ? (status.attempts ?? 1) + 1 : 1, startedAt, log, pending: status.pending };
  writeStatus({ ...base, state: "running" });
  say(`running on ${main.slice(0, 7)} (${log})`);
  const step = (args, opts = {}) => {
    writeSync(fd, `\n$ node tools/web_sync.mjs ${args.join(" ")}\n`);
    return spawnSync(process.execPath, [join(project, "tools", "web_sync.mjs"), ...args], {
      cwd: project, stdio: ["ignore", opts.pipe ? "pipe" : fd, opts.pipe ? "pipe" : fd], encoding: "utf8", maxBuffer: 1 << 26,
      // (a whole suite and others can be in the heavy lock's line ahead of the build)
      env: { ...process.env, WEB_SYNC_LOCK_TOKEN: token, HEAVY_LOCK_WAIT_MIN: process.env.HEAVY_LOCK_WAIT_MIN || "110" },
    });
  };
  const finish = (fields, message) => {
    closeSync(fd);
    writeStatus({ ...base, ...fields, finishedAt: new Date().toISOString() });
    say(message);
    notify(message);
    for (const old of readdirSync(RUNS).sort().slice(0, -KEEP_LOGS)) rmSync(join(RUNS, old), { force: true });
  };
  const tries = base.attempts < ATTEMPTS ? ` (try ${base.attempts} of ${ATTEMPTS}: again in ${everyH()} h)` : ` (try ${base.attempts} of ${ATTEMPTS}: next, a new main)`;

  const built = step(["--at", main]);
  const plan = readJson(join(project, "out", "web-sync-plan.json"));
  const check = plan?.check && { pass: plan.check.pass, readySeconds: plan.check.readySeconds, shots: plan.check.shots, failures: plan.check.failures };
  if (built.status !== 0 || !plan?.check?.pass || plan.head !== main) {
    const why = plan?.check?.failures?.length ? plan.check.failures.join("; ") : `web_sync.mjs --at exited ${built.status ?? built.signal}`;
    return finish({ state: "failed", step: "build and check", check, failures: [why] },
      `${main.slice(0, 7)}: the build or its check failed (${why})${tries}. Log: ${log}`);
  }

  const up = step(["--upload", plan.buildId, "--no-point"]);
  const res = readJson(join(project, "out", "web-sync-upload.json"));
  const fields = { buildId: plan.buildId, folder: res?.folder ?? plan.folder, check, uploaded: res?.uploaded, uploadedBytes: res?.uploadedBytes, cdnCheck: res?.cdnCheck };
  if (up.status !== 0 || res?.buildId !== plan.buildId) {
    const why = res?.outcome === "r2 sync failed" ? "the R2 sync (hasu-r2-sync) failed, so it wasn't checked"
      : res?.cdnCheck?.failures?.length ? `its check through the CDN: ${res.cdnCheck.failures.join("; ")}` : `web_sync.mjs --upload exited ${up.status ?? up.signal}`;
    return finish({ ...fields, state: "failed", step: "upload", failures: [why] }, `${main.slice(0, 7)}: the upload failed (${why})${tries}. Log: ${log}`);
  }
  if (res.outcome === "the beta's") {
    return finish({ ...fields, state: "the beta's", pending: undefined }, `${main.slice(0, 7)} builds ${plan.buildId}, which the beta plays already: nothing to do`);
  }

  const tidy = step(["--remove-old"], { pipe: true });
  writeSync(fd, `${tidy.stdout ?? ""}${tidy.stderr ?? ""}`);
  const removed = [...String(tidy.stdout).matchAll(/^\s+removing (campus-web\/[0-9a-f]{12})\//gm)].map((m) => m[1]);
  return finish({ ...fields, state: "waiting for OK", removed, removeFailed: tidy.status !== 0 || undefined,
    pending: { buildId: plan.buildId, commit: main.slice(0, 7), folder: fields.folder, at: new Date().toISOString() } },
    `${plan.buildId} (${main.slice(0, 7)}) is up, not on the beta yet. To put it there: node tools/web_sync.mjs --point ${plan.buildId}` +
    (tidy.status !== 0 ? ". Removing old folders failed (see the log)" : ""));
}

function status() {
  const s = readJson(STATUS);
  const agent = spawnSync("launchctl", ["print", `gui/${process.getuid()}/${LABEL}`], { stdio: "ignore" }).status === 0;
  console.log(`web_sync_auto: the agent is ${agent ? "installed" : "not installed (--install, from Terminal.app)"}; a run every ${everyH()} h at most`);
  const holder = existsSync(worktree()) ? lockHolder(worktree()) : null;
  if (holder) console.log(`  the web-sync worktree is busy: ${describeHolder(holder)}`);
  if (!s?.startedAt) return console.log("  no run yet");
  console.log(`  last run: ${s.commit}, ${s.state}${s.step ? ` (${s.step})` : ""}${s.attempts > 1 ? `, try ${s.attempts}` : ""}, started ${s.startedAt}` +
    `${s.finishedAt ? `, finished ${s.finishedAt}` : ""}`);
  if (s.check) console.log(`  check: ${s.check.pass ? "passed" : "failed"}, ready in ${s.check.readySeconds ?? "?"} s`);
  if (s.buildId) {
    console.log(`  build ${s.buildId} in ${s.folder}/: ${s.uploaded ?? 0} file(s) uploaded; ` +
      (s.cdnCheck ? `through the CDN ${s.cdnCheck.pass ? `passed, ready in ${s.cdnCheck.readySeconds} s` : "failed"}` : "no CDN check"));
  }
  if (s.removed?.length) console.log(`  removed: ${s.removed.join(", ")}`);
  if (s.failures?.length) console.log(`  failed: ${s.failures.join("; ")}`);
  console.log(`  log: ${s.log}`);
  if (s.pending) {
    // (the pointer as it is now: the user may have pointed the beta since the run)
    const r = spawnSync("gcloud", ["storage", "cat", POINTER], { encoding: "utf8" });
    let named = null;
    try { named = r.status === 0 ? JSON.parse(r.stdout).folder?.replace(/\/+$/, "") : null; } catch {}
    if (named === s.pending.folder) console.log(`  the beta plays ${s.pending.buildId} (${s.pending.commit}) now`);
    else {
      console.log(`  waiting for the OK: ${s.pending.buildId} (${s.pending.commit}), up since ${s.pending.at}` +
        `${r.status === 0 ? `; the beta plays ${named ?? "(couldn't read the pointer)"}/` : " (couldn't read the pointer: gcloud)"}`);
      console.log(`  to put it on the beta: node tools/web_sync.mjs --point ${s.pending.buildId} (in ${worktree()})`);
    }
  }
}

function install() {
  if (sandboxed()) {
    console.error("web_sync_auto: install it from Terminal.app: a launchd agent installed from a Claude session would be sandboxed");
    process.exit(2);
  }
  if (process.env.HASU_WEB_SYNC_AUTO_DIR || process.env.WEB_SYNC_WORKTREE || process.env.HASU_HEAVY_QUEUE_DIR) {
    console.error("web_sync_auto: unset HASU_WEB_SYNC_AUTO_DIR, WEB_SYNC_WORKTREE and HASU_HEAVY_QUEUE_DIR to install: the agent uses the usual ones");
    process.exit(2);
  }
  if (realpathSync(here) !== mainCheckout()) {
    console.error(`web_sync_auto: install it from the main checkout (node ${join(mainCheckout(), "tools", "web_sync_auto.mjs")} --install)`);
    process.exit(2);
  }
  if (!existsSync(join(worktree(), "tools", "web_sync.mjs"))) {
    console.error(`web_sync_auto: no web-sync worktree at ${worktree()} (README, "Keeping the site's copy in step")`);
    process.exit(2);
  }
  mkdirSync(DIR, { recursive: true, mode: 0o700 });
  mkdirSync(dirname(plist), { recursive: true });
  const x = (s) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
  const vars = Object.entries(process.env).filter(([k]) => k === "PATH" || k === "HOME");
  writeFileSync(plist, `<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>${LABEL}</string>
  <key>ProgramArguments</key><array><string>${x(process.execPath)}</string><string>${x(fileURLToPath(import.meta.url))}</string></array>
  <key>EnvironmentVariables</key><dict>${vars.map(([k, v]) => `<key>${x(k)}</key><string>${x(v)}</string>`).join("")}</dict>
  <key>StartInterval</key><integer>900</integer>
  <key>RunAtLoad</key><true/>
  <key>StandardOutPath</key><string>${x(join(DIR, "agent.log"))}</string>
  <key>StandardErrorPath</key><string>${x(join(DIR, "agent.log"))}</string>
</dict></plist>
`);
  const domain = `gui/${process.getuid()}`;
  spawnSync("launchctl", ["bootout", `${domain}/${LABEL}`]);
  const r = spawnSync("launchctl", ["bootstrap", domain, plist], { stdio: "inherit" });
  if (r.status !== 0) process.exit(r.status ?? 1);
  console.log(`web_sync_auto: installed (${plist}); a pass every 15 min, a run every ${everyH()} h at most; its log is ${join(DIR, "agent.log")}`);
}

function uninstall() {
  spawnSync("launchctl", ["bootout", `gui/${process.getuid()}/${LABEL}`], { stdio: "inherit" });
  rmSync(plist, { force: true });
  console.log("web_sync_auto: uninstalled");
}

const flag = process.argv[2];
if (!flag || flag === "--now") await pass(flag === "--now");
else if (flag === "--status") status();
else if (flag === "--install") install();
else if (flag === "--uninstall") uninstall();
else {
  console.error("usage: node tools/web_sync_auto.mjs [--now | --status | --install | --uninstall]");
  process.exit(2);
}
