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
//       up to an hour; then it joins the line) and no other web_sync run has the web-sync worktree: web_sync.mjs --at
//       <that main> there, then, if its check passed,
//       --upload <build id> --no-point and --remove-old. The upload puts the build in a new folder and leaves the beta as
//       it is: pointing the beta at it waits for the user's OK (the user, 2026-12-29), `node tools/web_sync.mjs --point
//       <build id>` in that worktree. --remove-old keeps the newest few folders, the beta's and its rollback (the user,
//       2026-12-29). A main whose run failed isn't tried again: the next main is (a run stopped partway is).
//   node tools/web_sync_auto.mjs --status      the last run: its main, build, checks, upload, what it removed, its log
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
import { describeHolder, lockHolder } from "./web_sync_lock.mjs";

const here = resolve(dirname(fileURLToPath(import.meta.url)), "..");
// (HASU_WEB_SYNC_AUTO_DIR, WEB_SYNC_WORKTREE: others, for testing beside the real ones)
const DIR = resolve(process.env.HASU_WEB_SYNC_AUTO_DIR || join(homedir(), ".cache", "hasu-campus", "web-sync-auto"));
const STATUS = join(DIR, "status.json"), RUNS = join(DIR, "runs");
const LABEL = "com.hasu-campus.web-sync-auto";
const plist = join(homedir(), "Library", "LaunchAgents", `${LABEL}.plist`);
const HEAVY_QUEUE = resolve(process.env.HASU_HEAVY_QUEUE_DIR || join(homedir(), ".cache", "hasu-web-reader", "heavy-queue"));
// how long a run that's due gives way to Unity runs waiting in the heavy lock's line before it joins the line anyway: at
// 21:00 PT on 2026-12-29 three were waiting, and on a busy day the line may never be empty
const YIELD_MS = 3600e3;
const KEEP_LOGS = 30;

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
const alive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === "EPERM";
  }
};

/** A notification on the Mac (the agent runs in the user's session). */
function notify(text) {
  const q = (s) => `"${s.replace(/[\\"]/g, "\\$&")}"`;
  spawnSync("osascript", ["-e", `display notification ${q(text)} with title ${q("Campus web build")}`]);
}

/** The Unity runs waiting in hasu-web-reader's heavy lock's line (its heavy-queue/ tickets: {pid, what, kind, …}), read only. */
function unityWaiting() {
  let names = [];
  try {
    names = readdirSync(HEAVY_QUEUE).filter((n) => n.endsWith(".json"));
  } catch {}
  return names.map((n) => readJson(join(HEAVY_QUEUE, n)))
    .filter((t) => t?.pid && alive(t.pid) && (t.kind === "unity" || t.kind === "exclusive" || /^Unity\b/.test(t.what ?? "")));
}

