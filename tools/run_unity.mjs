#!/usr/bin/env node
// Runs Unity 2022.3.62f2 in batch mode on this project once the Mac's heavy lock gives it a place (hasu-web-reader's
// scripts/heavy_lock.mjs: heavy jobs across every session and agent, as many as the Mac has room for; up to 4 Unity, one
// per project). Arguments go to Unity as they are; -projectPath defaults to this project. Exits with Unity's code.
//   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusWalkTest \
//     -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
// A Unity project opens in one process at a time: an agent on its own worktree runs its own copy.
import { spawn, spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, linkSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { advice, scanLog } from "./metal_cache.mjs";
import { runnerUp, sandboxed, submit } from "./unity_runner.mjs";

// The Mac kept awake while this run waits its turn and runs (caffeinate -i, until this process exits; it works from a
// session's sandbox too). The Mac sleeps after a minute idle: Unity holds that off while it runs, but nothing did while
// runs only waited in line. On waking, each waiting run found the runner's heartbeat minutes old and gave up, and the
// runner then stopped every run, the running one too (2026-12-29: twice, four runs each). Its own process group, so a
// signal to this one's (Ctrl-C, the runner's stop) leaves it until this exits, after stopping Unity; not in the copy the
// runner starts, whose waiting client holds it already.
if (process.platform === "darwin" && !process.env.HASU_UNITY_RUNNER_JOB) {
  const awake = spawn("/usr/bin/caffeinate", ["-i", "-w", String(process.pid)], { stdio: "ignore", detached: true });
  const warn = (why) => console.error(`run_unity: caffeinate ${why}: the Mac may sleep while this run waits, and a run waiting then is lost`);
  awake.on("error", (e) => warn(`didn't start (${e.message})`));
  awake.on("exit", (code, signal) => { if (code !== 0 || signal) warn(`ended early (${signal ?? `exit ${code}`})`); });
  awake.unref();
}

// From inside a Claude session's sandbox the run goes to the Unity runner when one is up (tools/unity_runner.mjs, started
// from Terminal.app), where Metal can compile the shaders it draws; it comes back here through this same script, with
// HASU_UNITY_RUNNER_JOB set. HASU_UNITY_RUNNER=0 keeps it here.
const inSandbox = sandboxed();
if (!process.env.HASU_UNITY_RUNNER_JOB && process.env.HASU_UNITY_RUNNER !== "0" && inSandbox) {
  if (runnerUp()) {
    const a = process.argv.slice(2), i = a.indexOf("-projectPath");
    if (i >= 0 && !a[i + 1]) {
      console.error("run_unity: -projectPath needs a folder");
      process.exit(2);
    }
    const project = resolve(i >= 0 ? a[i + 1] : resolve(dirname(fileURLToPath(import.meta.url)), ".."));
    if (i >= 0) a[i + 1] = project;
    else a.unshift("-projectPath", project);
    process.exit(await submit(project, a));
  }
  console.error("run_unity: no Unity runner is up, so this run stays in the session's sandbox, where Metal can't compile " +
    "shaders it hasn't compiled before (the user starts one from Terminal.app: node tools/unity_runner.mjs --install)");
}

// the Mac's heavy lock lives in the hasu-web-reader checkout (HASU_WEB_READER, else ~/github/hasu-web-reader)
const hasu = process.env.HASU_WEB_READER ?? resolve(homedir(), "github/hasu-web-reader");
const { holdHeavyLock } = await import(pathToFileURL(resolve(hasu, "scripts/heavy_lock.mjs")).href);

const here = dirname(fileURLToPath(import.meta.url));
const project = resolve(here, "..");
const editors = [
  process.env.UNITY_EDITOR,
  resolve(homedir(), "github/hasu-web-reader/.inspect-tmp/unity-2022.3.62f2/2022.3.62f2/Unity.app/Contents/MacOS/Unity"),
  "/Applications/Unity/Unity.app/Contents/MacOS/Unity",
].filter(Boolean);
const unity = editors.find((p) => existsSync(p));
if (!unity) {
  console.error("run_unity: no Unity 2022.3.62f2 found (set UNITY_EDITOR)");
  process.exit(2);
}
const args = process.argv.slice(2);
if (!args.includes("-projectPath")) args.unshift("-projectPath", project);
if (!args.includes("-batchmode")) args.unshift("-batchmode");
// Its own TMPDIR: Unity compiles with Roslyn's shared compiler server, whose socket is $TMPDIR/<pipe> and its name the
// same for every Unity from this install, so with the shared TMPDIR one session's compile went to a server another
// session's Unity had started, in that session's sandbox, and failed to write this worktree's Library ("Access to the
// path … is denied", 2026-12-22). Short, as a socket path can't pass 104 characters.
const projectPath = resolve(args[args.indexOf("-projectPath") + 1]);
const tmp = resolve(homedir(), ".cache/hasu-unity", createHash("sha1").update(projectPath).digest("hex").slice(0, 10));
mkdirSync(tmp, { recursive: true });
// Without -logFile, batch mode logs to ~/Library/Logs/Unity/Editor.log, which runs side by side would share: its own here
if (!args.includes("-logFile")) {
  args.push("-logFile", resolve(tmp, "unity.log"));
  console.error(`run_unity: its log is ${resolve(tmp, "unity.log")}`);
}
const waitMs = Number(process.env.HEAVY_LOCK_WAIT_MIN ?? 30) * 60000, deadline = Date.now() + waitMs;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const giveUp = (why) => {
  console.error(`run_unity: gave up after ${waitMs / 60000} min waiting for ${why} (HEAVY_LOCK_WAIT_MIN)`);
  process.exit(1);
};
const startOf = (pid) => spawnSync("ps", ["-o", "lstart=", "-p", String(pid)], { encoding: "utf8" }).stdout?.trim() ?? "";
const escape = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

// One run of a project at a time (Unity won't open it twice): a later one waits here, before the heavy lock's line. The
// lock (run.lock: the run's pid and start time, so a pid used again isn't taken for it) is linked in whole, and released
// at exit; one whose run is gone is cleared. A Unity still open on the project (its run killed) is waited for too.
const projectLock = resolve(tmp, "run.lock");
const mine = JSON.stringify({ pid: process.pid, start: startOf(process.pid) });
const unityOpen = () => spawnSync("pgrep", ["-f", `${escape(unity)} .*-projectPath ${escape(projectPath)}( |$)`]).status === 0;
const release = () => { try { if (readFileSync(projectLock, "utf8") === mine) rmSync(projectLock); } catch {} };
for (let said = ""; ;) {
  const part = `${projectLock}.${process.pid}`;
  writeFileSync(part, mine);
  let why;
  try {
    linkSync(part, projectLock);
    if (!unityOpen()) break;
    release();
    why = "the Unity still open on this project";
  } catch (e) {
    if (e.code !== "EEXIST") throw e;
    let text = "", rec = null;
    try { text = readFileSync(projectLock, "utf8"); rec = JSON.parse(text); } catch {}
    if (!rec || startOf(rec.pid) !== rec.start) {
      // its run is gone (and the lock is still that one)
      try { if (readFileSync(projectLock, "utf8") === text) rmSync(projectLock); } catch {}
      continue;
    }
    why = `this project's other run (pid ${rec.pid})`;
  } finally {
    rmSync(part, { force: true });
  }
  if (Date.now() > deadline) giveUp(why);
  if (said !== why) console.error(`run_unity: waiting for ${why} to end`);
  said = why;
  await sleep(5000);
}
process.on("exit", release);

// Up to 4 Unity at once (HEAVY_UNITY_MAX; the heavy lock still admits one only when the CPU, the GPU and memory have room).
// They share Roslyn's compiler server (its pipe's name is the same for every Unity from this install), which went wrong
// only when a server started inside one session's sandbox took another's compile (CS2012, 2026-12-23). So a run here,
// inside a sandbox (no runner up), runs alone; one outside (the Unity runner, Terminal.app) says so in its name, and runs
// beside others only while every Unity holding the lock says so too. One that doesn't (a run_unity.mjs from before this,
// maybe sandboxed) is run alone beside: the limit is 1 while it holds, and an admitted run waits for it to end.
const OUTSIDE = "Unity (outside the sandbox)";
// the heavy lock's holders (its heavy-slots/<pid>.json: { pid, what, kind, … }), read only
const slots = resolve(homedir(), ".cache", "hasu-web-reader", "heavy-slots");
const unmarked = () => {
  const found = [];
  for (const f of existsSync(slots) ? readdirSync(slots) : []) {
    try {
      const h = JSON.parse(readFileSync(resolve(slots, f), "utf8"));
      if (h.kind !== "unity" || h.pid === process.pid || String(h.what).startsWith(OUTSIDE)) continue;
      process.kill(h.pid, 0);
      found.push(h);
    } catch (e) {
      if (e.code === "EPERM") found.push({}); // there, in another sandbox
    }
  }
  return found;
};
if (inSandbox) await holdHeavyLock(`Unity ${args.join(" ").slice(0, 80)}`, { kind: "exclusive" });
else {
  const asked = process.env.HEAVY_UNITY_MAX ?? "4";
  const limit = () => { process.env.HEAVY_UNITY_MAX = unmarked().length ? "1" : asked; };
  limit();
  const timer = setInterval(limit, 500);
  await holdHeavyLock(`${OUTSIDE} ${args.join(" ").slice(0, 60)}`);
  clearInterval(timer);
  for (let said = false; unmarked().length; said = true) {
    if (Date.now() > deadline) giveUp("a Unity that may be sandboxed");
    if (!said) console.error(`run_unity: waiting for a Unity that may be inside a sandbox (pid ${unmarked()[0].pid ?? "?"}) to end: ` +
      "its compiler server mustn't take this run's compile");
    await sleep(5000);
  }
}
// Stop the compiler servers left idle, so this run's compile starts its own (and again when it's done): only when no other
// Unity of this install runs, as another's may be compiling (or an editor the user has open, which the lock doesn't cover).
const roslyn = resolve(dirname(unity), "../DotNetSdkRoslyn/VBCSCompiler.dll");
const stopServers = () => {
  if (spawnSync("pgrep", ["-f", unity]).status === 0) {
    console.error("run_unity: another Unity is running; leaving the compiler servers alone");
    return;
  }
  spawnSync("pkill", ["-f", roslyn]);
};
stopServers();
const child = spawn(unity, args, { stdio: "inherit", env: { ...process.env, TMPDIR: `${tmp}/` } });
// stopped (a timeout, Ctrl-C, the runner): Unity is stopped too, and the project's lock goes once it has
for (const sig of ["SIGINT", "SIGTERM", "SIGHUP"])
  process.on(sig, () => {
    child.kill("SIGTERM");
    setTimeout(() => { child.kill("SIGKILL"); process.exit(1); }, 15000).unref();
  });
child.on("exit", (code) => {
  stopServers();
  // Shaders Metal couldn't compile (a cold cache in a Claude session, tools/metal_cache.mjs): say so, Unity's code stays.
  // "-logFile -" (stdout) can't be checked.
  const log = args[args.indexOf("-logFile") + 1];
  if (log === "-") console.error("run_unity: the log went to stdout, so it can't be checked for a cold Metal cache");
  const { metal, staleCompile } = log !== "-" ? scanLog(resolve(log)) : {};
  if (metal) console.error(`run_unity: ${advice(metal, projectPath)}`);
  // The last compile failed in another Unity's compiler server (CS2012): the run went on with the old assemblies.
  if (staleCompile) console.error("run_unity: the compile failed in another Unity's compiler server (CS2012): this run tested " +
    "the old code; run it again (inside a sandbox, start the Unity runner: tools/unity_runner.mjs)");
  process.exit(staleCompile ? 1 : code ?? 1);
});
