#!/usr/bin/env node
// Runs the Claude sessions' Unity runs outside their sandbox, so Metal can compile the shaders they draw (#90; README,
// "The Unity runner"). A session's Unity inherits the Meta launcher's Seatbelt, where Metal can't write its cache, and it
// only drew shaders tools/warm_metal.mjs had compiled from Terminal.app: 40 times in Dec 23-28 a session stopped to ask
// for that. Started once from Terminal.app, this takes the runs tools/run_unity.mjs hands it from inside a sandbox and
// runs each through that worktree's own run_unity.mjs (the Mac's heavy lock and all), as if from Terminal.app.
//   node tools/unity_runner.mjs              run here until Ctrl-C
//   node tools/unity_runner.mjs --install    run as a launchd agent of this user: at login, restarted if it stops
//                                            (from the main checkout, whose copy it runs)
//   node tools/unity_runner.mjs --uninstall  stop the agent and remove it
//   node tools/unity_runner.mjs --status     whether one is up, and the runs it has
// A run is a folder in ~/.cache/hasu-campus/unity-runner/jobs/: run_unity.mjs writes job.json (the Unity arguments, the
// worktree, the variables below), this writes out.log and err.log (the run's output) and exit.json, and run_unity.mjs
// prints the one and exits with the other. A run whose run_unity.mjs is gone (killed, or it wrote cancel) is stopped.
// It runs the worktree's own code unsandboxed (run_unity.mjs, the project's C#, the variables' paths), so it isn't a
// sandbox for them: it takes only hasu-campus checkouts (this one, its .claude/worktrees/ and the .worktrees/ beside it),
// so a run goes where it would from Terminal.app, and passes on only the variables Unity runs read (CAMPUS_, HASU_,
// WEBGL_, HANASAKEBA_, HIKARI_, UNITY_, HEAVY_), the session's and none of its own: a new one needs such a prefix.
import { spawn, spawnSync } from "node:child_process";
import { closeSync, existsSync, mkdirSync, openSync, readdirSync, readFileSync, readSync, realpathSync, renameSync, rmSync, statSync, utimesSync, writeFileSync, writeSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

// (HASU_UNITY_RUNNER_DIR: another folder, for testing a runner beside the real one)
export const DIR = resolve(process.env.HASU_UNITY_RUNNER_DIR || join(homedir(), ".cache", "hasu-campus", "unity-runner"));
export const JOBS = join(DIR, "jobs");
export const STATE = join(DIR, "runner.json");
export const PROTOCOL = 1;
export const PASSED_ON = /^(CAMPUS|HASU|WEBGL|HANASAKEBA|HIKARI|UNITY|HEAVY)_/;
// a heartbeat older than STALE_MS: not up for a new run; one older than GONE_MS, or the runner's pid gone: a run's lost.
// The heartbeat's age counts from the Mac's last wake when that's later (runnerState).
const STALE_MS = 20000, GONE_MS = 120000, KEEP_MS = 24 * 3600 * 1000;
const LABEL = "com.hasu-campus.unity-runner";
const plist = join(homedir(), "Library", "LaunchAgents", `${LABEL}.plist`);

/** Whether this process is inside a sandbox (a Claude session's): applying another one then fails. */
export const sandboxed = () => spawnSync("/usr/bin/sandbox-exec", ["-p", "(version 1)(allow default)", "/usr/bin/true"]).status !== 0;

const alive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === "EPERM"; // there, another sandbox's
  }
};

/** When the Mac last woke (kern.waketime, "{ sec = …, usec = … } …"), in ms; 0 when it can't be read. */
const wokeAt = () => Number(/sec = (\d+)/.exec(spawnSync("sysctl", ["-n", "kern.waketime"], { encoding: "utf8" }).stdout ?? "")?.[1] ?? 0) * 1000;

/**
 * runner.json and its heartbeat's age (ms), whichever runner wrote it, else null. The age counts from the Mac's last wake
 * when that's later: asleep, the heartbeat stops with everything else, and on waking a client may look before the
 * runner's next tick (2026-12-29, 21:08 and 21:24Z: each waiting run gave up, so the runner stopped four sessions' runs).
 * run_unity.mjs keeps the Mac from sleeping idle meanwhile (caffeinate -i); this covers the sleeps it can't hold off.
 */
function runnerState() {
  try {
    const s = JSON.parse(readFileSync(STATE, "utf8")), mtime = statSync(STATE).mtimeMs;
    const age = Date.now() - mtime;
    return { ...s, age: age > STALE_MS ? Date.now() - Math.max(mtime, wokeAt()) : age };
  } catch {
    return null;
  }
}

