#!/usr/bin/env node
// Offline Unity 2022.3.62f2 C# compiler check, .meta/GUID hygiene check, and pure-C# NUnit runner.
// Runs on a Linux VM (or Mac) using only Node.js and the .NET SDK — zero NuGet / network calls.
//
// Prerequisites:
//   Unity 2022.3.62f2 managed reference DLLs exported once from the Mac:
//     node tools/export_unity_refs.mjs --pack
//   Place the unpacked directory at Local/unity-refs/ (or point UNITY_REFS_DIR / --refs at the
//   directory or unity-refs-*.tar.gz; tarballs in Local/, out/, or ~/upload/ auto-unpack).
//
// Usage:
//   node tools/check_csharp.mjs                       # .meta check + Editor/Tests & Player compile
//   node tools/check_csharp.mjs --meta-only           # .meta/GUID hygiene check only (no refs needed)
//   node tools/check_csharp.mjs --refs path/to/refs   # explicit refs dir or .tar.gz
//   node tools/check_csharp.mjs --test                # also run [Test] with [Category("Linux")]
//   node tools/check_csharp.mjs --test --test-filter Foo --category all
//   node tools/check_csharp.mjs --strict              # treat C# compiler warnings as errors

import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { basename, dirname, extname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const project = resolve(here, "..");
const assetsDir = resolve(project, "Assets");
const workRoot = resolve(project, "out/csharp-check");

const UNITY_2022_3_DEFINES = [
  "UNITY_2022_3_62",
  "UNITY_2022_3",
  "UNITY_2022_3_OR_NEWER",
  "UNITY_2022",
  "UNITY_2022_OR_NEWER",
  "UNITY_2021_3_OR_NEWER",
  "UNITY_2020_3_OR_NEWER",
  "UNITY_2019_4_OR_NEWER",
  "UNITY_5_3_OR_NEWER",
  "ENABLE_MONO",
  "NET_STANDARD_2_1",
  "NETSTANDARD2_1",
];

function parseArgs(argv) {
  const opts = {
    refs: null,
    metaOnly: false,
    skipMeta: false,
    skipPlayer: false,
    strict: false,
    runTests: false,
    testCategory: "Linux",
    testFilter: "",
    verbose: false,
  };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--refs" && argv[i + 1]) opts.refs = resolve(argv[++i]);
    else if (a === "--meta-only") opts.metaOnly = true;
    else if (a === "--skip-meta") opts.skipMeta = true;
    else if (a === "--skip-player") opts.skipPlayer = true;
    else if (a === "--strict") opts.strict = true;
    else if (a === "--test") opts.runTests = true;
    else if (a === "--category" && argv[i + 1]) opts.testCategory = argv[++i];
    else if (a === "--test-filter" && argv[i + 1]) opts.testFilter = argv[++i];
    else if (a === "-v" || a === "--verbose") opts.verbose = true;
    else if (a === "-h" || a === "--help") {
      console.log(
        [
          "Usage: node tools/check_csharp.mjs [options]",
          "  --refs <dir|tar.gz>   Unity 2022.3.62f2 reference DLL directory or tarball",
          "  --meta-only           Only run Assets/ .meta and GUID hygiene checks",
          "  --skip-meta           Skip .meta and GUID checks",
          "  --skip-player         Skip the non-UNITY_EDITOR Player compile pass",
          "  --strict              Treat C# compiler warnings as errors",
          "  --test                Run pure-C# NUnit [Test] methods on Linux",
          "  --category <name>     NUnit [Category] to run with --test (default: Linux; use 'all' for any)",
          "  --test-filter <sub >  Substring filter on FullName of test methods",
          "  -v, --verbose         Verbose dotnet build output",
        ].join("\n")
      );
      process.exit(0);
    } else {
      console.error(`check_csharp: unknown argument: ${a}`);
      process.exit(2);
    }
  }
  return opts;
}

