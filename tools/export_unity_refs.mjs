#!/usr/bin/env node
// Exports Unity 2022.3.62f2's managed reference DLLs (engine modules, Unity package assemblies from
// Library/ScriptAssemblies, and precompiled package DLLs like Newtonsoft.Json and nunit.framework) into
// Local/unity-refs/ (git-ignored) so tools/check_csharp.mjs can compile and type-check this project offline
// on a Linux VM without Unity installed.
//
// Usage (run once on the Mac where Unity 2022.3.62f2 has compiled this project):
//   node tools/export_unity_refs.mjs --pack
//
// Outputs:
//   Local/unity-refs/{engine,packages,precompiled,manifest.json}
//   out/unity-refs-2022.3.62f2.tar.gz  (when --pack is passed; never commit or publish)

import { spawnSync } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { basename, dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const project = resolve(here, "..");

const DEFAULT_SLIM_PACKAGES = new Set([
  "UnityEngine.UI",
  "Unity.TextMeshPro",
  "Unity.AI.Navigation",
  "Unity.RenderPipelines.Core.Runtime",
  "Unity.RenderPipelines.Universal.Runtime",
  "Unity.Timeline",
  "UnityEngine.TestRunner",
  "UnityEditor.TestRunner",
]);

function parseArgs(argv) {
  const opts = {
    outDir: resolve(project, "Local/unity-refs"),
    libraryDir: resolve(project, "Library"),
    pack: false,
    packPath: null,
    full: false,
  };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--out" && argv[i + 1]) opts.outDir = resolve(argv[++i]);
    else if (a === "--library" && argv[i + 1]) opts.libraryDir = resolve(argv[++i]);
    else if (a === "--full") opts.full = true;
    else if (a === "--pack") {
      opts.pack = true;
      if (argv[i + 1] && !argv[i + 1].startsWith("-")) opts.packPath = resolve(argv[++i]);
    } else if (a === "-h" || a === "--help") {
      console.log(
        "Usage: node tools/export_unity_refs.mjs [--library Library] [--out Local/unity-refs] [--full] [--pack [out/unity-refs-<ver>.tar.gz]]"
      );
      process.exit(0);
    } else {
      console.error(`export_unity_refs: unknown argument: ${a}`);
      process.exit(2);
    }
  }
  return opts;
}

function readProjectVersion() {
  const p = resolve(project, "ProjectSettings/ProjectVersion.txt");
  if (!existsSync(p)) return "2022.3.62f2";
  const m = readFileSync(p, "utf8").match(/^m_EditorVersion:\s*(\S+)/m);
  return m ? m[1] : "2022.3.62f2";
}

function findUnityManagedEngineDir() {
  const editors = [
    process.env.UNITY_EDITOR,
    resolve(homedir(), "github/hasu-web-reader/.inspect-tmp/unity-2022.3.62f2/2022.3.62f2/Unity.app/Contents/MacOS/Unity"),
    "/Applications/Unity/Unity.app/Contents/MacOS/Unity",
    "/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity",
  ].filter(Boolean);

  const unity = editors.find((p) => existsSync(p));
  if (!unity) {
    console.error("export_unity_refs: no Unity 2022.3.62f2 found (set UNITY_EDITOR)");
    process.exit(2);
  }

  // macOS: Unity.app/Contents/MacOS/Unity -> Contents/Managed/UnityEngine
  // Linux: Editor/Unity -> Editor/Data/Managed/UnityEngine
  const candidates = [
    resolve(dirname(unity), "../Managed/UnityEngine"),
    resolve(dirname(unity), "Data/Managed/UnityEngine"),
  ];
  const engineDir = candidates.find((d) => existsSync(d));
  if (!engineDir) {
    console.error(`export_unity_refs: found Unity at ${unity}, but Managed/UnityEngine not found`);
    process.exit(2);
  }
  return { unity, engineDir };
}

function collectAsmdefMetadata() {
  const names = new Set();
  const refs = new Set();
  const precompiled = new Set(["Newtonsoft.Json.dll", "nunit.framework.dll"]);
  const walk = (dir) => {
    for (const ent of readdirSync(dir, { withFileTypes: true })) {
      if (ent.name === "MagicaCloth2") continue;
      const full = join(dir, ent.name);
      if (ent.isDirectory()) walk(full);
      else if (ent.name.endsWith(".asmdef")) {
        try {
          const j = JSON.parse(readFileSync(full, "utf8"));
          if (j.name) names.add(j.name);
          for (const r of j.references ?? []) if (!r.startsWith("GUID:")) refs.add(r);
          for (const p of j.precompiledReferences ?? []) precompiled.add(p);
        } catch {
          // ignore malformed
        }
      }
    }
  };
  walk(resolve(project, "Assets"));
  return { names, refs, precompiled };
}

function isForbidden(name) {
  return /magica/i.test(name);
}

function findFileRecursive(root, targetFileName, preferSubstrings = []) {
  const matches = [];
  const walk = (dir) => {
    for (const ent of readdirSync(dir, { withFileTypes: true })) {
      const full = join(dir, ent.name);
      if (ent.isDirectory()) walk(full);
      else if (ent.name === targetFileName) matches.push(full);
    }
  };
  if (existsSync(root)) walk(root);
  if (matches.length === 0) return null;
  for (const sub of preferSubstrings) {
    const hit = matches.find((m) => m.includes(sub));
    if (hit) return hit;
  }
  return matches[0];
}

