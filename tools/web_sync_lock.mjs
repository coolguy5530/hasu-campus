// The web-sync worktree's own lock (#187): one tools/web_sync.mjs run at a time in a checkout, from its checkout (--at)
// until its plan is written, and again for --upload and --point. The heavy lock covers only the Unity build inside a run;
// on 2026-12-29 a second session checked out origin/main in .claude/worktrees/web-sync while a run there was packaging
// another commit, so neither run's plan matched its commit.
// The lock is out/web-sync.lock: {pid, started (ps's lstart for that pid), commit, args, session, at}. It's a leftover,
// and cleared, when that pid is gone or is another process now (its lstart differs), as hasu-web-reader's heavy lock
// tells. A run started by one that holds the lock (--at runs the checked-out commit's own web_sync.mjs) gets its token in
// WEB_SYNC_LOCK_TOKEN and doesn't take it again.
import { execFileSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { linkSync, readFileSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** ps's start time (lstart) of a pid, "" when there's no such process, or null when ps can't say. */
function startTime(pid) {
  try {
    return execFileSync("ps", ["-o", "lstart=", "-p", String(pid)], { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] }).trim();
  } catch (e) {
    return e.status === 1 ? "" : null; // ps exits 1 when the pid isn't there (or can't be one)
  }
}

const read = (file) => {
  try {
    return JSON.parse(readFileSync(file, "utf8"));
  } catch {
    return null; // none, or its owner between creating it and writing it
  }
};

export const lockPath = (project) => join(project, "out", "web-sync.lock");

/** Who holds the checkout's lock ({pid, started, commit, args, session, at}), or null: nobody, or a leftover. */
export function lockHolder(project) {
  const rec = read(lockPath(project));
  if (!rec?.pid) return null;
  const t = startTime(rec.pid);
  // ps can't say (it doesn't answer for this process either): nobody is taken for gone on a hiccup
  if (t === null || !startTime(process.pid)) return rec;
  if (!t) return null; // gone
  return !rec.started || t === rec.started ? rec : null; // else another process has its pid now
}

/** "pid 123 (web_sync.mjs --at origin/main, 41f21b1, session b2877e0d, since 20:15:02Z)" */
export const describeHolder = (h) =>
  `pid ${h.pid} (web_sync.mjs ${h.args || "(plain run)"}, ${h.commit}${h.session ? `, session ${h.session}` : ""}, ` +
  `since ${h.at?.slice(11, 19) ?? "?"}Z)`;

/**
 * Take the checkout's lock, or wait for it up to `waitMin` minutes (0: not at all), then exit 3 naming who holds it. It's
 * given back when this process exits, however it exits but SIGKILL (which leaves a leftover the next run clears).
 * -> the token (for a run this one starts)
 */
export async function takeLock(project, { commit, args, waitMin = 0, log = console.error }) {
  const file = lockPath(project);
  const inherited = process.env.WEB_SYNC_LOCK_TOKEN;
  if (inherited) {
    if (read(file)?.token === inherited) return inherited;
    log("web_sync: WEB_SYNC_LOCK_TOKEN names a lock that isn't this checkout's: taking the lock as a run of its own");
  }
  const token = randomBytes(8).toString("hex");
  const started = startTime(process.pid) || null;
  const deadline = Date.now() + waitMin * 60000;
  let said = null;
  for (;;) {
    try {
      writeFileSync(file, `${JSON.stringify({ pid: process.pid, started, token, commit, args,
        session: process.env.AH_SESSION_ID ?? null, at: new Date().toISOString() }, null, 2)}\n`, { flag: "wx" });
      break;
    } catch (e) {
      if (e.code !== "EEXIST") throw e;
    }
    const rec = read(file), holder = lockHolder(project);
    if (!holder) {
      if (rec) clearLeftover(file, rec);
      else await sleep(200); // its owner hasn't written it yet (it does within milliseconds)
      continue;
    }
    if (Date.now() >= deadline) {
      log(`web_sync: another run has this checkout: ${describeHolder(holder)}. Wait for it to finish; don't check out or ` +
        `build here meanwhile${waitMin ? ` (waited ${waitMin} min)` : " (WEB_SYNC_WAIT_MIN=<minutes> waits for it)"}`);
      process.exit(3);
    }
    if (said !== holder.token) {
      log(`web_sync: waiting for ${describeHolder(holder)} (up to ${waitMin} min, WEB_SYNC_WAIT_MIN)`);
      said = holder.token;
    }
    await sleep(15000);
  }
  // (exit handlers run synchronously; the signals' defaults would skip them)
  process.on("exit", () => {
    if (read(file)?.token === token) rmSync(file, { force: true });
  });
  for (const [sig, n] of [["SIGINT", 2], ["SIGTERM", 15], ["SIGHUP", 1]]) process.on(sig, () => process.exit(128 + n));
  return token;
}

/**
 * Remove a leftover lock, only if it's still the one judged gone: moved aside in one step, then put back (if nobody took
 * the lock meanwhile) when what was moved turns out to be another run's.
 */
function clearLeftover(file, rec) {
  const aside = `${file}.${process.pid}.gone`;
  try {
    renameSync(file, aside);
  } catch {
    return; // someone else cleared it
  }
  if (read(aside)?.token !== rec.token) {
    try { linkSync(aside, file); } catch {}
  }
  rmSync(aside, { force: true });
}
