# Hasunosora campus walk

The [Hasunosora Archive](https://github.com/coolguy5530/hasu-web-reader)'s campus walk: a small RPG on the game's own
campus. This repo holds its plans (`docs/campus-roadmap.md`: the milestones, who's on what, the decisions), its data
(`data/campus/`: the members you meet and their story lines, made by `tools/make_campus_npcs.py` from the story) and
the Unity version (the Unity project is this folder). The browser version is part of the site, in hasu-web-reader
(`src/campus/`, its `docs/campus.md`); it loads a copy of `data/campus/`, which a session in hasu-web-reader copies over
(`tools/make_campus_npcs.py --site`, then a PR there). The issues and the milestone "Campus walk" are here.

## The data

    HASU_WEB_READER=<an up-to-date hasu-web-reader worktree> uv run tools/make_campus_npcs.py [--site <that worktree>]

reads the story's compiled scenarios, its index and the story sets from a hasu-web-reader checkout (`HASU_WEB_READER`,
default the main checkout, which can lag: use a worktree off origin/main) and the asset store from the main checkout, and writes `data/campus/npcs.json` (each member's own lines
where she stands) and `npcs-<cid>.json` (real exchanges between you and her, for each of The Buds' eight as the
player: school scenes only, her own spot's places first). `--site` also copies them into that worktree's
`public/data/campus/` for the browser version: run it from a session in hasu-web-reader, not from here. Moved here
from hasu-web-reader on 2026-12-22.

# The Unity version

The [Hasunosora Archive](https://github.com/coolguy5530/hasu-web-reader)'s campus walk as a Unity 2022.3.62f2 project
(hasu-web-reader's `docs/campus.md`; this repo's `docs/campus-roadmap.md`, M12). It loads the game's own iOS
asset bundles at run time from a local dump: no game data is in this repo or in git.

It works next to a checkout of hasu-web-reader (`HASU_WEB_READER`, default `~/github/hasu-web-reader`), which holds the
game dump, the bundle index, the asset store and the Mac's heavy-job lock; the campus data is this repo's `data/campus/`
(`HASU_CAMPUS_DATA` points elsewhere). Moved here from hasu-web-reader's
`unity/CampusWalk` on 2026-12-22, with its history.

## Setting up

1. Unity **2022.3.62f2** (the version that loads the game's bundles; `.inspect-tmp/unity-2022.3.62f2/` has one).
2. **MagicaCloth 2** (Asset Store, paid; the game's cloth): import your own copy so it lands in `Assets/MagicaCloth2/`
   (git-ignored, never commit it). Without it the costumes load with their cloth as missing scripts.
3. From this repo's root, with hasu-web-reader's dump (`data-inspect/ios-full`) and bundle index (`.inspect-tmp/ios_index.jsonl`):
   - `uv run tools/make_manifest.py`: which bundles to load → `campus_manifest.json`
   - `uv run --with numpy --with brotli python -I tools/make_collision.py`: the campus's collision
     mesh from our stage 38 export → `Local/campus_collision.bin` (the game's own meshes are unreadable to scripts)
4. Open this folder in Unity, open `Assets/Campus/Campus.unity` (or menu **Campus ▸ Make the scene**), press Play.

**Controls**: WASD or the arrow keys (keys run, Shift walks), drag with a mouse button to turn the view, the wheel zooms.

## What's in it (2026-12-22)

- Stage 38 as the game ships it (its own shaders), on a collision mesh made from our export, two-sided.
- Kaho (`playerCostume` on the Campus object) walking and running on story motions' own loops (`CampusMember`, since
  2026-12-23): Kaho's 歩く (`mot_00_40420@l`, 105-ep12-part13, 2.73 s) and 走る (`mot_00_01280@l`, 1.53 s), two gait
  cycles each, which walk and run in place and close without a seam. Each is sampled once: its hips travel (none on
  these) is taken back out every frame, and how fast her planted foot slides back is her speed (0.58 m/s walking,
  2.87 m/s running on Kaho); her hips are kept over her from the pose itself, but for each gait's sway. The walk and run keep
  in step by their cycles, and she blends between standing, walking and running linearly over 0.4 s. After a change to
the motions (`MOTIONS` in `tools/make_manifest.py`), run `make_manifest.py` again. Before, the gaits
  were one stride each cut from the walk-out and run-out motions (the browser's `gait.ts`): their ends didn't meet,
  so each loop jumped back at its seam (the run's by 9 times a normal frame's pose change), the walk surged over her
  feet as its travel was taken out evenly, and the run went 1.53 m/s. The game's MagicaCloth on her uniform; a
  CharacterController (0.3 m steps) and a follow camera.
- The Buds' other members standing in their uniforms and standing motions at the browser's spots
  (`public/data/campus/npcs.json`), each on the nearest open floor.

- Faces, blink, helper bones and face bones (2026-12-22), the game's scripts that load missing here, ported from the
  browser's ports and run after the pose, before MagicaCloth (`CampusMember.LateUpdate`):
  - `Assets/Campus/GameScripts` is an assembly named `Core`, as the game's MonoScripts name it (the way MagicaCloth's
    `MagicaClothV2` binds), with the field layouts of the game's `FaceBonesCopier`, `SubBoneController`,
    `BonePairDefinitionMaster` and their types from dump.cs. The prefab's own serialized data binds to them: the face
    rig's bones, the 42 helper rules and their rest pose (on all eight uniforms it equals the bones' rest: 0.000°, 0.00 mm).
  - `SubBones` (`src/engine/subBoneController.ts`), `FaceBones` (`faceBonesCopier.ts`), `FaceRig` (`src/live/face.ts`:
    the normal expression), its data read at run time from the local store
    (`live/face/<costume>_face.json`, `AssetStore`); every shape it names is on the meshes (63 to 140 per member).
  - The helpers call Unity's own `Quaternion.SlerpUnclamped`, as the game's `TwistSubBone` does: for the rolls'
    negative magnifications it isn't a slerp, so the browser's rolls differ (#428).
  - The blink is the game's rule off a stream, as the browser has it since hasu-web-reader#460 (`storyBlink.ts`): story
    mode's, on each member's EmotionData (`3d/emotions/emotion_<name>.json`, from the local store): every
    `BlinkInterval` s (5 s for Kaho, 6 s Sayaka, 7 s Kozue, 8 s Tsuzuri), the eyelids close linearly, stay shut and snap
    open, on expressions that allow blinking. A live costume's own `AutoBlink` has no timer (it blinks only on a
    stream's switch packets).

Not yet: talking, the minimap, building members near you only, the show's lighting (its timeline's own tracks don't
load). The sky dome draws with URP's Unlit and its own texture for now: its Shader Graph has no variant for this
project's renderer settings.

## Checking it

`Assets/Campus/Tests/CampusWalkTest.cs` drives her with a scripted stick and writes pictures to `out/`. Run Unity
through `tools/run_unity.mjs`: it waits for the Mac's heavy lock (`scripts/heavy_lock.mjs`: one heavy job at a time,
Unity or headless Chrome, across every session and agent), then runs this project in batch mode:

    node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusWalkTest \
      -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"

(Absolute paths: Unity resolves a relative `-testResults` inside the project.)

`CampusFaceTest` checks the faces and helper
bones: what bound per member, the blink's times, Kaho's face open, half-closed and closed, her run's @a at 1.5 s with the
helper bones driven and as the prefab has them (body, elbow, knee, shoulder), and every helper's local transform
(`out/unity_subbones.json`). Against the browser's in the same pose (characters.html, `window.__characterStage`): with
Unity's own input rotations, the browser's solver gives every helper within 0.026° but the left upper-arm rolls (#428);
the helpers differ more (median 0.5–0.9°, at most 4.9°) because the input bones do (0.6–4.9°: Unity's humanoid
retargeting against the browser's port of it).

`run_unity.mjs` gives each project its own `TMPDIR`: Unity compiles through Roslyn's shared compiler server, whose
socket is in `$TMPDIR` under one name for every Unity from this install, so a compile could go to a server another
session's Unity had started, in that session's sandbox, and fail to write this project's `Library` ("Access … denied").

A Unity project opens in one process at a time: working in another worktree, give it its own copy (its `Library/`
can be copied from here with `rsync -a` to skip the first import, and `Assets/MagicaCloth2/` copied too). If a batch
compile then fails with "Cannot open … `Library/Bee/artifacts/…/HasuCampus.dll` for writing … denied", delete the
copied `HasuCampus.*` there: files the editor wrote (with `com.apple.provenance`) could be read but not rewritten by
the batch run's compiler (2026-12-23).

It prints `CAMPUS` lines: how far she went, the gaits' speeds, how far her hips get ahead of her, how far her pose
moves per frame (a seam or a hard blend shows as a maximum well over the median: the run must stay under twice it),
where the hedge stopped her.
Renders from a Claude session need the Metal shader cache warmed once (memory `unity-oracle`).