/** The runner that's up (its heartbeat fresh, the same protocol), else null. */
export function runnerUp() {
  const s = runnerState();
  return s && s.age <= STALE_MS && s.protocol === PROTOCOL && alive(s.pid) ? s : null;
}

/** Whether path is root or in it (both real paths). */
function inside(path, root) {
  try {
    const p = realpathSync(path), r = realpathSync(root);
    return p === r || p.startsWith(r + sep);
  } catch {
    return false;
  }
}

// the checkouts it takes: the main one (git's common dir's parent), its .claude/worktrees/ and <main>.worktrees/
const here = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const mainCheckout = () => {
  const r = spawnSync("git", ["-C", here, "rev-parse", "--path-format=absolute", "--git-common-dir"], { encoding: "utf8" });
  return realpathSync(dirname(r.status === 0 ? r.stdout.trim() : join(here, ".git")));
};
export function allowed(project) {
  let real;
  try {
    real = realpathSync(project);
  } catch {
    return false;
  }
  const main = mainCheckout();
  const under = (root) => real.startsWith(root + sep) && !real.slice(root.length + 1).includes(sep);
  return (real === main || under(join(main, ".claude", "worktrees")) || under(`${main}.worktrees`))
    && existsSync(join(real, "Assets", "Campus")) && existsSync(join(real, "tools", "run_unity.mjs"));
}
/** Whether a run may start in this folder: in the main checkout (its worktrees too) or the .worktrees/ beside it. */
const cwdAllowed = (cwd) => { const main = mainCheckout(); return inside(cwd, main) || inside(cwd, `${main}.worktrees`); };

/**
 * Hands a run to the runner and waits for it (run_unity.mjs, from inside a sandbox): prints its output as it comes and
 * gives its exit code. `args` are run_unity.mjs's, with -projectPath `project`.
 */
export async function submit(project, args) {
  const id = `${Date.now().toString(36)}-${process.pid}`;
  const tmp = join(JOBS, `${id}.tmp`), dir = join(JOBS, id);
  mkdirSync(tmp, { recursive: true, mode: 0o700 });
  const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => PASSED_ON.test(k)));
  writeFileSync(join(tmp, "job.json"), JSON.stringify({ project, args, cwd: process.cwd(), env, client: process.pid, at: new Date().toISOString() }, null, 2));
  renameSync(tmp, dir); // the runner sees it whole
  const where = runnerState()?.sandboxed ? "sandboxed too (--allow-sandbox)" : "outside the sandbox";
  console.error(`run_unity: handed to the Unity runner, ${where} (${dir})`);
  for (const sig of ["SIGINT", "SIGTERM", "SIGHUP"])
    process.on(sig, () => { try { writeFileSync(join(dir, "cancel"), sig); } catch {} process.exit(130); });
  const at = { out: 0, err: 0 };
  const drain = () => {
    for (const [name, to] of [["out", process.stdout], ["err", process.stderr]]) {
      const log = join(dir, `${name}.log`);
      if (!existsSync(log)) continue;
      const fd = openSync(log, "r");
      const buf = Buffer.alloc(1 << 16);
      for (let n; (n = readSync(fd, buf, 0, buf.length, at[name])) > 0; at[name] += n) to.write(buf.subarray(0, n));
      closeSync(fd);
    }
  };
  for (;;) {
    await new Promise((r) => setTimeout(r, 500));
    drain();
    if (existsSync(join(dir, "exit.json"))) {
      drain();
      const exit = JSON.parse(readFileSync(join(dir, "exit.json"), "utf8"));
      if (exit.why) console.error(`run_unity: the runner: ${exit.why}`);
      // out of the runner's sight first (it passes over *.tmp), so it can't take the folder for a new run while it goes
      const gone = join(JOBS, `${id}.done.tmp`);
      renameSync(dir, gone);
      rmSync(gone, { recursive: true, force: true });
      return exit.code ?? 1;
    }
    // lost when the runner is gone or stalled for minutes (counted from the Mac's last wake: runnerState), or the run's
    // folder went (a runner clearing finished runs older than a day, the Mac asleep that long)
    const s = runnerState();
    if (!s || !alive(s.pid) || s.age > GONE_MS || !existsSync(dir)) {
      console.error(`run_unity: the Unity runner stopped before the run ended (${dir})`);
      return 1;
    }
  }
}

