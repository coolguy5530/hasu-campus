# hasu-campus-unity: notes for agents

The Hasunosora Archive's campus walk in Unity. The project it belongs to is
[hasu-web-reader](https://github.com/coolguy5530/hasu-web-reader): read its `CLAUDE.md` (in the checkout at
`~/github/hasu-web-reader`) first. Its ground rules apply here in full, above all:

- **Faithful to the game, built only from the game's own data and code.** Read the game's code before guessing (its
  `dump.cs` and `docs/game-data.md`); what isn't in the data is left out and said so. Anything made up (a spot, a
  schedule, a stand-in) needs the user's OK and a row in hasu-web-reader's `docs/data-not-from-the-dump.md`.
- **Never commit game data** (this repo is public): bundles, decoded tables, fonts, icons and anything generated from
  them stay in git-ignored folders (`Local/`, `campus_manifest.json`, `out/`). Never commit MagicaCloth 2 (paid).
- **Never upload images to Pixelcloud.** PR pictures go to hasu-web-reader's docs bucket (its
  `scripts/upload_docs_media.sh`).
- **One heavy thing at a time on the Mac:** run Unity only through `node tools/run_unity.mjs` (the shared heavy lock).

Here:
- `README.md`: setting up, what's in it, checking it (play-mode tests with pictures in `out/`).
- The work is tracked in hasu-web-reader's `docs/campus-roadmap.md` (M12) and its GitHub milestone "Campus walk";
  follow-ups go there as issues too, with the label `live`.
- When a change is done: a PR here, one `/code-review`, the play-mode tests pass, then squash-merge; keep the branch.
- Unity 2022.3.62f2 only (the version that loads the game's bundles); the user's game-dev skills are written for Unity 6.