// ---------------------------------------------------------------------------
// 1. Assets/ .meta and GUID hygiene check (no Unity refs needed)
// ---------------------------------------------------------------------------
function checkMeta() {
  const errors = [];
  const guids = new Map(); // guid -> relPath

  const shouldIgnoreName = (name) =>
    name.startsWith(".") || name.endsWith("~") || name === "MagicaCloth2" || name === "MagicaCloth2.meta";

  const walk = (dir) => {
    const entries = readdirSync(dir, { withFileTypes: true }).filter((e) => !shouldIgnoreName(e.name));
    const names = new Set(entries.map((e) => e.name));

    for (const ent of entries) {
      const full = join(dir, ent.name);
      const rel = relative(project, full);

      if (ent.name.endsWith(".meta")) {
        const target = ent.name.slice(0, -5);
        if (!names.has(target)) {
          errors.push(`orphan .meta (no matching asset): ${rel}`);
        }
        const text = readFileSync(full, "utf8");
        const m = text.match(/^guid:\s*([0-9a-f]{32})\s*$/m);
        if (!m) {
          errors.push(`invalid or missing 32-hex guid in ${rel}`);
        } else {
          const prev = guids.get(m[1]);
          if (prev) errors.push(`duplicate guid ${m[1]} in ${rel} and ${prev}`);
          else guids.set(m[1], rel);
        }
        continue;
      }

      if (!names.has(`${ent.name}.meta`)) {
        errors.push(`missing .meta file for: ${rel}`);
      }
      if (ent.isDirectory()) walk(full);
    }
  };

  walk(assetsDir);
  if (errors.length > 0) {
    console.error(`check_csharp: .meta hygiene failed (${errors.length} issue(s)):`);
    for (const e of errors) console.error(`  - ${e}`);
    return false;
  }
  console.log(`check_csharp: .meta hygiene OK (${guids.size} unique GUIDs under Assets/)`);
  return true;
}

// ---------------------------------------------------------------------------
// 2. Locate or unpack Unity 2022.3.62f2 reference assemblies
// ---------------------------------------------------------------------------
function unpackTarball(tarPath, destDir) {
  rmSync(destDir, { recursive: true, force: true });
  mkdirSync(destDir, { recursive: true });
  const isXz = tarPath.endsWith(".tar.xz") || tarPath.includes(".tar.xz.");
  const flag = isXz ? "-xJf" : "-xzf";
  let r;
  if (/\.tar\.(gz|xz)\.aa$/.test(tarPath)) {
    const prefix = tarPath.slice(0, -2);
    const dir = dirname(tarPath);
    const parts = readdirSync(dir)
      .filter((f) => join(dir, f).startsWith(prefix))
      .sort()
      .map((f) => join(dir, f));
    const tarFlag = isXz ? "-xJ" : "-xz";
    r = spawnSync("sh", ["-c", 'cat "$@" | tar ' + tarFlag + ' -C "$0"', destDir, ...parts], { stdio: "inherit" });
  } else {
    r = spawnSync("tar", [flag, tarPath, "-C", destDir], { stdio: "inherit" });
  }
  if (r.status !== 0) {
    console.error(`check_csharp: failed to unpack ${tarPath}`);
    process.exit(r.status ?? 1);
  }
  console.log(`check_csharp: unpacked ${tarPath} -> ${destDir}`);
}

function findTarballIn(dir, depth = 0) {
  if (!existsSync(dir)) return null;
  const entries = readdirSync(dir, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name));
  const files = entries.filter((e) => e.isFile()).map((e) => e.name);
  const single = files.filter((f) => /^unity-refs.*\.tar\.(gz|xz)$/.test(f)).pop();
  if (single) return join(dir, single);
  const splitFirst = files.filter((f) => /^unity-refs.*\.tar\.(gz|xz)\.aa$/.test(f)).pop();
  if (splitFirst) return join(dir, splitFirst);
  if (depth > 0) {
    for (const ent of entries) {
      if (ent.isDirectory()) {
        const nested = findTarballIn(join(dir, ent.name), depth - 1);
        if (nested) return nested;
      }
    }
  }
  return null;
}

