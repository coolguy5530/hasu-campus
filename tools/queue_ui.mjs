#!/usr/bin/env node
// A page for the Mac's heavy lock (hasu-web-reader's scripts/heavy_lock.mjs: one Unity or headless Chrome at a time,
// across every session): who holds it and for how long, who's waiting in what order, the processes under each job
// (Unity, Chrome) with their CPU and memory, the Claude session each job came from (a job inherits its session's
// CLAUDE_CODE_CURRENT_SESSION_ID and transcript path; the page shows the session's first prompt and when it was last
// active), and a Kill button. Run it from Terminal.app:
//   node tools/queue_ui.mjs [--no-open]        (http://127.0.0.1:7391, QUEUE_UI_PORT to change it)
// It only reads the lock's files, never writes them: the heavy lock's own rules clear what a killed job leaves (a holder
// that's gone is taken over by the first in line, gone waiters' tickets are swept). Kill stops only a job that holds or
// waits for the lock, and only the process that took the ticket (its start time checked, so a reused pid is safe), with
// everything under it: SIGTERM, then SIGKILL after 5 s. HEAVY_LOCK_DIR points it at another lock folder (for trying it).
import { execFileSync, spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { closeSync, openSync, readFileSync, readSync, readdirSync, statSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { basename, join } from "node:path";

const DIR = process.env.HEAVY_LOCK_DIR ?? join(homedir(), ".cache", "hasu-web-reader");
const LOCK = join(DIR, "heavy-browser.lock");
const QUEUE = join(DIR, "heavy-queue");
const PORT = Number(process.env.QUEUE_UI_PORT ?? 7391);
const LONG_HOLD_MIN = 20; // as heavy_lock.mjs: the holder is flagged after this long
const TOKEN = randomBytes(16).toString("hex"); // in the page only: another site can't read it, so can't post a kill
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const readJson = (file) => {
  try {
    return JSON.parse(readFileSync(file, "utf8"));
  } catch {
    return null; // gone, or its owner hasn't written it yet
  }
};

/** Every process: pid → { pid, ppid, cpu, rss (KB), started (ps's lstart, as heavy_lock.mjs stamps it), comm }. */
function processes() {
  const out = new Map();
  const text = execFileSync("ps", ["-A", "-o", "pid=,ppid=,pcpu=,rss=,lstart=,comm="], { encoding: "utf8", maxBuffer: 1 << 26 });
  for (const line of text.split("\n")) {
    // lstart is five words ("Fri Dec 26 10:49:05 2026"); comm can have spaces
    const m = line.trim().match(/^(\d+)\s+(\d+)\s+([\d.]+)\s+(\d+)\s+(\S+\s+\S+\s+\S+\s+\S+\s+\S+)\s+(.*)$/);
    if (m) out.set(Number(m[1]), { pid: Number(m[1]), ppid: Number(m[2]), cpu: Number(m[3]), rss: Number(m[4]),
      started: m[5].replace(/\s+/g, " "), comm: m[6] });
  }
  return out;
}

/** The processes under `pid`, parents before children. */
function descendants(procs, pid) {
  const kids = new Map();
  for (const p of procs.values()) {
    if (!kids.has(p.ppid)) kids.set(p.ppid, []);
    kids.get(p.ppid).push(p);
  }
  const out = [];
  for (let todo = [...(kids.get(pid) ?? [])]; todo.length; ) {
    const p = todo.shift();
    out.push(p);
    todo.push(...(kids.get(p.pid) ?? []));
  }
  return out;
}

// pid+start → what a job's environment says about its session (it doesn't change while the job runs)
const sessionOf = new Map();
function session(procs, pid, started) {
  const key = `${pid} ${started}`;
  if (!sessionOf.has(key)) {
    let env = "";
    try {
      env = execFileSync("ps", ["-E", "-ww", "-o", "command=", "-p", String(pid)], { encoding: "utf8", maxBuffer: 1 << 24 });
    } catch {}
    const id = env.match(/\bCLAUDE_CODE_CURRENT_SESSION_ID=([0-9a-f-]{36})/)?.[1] ?? null;
    const transcript = env.match(/\bCLAUDE_CODE_CURRENT_TRANSCRIPT_PATH=(\S+\.jsonl)/)?.[1] ?? null;
    // the app it runs under (VS Code, Terminal…): the outermost ancestor inside an .app; none for a detached job
    const chain = [];
    for (let p = procs.get(pid); p && p.pid > 1 && chain.length < 30; p = procs.get(p.ppid)) chain.push(p.comm);
    const codex = chain.some((c) => /codex/i.test(basename(c)));
    const app = chain.map((c) => c.match(/([^/]+)\.app\//)?.[1]).filter(Boolean).pop() ?? null;
    sessionOf.set(key, { id, transcript, codex, app });
  }
  const s = sessionOf.get(key);
  // a session that moved into a worktree writes its transcript under that worktree's project folder from then on
  if (s.id && !exists(s.transcript)) s.transcript = findTranscript(s.id) ?? s.transcript;
  return { ...s, ...transcriptInfo(s.transcript) };
}

const exists = (p) => {
  try {
    return !!p && statSync(p).isFile();
  } catch {
    return false;
  }
};
const PROJECTS = join(homedir(), ".claude", "projects");
function findTranscript(id) {
  let dirs = [];
  try {
    dirs = readdirSync(PROJECTS);
  } catch {}
  return dirs.map((d) => join(PROJECTS, d, `${id}.jsonl`)).find(exists) ?? null;
}

// transcript path → its first prompt (read once) and when it last changed
const promptOf = new Map();
function transcriptInfo(path) {
  if (!path) return {};
  let active = null;
  try {
    active = statSync(path).mtimeMs;
  } catch {
    return {};
  }
  if (!promptOf.has(path)) promptOf.set(path, firstPrompt(path));
  return { prompt: promptOf.get(path), active };
}

/** The first thing the user typed in a Claude transcript (its first user message's text that isn't a system block). */
function firstPrompt(path) {
  const buf = Buffer.alloc(4 << 20);
  let n = 0;
  try {
    const fd = openSync(path, "r");
    n = readSync(fd, buf, 0, buf.length, 0);
    closeSync(fd);
  } catch {
    return null;
  }
  for (const line of buf.subarray(0, n).toString("utf8").split("\n")) {
    let d;
    try {
      d = JSON.parse(line);
    } catch {
      continue;
    }
    if (d.type !== "user" || d.isSidechain) continue;
    const c = d.message?.content;
    const texts = typeof c === "string" ? [c] : Array.isArray(c) ? c.filter((b) => b.type === "text").map((b) => b.text) : [];
    const text = texts.map((t) => t.trim()).find((t) => t && !t.startsWith("<"));
    if (text) return text.slice(0, 500);
  }
  return null;
}

/** The holder and the waiters in line order, each with its processes and session. */
function state() {
  const procs = processes();
  const job = (rec, role, place) => {
    const p = rec ? procs.get(rec.pid) : null;
    const alive = !!p && p.started === rec.started;
    // heavy_lock.mjs's watchdog (an sh polling with sleep) is under every job: not worth a line
    const all = alive ? descendants(procs, rec.pid) : [];
    // (its loop forks pgrep and grep, seen for a moment, some as "(grep)" while they exit)
    const watchdog = new Set();
    const name = (c) => basename(c.comm).replace(/^\((.*)\)$/, "$1");
    for (const k of all.filter((c) => c.ppid === rec.pid && name(c) === "sh")) {
      const tree = [k, ...descendants(procs, k.pid)];
      if (tree.every((c) => ["sh", "bash", "sleep", "pgrep", "grep"].includes(name(c)))) tree.forEach((c) => watchdog.add(c.pid));
    }
    const kids = all.filter((k) => !watchdog.has(k.pid));
    return {
      role, place, pid: rec?.pid ?? null, started: rec?.started ?? null, what: rec?.what ?? "a run just starting",
      cwd: rec?.cwd ?? null, since: rec?.since ?? null, alive,
      self: alive ? { comm: basename(p.comm), cpu: p.cpu, rss: p.rss } : null,
      children: kids.map((k) => ({ pid: k.pid, comm: basename(k.comm), cpu: k.cpu, rss: k.rss })),
      session: alive ? session(procs, rec.pid, rec.started) : null,
    };
  };
  const jobs = [];
  let holderSince = null;
  try {
    holderSince = statSync(LOCK).mtimeMs; // heavy_lock.mjs times a hold by the lock file's mtime
    jobs.push(job(readJson(LOCK), "holding", 0));
  } catch {}
  let names = [];
  try {
    names = readdirSync(QUEUE);
  } catch {}
  names
    .map((name) => name.match(/^(\d+)-(\d+)\.json$/))
    .filter(Boolean)
    .map(([name, n, pid]) => ({ file: join(QUEUE, name), n: Number(n), pid: Number(pid) }))
    .sort((a, b) => a.n - b.n || a.pid - b.pid)
    .forEach((t, i) => jobs.push(job(readJson(t.file) ?? { pid: t.pid }, "waiting", i + 1)));
  return { now: Date.now(), dir: DIR, home: homedir(), holderSince, longHoldMin: LONG_HOLD_MIN, jobs };
}

/** Stops a job that holds or waits for the lock, and everything under it. */
async function kill(pid, started) {
  const before = state().jobs.find((j) => j.pid === pid && j.started === started && j.alive);
  if (!before) return { ok: false, error: "not a live job in the queue (finished already?)" };
  const procs = processes();
  const targets = [procs.get(pid), ...descendants(procs, pid)].filter(Boolean);
  const living = () => {
    const now = processes();
    return targets.filter((t) => now.get(t.pid)?.started === t.started);
  };
  let refused = false;
  const signal = (sig) => {
    const left = living();
    // children first, so the job's watchdog and exit handlers don't race them
    for (const t of [...left].reverse()) {
      try {
        process.kill(t.pid, sig);
      } catch (e) {
        if (e.code === "EPERM") refused = true;
      }
    }
    return left.map((t) => t.pid);
  };
  const termed = signal("SIGTERM");
  if (refused && living().some((t) => t.pid === pid))
    return { ok: false, error: "the signal was refused (a sandbox?): run queue_ui.mjs from Terminal.app" };
  for (let i = 0; i < 25; i++) {
    await sleep(200);
    if (!living().length) return { ok: true, termed, killed: [] };
  }
  const killed = signal("SIGKILL");
  await sleep(500);
  const left = living().map((t) => t.pid);
  return left.length ? { ok: false, error: `still running after SIGKILL: ${left.join(", ")}` } : { ok: true, termed, killed };
}

const PAGE = `<!doctype html>
<meta charset="utf-8">
<title>Heavy lock</title>
<style>
  body { font: 13px -apple-system, system-ui, sans-serif; margin: 16px; color: #1d1d1f; background: #fafafa; }
  h1 { font-size: 16px; margin: 0 0 4px; }
  .sub { color: #6e6e73; margin-bottom: 12px; }
  table { border-collapse: collapse; width: 100%; background: #fff; }
  th, td { text-align: left; vertical-align: top; padding: 6px 8px; border-bottom: 1px solid #e5e5ea; }
  th { font-weight: 600; color: #6e6e73; font-size: 12px; }
  tr.holding td { background: #eef6ff; }
  tr.long td { background: #fff4e5; }
  tr.gone td { color: #aeaeb2; }
  .status { white-space: nowrap; font-weight: 600; }
  .mono { font: 12px ui-monospace, Menlo, monospace; }
  .muted { color: #6e6e73; }
  .prompt { max-width: 420px; }
  .clamp { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
  .procs div { white-space: nowrap; }
  button { font: inherit; padding: 3px 10px; border-radius: 6px; border: 1px solid #d70015; color: #d70015; background: #fff; cursor: pointer; }
  button:hover { background: #d70015; color: #fff; }
  button.copy { border-color: #c7c7cc; color: #3a3a3c; padding: 1px 6px; font-size: 11px; }
  button.copy:hover { background: #e5e5ea; color: #1d1d1f; }
  #err { color: #d70015; }
</style>
<h1>Heavy lock</h1>
<div class="sub"><span id="summary"></span> <span id="err"></span></div>
<table>
  <thead><tr><th>Status</th><th>Job</th><th>Worktree</th><th>Session</th><th>Processes</th><th></th></tr></thead>
  <tbody id="rows"></tbody>
</table>
<script>
const TOKEN = "${TOKEN}";
const dur = (ms) => { const s = Math.max(0, Math.round(ms / 1000)); return s < 60 ? s + " s" : s < 3600 ? Math.floor(s / 60) + " min" : Math.floor(s / 3600) + " h " + Math.floor(s % 3600 / 60) + " min"; };
const mb = (kb) => kb > 1 << 20 ? (kb / (1 << 20)).toFixed(1) + " GB" : Math.round(kb / 1024) + " MB";
const el = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); e.append(...kids.filter((k) => k != null)); return e; };
let busy = false;
async function refresh() {
  if (busy) return;
  let s;
  try { s = await (await fetch("/api/state")).json(); document.getElementById("err").textContent = ""; }
  catch (e) { document.getElementById("err").textContent = "can't reach queue_ui.mjs (stopped?)"; return; }
  const tilde = (p) => p ? (p.startsWith(s.home) ? "~" + p.slice(s.home.length) : p) : "";
  // "hasu-campus › mac-build" for a worktree of either repo, else the path
  const place = (p) => { const m = (p || "").match(/([^/]+?)(?:\\/\\.claude\\/worktrees|\\.worktrees)\\/([^/]+)/); return m ? m[1] + " › " + m[2] : tilde(p); };
  const waiting = s.jobs.filter((j) => j.role === "waiting").length;
  const holder = s.jobs.find((j) => j.role === "holding");
  document.getElementById("summary").textContent = (holder ? "held for " + dur(s.now - s.holderSince) : "free") +
    " · " + waiting + " waiting · " + tilde(s.dir) + " · updated " + new Date(s.now).toLocaleTimeString();
  const rows = s.jobs.map((j) => {
    const held = j.role === "holding" ? s.now - s.holderSince : null;
    const long = held != null && held > s.longHoldMin * 60000;
    const status = j.role === "holding" ? "holding · " + dur(held) : "#" + j.place + " · waiting " + (j.since ? dur(s.now - Date.parse(j.since)) : "");
    const ses = j.session;
    let sessionCell = el("td", { className: "muted" }, j.alive ? "not from a Claude session" : "gone (the lock's rules clear it)");
    if (ses && (ses.id || ses.codex)) {
      const who = ses.id ? el("span", { className: "mono", title: ses.id + (ses.transcript ? "\\n" + ses.transcript : "") }, ses.id.slice(0, 8)) : el("span", {}, "Codex");
      const copy = ses.id ? el("button", { className: "copy", textContent: "copy id", onclick: () => navigator.clipboard.writeText(ses.id) }) : null;
      const active = ses.active ? el("span", { className: "muted" }, " · active " + dur(s.now - ses.active) + " ago") : null;
      sessionCell = el("td", { className: "prompt" }, el("div", {}, who, " ", copy, active, ses.app ? el("span", { className: "muted" }, " · " + ses.app) : null),
        ses.prompt ? el("div", { className: "muted clamp", title: ses.prompt }, "“" + ses.prompt + "”") : null);
    }
    // one line per process name: "UnityShaderCompiler ×20"
    const groups = new Map();
    for (const p of [j.self && { pid: j.pid, ...j.self }, ...j.children].filter(Boolean)) {
      const g = groups.get(p.comm) ?? { comm: p.comm, pids: [], cpu: 0, rss: 0 };
      g.pids.push(p.pid); g.cpu += p.cpu; g.rss += p.rss;
      groups.set(p.comm, g);
    }
    const procs = [...groups.values()].map((g) => el("div", { className: "mono", title: "pid " + g.pids.join(", ") },
      g.comm + (g.pids.length > 1 ? " ×" + g.pids.length : "") + " ",
      el("span", { className: "muted" }, (g.pids.length > 1 ? "" : g.pids[0] + " · ") + g.cpu.toFixed(0) + "% · " + mb(g.rss))));
    const btn = j.alive ? el("button", { textContent: "Kill", onclick: () => killJob(j) }) : null;
    return el("tr", { className: [j.role, long ? "long" : "", j.alive ? "" : "gone"].join(" ") },
      el("td", { className: "status" }, status), el("td", {}, j.what),
      el("td", { className: "mono", title: j.cwd || "" }, place(j.cwd)), sessionCell,
      el("td", { className: "procs" }, ...procs), el("td", {}, btn));
  });
  document.getElementById("rows").replaceChildren(...(rows.length ? rows : [el("tr", {}, el("td", { colSpan: 6, className: "muted" }, "Nobody holds or waits for the lock."))]));
}
async function killJob(j) {
  const kids = j.children.length ? "\\nand under it: " + j.children.map((c) => c.comm + " " + c.pid).join(", ") : "";
  busy = true;
  const yes = confirm("Kill " + j.what + " (pid " + j.pid + ")" + kids + "?\\n\\nIts session will see the job fail.");
  busy = false;
  if (!yes) return;
  const r = await (await fetch("/api/kill", { method: "POST", headers: { "Content-Type": "application/json", "X-Token": TOKEN },
    body: JSON.stringify({ pid: j.pid, started: j.started }) })).json();
  if (!r.ok) alert("Not killed: " + r.error);
  else if (r.killed.length) alert("Stopped; needed SIGKILL for " + r.killed.join(", "));
  refresh();
}
refresh();
setInterval(refresh, 2000);
</script>
`;

const send = (res, code, type, body) => {
  res.writeHead(code, { "Content-Type": type, "Cache-Control": "no-store" });
  res.end(body);
};
const server = createServer(async (req, res) => {
  // this machine's own pages only (DNS rebinding can't pass a Host check)
  if (![`127.0.0.1:${PORT}`, `localhost:${PORT}`].includes(req.headers.host)) return send(res, 403, "text/plain", "forbidden");
  try {
    if (req.method === "GET" && req.url === "/") return send(res, 200, "text/html; charset=utf-8", PAGE);
    if (req.method === "GET" && req.url === "/api/state") return send(res, 200, "application/json", JSON.stringify(state()));
    if (req.method === "POST" && req.url === "/api/kill") {
      if (req.headers["x-token"] !== TOKEN) return send(res, 403, "application/json", JSON.stringify({ ok: false, error: "bad token" }));
      let body = "";
      for await (const chunk of req) body += chunk;
      const { pid, started } = JSON.parse(body);
      const r = await kill(Number(pid), String(started));
      if (r.ok) console.log(`queue_ui: stopped pid ${pid} (SIGTERM ${r.termed.join(" ")}${r.killed.length ? `; SIGKILL ${r.killed.join(" ")}` : ""})`);
      return send(res, 200, "application/json", JSON.stringify(r));
    }
    send(res, 404, "text/plain", "not found");
  } catch (e) {
    send(res, 500, "application/json", JSON.stringify({ ok: false, error: String(e?.message ?? e) }));
  }
});
server.on("error", (e) => {
  console.error(e.code === "EADDRINUSE" ? `queue_ui: port ${PORT} is taken (already running? QUEUE_UI_PORT picks another)` : `queue_ui: ${e.message}`);
  process.exit(1);
});
server.listen(PORT, "127.0.0.1", () => {
  const url = `http://127.0.0.1:${PORT}/`;
  console.log(`queue_ui: ${url} (Ctrl-C stops it)`);
  if (!process.argv.includes("--no-open")) spawn("open", [url], { stdio: "ignore", detached: true }).unref();
});
