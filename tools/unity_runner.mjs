#!/usr/bin/env node
// Runs the Claude sessions' Unity runs outside their sandbox, so Metal can compile the shaders they draw (#90; README,
// "The Unity runner"). A session's Unity inherits the Meta launcher's Seatbelt, where Metal can't write its cache, and it
// only drew shaders tools/warm_metal.mjs had compiled from Terminal.app: 40 times in Dec 23-28 a session stopped to ask
// for that. Started once from Terminal.app, this takes the runs tools/run_unity.mjs hands it from inside a sandbox and
// runs each through that worktree's own run_unity.mjs (the Mac's heavy lock and all), as if from Terminal.app.
//   node tools/unity_runner.mjs              run here until Ctrl-C
//   node tools/unity_runner.mjs --install    run as a launchd agent of this user: at login, restarted if it stops
//   node tools/unity_runner.mjs --uninstall  stop the agent and remove it
//   node tools/unity_runner.mjs --status     whether one is up, and the runs it has
// A run is a folder in ~/.cache/hasu-campus/unity-runner/jobs/: run_unity.mjs writes job.json (the Unity arguments, the
// worktree, the variables below), this writes out.log (the run's output) and exit.json, and run_unity.mjs prints the one
// and exits with the other. A run whose run_unity.mjs is gone (killed, or it wrote cancel) is stopped.
// It takes only hasu-campus checkouts (this one, its .claude/worktrees/ and the .worktrees/ beside it) and passes on only
// the variables Unity runs read (CAMPUS_, HASU_, WEBGL_, HANASAKEBA_, HIKARI_, UNITY_, HEAVY_): a new one needs a prefix.
import { spawn, spawnSync } from "node:child_process";
import { closeSync, existsSync, mkdirSync, openSync, readdirSync, readFileSync, readSync, realpathSync, renameSync, rmSync, statSync, utimesSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

export const DIR = join(homedir(), ".cache", "hasu-campus", "unity-runner");
export const JOBS = join(DIR, "jobs");
export const STATE = join(DIR, "runner.json");
export const PROTOCOL = 1;
export const PASSED_ON = /^(CAMPUS|HASU|WEBGL|HANASAKEBA|HIKARI|UNITY|HEAVY)_/;
const STALE_MS = 20000, KEEP_MS = 24 * 3600 * 1000;
const LABEL = "com.hasu-campus.unity-runner";
const plist = join(homedir(), "Library", "LaunchAgents", `${LABEL}.plist`);

/** Whether this process is inside a sandbox (a Claude session's): applying another one then fails. */
export const sandboxed = () => spawnSync("/usr/bin/sandbox-exec", ["-p", "(version 1)(allow default)", "/usr/bin/true"]).status !== 0;

/** The runner that's up (runner.json, its heartbeat fresh, the same protocol), else null. */
export function runnerUp() {
  try {
    if (Date.now() - statSync(STATE).mtimeMs > STALE_MS) return null;
    const s = JSON.parse(readFileSync(STATE, "utf8"));
    return s.protocol === PROTOCOL ? s : null;
  } catch {
    return null;
  }
}

const alive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === "EPERM"; // there, another sandbox's
  }
};

// the checkouts it takes: the main one (git's common dir's parent), its .claude/worktrees/ and <main>.worktrees/
const here = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const commonDir = () => {
  const r = spawnSync("git", ["-C", here, "rev-parse", "--path-format=absolute", "--git-common-dir"], { encoding: "utf8" });
  return r.status === 0 ? r.stdout.trim() : join(here, ".git");
};
export function allowed(project) {
  let real;
  try {
    real = realpathSync(project);
  } catch {
    return false;
  }
  const main = realpathSync(dirname(commonDir()));
  const under = (root) => real.startsWith(root + sep) && !real.slice(root.length + 1).includes(sep);
  return (real === main || under(join(main, ".claude", "worktrees")) || under(`${main}.worktrees`))
    && existsSync(join(real, "Assets", "Campus")) && existsSync(join(real, "tools", "run_unity.mjs"));
}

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
  const where = runnerUp()?.sandboxed ? "sandboxed too (--allow-sandbox)" : "outside the sandbox";
  console.error(`run_unity: handed to the Unity runner, ${where} (${dir})`);
  for (const sig of ["SIGINT", "SIGTERM", "SIGHUP"])
    process.on(sig, () => { try { writeFileSync(join(dir, "cancel"), sig); } catch {} process.exit(130); });
  let at = 0;
  const drain = () => {
    const log = join(dir, "out.log");
    if (!existsSync(log)) return;
    const fd = openSync(log, "r");
    const buf = Buffer.alloc(1 << 16);
    for (let n; (n = readSync(fd, buf, 0, buf.length, at)) > 0; at += n) process.stdout.write(buf.subarray(0, n));
    closeSync(fd);
  };
  for (;;) {
    await new Promise((r) => setTimeout(r, 500));
    drain();
    if (existsSync(join(dir, "exit.json"))) {
      drain();
      const exit = JSON.parse(readFileSync(join(dir, "exit.json"), "utf8"));
      if (exit.why) console.error(`run_unity: the runner: ${exit.why}`);
      rmSync(dir, { recursive: true, force: true });
      return exit.code ?? 1;
    }
    if (!runnerUp()) {
      console.error(`run_unity: the Unity runner stopped before the run ended (${dir})`);
      return 1;
    }
  }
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