function resolveRefsDir(explicitPath) {
  const defaultDir = resolve(project, "Local/unity-refs");
  const candidate = explicitPath ?? (process.env.UNITY_REFS_DIR ? resolve(process.env.UNITY_REFS_DIR) : null);

  if (candidate) {
    if (!existsSync(candidate)) {
      console.error(`check_csharp: refs path not found: ${candidate}`);
      process.exit(2);
    }
    if (statSync(candidate).isFile() && /\.tar\.(gz|xz)(\.aa)?$/.test(candidate)) {
      const dest = resolve(workRoot, "unpacked-refs");
      unpackTarball(candidate, dest);
      return dest;
    }
    return candidate;
  }

  if (existsSync(join(defaultDir, "engine"))) return defaultDir;

  // Auto-discover packed tarball (or split .aa/.ab parts) in Local/, out/, or Antigravity upload/<uuid>/
  const tarSearchDirs = [
    [resolve(project, "Local"), 0],
    [resolve(project, "out"), 0],
    [resolve(homedir(), "upload"), 1],
    [project, 0],
  ];
  for (const [d, depth] of tarSearchDirs) {
    const tar = findTarballIn(d, depth);
    if (tar) {
      unpackTarball(tar, defaultDir);
      if (existsSync(join(defaultDir, "engine"))) return defaultDir;
    }
  }

  console.error(
    [
      "check_csharp: Unity 2022.3.62f2 reference DLLs not found.",
      "  Export them once on the Mac (from this repo after Unity has compiled it):",
      "    node tools/export_unity_refs.mjs --pack",
      "  Then copy or upload out/unity-refs-2022.3.62f2.tar.gz to Local/ (or pass --refs / UNITY_REFS_DIR).",
    ].join("\n")
  );
  process.exit(2);
}

// ---------------------------------------------------------------------------
// 3. Parse Assets/**/*.asmdef and assign .cs files using Unity's nearest-asmdef rule
// ---------------------------------------------------------------------------
function discoverAssemblies() {
  const asmdefs = [];
  const csFiles = [];

  const walk = (dir) => {
    for (const ent of readdirSync(dir, { withFileTypes: true })) {
      if (ent.name.startsWith(".") || ent.name.endsWith("~") || ent.name === "MagicaCloth2") continue;
      const full = join(dir, ent.name);
      if (ent.isDirectory()) {
        walk(full);
      } else if (ent.name.endsWith(".asmdef")) {
        const json = JSON.parse(readFileSync(full, "utf8"));
        let guid = null;
        const metaPath = `${full}.meta`;
        if (existsSync(metaPath)) {
          const m = readFileSync(metaPath, "utf8").match(/^guid:\s*([0-9a-f]{32})\s*$/m);
          if (m) guid = m[1];
        }
        asmdefs.push({
          name: json.name,
          dir: dirname(full),
          path: full,
          guid,
          json,
          csFiles: [],
        });
      } else if (ent.name.endsWith(".cs")) {
        csFiles.push(full);
      }
    }
  };

  walk(assetsDir);

  // Sort longest dir first so nested asmdefs claim their own .cs files before parent asmdefs
  asmdefs.sort((a, b) => b.dir.length - a.dir.length);

  const orphans = [];
  for (const cs of csFiles.sort()) {
    const owner = asmdefs.find((a) => cs.startsWith(a.dir + "/") || dirname(cs) === a.dir);
    if (owner) owner.csFiles.push(cs);
    else orphans.push(relative(project, cs));
  }

  if (orphans.length > 0) {
    console.warn(`check_csharp: warning: ${orphans.length} .cs file(s) outside any .asmdef: ${orphans.join(", ")}`);
  }

  // Return sorted by name for deterministic output
  asmdefs.sort((a, b) => a.name.localeCompare(b.name));
  return asmdefs;
}

function xmlEscape(s) {
  return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}

function listDlls(dir) {
  if (!existsSync(dir)) return [];
  return readdirSync(dir)
    .filter((f) => f.endsWith(".dll"))
    .sort()
    .map((f) => join(dir, f));
}

function isEditorOnlyAsmdef(a) {
  const inc = a.json.includePlatforms ?? [];
  return inc.length > 0 && inc.every((p) => p === "Editor");
}

function isTestOnlyAsmdef(a) {
  const dc = a.json.defineConstraints ?? [];
  return dc.includes("UNITY_INCLUDE_TESTS") || dc.includes("UNITY_EDITOR");
}

