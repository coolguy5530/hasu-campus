#!/usr/bin/env node
// Runs Unity 2022.3.62f2 in batch mode on this project once the Mac's heavy lock gives it a place (hasu-web-reader's
// scripts/heavy_lock.mjs: heavy jobs across every session and agent, as many as the Mac has room for; up to 4 Unity, one
// per project). Arguments go to Unity as they are; -projectPath defaults to this project. Exits with Unity's code.
//   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusWalkTest \
//     -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
// A Unity project opens in one process at a time: an agent on its own worktree runs its own copy.
import { spawn, spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { closeSync, existsSync, mkdirSync, openSync, readFileSync, rmSync, writeSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { advice, metalErrors } from "./metal_cache.mjs";
import { runnerUp, sandboxed, submit } from "./unity_runner.mjs";

// From inside a Claude session's sandbox the run goes to the Unity runner when one is up (tools/unity_runner.mjs, started
// from Terminal.app), where Metal can compile the shaders it draws; it comes back here through this same script, with
// HASU_UNITY_RUNNER_JOB set. HASU_UNITY_RUNNER=0 keeps it here.
if (!process.env.HASU_UNITY_RUNNER_JOB && process.env.HASU_UNITY_RUNNER !== "0" && sandboxed()) {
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
// One run of a project at a time (Unity won't open it twice): a later one waits here, before the heavy lock's line.
const projectLock = resolve(tmp, "run.lock");
for (let said = false; ;) {
  try {
    const fd = openSync(projectLock, "wx");
    writeSync(fd, String(process.pid));
    closeSync(fd);
    break;
  } catch {
    const pid = Number(existsSync(projectLock) ? readFileSync(projectLock, "utf8") : 0);
    let alive = false;
    try { process.kill(pid, 0); alive = pid > 0; } catch (e) { alive = e.code === "EPERM"; }
    if (!alive) { rmSync(projectLock, { force: true }); continue; } // its run is gone
    if (!said) console.error(`run_unity: waiting for this project's other run (pid ${pid}) to end`);
    said = true;
    await new Promise((r) => setTimeout(r, 5000));
  }
}
process.on("exit", () => { try { if (Number(readFileSync(projectLock, "utf8")) === process.pid) rmSync(projectLock); } catch {} });
// Up to 4 Unity at once (HEAVY_UNITY_MAX; the heavy lock still admits one only when the CPU, the GPU and memory have room).
// They share Roslyn's compiler server (its pipe's name is the same for every Unity from this install), which went wrong
// only when a server started inside one session's sandbox took another's compile (CS2012, 2026-12-23): outside a sandbox
// (the Unity runner, Terminal.app) they share it as it's meant to be. A run left inside a sandbox (no runner up) runs
// alone, so its server is never anyone else's.
const inSandbox = sandboxed();
if (!inSandbox) process.env.HEAVY_UNITY_MAX ??= "4";
await holdHeavyLock(`Unity ${args.join(" ").slice(0, 80)}`, inSandbox ? { kind: "exclusive" } : {});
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
child.on("exit", (code) => {
  stopServers();
  // Shaders Metal couldn't compile (a cold cache in a Claude session, tools/metal_cache.mjs): say so, Unity's code stays.
  // Without -logFile, batch mode logs to ~/Library/Logs/Unity/Editor.log; "-logFile -" (stdout) can't be checked.
  const i = args.indexOf("-logFile");
  const log = i < 0 ? resolve(homedir(), "Library/Logs/Unity/Editor.log") : args[i + 1];
  if (!log || log === "-") console.error("run_unity: the log went to stdout, so it can't be checked for a cold Metal cache");
  const n = log && log !== "-" ? metalErrors(resolve(log)) : 0;
  if (n) console.error(`run_unity: ${advice(n, projectPath)}`);
  // A compile another Unity's compiler server failed (CS2012): the run went on with the old assemblies, so it fails here.
  const collided = log && log !== "-" && existsSync(resolve(log)) && /error CS2012/.test(readFileSync(resolve(log), "utf8"));
  if (collided) console.error("run_unity: the compile failed in another Unity's compiler server (CS2012): this run tested the old " +
    "code; run it again (inside a sandbox, start the Unity runner: tools/unity_runner.mjs)");
  process.exit(collided ? 1 : code ?? 1);
});