const opts = parseArgs(process.argv.slice(2));
const version = readProjectVersion();
const { unity, engineDir } = findUnityManagedEngineDir();
const scriptAssembliesDir = resolve(opts.libraryDir, "ScriptAssemblies");
const packageCacheDir = resolve(opts.libraryDir, "PackageCache");

const hasScriptDlls =
  existsSync(scriptAssembliesDir) && readdirSync(scriptAssembliesDir).some((f) => f.endsWith(".dll"));
if (!hasScriptDlls) {
  console.error(
    [
      `export_unity_refs: no compiled DLLs in ${scriptAssembliesDir}.`,
      "  Either pass --library <path/to/compiled/Library> from a checkout Unity has already opened,",
      "  or populate Library/ once with:",
      '    node tools/run_unity.mjs -quit -nographics -logFile "$PWD/out/compile.log"',
    ].join("\n")
  );
  process.exit(2);
}

const { names: projectAsmdefs, refs: asmdefRefs, precompiled: precompiledWanted } = collectAsmdefMetadata();
const slimPackages = new Set([...DEFAULT_SLIM_PACKAGES, ...asmdefRefs]);

rmSync(opts.outDir, { recursive: true, force: true });
const outEngine = join(opts.outDir, "engine");
const outPackages = join(opts.outDir, "packages");
const outPrecompiled = join(opts.outDir, "precompiled");
mkdirSync(outEngine, { recursive: true });
mkdirSync(outPackages, { recursive: true });
mkdirSync(outPrecompiled, { recursive: true });

// 1. UnityEngine*.dll and UnityEditor*.dll from Managed/UnityEngine/
// Slim mode (default, ~6.8 MB gzipped) drops unused UnityEditor.*Module.dll except CoreModule.
const engineFiles = [];
for (const name of readdirSync(engineDir).sort()) {
  if (!name.endsWith(".dll")) continue;
  if (!name.startsWith("UnityEngine") && !name.startsWith("UnityEditor")) continue;
  if (isForbidden(name)) continue;
  if (!opts.full && /^UnityEditor\..+Module\.dll$/.test(name) && name !== "UnityEditor.CoreModule.dll") continue;
  copyFileSync(join(engineDir, name), join(outEngine, name));
  engineFiles.push(name);
}

// 2. Compiled Unity package assemblies from Library/ScriptAssemblies/
const packageFiles = [];
for (const name of readdirSync(scriptAssembliesDir).sort()) {
  if (!name.endsWith(".dll")) continue;
  if (isForbidden(name)) continue;
  const stem = name.slice(0, -4);
  if (projectAsmdefs.has(stem) || stem.startsWith("Assembly-CSharp")) continue;
  if (!opts.full && !slimPackages.has(stem)) continue;
  copyFileSync(join(scriptAssembliesDir, name), join(outPackages, name));
  packageFiles.push(name);
}

// 3. Precompiled package DLLs (Newtonsoft.Json.dll, nunit.framework.dll, etc.)
const precompiledFiles = [];
const precompiledPrefs = {
  "Newtonsoft.Json.dll": ["/Runtime/Newtonsoft.Json.dll"],
  "nunit.framework.dll": ["/unity-custom/nunit.framework.dll", "/net40/", "/net35/"],
};
for (const dll of [...precompiledWanted].sort()) {
  if (isForbidden(dll)) continue;
  const found = findFileRecursive(packageCacheDir, dll, precompiledPrefs[dll] ?? []);
  if (!found) {
    console.warn(`export_unity_refs: warning: precompiled DLL not found in PackageCache: ${dll}`);
    continue;
  }
  copyFileSync(found, join(outPrecompiled, dll));
  precompiledFiles.push(dll);
}

const manifest = {
  editorVersion: version,
  mode: opts.full ? "full" : "slim",
  generatedAt: new Date().toISOString(),
  counts: {
    engine: engineFiles.length,
    packages: packageFiles.length,
    precompiled: precompiledFiles.length,
  },
  engine: engineFiles,
  packages: packageFiles,
  precompiled: precompiledFiles,
};
writeFileSync(join(opts.outDir, "manifest.json"), JSON.stringify(manifest, null, 2) + "\n");

console.log(
  `export_unity_refs: exported Unity ${version} (${manifest.mode}) refs from ${unity} -> ${opts.outDir}\n` +
    `  engine: ${engineFiles.length} DLLs, packages: ${packageFiles.length} DLLs, precompiled: ${precompiledFiles.length} DLLs`
);

if (opts.pack) {
  const tarPath = opts.packPath ?? resolve(project, `out/unity-refs-${version}.tar.gz`);
  mkdirSync(dirname(tarPath), { recursive: true });
  const r = spawnSync("tar", ["-czf", tarPath, "-C", opts.outDir, "."], {
    stdio: "inherit",
    env: { ...process.env, GZIP: "-9" },
  });
  if (r.status !== 0) process.exit(r.status ?? 1);
  const mb = (statSync(tarPath).size / (1024 * 1024)).toFixed(1);
  console.log(`export_unity_refs: packed ${tarPath} (${mb} MB)`);
}