function generatePassProjects(passName, asmdefs, refsDir, { isEditor, strict }) {
  const passDir = join(workRoot, passName);
  rmSync(passDir, { recursive: true, force: true });
  mkdirSync(passDir, { recursive: true });

  // Ensure dotnet restore never contacts the network
  writeFileSync(
    join(passDir, "NuGet.Config"),
    `<?xml version="1.0" encoding="utf-8"?>\n<configuration>\n  <packageSources>\n    <clear />\n  </packageSources>\n</configuration>\n`
  );

  const byName = new Map(asmdefs.map((a) => [a.name, a]));
  const byGuid = new Map(asmdefs.filter((a) => a.guid).map((a) => [a.guid, a.name]));

  const engineDlls = listDlls(join(refsDir, "engine")).filter((p) => {
    const f = basename(p);
    if (!isEditor && f.startsWith("UnityEditor")) return false;
    return true;
  });
  const packageDllMap = new Map(listDlls(join(refsDir, "packages")).map((p) => [basename(p, ".dll"), p]));
  const precompiledDllMap = new Map(listDlls(join(refsDir, "precompiled")).map((p) => [basename(p), p]));

  const active = asmdefs.filter((a) => {
    if (a.csFiles.length === 0) return false;
    if (!isEditor && (isEditorOnlyAsmdef(a) || isTestOnlyAsmdef(a))) return false;
    return true;
  });
  const activeNames = new Set(active.map((a) => a.name));

  const defines = [...UNITY_2022_3_DEFINES];
  if (isEditor) defines.push("UNITY_EDITOR", "UNITY_EDITOR_OSX", "UNITY_INCLUDE_TESTS");
  else defines.push("UNITY_STANDALONE", "UNITY_STANDALONE_OSX");

  const projectFiles = [];

  for (const a of active) {
    const projDir = join(passDir, a.name);
    mkdirSync(projDir, { recursive: true });
    const projPath = join(projDir, `${a.name}.csproj`);
    projectFiles.push(projPath);

    const projectRefs = [];
    const dllRefs = [];

    // 1. Engine modules (unless noEngineReferences)
    if (!a.json.noEngineReferences) {
      for (const dll of engineDlls) dllRefs.push(dll);
    }

    // 2. Explicit asmdef references (project-to-project or Unity package DLLs)
    for (const rawRef of a.json.references ?? []) {
      const refName = rawRef.startsWith("GUID:") ? byGuid.get(rawRef.slice(5)) ?? rawRef : rawRef;
      if (activeNames.has(refName)) {
        projectRefs.push(`../${refName}/${refName}.csproj`);
      } else if (packageDllMap.has(refName)) {
        dllRefs.push(packageDllMap.get(refName));
      } else {
        console.warn(`check_csharp: [${passName}] ${a.name} references '${rawRef}' which is not in project or refs/packages/`);
      }
    }

    // 3. Precompiled references (exact Unity overrideReferences semantics)
    if (a.json.overrideReferences) {
      for (const pre of a.json.precompiledReferences ?? []) {
        const hit = precompiledDllMap.get(pre);
        if (hit) dllRefs.push(hit);
        else console.warn(`check_csharp: [${passName}] ${a.name} precompiledReference '${pre}' not found in refs/precompiled/`);
      }
    } else {
      for (const [dllName, dllPath] of precompiledDllMap.entries()) {
        if (dllName === "nunit.framework.dll" && !isEditor) continue;
        dllRefs.push(dllPath);
      }
    }

    const dedupDllRefs = [...new Set(dllRefs)];
    const compileItems = a.csFiles
      .map((f) => `    <Compile Include="${xmlEscape(f)}" Link="${xmlEscape(relative(a.dir, f))}" />`)
      .join("\n");
    const projRefItems = projectRefs
      .map((p) => `    <ProjectReference Include="${xmlEscape(p)}" />`)
      .join("\n");
    const refItems = dedupDllRefs
      .map(
        (dll) =>
          `    <Reference Include="${xmlEscape(basename(dll, ".dll"))}">\n      <HintPath>${xmlEscape(dll)}</HintPath>\n      <Private>false</Private>\n    </Reference>`
      )
      .join("\n");

    const csproj = `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>9.0</LangVersion>
    <AssemblyName>${xmlEscape(a.name)}</AssemblyName>
    <AllowUnsafeBlocks>${a.json.allowUnsafeCode ? "true" : "false"}</AllowUnsafeBlocks>
    <DefineConstants>${xmlEscape(defines.join(";"))}</DefineConstants>
    <EnableDefaultItems>false</EnableDefaultItems>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
    <ProduceReferenceAssembly>false</ProduceReferenceAssembly>
    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>
    <RestoreSources></RestoreSources>
    <NoWarn>$(NoWarn);0649</NoWarn>
    <TreatWarningsAsErrors>${strict ? "true" : "false"}</TreatWarningsAsErrors>
    <OutputPath>${xmlEscape(join(passDir, "bin"))}/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup>
${compileItems}
  </ItemGroup>
  <ItemGroup>
${projRefItems}
  </ItemGroup>
  <ItemGroup>
${refItems}
  </ItemGroup>
</Project>
`;
    writeFileSync(projPath, csproj);
  }

  // Traversal project to build every assembly in dependency order in one dotnet build call
  const traversalPath = join(passDir, "All.proj");
  const traversal = `<Project DefaultTargets="Build">
  <ItemGroup>
${projectFiles.map((p) => `    <ProjectReference Include="${xmlEscape(p)}" />`).join("\n")}
  </ItemGroup>
  <Target Name="Restore">
    <MSBuild Projects="@(ProjectReference)" Targets="Restore" />
  </Target>
  <Target Name="Build">
    <MSBuild Projects="@(ProjectReference)" Targets="Build" BuildInParallel="false" />
  </Target>
</Project>
`;
  writeFileSync(traversalPath, traversal);
  return { passDir, traversalPath, active };
}

