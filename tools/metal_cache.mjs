#!/usr/bin/env node
// Counts the shader compiles a Unity run lost because Metal's cache was cold for it (#90): each is a log line
// "unable to open output file '…/com.apple.metalfe/…/monolithic_metal.pcm': 'Operation not permitted'", the rule
// CampusWalkTest's MetalCacheUnwritable reads too. A Claude session runs inside the Meta launcher's Seatbelt sandbox
// (META_3PAI_SANDBOX_RUNTIME=seatbelt; the Bash tool's sandbox switch doesn't lift it), every Unity it starts inherits
// it, and a sandboxed process can't issue the sandbox extension Metal's compiler service needs for Unity's cache folder
// ("sandbox_extension_issue_file failed … Operation not permitted" just before). So a session can only draw shaders
// Metal has already compiled: the user warms them with tools/warm_metal.mjs from Terminal.app.
//   node tools/metal_cache.mjs out/unity.log   (prints the count; exits 1 when it isn't 0)
import { closeSync, existsSync, openSync, readSync } from "node:fs";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

/**
 * One pass over a Unity log: `metal`, the shader compiles Metal's cold cache lost; `staleCompile`, whether its last
 * compile failed in another Unity's compiler server (CS2012 after the last "Tundra build success"), so the run went on
 * with the old assemblies.
 */
export function scanLog(log) {
  if (!existsSync(log)) return { metal: 0, staleCompile: false };
  // read in pieces: a run whose shaders fell back logged a stack trace a frame, 10 GB (2026-12-27), past what one string holds
  const fd = openSync(log, "r"), buf = Buffer.alloc(16 << 20);
  let metal = 0, staleCompile = false, rest = "";
  const line = (l) => {
    if (l.includes("monolithic_metal.pcm") && l.includes("Operation not permitted")) metal++;
    else if (l.includes("error CS2012")) staleCompile = true;
    else if (l.includes("*** Tundra build success")) staleCompile = false;
  };
  try {
    for (let got; (got = readSync(fd, buf, 0, buf.length, null)) > 0;) {
      const lines = (rest + buf.toString("utf8", 0, got)).split("\n");
      rest = lines.pop();
      lines.forEach(line);
    }
  } finally { closeSync(fd); }
  line(rest);
  return { metal, staleCompile };
}

export const metalErrors = (log) => scanLog(log).metal;

export const advice = (n, worktree) =>
  `${n} shader compile${n === 1 ? "" : "s"} failed: Metal's cache is cold for this run (a Claude session's sandbox ` +
  `can't write it). Stop and ask the user to start the Unity runner from Terminal.app ("node tools/unity_runner.mjs ` +
  `--install", once), then run it again; or to run "node tools/warm_metal.mjs ${worktree}" there. Magenta, black or ` +
  `failing pictures from this run aren't the change's.`;

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const log = process.argv[2];
  if (!log) {
    console.error("usage: node tools/metal_cache.mjs <unity.log>");
    process.exit(2);
  }
  if (!existsSync(log)) {
    console.error(`metal_cache: no ${log}`);
    process.exit(2);
  }
  const n = metalErrors(log);
  console.log(n);
  // the worktree the log is in (its out/), else this checkout
  const wt = [resolve(log, "../.."), resolve(fileURLToPath(import.meta.url), "../..")].find((p) => existsSync(resolve(p, "Assets/Campus")));
  if (n) console.error(`metal_cache: ${advice(n, wt)}`);
  process.exit(n ? 1 : 0);
}