function serve() {
  if (sandboxed() && !process.argv.includes("--allow-sandbox")) {
    console.error("unity_runner: run this from Terminal.app: inside a Claude session its Unity runs would be sandboxed as theirs are");
    process.exit(2);
  }
  const up = runnerUp();
  if (up && up.pid !== process.pid && alive(up.pid)) {
    console.error(`unity_runner: one is up already (pid ${up.pid}, since ${up.since})`);
    process.exit(1);
  }
  mkdirSync(JOBS, { recursive: true, mode: 0o700 });
  const state = { pid: process.pid, since: new Date().toISOString(), protocol: PROTOCOL, sandboxed: sandboxed(), checkout: here };
  writeFileSync(STATE, JSON.stringify(state, null, 2));
  const running = new Map(); // job id -> { child, client }
  const say = (id, msg) => console.log(`${new Date().toISOString()} ${id}: ${msg}`);

  const finish = (id, code, signal, why) => {
    const dir = join(JOBS, id);
    writeFileSync(join(dir, "exit.json.tmp"), JSON.stringify({ code, signal, why, at: new Date().toISOString() }));
    renameSync(join(dir, "exit.json.tmp"), join(dir, "exit.json"));
    running.delete(id);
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
    // started by a runner before this one, which stopped during it: not run twice
    if (existsSync(join(dir, "started"))) return finish(id, 1, null, "the runner stopped during it");
    writeFileSync(join(dir, "started"), String(process.pid));
    const at = job.args.indexOf("-projectPath");
    if (!allowed(job.project) || (at >= 0 && !inside(job.args[at + 1], job.project)))
      return finish(id, 2, null, `refused: ${job.project} isn't a hasu-campus checkout`);
    const env = { ...process.env, HASU_UNITY_RUNNER_JOB: id };
    for (const [k, v] of Object.entries(job.env ?? {})) if (PASSED_ON.test(k) && typeof v === "string") env[k] = v;
    const out = openSync(join(dir, "out.log"), "a");
    // its own process group, so stopping it stops the Unity its run_unity.mjs started too
    const child = spawn(process.execPath, [join(job.project, "tools", "run_unity.mjs"), ...job.args],
      { cwd: inside(job.cwd, job.project) ? job.cwd : job.project, env, stdio: ["ignore", out, out], detached: true });
    closeSync(out);
    const r = { child, client: job.client, stopping: false };
    running.set(id, r);
    say(id, `${job.project}: ${job.args.join(" ").slice(0, 160)}`);
    let done = false;
    const end = (code, signal, why) => { if (!done) { done = true; finish(id, code, signal, why); } };
    child.on("error", (e) => end(1, null, `couldn't start: ${e.message}`));
    child.on("exit", (code, signal) => end(code, signal, r.stopping ? "stopped: its run_unity.mjs was gone or asked" : undefined));
  };

  const tick = () => {
    const now = new Date();
    utimesSync(STATE, now, now); // the heartbeat
    for (const id of readdirSync(JOBS)) {
      if (id.endsWith(".tmp")) continue;
      const dir = join(JOBS, id);
      const r = running.get(id);
      if (r) {
        // stopped when its run_unity.mjs asks or is gone
        if (!r.stopping && (existsSync(join(dir, "cancel")) || !alive(r.client))) {
          r.stopping = true;
          say(id, "stopping: its run_unity.mjs is gone or asked");
          try { process.kill(-r.child.pid, "SIGTERM"); } catch {}
          setTimeout(() => { try { process.kill(-r.child.pid, "SIGKILL"); } catch {} }, 10000);
        }
      } else if (!existsSync(join(dir, "exit.json"))) start(id);
      else if (now - statSync(join(dir, "exit.json")).mtimeMs > KEEP_MS) rmSync(dir, { recursive: true, force: true });
    }
  };
  const timer = setInterval(() => {
    try { tick(); } catch (e) { console.error(`unity_runner: ${e.stack ?? e}`); }
  }, 1000);
  tick();
  console.log(`unity_runner: up (pid ${process.pid}${state.sandboxed ? ", sandboxed: Metal won't compile here either" : ""}), taking runs from ${JOBS}`);
  const stop = () => {
    clearInterval(timer);
    for (const { child } of running.values()) try { process.kill(-child.pid, "SIGTERM"); } catch {}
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
  mkdirSync(DIR, { recursive: true, mode: 0o700 });
  mkdirSync(dirname(plist), { recursive: true });
  const x = (s) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
  const vars = Object.entries(process.env).filter(([k]) => k === "PATH" || k === "HOME" || PASSED_ON.test(k));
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
  const up = runnerUp();
  console.log(up ? `up: pid ${up.pid}, since ${up.since}, from ${up.checkout}${up.sandboxed ? " (sandboxed)" : ""}` : "not up");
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
