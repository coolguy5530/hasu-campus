# Winding hasu-campus down

The campus walk moved to three.js on the site (the user, 2026-12-30: `docs/three-js-port.md`, M20, #198). On
2026-12-31 the beta's computers switched to the three.js walk, and the Unity web build was retired (#215). This repo is
**frozen**: no new features go into the Unity walk. It's wound down in two steps, then archived on GitHub, where it stays
readable as the port's reference and the walk's history.

## What still lives here (2026-12-31)

| What | Why it's still needed | Where it goes |
| --- | --- | --- |
| `tools/make_campus_npcs.py` and `data/campus/` | the site's `public/data/campus/` (the members you meet and their story lines) is generated here and copied with `--site` (hasu-web-reader `docs/campus.md`, "Members you meet") | moved into hasu-web-reader (step 1) |
| The Unity walk's C# | the port's reference: items 9 part 2, 24 part 2, 26, 28, 28b, 30–33 port its behaviour | stays, read-only; the archive keeps it readable |
| `tools/make_lake.py`, `tools/make_bgp.py` | the private 蓮を散歩 mirror's lake (fishing, rafting) and Bloom Garden Party field stage are extracted here, as Unity binaries (`Local/lake.bin`, `Local/bgp.bin`) | redone for the site, beta only (step 1) |
| `docs/campus-roadmap.md`, `docs/three-js-port.md`, the open "Campus walk" issues | planning and tracking | moved to hasu-web-reader (step 1); the roadmap came from there on 2026-12-22 |
| `docs/data-not-from-the-dump.md` | the record of everything the Unity walk showed that isn't from the game | stays as history; the port's rows are in the site's list (D7) |
| The `film-dance` branch (M16, M18, M19: the Hikari and Hana Sakeba dances rebuilt from the films) | skipped in the port (the user, 2026-12-30) | the user decides: keep it as history, or bring the dances to the site later |
| The Mac app, `run_unity.mjs`, the Unity runner's launch agent (`com.hasu-campus.unity-runner`) | the Unity walk itself | removed or kept as history at archive time (step 2) |

## Step 1: move what's alive into hasu-web-reader

From hasu-web-reader sessions (this repo never changes the site), with the handoffs in `out/wind-down/` (git-ignored):

1. **The data generator:** `make_campus_npcs.py` into the site's `scripts/`, producing `public/data/campus/` directly;
   checked by regenerating on both sides and comparing byte for byte. Then this repo's copy is removed.
2. **The mirror's lake and field stage:** extracted for the three.js walk, served on the beta only (D5), never
   committed. #182 (the lake 1.28 m above the walk) and #217 (the mirror's positions 6.3 m off along z) come with them.
3. **Tracking:** the roadmap and the port plan into the site's docs; the open issues triaged: the ones about the
   three.js walk transferred (`gh issue transfer`), the Unity-only ones closed with a line each.

## Step 2: archive

When the port's last item lands and step 1 is done: remove the moved tools and the Unity runner's launch agent, write
"archived" at the top of README and CLAUDE.md, settle `film-dance`, then archive the repository on GitHub (the user's
OK first). Archived, it stays readable: `git show origin/main:Assets/Campus/Scripts/…` keeps working for anyone porting.

## Until then

Changes here are limited to the data generator (until it moves), answers to port questions, and the wind-down itself.
Bugs in the Unity walk stay open only if the three.js walk has them too.
