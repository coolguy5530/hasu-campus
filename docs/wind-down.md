# Winding hasu-campus down

The campus walk moved to three.js on the site (the user, 2026-12-30: `docs/three-js-port.md`, M20, #198). On
2026-12-31 the beta's computers switched to the three.js walk, and the Unity web build was retired (#215). This repo is
**frozen**: no new features go into the Unity walk. It's wound down in two steps, then archived on GitHub, where it stays
readable as the port's reference and the walk's history.

## What lived here when it was frozen (2026-12-31)

| What | Why it's still needed | Where it goes |
| --- | --- | --- |
| `tools/make_campus_npcs.py` and `data/campus/` | the site's `public/data/campus/` (the members you meet and their story lines) is generated here and copied with `--site` (hasu-web-reader `docs/campus.md`, "Members you meet") | moved into hasu-web-reader (step 1) |
| The Unity walk's C# | the port's reference: items 9 part 2, 24 part 2, 26, 28, 28b, 30–33 port its behaviour | stays, read-only; the archive keeps it readable |
| `tools/make_lake.py`, `tools/make_bgp.py` | the private 蓮を散歩 mirror's lake (fishing, rafting) and Bloom Garden Party field stage are extracted here, as Unity binaries (`Local/lake.bin`, `Local/bgp.bin`) | redone for the site, beta only (step 1) |
| `docs/campus-roadmap.md`, `docs/three-js-port.md`, the open "Campus walk" issues | planning and tracking | moved to hasu-web-reader (step 1); the roadmap came from there on 2026-12-22 |
| `docs/data-not-from-the-dump.md` | the record of everything the Unity walk showed that isn't from the game | stays as history; the port's rows are in the site's list (D7) |
| The film dances: `film-dance` and the `campus-hikari-*`, `campus-hanasakeba*`, `campus/motion-prior*` and `m16-hikari-show` branches (M16, M18, M19), and their issues | skipped in the port (the user, 2026-12-30) | transferred to hasu-web-reader, branches and issues (the user, 2026-12-31; step 1) |
| The Mac app, `run_unity.mjs`, the Unity runner's launch agent (`com.hasu-campus.unity-runner`) | the Unity walk itself | removed or kept as history at archive time (step 2) |

## The user's decisions (2026-12-31)

1. The issue triage in `out/wind-down/03-tracking.md` is approved as written.
2. The film dances aren't closed: their branches and issues move to hasu-web-reader (branches under `hasu-campus/`).
3. At the archive, the Unity runner's launch agent and the Mac app go: nothing runs Unity on the Mac after the port.
4. The repository is archived on GitHub once step 1 and the port's last items are done.
5. The overlap ends after about a week of testers on the three.js walk (around 2027-01-07): then `campus-full.html`
   and the Unity build's `campus-web/` folders go.
6. The bucket writes the port needs (the stages' audience bodies #818, Bloom Garden Party's lasers #823, the mirror's
   pieces on the beta) are approved in principle, each still shown before it happens; the site's assets are on
   Cloudflare R2 (`assets.hasu-archive.com`) now, so they go there.

## Step 1: move what's alive into hasu-web-reader

From hasu-web-reader sessions (this repo never changes the site), with the handoffs in `out/wind-down/` (git-ignored):

1. **The data generator:** `make_campus_npcs.py` into the site's `scripts/`, producing `public/data/campus/` directly;
   checked by regenerating on both sides and comparing byte for byte. Then this repo's copy is removed.
2. **The mirror's lake and field stage:** extracted for the three.js walk, served on the beta only (D5), never
   committed. #182 (the lake 1.28 m above the walk) and #217 (the mirror's positions 6.3 m off along z) come with them.
3. **Tracking:** the roadmap and the port plan into the site's docs; the open issues triaged: the ones about the
   three.js walk and the film dances transferred (`gh issue transfer`), the Unity-only ones closed with a line each;
   the film-dance branches pushed to hasu-web-reader under `hasu-campus/`.

Done by 2026-12-31: the generator is hasu-web-reader's `scripts/make_campus_npcs.py` (#968, #984), its
`public/data/campus/` on beta is the data (byte for byte what `data/campus/` held), the field stage's sets come from
the mirror there (#996, #999) and the three.js walk's lake from the reference's outdoor scene (#888, #918), the
roadmap and port plan are its `docs/campus-roadmap.md` and `docs/campus-port.md` on beta (#987), and the 31
film-dance branches are its `hasu-campus/<name>`. This repo's `tools/make_campus_npcs.py`, `data/campus/`,
`tools/make_lake.py` and `tools/make_bgp.py` were removed then (they stay in the history). To run the Unity walk from
the archive, point `HASU_CAMPUS_DATA` at the site's `public/data/campus/`.

## Step 2: archive

When the port's last item lands and step 1 is done: remove the moved tools (done with step 1, above) and the Unity runner's launch agent, write
"archived" at the top of README and CLAUDE.md, settle `film-dance`, then archive the repository on GitHub (the user's
OK first). Archived, it stays readable: `git show origin/main:Assets/Campus/Scripts/…` keeps working for anyone porting.

Done 2026-12-31: the Unity runner's launch agent unloaded (`node tools/unity_runner.mjs --uninstall`; no built Mac app
was left on the Mac), the film dances' 31 branches checked in hasu-web-reader (each `hasu-campus/<name>` with the same
tree as here; the commits re-authored, so their ids differ; the branches are kept here too), "archived" written at the
top of README and CLAUDE.md, and the repository archived on GitHub (the user's OK).

## Until then

Changes here are limited to the data generator (until it moves), answers to port questions, and the wind-down itself.
Bugs in the Unity walk stay open only if the three.js walk has them too.
