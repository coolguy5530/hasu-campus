// The web-sync worktree's own lock (#187): one tools/web_sync.mjs run at a time in a checkout, from its checkout (--at)
// until its plan is written, and again for --upload and --point. The heavy lock covers only the Unity build inside a run;
// on 2026-12-29 a second session checked out origin/main in .claude/worktrees/web-sync while a run there was packaging
// another commit, so neither run's plan matched its commit.
// The lock is out/web-sync.lock: {pid, started (ps's lstart for that pid), token, commit, args, session, at}, linked in
// whole as run_unity.mjs links its run.lock. It's a leftover, and cleared, when that pid is gone or is another process now
// (its lstart differs), as hasu-web-reader's heavy lock tells, or when it can't be read and is older than 10 s. A run
// started by one that holds the lock (--at runs the checked-out commit's own web_sync.mjs; web_sync_auto.mjs runs each
// step) gets its token in WEB_SYNC_LOCK_TOKEN: it adds itself to the lock as its child, so the lock stays held while it
// runs even if its starter is killed, and leaves releasing it to its starter.
import { execFileSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { linkSync, mkdirSync, readFileSync, renameSync, rmdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const ageMs = (path) => {
  try {
    return Date.now() - statSync(path).mtimeMs;
  } catch {
    return 0; // gone
  }
};

/**
 * ps's start time (lstart) of a pid, "" when there's no such process, or null when ps can't say. In UTC and the C locale,
 * so every caller writes the same pid's the same way.
 */
function startTime(pid) {
  try {
    return execFileSync("ps", ["-o", "lstart=", "-p", String(pid)],
      { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"], env: { ...process.env, TZ: "UTC", LC_ALL: "C" } }).trim();
  } catch (e) {
    return e.status === 1 ? "" : null; // ps exits 1 when the pid isn't there (or can't be one)
  }
}

const read = (file) => {
  try {
    return JSON.parse(readFileSync(file, "utf8"));
  } catch {
    return null;
  }
};

export const lockPath = (project) => join(project, "out", "web-sync.lock");

/** Whether a lock's process is still there (ps can't say: yes, so nobody is taken for gone on a hiccup). */
function alive(rec) {
  const t = startTime(rec.pid);
  if (t === null || !startTime(process.pid)) return true;
  if (!t) return false;
  return !rec.started || t === rec.started; // else another process has its pid now
}

/**
 * Who holds the checkout's lock ({pid, started, commit, args, session, at, child}), or null: nobody, or a leftover. It's
 * held while its taker or the run it started last (child) is there.
 */
export function lockHolder(project) {
  const rec = read(lockPath(project));
  return rec?.pid && held(rec) ? rec : null;
}
const held = (rec) => alive(rec) || (!!rec.child?.pid && alive(rec.child));

/** "pid 123 (web_sync.mjs --at origin/main, 41f21b1, session b2877e0d, since 20:15:02Z)" */
export const describeHolder = (h) =>
  `pid ${h.pid} (web_sync.mjs ${h.args || "(plain run)"}, ${h.commit}${h.session ? `, session ${h.session}` : ""}, ` +
  `since ${h.at?.slice(11, 19) ?? "?"}Z)`;

/** Write a whole file in one step: into a part file, then renamed over it. */
const writeWhole = (file, text) => {
  const part = `${file}.${process.pid}.part`;
  writeFileSync(part, text);
  renameSync(part, file);
};

/**
 * Take the checkout's lock, or wait for it up to `waitMin` minutes (0: not at all), then exit 3 naming who holds it. It's
 * given back when this process exits, on Ctrl-C and on SIGTERM; SIGKILL and a hangup leave a leftover the next run clears.
 * -> the token (for a run this one starts)
 */
export async function takeLock(project, { commit, args, waitMin = 0, log = console.error }) {
  const file = lockPath(project);
  const started = startTime(process.pid) || null;
  const inherited = process.env.WEB_SYNC_LOCK_TOKEN;
  if (inherited) {
    const rec = read(file);
    if (rec?.token === inherited) {
      writeWhole(file, `${JSON.stringify({ ...rec, child: { pid: process.pid, started } }, null, 2)}\n`);
      return inherited;
    }
    log("web_sync: WEB_SYNC_LOCK_TOKEN names a lock that isn't this checkout's: taking the lock as a run of its own");
  }
  const token = randomBytes(8).toString("hex");
  const text = `${JSON.stringify({ pid: process.pid, started, token, commit, args,
    session: process.env.AH_SESSION_ID ?? null, at: new Date().toISOString() }, null, 2)}\n`;
  const part = `${file}.${process.pid}.part`;
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(part, text);
  const deadline = Date.now() + waitMin * 60000;
  let said = null;
  try {
    for (;;) {
      try {
        linkSync(part, file); // (in whole, or not at all)
        break;
      } catch (e) {
        if (e.code !== "EEXIST") throw e;
      }
      const holder = lockHolder(project);
      if (!holder) {
        await clearLeftover(file);
        continue;
      }
      if (Date.now() >= deadline) {
        log(`web_sync: another run has this checkout: ${describeHolder(holder)}. Wait for it to finish; don't check out or ` +
          `build here meanwhile${waitMin ? ` (waited ${waitMin} min)` : " (WEB_SYNC_WAIT_MIN=<minutes> waits for it)"}`);
        rmSync(part, { force: true }); // (exit skips finally)
        process.exit(3);
      }
      if (said !== holder.token) {
        log(`web_sync: waiting for ${describeHolder(holder)} (up to ${waitMin} min, WEB_SYNC_WAIT_MIN)`);
        said = holder.token;
      }
      await sleep(15000);
    }
  } finally {
    rmSync(part, { force: true });
  }
  // (exit handlers run synchronously; SIGINT's and SIGTERM's defaults would skip them. Not SIGHUP: a listener would undo
  // nohup's ignoring it, and a run in the background would stop with its session)
  process.on("exit", () => {
    if (read(file)?.token === token) rmSync(file, { force: true });
  });
  for (const [sig, n] of [["SIGINT", 2], ["SIGTERM", 15]]) process.on(sig, () => process.exit(128 + n));
  return token;
}

/**
 * Remove the lock if it's a leftover, judged again while holding the clearing guard (a folder beside it): only one run
 * clears at a time, and a new lock can't be linked in while the old one is there, so what's judged is what's removed.
 */
async function clearLeftover(file) {
  const guard = `${file}.clearing`;
  try {
    mkdirSync(guard);
  } catch (e) {
    if (e.code !== "EEXIST") throw e;
    if (ageMs(guard) > 10000) rmSync(guard, { recursive: true, force: true }); // its clearer was killed
    await sleep(100);
    return;
  }
  try {
    const rec = read(file);
    // (one that can't be read is a leftover once it's old: it's linked in whole, so only a disk that filled leaves one)
    if (rec?.pid ? !held(rec) : ageMs(file) > 10000) rmSync(file, { force: true });
    else if (!rec?.pid) await sleep(200);
  } finally {
    try { rmdirSync(guard); } catch {}
  }
}