function runDotnetBuild(passName, traversalPath, verbose) {
  const args = [
    "build",
    traversalPath,
    "--nologo",
    "-v",
    verbose ? "normal" : "minimal",
    "-p:RestoreIgnoreFailedSources=true",
  ];
  const r = spawnSync("dotnet", args, {
    cwd: dirname(traversalPath),
    stdio: "inherit",
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", DOTNET_NOLOGO: "1" },
  });
  if (r.status !== 0) {
    console.error(`check_csharp: [${passName}] build FAILED (exit ${r.status})`);
    return false;
  }
  console.log(`check_csharp: [${passName}] build OK`);
  return true;
}

// ---------------------------------------------------------------------------
// 4. Offline pure-C# NUnit runner (runs [Test]/[TestCase] on net8.0 without NuGet)
// ---------------------------------------------------------------------------
function runPureCSharpTests(editorPassDir, refsDir, { testCategory, testFilter, verbose }) {
  const binDir = join(editorPassDir, "bin");
  const nunitDll = join(refsDir, "precompiled/nunit.framework.dll");
  if (!existsSync(nunitDll)) {
    console.error(`check_csharp: --test requires ${nunitDll}`);
    return false;
  }

  const testDlls = readdirSync(binDir)
    .filter((f) => f.endsWith("Tests.dll") || f.endsWith(".Tests.dll"))
    .map((f) => join(binDir, f));
  if (testDlls.length === 0) {
    console.log("check_csharp: no *Tests.dll assemblies built");
    return true;
  }

  const runnerDir = join(workRoot, "test-runner");
  rmSync(runnerDir, { recursive: true, force: true });
  mkdirSync(runnerDir, { recursive: true });

  writeFileSync(
    join(runnerDir, "NuGet.Config"),
    `<?xml version="1.0" encoding="utf-8"?>\n<configuration>\n  <packageSources>\n    <clear />\n  </packageSources>\n</configuration>\n`
  );

  let runnerTfm = "net8.0";
  const rtProbe = spawnSync("dotnet", ["--list-runtimes"], { encoding: "utf8" });
  if (rtProbe.status === 0) {
    const majors = [...rtProbe.stdout.matchAll(/^Microsoft\.NETCore\.App\s+(\d+)\./gm)]
      .map((m) => Number(m[1]))
      .filter((n) => n >= 6)
      .sort((a, b) => b - a);
    if (majors.length > 0) runnerTfm = `net${majors[0]}.0`;
  }

  writeFileSync(
    join(runnerDir, "Runner.csproj"),
    `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>${runnerTfm}</TargetFramework>
    <UseAppHost>false</UseAppHost>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>
    <RestoreSources></RestoreSources>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="nunit.framework">
      <HintPath>${xmlEscape(nunitDll)}</HintPath>
    </Reference>
  </ItemGroup>
</Project>
`
  );

  writeFileSync(
    join(runnerDir, "Program.cs"),
    `using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using NUnit.Framework;

internal static class Program
{
    static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("usage: Runner <category> <filter> <searchDirsCsv> <testDll>...");
            return 2;
        }
        string category = args[0];
        string filter = args[1];
        string[] searchDirs = args[2].Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        string[] testDlls = args.Skip(3).ToArray();

        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            foreach (var dir in searchDirs)
            {
                var p = Path.Combine(dir, name.Name + ".dll");
                if (File.Exists(p)) return ctx.LoadFromAssemblyPath(p);
            }
            return null;
        };

        int passed = 0, failed = 0, skipped = 0;

        foreach (var dll in testDlls)
        {
            var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }

            foreach (var type in types.Where(t => t.IsClass && !t.IsAbstract).OrderBy(t => t.FullName))
            {
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                var candidates = new List<(MethodInfo m, object[] parms, string label)>();

                foreach (var m in methods.OrderBy(x => x.Name))
                {
                    if (HasAttr(m, "UnityTestAttribute")) continue;
                    var isTest = HasAttr(m, "TestAttribute");
                    var testCases = m.GetCustomAttributes(true).Where(a => a.GetType().Name == "TestCaseAttribute").ToArray();
                    if (!isTest && testCases.Length == 0) continue;

                    if (!MatchesCategory(type, m, category)) continue;
                    string fullBase = type.FullName + "." + m.Name;
                    if (!string.IsNullOrEmpty(filter) && fullBase.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    if (testCases.Length > 0)
                    {
                        foreach (var tc in testCases)
                        {
                            var argsProp = tc.GetType().GetProperty("Arguments")?.GetValue(tc) as object[] ?? Array.Empty<object>();
                            string label = $"{fullBase}({string.Join(", ", argsProp.Select(v => v?.ToString() ?? "null"))})";
                            candidates.Add((m, argsProp, label));
                        }
                    }
                    else
                    {
                        candidates.Add((m, Array.Empty<object>(), fullBase));
                    }
                }

                if (candidates.Count == 0) continue;

                object instance = null;
                var oneTimeSetUps = methods.Where(m => HasAttr(m, "OneTimeSetUpAttribute")).ToArray();
                var setUps = methods.Where(m => HasAttr(m, "SetUpAttribute")).ToArray();
                var tearDowns = methods.Where(m => HasAttr(m, "TearDownAttribute")).ToArray();
                var oneTimeTearDowns = methods.Where(m => HasAttr(m, "OneTimeTearDownAttribute")).ToArray();

                try
                {
                    if (candidates.Any(c => !c.m.IsStatic)) instance = Activator.CreateInstance(type);
                    foreach (var s in oneTimeSetUps) s.Invoke(s.IsStatic ? null : instance, null);

                    foreach (var (m, parms, label) in candidates)
                    {
                        try
                        {
                            foreach (var s in setUps) s.Invoke(s.IsStatic ? null : instance, null);
                            m.Invoke(m.IsStatic ? null : instance, parms);
                            passed++;
                            Console.WriteLine($"  PASS  {label}");
                        }
                        catch (TargetInvocationException tie) when (tie.InnerException is SuccessException)
                        {
                            passed++;
                            Console.WriteLine($"  PASS  {label}");
                        }
                        catch (TargetInvocationException tie) when (tie.InnerException is IgnoreException || tie.InnerException is InconclusiveException)
                        {
                            skipped++;
                            Console.WriteLine($"  SKIP  {label}: {tie.InnerException.Message}");
                        }
                        catch (TargetInvocationException tie)
                        {
                            failed++;
                            var ex = tie.InnerException ?? tie;
                            Console.Error.WriteLine($"  FAIL  {label}\\n        {ex.GetType().Name}: {ex.Message}");
                            if (ex.StackTrace != null)
                                Console.Error.WriteLine("        " + ex.StackTrace.Replace("\\n", "\\n        "));
                        }
                        finally
                        {
                            foreach (var td in tearDowns)
                            {
                                try { td.Invoke(td.IsStatic ? null : instance, null); } catch { }
                            }
                        }
                    }
                }
                finally
                {
                    foreach (var td in oneTimeTearDowns)
                    {
                        try { td.Invoke(td.IsStatic ? null : instance, null); } catch { }
                    }
                }
            }
        }

        Console.WriteLine($"check_csharp: pure-C# tests: {passed} passed, {failed} failed, {skipped} skipped (category={category})");
        return failed > 0 ? 1 : 0;
    }

    static bool HasAttr(MemberInfo m, string shortName) =>
        m.GetCustomAttributes(true).Any(a => a.GetType().Name == shortName);

    static bool MatchesCategory(Type type, MethodInfo m, string wanted)
    {
        if (string.Equals(wanted, "all", StringComparison.OrdinalIgnoreCase)) return true;
        var cats = type.GetCustomAttributes(true).Concat(m.GetCustomAttributes(true))
            .Where(a => a.GetType().Name == "CategoryAttribute")
            .Select(a => a.GetType().GetProperty("Name")?.GetValue(a) as string)
            .Where(s => !string.IsNullOrEmpty(s));
        return cats.Any(c => string.Equals(c, wanted, StringComparison.OrdinalIgnoreCase));
    }
}
`
  );

  const searchDirs = [binDir, join(refsDir, "engine"), join(refsDir, "packages"), join(refsDir, "precompiled")].join(":");
  const buildArgs = ["build", join(runnerDir, "Runner.csproj"), "--nologo", "-v", verbose ? "normal" : "quiet"];
  const br = spawnSync("dotnet", buildArgs, {
    cwd: runnerDir,
    stdio: "inherit",
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", DOTNET_NOLOGO: "1" },
  });
  if (br.status !== 0) return false;

  const runnerDll = join(runnerDir, `bin/Debug/${runnerTfm}/Runner.dll`);
  const rr = spawnSync("dotnet", [runnerDll, testCategory, testFilter, searchDirs, ...testDlls], {
    cwd: project,
    stdio: "inherit",
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1" },
  });
  return rr.status === 0;
}