function serve() {
  if (sandboxed() && !process.argv.includes("--allow-sandbox")) {
    console.error("unity_runner: run this from Terminal.app: inside a Claude session its Unity runs would be sandboxed as theirs are");
    process.exit(2);
  }
  // one at a time, whatever its version or heartbeat: two would take the same runs
  const other = runnerState();
  if (other && other.pid !== process.pid && alive(other.pid)) {
    console.error(`unity_runner: one is up already (pid ${other.pid}, since ${other.since}; --uninstall, or stop it)`);
    process.exit(1);
  }
  mkdirSync(JOBS, { recursive: true, mode: 0o700 });
  const state = { pid: process.pid, since: new Date().toISOString(), protocol: PROTOCOL, sandboxed: sandboxed(), checkout: here };
  writeFileSync(STATE, JSON.stringify(state, null, 2));
  const running = new Map(); // job id -> { child, client, stopping }
  const say = (id, msg) => console.log(`${new Date().toISOString()} ${id}: ${msg}`);
  const killGroup = (pid, sig) => { try { process.kill(-pid, sig); } catch {} };

  const finish = (id, code, signal, why) => {
    running.delete(id);
    const dir = join(JOBS, id);
    try {
      writeFileSync(join(dir, "exit.json.tmp"), JSON.stringify({ code, signal, why, at: new Date().toISOString() }));
      renameSync(join(dir, "exit.json.tmp"), join(dir, "exit.json"));
    } catch (e) {
      console.error(`unity_runner: ${id}: couldn't write its exit: ${e.message}`);
    }
    say(id, why ?? `exit ${code ?? signal}`);
  };

  const start = (id) => {
    const dir = join(JOBS, id);
    let job;
    try {
      job = JSON.parse(readFileSync(join(dir, "job.json"), "utf8"));
    } catch {
      return; // not a job (run_unity.mjs renames a job's folder in whole)
    }
    // claimed once ("started": the runner's pid), so never run twice
    try {
      const fd = openSync(join(dir, "started"), "wx");
      writeSync(fd, String(process.pid));
      closeSync(fd);
    } catch {
      const owner = Number(readFileSync(join(dir, "started"), "utf8")) || 0;
      if (owner && owner !== process.pid && alive(owner)) return; // another runner's (a moment, before one gives way)
      // a runner before this one stopped during it: its run (its own process group) is stopped too
      const child = Number(existsSync(join(dir, "child")) ? readFileSync(join(dir, "child"), "utf8") : 0);
      if (child && alive(child)) killGroup(child, "SIGKILL");
      return finish(id, 1, null, "the runner stopped during it");
    }
    const at = job.args.indexOf("-projectPath");
    if (!allowed(job.project) || (at >= 0 && !inside(job.args[at + 1], job.project)))
      return finish(id, 2, null, `refused: ${job.project} isn't a hasu-campus checkout`);
    if (!cwdAllowed(job.cwd)) return finish(id, 2, null, `refused: start it from a hasu-campus checkout, not ${job.cwd}`);
    if (!alive(job.client)) return finish(id, 1, null, "its run_unity.mjs was gone before it started");
    // the session's variables, none of this process's own (from the shell that started it)
    const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => !PASSED_ON.test(k)));
    for (const [k, v] of Object.entries(job.env ?? {})) if (PASSED_ON.test(k) && typeof v === "string") env[k] = v;
    env.HASU_UNITY_RUNNER_JOB = id;
    const out = openSync(join(dir, "out.log"), "a"), err = openSync(join(dir, "err.log"), "a");
    // its own process group, so stopping it stops the Unity its run_unity.mjs started too
    const child = spawn(process.execPath, [join(job.project, "tools", "run_unity.mjs"), ...job.args],
      { cwd: job.cwd, env, stdio: ["ignore", out, err], detached: true });
    closeSync(out);
    closeSync(err);
    const r = { child, client: job.client, stopping: false };
    running.set(id, r);
    let done = false;
    const end = (code, signal, why) => { if (!done) { done = true; finish(id, code, signal, why); } };
    child.on("error", (e) => end(1, null, `couldn't start: ${e.message}`));
    child.on("exit", (code, signal) => end(code, signal, r.stopping ? "stopped: its run_unity.mjs was gone or asked" : undefined));
    if (child.pid) writeFileSync(join(dir, "child"), String(child.pid));
    say(id, `${job.project}: ${job.args.join(" ").slice(0, 160)}`);
  };

  const tick = () => {
    const now = new Date();
    utimesSync(STATE, now, now); // the heartbeat
    for (const id of readdirSync(JOBS)) {
      const dir = join(JOBS, id);
      const old = () => now - statSync(dir).mtimeMs > KEEP_MS;
      const r = running.get(id);
      if (id.endsWith(".tmp")) {
        if (old()) rmSync(dir, { recursive: true, force: true }); // a run_unity.mjs killed while writing or removing it
      } else if (r) {
        // stopped when its run_unity.mjs asks or is gone
        if (!r.stopping && (existsSync(join(dir, "cancel")) || !alive(r.client))) {
          r.stopping = true;
          say(id, "stopping: its run_unity.mjs is gone or asked");
          killGroup(r.child.pid, "SIGTERM");
          setTimeout(() => killGroup(r.child.pid, "SIGKILL"), 10000);
        }
      } else if (existsSync(join(dir, "exit.json"))) {
        if (now - statSync(join(dir, "exit.json")).mtimeMs > KEEP_MS) rmSync(dir, { recursive: true, force: true });
      } else if (existsSync(join(dir, "job.json"))) start(id);
      else if (old()) rmSync(dir, { recursive: true, force: true });
    }
  };
  const timer = setInterval(() => {
    try { tick(); } catch (e) { console.error(`unity_runner: ${e.stack ?? e}`); }
  }, 1000);
  tick();
  console.log(`unity_runner: up (pid ${process.pid}${state.sandboxed ? ", sandboxed: Metal won't compile here either" : ""}), taking runs from ${JOBS}`);
  const stop = () => {
    clearInterval(timer);
    for (const { child } of running.values()) killGroup(child.pid, "SIGTERM");
    try {
      if (JSON.parse(readFileSync(STATE, "utf8")).pid === process.pid) rmSync(STATE);
    } catch {}
    process.exit(0);
  };
  process.on("SIGINT", stop);
  process.on("SIGTERM", stop);
}