/** One pass (the agent's every 15 minutes). */
function pass(now) {
  const project = worktree(), status = readJson(STATUS, {});
  if (!existsSync(join(project, "tools", "web_sync.mjs"))) return say(`no web-sync worktree at ${project}`);
  if (status.state === "running" && status.pid && alive(status.pid)) return; // (launchd doesn't overlap; a pass by hand might)
  const holder = lockHolder(project);
  if (holder) return; // another run has the worktree: the next pass looks again
  if (spawnSync("git", ["-C", project, "fetch", "-q", "origin", "main"], { stdio: "inherit" }).status !== 0) {
    return say("git fetch origin main failed: next pass");
  }
  const main = String(spawnSync("git", ["-C", project, "rev-parse", "origin/main"], { encoding: "utf8" }).stdout).trim();
  // (a run left "running" was stopped partway, the Mac restarting say: its main goes again, without waiting)
  const stopped = status.state === "running";
  if (!main || (main === status.main && !stopped)) return;
  const everyH = Number(process.env.WEB_SYNC_EVERY_H || 3);
  if (!(everyH > 0)) return say(`WEB_SYNC_EVERY_H is hours, more than 0: ${process.env.WEB_SYNC_EVERY_H}`);
  const sinceH = (Date.now() - (Date.parse(status.startedAt) || 0)) / 3600e3;
  if (!now && !stopped && sinceH < everyH) return;
  const waiting = unityWaiting(), dueSince = status.dueFor === main ? Date.parse(status.dueSince) : NaN;
  if (waiting.length && !(Date.now() - dueSince > YIELD_MS)) {
    if (status.dueFor !== main) writeStatus({ ...status, dueFor: main, dueSince: new Date().toISOString() });
    return say(`main is at ${main.slice(0, 7)}; ${waiting.length} Unity run(s) wait in the heavy lock's line: next pass`);
  }

  // the run, its output in a log of its own
  mkdirSync(RUNS, { recursive: true });
  const startedAt = new Date().toISOString();
  const log = join(RUNS, `${startedAt.replace(/[:.]/g, "-")}-${main.slice(0, 7)}.log`);
  const fd = openSync(log, "a");
  const base = { main, commit: main.slice(0, 7), startedAt, log, pid: process.pid };
  writeStatus({ ...base, state: "running" });
  say(`running on ${main.slice(0, 7)} (${log})`);
  const step = (args, opts = {}) => {
    writeSync(fd, `\n$ node tools/web_sync.mjs ${args.join(" ")}\n`);
    return spawnSync(process.execPath, [join(project, "tools", "web_sync.mjs"), ...args], {
      cwd: project, stdio: ["ignore", opts.pipe ? "pipe" : fd, opts.pipe ? "pipe" : fd], encoding: "utf8", maxBuffer: 1 << 26,
      // (a whole suite and others can be in the heavy lock's line ahead of the build)
      env: { ...process.env, HEAVY_LOCK_WAIT_MIN: process.env.HEAVY_LOCK_WAIT_MIN || "110", WEB_SYNC_WAIT_MIN: "0" },
    });
  };
  const finish = (fields, message) => {
    closeSync(fd);
    writeStatus({ ...base, ...fields, finishedAt: new Date().toISOString(), pid: undefined });
    say(message);
    notify(message);
    for (const old of readdirSync(RUNS).sort().slice(0, -KEEP_LOGS)) rmSync(join(RUNS, old), { force: true });
  };

  const built = step(["--at", main]);
  if (built.status === 3) {
    // a session took the worktree between the look above and the run: as if this pass hadn't run
    closeSync(fd);
    writeStatus(status);
    return say("another web_sync run took the worktree first: next pass");
  }
  const plan = readJson(join(project, "out", "web-sync-plan.json"));
  const check = plan?.check && { pass: plan.check.pass, readySeconds: plan.check.readySeconds, shots: plan.check.shots, failures: plan.check.failures };
  if (built.status !== 0 || !plan?.check?.pass || plan.head !== main) {
    const why = plan?.check?.failures?.length ? plan.check.failures.join("; ") : `web_sync.mjs --at exited ${built.status ?? built.signal}`;
    return finish({ state: "failed", step: "build and check", check, failures: [why] },
      `${main.slice(0, 7)}: the build or its check failed (${why}). Log: ${log}`);
  }

  const up = step(["--upload", plan.buildId, "--no-point"]);
  const res = readJson(join(project, "out", "web-sync-upload.json"));
  const fields = { buildId: plan.buildId, folder: res?.folder ?? plan.folder, check, uploaded: res?.uploaded, uploadedBytes: res?.uploadedBytes, cdnCheck: res?.cdnCheck };
  if (up.status !== 0 || !res || res.buildId !== plan.buildId) {
    const why = res?.cdnCheck?.failures?.length ? `its check through the CDN: ${res.cdnCheck.failures.join("; ")}` : `web_sync.mjs --upload exited ${up.status ?? up.signal}`;
    return finish({ ...fields, state: "failed", step: "upload", failures: [why] }, `${main.slice(0, 7)}: the upload failed (${why}). Log: ${log}`);
  }
  if (res.outcome === "the beta's") {
    return finish({ ...fields, state: "the beta's", removed: [] }, `${main.slice(0, 7)} builds ${plan.buildId}, which the beta plays already: nothing to do`);
  }

  const tidy = step(["--remove-old"], { pipe: true });
  writeSync(fd, `${tidy.stdout ?? ""}${tidy.stderr ?? ""}`);
  const removed = [...String(tidy.stdout).matchAll(/^\s+removing (campus-web\/[0-9a-f]{12})\//gm)].map((m) => m[1]);
  return finish({ ...fields, state: "waiting for OK", removed, removeFailed: tidy.status !== 0 || undefined },
    `${plan.buildId} (${main.slice(0, 7)}) is up, not on the beta yet. To put it there: node tools/web_sync.mjs --point ${plan.buildId}` +
    (tidy.status !== 0 ? ". Removing old folders failed (see the log)" : ""));
}

function status() {
  const s = readJson(STATUS);
  const agent = spawnSync("launchctl", ["print", `gui/${process.getuid()}/${LABEL}`], { stdio: "ignore" }).status === 0;
  console.log(`web_sync_auto: the agent is ${agent ? "installed" : "not installed (--install, from Terminal.app)"}; every ${Number(process.env.WEB_SYNC_EVERY_H || 3)} h at most`);
  const holder = existsSync(worktree()) ? lockHolder(worktree()) : null;
  if (holder) console.log(`  the web-sync worktree is busy: ${describeHolder(holder)}`);
  if (!s) return console.log("  no run yet");
  console.log(`  last run: ${s.commit}, ${s.state}${s.step ? ` (${s.step})` : ""}, started ${s.startedAt}${s.finishedAt ? `, finished ${s.finishedAt}` : ""}`);
  if (s.check) console.log(`  check: ${s.check.pass ? "passed" : "failed"}, ready in ${s.check.readySeconds ?? "?"} s`);
  if (s.buildId) console.log(`  build ${s.buildId} in ${s.folder}/: ${s.uploaded ?? 0} file(s) uploaded; through the CDN ${s.cdnCheck?.pass ? `passed, ready in ${s.cdnCheck.readySeconds} s` : "failed"}`);
  if (s.state === "waiting for OK") console.log(`  not on the beta yet: node tools/web_sync.mjs --point ${s.buildId} (in ${worktree()})`);
  if (s.removed?.length) console.log(`  removed: ${s.removed.join(", ")}`);
  if (s.failures?.length) console.log(`  failed: ${s.failures.join("; ")}`);
  console.log(`  log: ${s.log}`);
}

function install() {
  if (sandboxed()) {
    console.error("web_sync_auto: install it from Terminal.app: a launchd agent installed from a Claude session would be sandboxed");
    process.exit(2);
  }
  if (process.env.HASU_WEB_SYNC_AUTO_DIR || process.env.WEB_SYNC_WORKTREE) {
    console.error("web_sync_auto: unset HASU_WEB_SYNC_AUTO_DIR and WEB_SYNC_WORKTREE to install: the agent uses the usual ones");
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
  console.log(`web_sync_auto: installed (${plist}); a pass every 15 min, a run at most every ${Number(process.env.WEB_SYNC_EVERY_H || 3)} h; ` +
    `its log is ${join(DIR, "agent.log")}`);
}

function uninstall() {
  spawnSync("launchctl", ["bootout", `gui/${process.getuid()}/${LABEL}`], { stdio: "inherit" });
  rmSync(plist, { force: true });
  console.log("web_sync_auto: uninstalled");
}

const flag = process.argv[2];
if (!flag || flag === "--now") pass(flag === "--now");
else if (flag === "--status") status();
else if (flag === "--install") install();
else if (flag === "--uninstall") uninstall();
else {
  console.error("usage: node tools/web_sync_auto.mjs [--now | --status | --install | --uninstall]");
  process.exit(2);
}
