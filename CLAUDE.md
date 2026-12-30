# hasu-campus: notes for agents

The Hasunosora Archive's campus walk: its plans, its data and the Unity version (the browser version is in the site). The project it belongs to is
[hasu-web-reader](https://github.com/coolguy5530/hasu-web-reader): read its `CLAUDE.md` (in the checkout at
`~/github/hasu-web-reader`) first. Its ground rules apply here, but for where the campus comes from:

- **The campus walk is a rehost of hoo-knows' campus archive** (the user, 2026-12-29; its owner gave them permission):
  [the archive of 蓮を散歩 with its seamless doors](https://hoo-knows.github.io/hasunosora-campus-archive/preview/transitions/?seamless).
  Its outdoor scene, its buildings, its rooms and how they join (doors, stairs, what's behind each) are the walk's, and
  ours goes on top: the 3rd-person walk, the members and their days, the minigames, the shows.
  - Where a building, a door or a room is, and what a door leads to, is answered by the reference, not by stage 38 or by
    us. Read its viewer first (`viewer/suite-layout.js`: `SUITES`, the outdoor portals `O1`–`O9`) and the private
    backup of its files (`~/.cache/hasu-campus/site-mirror-backup/`).
  - Its outdoor scene is stage 38 exported as glTF with x mirrored, with the site's own meshes laid on it: its x is our
    −x (`tools/make_lake.py`).
  - Its pieces are brought in from the backup by our tools (as `make_lake.py` does), each with a row in
    `docs/data-not-from-the-dump.md` (kind "outside the game", source "蓮を散歩 mirror"). A file the backup lacks is
    fetched from the reference into the backup.
  - Its files are never committed: they stay git-ignored and load locally, like the game's bundles.
- **What the reference doesn't have comes from the game**, its code read before guessing (its `dump.cs` and
  `docs/game-data.md`), and only then from pieces we compose. Anything made up (a spot, a schedule, a stand-in) needs the
  user's OK and a row in this repo's `docs/data-not-from-the-dump.md` (the campus walk's own list; the user, 2026-12-23).
- **Minigame rules are borrowed from open-source games** (the game has none), with each game's source named in its row.
  Code ported from an MIT, BSD, Apache, zlib, Unlicense or CC0 project:
  - keeps its copyright notice in the file header and in `THIRD_PARTY_NOTICES.md`;
  - is pinned to the commit it came from, after re-reading that commit's LICENSE.

  GPL or unlicensed games are borrowed for their rules only.
- **Never commit game data** (this repo is public): bundles, decoded tables, fonts, icons and anything generated from
  them stay in git-ignored folders (`Local/`, `campus_manifest.json`, `out/`). Never commit MagicaCloth 2 (paid).
- **Never upload images or videos to Pixelcloud.** PR pictures and videos go to hasu-web-reader's docs bucket
  (`gs://hasu-archive-docs/docs/media/`, as its `scripts/upload_docs_media.sh` does).
- **Heavy things go through the Mac's heavy lock:** run Unity only through `node tools/run_unity.mjs` (the shared heavy
  lock; up to 4 Unity at once, one per worktree, the user 2026-12-29).

Here:
- **Use a room's complete version, not its stream one** (the user, 2026-12-30). Where the game has a room both as a
  With×MEETS / stream set (`3d_stage_NN`: the club room 03, the lesson room 07, the members' rooms) and as a story set
  (`ppadv…`: `ppadv101_clubroom`, `ppadv131_lessonroom`, `ppadv201_kahoroom`…), the walk uses the story set. The stream
  sets leave out the sides their camera films from: 03 had no back wall until #202 borrowed it from `ppadv101`. A gap in
  a scene isn't "how the game is" until the room's other sets have been compared piece by piece.
- **The film dances live on the `film-dance` branch, not main** (the user, 2026-12-28: they look wrong). That's the
  dancers reconstructed from the movies (M16 Hikari, M18 Hana Sakeba), their tools (`tools/hikari/`, `tools/movie/`'s
  fitting, `tools/motion_prior/`) and players (`HikariDance`, `MovieDance`). Base dance work and its PRs on
  `film-dance`; main's shows play with the stage empty.
- `README.md`: setting up, what's in it, checking it (play-mode tests with pictures in `out/`).
- The work is tracked here: `docs/campus-roadmap.md` (update a milestone's row in the same change that moves it) and
  this repo's issues and milestone "Campus walk". Follow-ups go here as issues. A bug in the site's own code (the
  browser viewers) is a hasu-web-reader issue.
- **hasu-web-reader is fixed from its own session, not from here.** If something there turns out broken (its scripts,
  its dump, its heavy lock, the browser viewers), don't fix it or change it from this session, not even in a worktree.
  Stop and tell the user what's broken, with the evidence, so they can start a session in hasu-web-reader. Work around
  it here only with the user's OK. Reading hasu-web-reader (its dump, its code, its docs) is fine.
- `data/campus/` comes from `tools/make_campus_npcs.py`; regenerate it rather than editing it. Don't run `--site` from
  here: when the browser version should get the new data, tell the user, and a session in hasu-web-reader copies it
  over (`--site` into its worktree, then a PR there).
- **PRs show the change on video, recorded from headless Unity** (as hasu-web-reader's PRs carry frames and grids from
  headless Chrome). Anything you can see (walking, a room, the HUD or a menu, faces, the sky, a member's motion) gets a
  short MP4 in its PR: the play-mode test writes frames at a fixed `Time.captureFramerate` in a batch run through
  `node tools/run_unity.mjs`, and ffmpeg joins them (into the git-ignored `out/`). Show before and after when the change
  alters something that's already there. Upload it to the public docs bucket like the pictures, and link it from the
  PR. Inside the launcher's sandbox Metal can't compile shaders, so `run_unity.mjs` hands each run to the Unity runner
  (`tools/unity_runner.mjs`, the user, 2026-12-28; README, "Checking it"), which the user starts from Terminal.app. When
  `run_unity.mjs` says shaders couldn't compile (or `node tools/metal_cache.mjs <log>` counts any), stop: don't report
  that run's failures or pictures as the change's, and ask the user to start the runner (`node tools/unity_runner.mjs
  --install` from Terminal.app, once; it says when none is up). Don't claim a visual change works without the video or
  pictures.
- **Mind the picture budget** (the user, 2026-12-26). Every image an agent reads stays in its conversation and is resent
  each turn. A session dies at about 31 MB per request (session 04213c22 did, after 56 sheets of 0.3–1.7 MB). So:
  - write sheets you'll look at at no more than 1024 px on the long side, JPEG quality 70, and crop to what matters;
  - look at many pictures (naming members across takes, frame checks) in subagents, which return text;
  - decide with numbers where the scripts give them, and never read the MP4s;
  - start a fresh session at each PR.
- **The web build follows main** (#138, the user, 2026-12-27; README, "Keeping the site's copy in step"). The beta's
  `campus-full.html` plays a folder of the bucket's `campus-web/`; `--upload` puts each build in a new one,
  `campus-web/<build id>/`, never the one the beta plays (the user, 2026-12-28).
  - Run it in a worktree kept for it (`.claude/worktrees/web-sync`), not in the PR's worktree: the build leaves the
    Library on WebGL, and switching back to the Mac costs a full reimport.
  - Start it with `--at <commit>` (`origin/main`, the PR's branch): it checks the worktree out itself, under a lock that
    one run holds from the checkout until its plan is written (#187). Never `git checkout` there yourself. On
    2026-12-29 a session checked out over another's run there, and neither plan could be trusted. If it says another
    run has the checkout, wait for that one (`WEB_SYNC_WAIT_MIN=100`, the run in the background): don't work around it.
  - A visible PR also runs `node tools/web_sync.mjs` (build, package, browser check; no upload) and reports the check's
    numbers next to the editor video.
  - **Merged main goes up on its own** (#188, the user, 2026-12-29). `tools/web_sync_auto.mjs`, a launchd agent on the
    Mac, builds, checks and uploads the newest main at most every 3 hours, in batches (not per PR). It leaves the beta
    as it is. Don't run `web_sync` on a merged main yourself: `node tools/web_sync_auto.mjs --status` says where it
    stands.
  - **Pointing the beta at a new build waits for the user's OK** (the user, 2026-12-29). When the status says a build is
    up, ask, and after their OK run `node tools/web_sync.mjs --point <build id>` in the web-sync worktree. `--point`
    with an older id rolls back.
  - A run by hand (`--at origin/main`, then `--upload <build id>`) is for when the user asks for one. Show them the plan
    (what would go up, the check's numbers) and upload only after their OK, with the plan's build id: it refuses a plan
    another run wrote since. `--upload` takes only a commit on origin/main, with nothing uncommitted.
  - The automatic run removes old build folders after each upload (`--remove-old`). It keeps the newest 3, the beta's
    and its rollback (the user, 2026-12-29). Nothing else here deletes from the bucket.
- **One whole suite per PR** (the user, 2026-12-28). Unity runs few at a time across the Mac (up to 4), and the whole
  PlayMode suite takes 5–13 minutes: in Dec 23–28, when it was one at a time, 89 whole-suite runs held that place for 19
  hours, and one PR ran it four times. While working, run only the fixtures the change touches (`-testFilter "CampusRoomsTest;CampusWalkTest"`,
  quoted for the `;`), and take the PR's pictures and clips from those runs. Run the whole suite once, on the code you'll
  merge, after the review's fixes; run it again only if code changes after that.
- **Give a Unity run time to wait its turn** (2026-12-28). The Bash tool stops a background command after 30 minutes,
  and the heavy lock stops waiting after 30 (`HEAVY_LOCK_WAIT_MIN`), while 10 or more runs can be in line: a whole suite
  was killed partway through so. Run Unity in the background with the longest timeout (7200000 ms) and
  `HEAVY_LOCK_WAIT_MIN=100`.
- When a change is done: a PR here, one `/code-review`, the play-mode tests pass, then squash-merge; keep the branch.
  A change that is only docs is committed and pushed straight to main, with no branch or PR.
- Unity 2022.3.62f2 only (the version that loads the game's bundles); the user's game-dev skills are written for Unity 6.