function install() {
  if (sandboxed()) {
    console.error("unity_runner: install it from Terminal.app: a launchd agent installed from a Claude session would be sandboxed");
    process.exit(2);
  }
  // the agent serves the usual folder (it gets only PATH and HOME)
  if (process.env.HASU_UNITY_RUNNER_DIR) {
    console.error("unity_runner: unset HASU_UNITY_RUNNER_DIR to install: the agent serves ~/.cache/hasu-campus/unity-runner");
    process.exit(2);
  }
  // the agent runs this file: a worktree's copy would go when the worktree does
  if (realpathSync(here) !== mainCheckout()) {
    console.error(`unity_runner: install it from the main checkout (node ${join(mainCheckout(), "tools", "unity_runner.mjs")} --install)`);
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
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>StandardOutPath</key><string>${x(join(DIR, "runner.log"))}</string>
  <key>StandardErrorPath</key><string>${x(join(DIR, "runner.log"))}</string>
</dict></plist>
`);
  const domain = `gui/${process.getuid()}`;
  spawnSync("launchctl", ["bootout", `${domain}/${LABEL}`]);
  const r = spawnSync("launchctl", ["bootstrap", domain, plist], { stdio: "inherit" });
  if (r.status !== 0) process.exit(r.status ?? 1);
  console.log(`unity_runner: installed (${plist}); its log is ${join(DIR, "runner.log")}`);
}

function uninstall() {
  spawnSync("launchctl", ["bootout", `gui/${process.getuid()}/${LABEL}`], { stdio: "inherit" });
  rmSync(plist, { force: true });
  console.log("unity_runner: uninstalled");
}

function status() {
  const s = runnerState(), up = runnerUp();
  console.log(up ? `up: pid ${up.pid}, since ${up.since}, from ${up.checkout}${up.sandboxed ? " (sandboxed)" : ""}`
    : s && alive(s.pid) ? `not taking runs: pid ${s.pid}'s heartbeat is ${Math.round(s.age / 1000)} s old, protocol ${s.protocol} (this is ${PROTOCOL})`
    : "not up");
  for (const id of existsSync(JOBS) ? readdirSync(JOBS) : []) {
    try {
      const job = JSON.parse(readFileSync(join(JOBS, id, "job.json"), "utf8"));
      const exit = existsSync(join(JOBS, id, "exit.json")) ? JSON.parse(readFileSync(join(JOBS, id, "exit.json"), "utf8")) : null;
      console.log(`${id} ${exit ? `exit ${exit.code ?? exit.signal}` : "running"} ${job.project}: ${job.args.join(" ").slice(0, 100)}`);
    } catch {}
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const flag = process.argv.slice(2).find((a) => a !== "--allow-sandbox");
  if (!flag) serve();
  else if (flag === "--install") install();
  else if (flag === "--uninstall") uninstall();
  else if (flag === "--status") status();
  else {
    console.error("usage: node tools/unity_runner.mjs [--install | --uninstall | --status]");
    process.exit(2);
  }
}