// ---------------------------------------------------------------------------
// Main
// ---------------------------------------------------------------------------
const opts = parseArgs(process.argv.slice(2));
let ok = true;

if (!opts.skipMeta) {
  if (!checkMeta()) ok = false;
}
if (opts.metaOnly) process.exit(ok ? 0 : 1);

const refsDir = resolveRefsDir(opts.refs);
const manifestPath = join(refsDir, "manifest.json");
if (existsSync(manifestPath)) {
  const m = JSON.parse(readFileSync(manifestPath, "utf8"));
  console.log(
    `check_csharp: using Unity ${m.editorVersion ?? "?"} refs from ${refsDir} ` +
      `(engine=${m.counts?.engine ?? "?"}, packages=${m.counts?.packages ?? "?"}, precompiled=${m.counts?.precompiled ?? "?"})`
  );
} else {
  console.log(`check_csharp: using Unity refs from ${refsDir}`);
}

const asmdefs = discoverAssemblies();
console.log(
  `check_csharp: discovered ${asmdefs.length} assemblies: ` +
    asmdefs.map((a) => `${a.name} (${a.csFiles.length} files)`).join(", ")
);

// Pass 1: Editor + Tests (with UNITY_EDITOR, UNITY_INCLUDE_TESTS)
const editorPass = generatePassProjects("editor", asmdefs, refsDir, { isEditor: true, strict: opts.strict });
if (!runDotnetBuild("editor", editorPass.traversalPath, opts.verbose)) ok = false;

// Pass 2: Player build (without UNITY_EDITOR / UnityEditor*.dll)
if (!opts.skipPlayer) {
  const playerPass = generatePassProjects("player", asmdefs, refsDir, { isEditor: false, strict: opts.strict });
  if (!runDotnetBuild("player", playerPass.traversalPath, opts.verbose)) ok = false;
}

// Optional Pass 3: pure-C# NUnit tests
if (ok && opts.runTests) {
  if (!runPureCSharpTests(editorPass.passDir, refsDir, opts)) ok = false;
}

process.exit(ok ? 0 : 1);
