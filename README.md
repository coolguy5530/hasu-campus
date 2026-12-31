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
player: school scenes only, her own spot's places first; each marked `at` the outdoor campus place it happens at in
the story, where it is one, and with `meet`, two of the pair's exchanges at each such place, for the Unity walk's
meetings). `--site` also copies them into that worktree's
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
   - `uv run tools/make_manifest.py` lists the bundles in `campus_manifest.json` for stage 38, eleven rooms,
     the members' exported costumes, motions, both outdoor sets, the council room, both halls, and M4's places: the
     music halls' dated versions, the With×MEETS club room and studio, eight story sets behind doors (the lesson room among them) and the
     story's courtyard and gate sets laid on the campus (six versions); the six
     off-campus Fes×LIVE venues (M17e); and the recorded concerts' costumes, props and timelines (about 650 groups, 7 MB).
     Rerun all three setup commands after pulling a change that adds places.
   - `uv run --with numpy --with brotli python -I tools/make_collision.py`: each place's collision
     mesh from our exports of stage 38, the rooms, both halls, M4's places and the off-campus venues →
     `Local/collision_<id>.bin` (the game's own meshes are unreadable to scripts; missing GLBs in the local store are
     skipped with a warning), and the campus's cuts for the story ground (`collision_38_base`, `collision_38_gate`, `collision_38_under` and
     each courtyard and gate set's `collision_<id>_campus`, and the gate sets' ground cut off the courtyard's,
     `ground_<id>.bin`; without them the campus is stage 38 alone), and beside each what its collider leaves out that's
     drawn, which only the talks' story cameras see, `occluders_<id>.bin` (the light strings, glows and laid sets' leaves:
     rerun it if a talk's camera looks through them)
   - `uv run --with pillow --with fonttools --with brotli python -I tools/make_ui_assets.py`: the
     story's face icons as PNGs → `Local/charaicon/`, the costume and place thumbnails for the wardrobe's and the
     places' cards as JPEGs → `Local/costume-thumb/`, `Local/room-thumb/` (the store's are WebP, which Unity can't decode), and the
     site's web cuts of Klee One as TTFs → `Local/fonts/` (the store's are woff2, which Unity's FreeType can't open;
     used only without the whole font, next). Run it again for the school hall, dorm hall and council room cards, and M4's places' cards.
     It also writes the tea's story background as a PNG → `Local/story_bg/`, its card, and its sound effects as Ogg
     Vorbis → `Local/sound/` (ffmpeg; the store's are WebM, which Unity can't play).
   - `uv run python -I tools/make_talk_voices.py`: the talks' voices (every clip `data/campus/` names) as Ogg Vorbis →
     `Local/voice/` (ffmpeg, about 25 s, 107 MB; the store's are WebM). Run it again after `make_campus_npcs.py`.
   - `python3 -I tools/make_lake.py`: the lake for the fishing, from the private backup of the 蓮を散歩 mirror
     (`~/.cache/hasu-campus/site-mirror-backup/`) → `Local/lake.bin` (never committed: not the game's, and not ours)
   - `python3 -I tools/make_bgp.py`: the Bloom Garden Party's field stage and festival, from the same backup →
     `Local/bgp.bin` (never committed; without it the switch has no field stage)
   - `uv run --with UnityPy==1.25.4 python -I tools/make_game_fonts.py`: the game's own fonts, whole, from the client
     APK (hasu-web-reader's `.inspect-tmp/llll-alfa/dl/*.apk`, or `--apk`) → `Local/fonts/`: Klee One SemiBold (the
     message window), Poppins Medium, Regular and Light and Noto Sans JP Medium (the HUD's UI faces); with `--rodin`
     also FOT-RODIN Pro B and EB (the game's rhythm-game face, the minigames' HUD's: "The fonts", below).
     FOT-RODIN Pro is a commercial Fontworks font, not open source like the others: like the bundles it stays in the
     git-ignored `Local/fonts/`, never committed and never uploaded, except drawn into a picture or a video.
   - `uv run --with UnityPy==1.25.4 python -I tools/make_hud_assets.py`: the minigames' HUD art, the game's own rhythm-game
     HUD and result screen from the client APK's built-in data (as `make_game_fonts.py`'s) → `Local/hud/`: its score and
     combo digits, its judgement words (PERFECT, GOOD, MISS), its ring gauges and clock icon, its rank hexagon, its RESULT
     letters, its speech bubble and its glossy square button (the key caps), with their nine-slice borders in
     `borders.json`. Never committed (game data), like the fonts.
   - `uv run --with numpy python -I tools/make_live_audio.py fes-20251228 fes-20231030 fes-20231030-2 fes-20231228 fes-20240229 fes-20240328 fes-20241028 fes-20241028-2 fes-20250330 fes-20250430 fes-20250629 fes-20251031 fes-20260330 fes-20231129 fes-20240131 fes-20240429 fes-20240731 fes-20250126 fes-20250126-2 fes-20250829`:
     each song of The Buds after Snowmelt (M17a), of the 1st music hall's four concerts (M17d), of the 2nd's eight
     (M17c) and of the off-campus venues' seven (M17e) cut from the show's `audio.m4a` in the local live store into
     `~/.cache/hasu-campus/live/<live>/<timeline>.ogg` (a timeline a show sings more than once, 竜胆祭's Dream Believers,
     the exhibition's four on one: `<timeline>_<its start's second>.ogg`; ffmpeg; never committed or uploaded), with a 20 s
     reference of each song's start decoded straight from the show's audio beside it (`.ref.f32`, for `CampusBudsTest`,
     `CampusHallConcertTest`, `CampusHall2ConcertTest` and `CampusVenuesTest`). Without a song's Ogg, that song refuses
     to start.
   - For the checks only: `node --experimental-transform-types tools/live_reference.mjs <live>` (once for each of the five
     above, for fes-20251031 and fes-20260330, and for the off-campus seven) runs hasu-web-reader's own live viewer parsers and solver (its `src/live` at `origin/main`, read with
     `git show`, copied to a scratch folder) on the same chunks and writes what they give to
     `out/live-reference/<live>.json` (git-ignored), which `LiveChunksTest`, `CampusBudsTest`,
     `CampusHallConcertTest`, `CampusHall2ConcertTest` and `CampusVenuesTest` compare against.
   - `uv run --with UnityPy==1.25.4 python -I tools/make_dmx_forms.py`: the moving lights' waveforms (the game's
     `XmlExportedForms`, read from the client APK as `make_game_fonts.py` reads it) → `Local/dmx_forms.json` (never
     committed). Without it the concert's songs play on the venue's own materials and the bar's chip says so (M17b).
   - For the checks only: `node --experimental-transform-types tools/lighting_reference.mjs [live]` runs hasu-web-reader's
     own `stageLighting.ts`, `dmx.ts` and `lightLookAt.ts` (read with `git show`, as above) on the concert's exported
     lighting at fixed times of every timeline → `out/live-reference/<live>-lighting.json` (The Buds' by default; also
     fes-20251031 and fes-20260330), which `CampusBudsLightingTest`, `CampusHall2LightingTest` and
     `CampusHall2ConcertTest` compare against.
4. Open this folder in Unity, open `Assets/Campus/Campus.unity` (or menu **Campus ▸ Make the scene**), press Play.

**Controls**: WASD or the arrow keys (keys run, Shift walks), drag with a mouse button to turn the view, the wheel zooms.
Near a member, **E** (or the Talk button) talks to her; Space, Enter or a click for her next line, Esc or Bye to close.
**C** (or Characters) picks who you walk as; **B** (or the Crowd pill on the campus) toggles The Buds' crowd on the
gate road. **P** (or **M**, or a click on the minimap): Places, a map of the campus from above with a node at each door
(the halls' in the season's version) and the members' faces where they walk; click a node to go there. The school hall, the dorm hall and the
club room open their own floor plans (drawn from their collision meshes), with a node at each door, the members' rooms
by their faces. Beside the map: the place under the pointer, and every place on the map in a list, with the off-campus
Fes×LIVE venues under it; W/S and A/D move, Enter goes, Esc backs out to the campus and closes, T or its button the
season / date. It opens on the building she's in, her arrow where she is. **T**: the season / date (which versions of
the music halls and the story's sets load, and the story's courtyard and gate on the campus; December and February keep
stage 38's snow, the other months green it, March and April with cherry blossom). At the
foot of its list, **Bloom Garden Party** turns that event's dressing on or off: on (as it starts), the 2nd music hall is
八重咲ステージ2603 (39) in every month and the field stage stands on the sports field; off, the 2nd hall follows the
month (March's is the undecorated hall) and there's no field stage, festival, nor Hana Sakeba on it. **K** (or a click on the clock chip below the minimap): the time of day (the 64-minute
auto cycle, Morning / Lunch / After school / Night pinned, or pause/resume): the campus is lit as morning, day, dusk or
the game's own night, and the story's courtyard and gate take that hour's versions (the campus reloads where she stands). In her own room, E by her wardrobe (or F
anywhere in it, for now): her outfits. In a list, the arrow keys and Enter, or a click; Esc closes it.

**Walking indoors**. From the main gate, follow the road and go around the right side of the concert stage.
Climb the steps behind it and face the school. Use **E** or click the prompt at the glass doors.

- **Right doors · School hall** — Walk along the hall to the door on the left marked 生徒会室, beside the noticeboard and desk.
- **Left doors · Dorm hall** — Follow the red carpet past the labelled doors to the eleven members' rooms.
- **Going back** — Step up to the room door and press **E**. Follow the hall to the stairs and press **E** again to get outside.
  **P** still offers direct travel, including both halls.
- **M4's doors** — Coloured discs on the floor: on the campus, the two music halls and the club room (on the lit
  campus's edge towards each building); in the school hall, the hall, the classroom and
  the rooftop; in the dorm hall, the lounge and the bath; in the club room, the lesson room, the studio and the story's
  club room. A white disc goes back.

Stage 38 has no dorm building. The [connections between the game's sets](docs/data-not-from-the-dump.md) are ours.

**One campus** (2026-12-28). The campus is stage 38 with the story's own courtyard (中庭: the plaza in front of the school,
ppadv139/153/154) and gate (ppadv164/165/166) laid on it in the season's versions (`CampusStoryGround`), where they
[fit stage 38's geometry](docs/data-not-from-the-dump.md); at Halloween and in December the gate is stage 38's own. A day
or evening courtyard brings its sky; the campus's shows play on stage 38 as it was.

**Bloom Garden Party** is on the running track opposite the gym, on the left of Places' map (while its switch, under the
season / date's months, is on), with its festival across the campus: stalls along the courtyard, flower arches,
bunting and banners down the avenue from the gate, and fairy lights at night (**K**, Night). Both are the 蓮を散歩
mirror's, from its private backup (`python3 -I tools/make_bgp.py`; [outside the game](docs/data-not-from-the-dump.md));
the Mac app and the web build leave them out for now. The short steps beside the middle runway lead up onto it; walk it
to the deck in front of the stage and press **E** to close the curtain, again to open the gold staircase, and once more
to put the opening set back, each at once as the mirror changes them. Come back in front of the stage to change sets.

**The minigames' HUD** is in the game's rhythm-game look (`HudKit`, `MinigameHud`; the user's pick): the plum score pill
with the game's digits and COMBO, the clock pill with [Esc] Leave, its judgement words, its ring gauges and bars, its
speech bubble, and its result screen (RESULT, the rank hexagon, the light panel, NEW RECORD!!), in FOT-RODIN Pro with
outlines. Prompts put the key first as a key cap ("Hold [Space] Reel in"), across the campus too ([E] Make tea); a
tip shows once, at the moment it's wanted. Run `tools/make_hud_assets.py` and `make_game_fonts.py --rodin` for it.

**The minigames' hosts** (M10e): each minigame has a member by its way in who asks you along. Walk up to her and press
**E**: she says two or three lines the first time in a walk (one after), and her last offers the minigame. Its pill,
**Enter** or **E** starts it; **Not now** or **Esc** doesn't (**Space** only reads on). Walking as the host, another
stands in for her. Out of the minigame, you're back in front of her.

**Tea in the club room** (M10a): in the club room (its campus door, or P), Kozue on the right, "Make tea" (or P,
"Tea in the club room"). Hold **Space** to pour, let go to stop in the order's bright band, **A/D** to pick who to serve,
**Space** to serve; six cups make a round, **Space** again or **Esc** back to the club room. Its club room, props,
motions, sounds, cameras and light are the story's (104-ep13-part11, where Kaho brews Kozue a cup); its rules are
[borrowed from two open-source games](docs/data-not-from-the-dump.md). Run `uv run tools/make_manifest.py` and
`tools/make_ui_assets.py` again for its bundles, its sky, its card and its sounds.

**Boxes into Kaho's room** (M10b): in the dorm corridor, Kaho by door10 (Sayaka while you're Kaho), "Help Kaho move in" (or P). **Space** lifts the
next box, **A/D** picks the stack (single boxes left, doubles right), **Space** sets it down when the green marker is
on the stack's centre; fifteen boxes make a round, three misses end it, and a stack that reaches the ceiling is carried
further in. Kaho's room, its boxes, the motions and the sounds are the story's (104-ep1-part17, where Sayaka and
Rurino bring her boxes up); its rules are [borrowed from open-stack-game](docs/data-not-from-the-dump.md).

**Fishing at Lake Hasu** (M10c): Rurino past the far end of the outfield's track (Hime while you're Rurino), "Go fishing" (or P). Wait for the
bite (the rod twitches at a nibble; a press before the bite scares the fish), press **Space** at BITE!, then hold
**Space** to reel in and let go to give line, keeping the line's marker in its bright band till the fish is in; two
minutes a session. The lake is from the
private backup of the 蓮を散歩 mirror (`python3 -I tools/make_lake.py` → `Local/lake.bin`; never committed), the rod,
the fish, the motions and the sounds are the story's (103-ep17-part5, 104-ep6-part4); its rules are
[borrowed](docs/data-not-from-the-dump.md).

**Rafting across Lake Hasu** (M10d): Kosuzu beside Rurino (Sayaka while you're Kosuzu), "Raft across the lake" (or P). **A** and **D**
paddle on the left and right: in turn she goes straight, on one side again and again she tips over (then **Space**
climbs back on), and paddling when spent wears the branch till it snaps. Cross to the far shore against the clock. The lake is the
fishing's; the raft, the branch, the motions and the sounds are the story's (104-ep1-part8); its rules are
[borrowed](docs/data-not-from-the-dump.md).

**Straight to a minigame, for testing**: in the Editor, menu **Campus ▸ Play a minigame ▸** (tea, boxes, fishing or
rafting) presses Play in `Campus.unity` and goes straight to it once the walk is up, its round started, as from Places (P);
picked while playing, it goes there from wherever she is. The Mac app takes `-campus-start <place>` (`tea`, `boxes`,
`fishing`, `rafting`, or any place's id: `03`, `school_hall`…):

    HasuCampus.app/Contents/MacOS/HasuCampus -campus-start tea

Esc leaves for the minigame's host, as ever. The lake's two need `Local/lake.bin`; without it their menu items are
greyed out and the app stays on the gate road (`CampusBootstrap.StartAt`, `Jump`; `CampusStartAtTest`).

**Hikari no Naka de Hana Saite** is at the open-air theater in the lower left of the map. Walk down the
terraces towards the round deck. On the first terrace, front steps or deck, press **E** or click
**Start performance**. The camera follows the song from the terraces to overhead shots, pulls back through
the blue flowers and moves up among the floating pictures. Drag to turn or scroll to zoom. After you let go,
your adjustment eases away and the camera continues on cue. **Esc** or **Leave** asks first: **Enter** or **Leave** restores
the walk and its lens, **Esc** or **Stay** plays on.
The stage is empty: the game has no Hikari dance recording, and the dance reconstructed from the film lives on the
`film-dance` branch, not main (the user, 2026-12-28).
The camera follows [cuts and background motion](docs/campus-roadmap.md#m16--hikari-no-naka-de-hana-saite-music-and-lights-35-53)
from the supplied movie through the amphitheater and the light field. The floating frames that appear during
the gold wave have their own 3D sets. The ending follows the stars, 25 framed views and the sunrise lookout.

Put the 4:48 recording in `Local/hikari.ogg` (Ogg Vorbis) or `~/.cache/hasu-campus/hikari.ogg` to share it
across worktrees. The project copy takes precedence. A different edit may move the cues off the music.
Without the song the walk stays usable and the button explains what is missing.

Optional, for the supplied 1080p cut only, with ffmpeg on PATH:

    uv run --with numpy --with pillow python -I tools/hikari_credits.py /path/to/movie.mkv

This writes the monochrome credit lettering and end marks to `Local/hikari-credits/`. The camera centers
each framed view if those files are absent. The old `hikari-screens` movie clips are no longer used.

Keep the movie and the soundtrack out of Git and public clips.

**Hana Sakeba Yume Kakeru** (M18, #86) is the movie's song on the field stage (the mirror's, #177). Stand on the field
past the middle runway's round end and press **E** or **Start performance** (on the deck E still changes the sets). The camera
follows the song's 110 takes in the supplied movie (10:50.8 to 14:15.5): over the crowd, onto each unit at a runway's round
end, up over the middle runway, behind the stage out to the grandstand. The curtain closes over the opening set and
opens on the staircase at the film's cue, 12:45, and the walk's set comes back afterwards. The sky is the day dome of the
story's school yard set (`ppadv159_schoolyard`) while it plays. Drag and scroll as at Hikari; **Esc** or **Leave**
asks, then returns to the walk. The game has no music, motion or MV for the song. The film's backup dancers and crowd are left out
([approved](docs/data-not-from-the-dump.md)), and the stage is empty: the eleven's dance reconstructed from the film
lives on the `film-dance` branch, not main (the user, 2026-12-28).
Put the song in `Local/hanasakeba.ogg` or `~/.cache/hasu-campus/hanasakeba.ogg`, and rerun
`uv run tools/make_manifest.py` for the sky. `tools/movie/wire.py` draws the stage's outline over a movie frame
through a take's camera, and `tools/movie/solve.py` fits a camera to marked points, without a Unity run. Keep the
movie and its frames out of Git and public clips.

**The Buds after Snowmelt** (M17a, #64) is on its own stage by the school steps, 105期 Fes×LIVE of 2025-12-28 played
from its recording. Walk up the gate road to the front block of the crowd's seats, right before the stage, and press
**E** or **Start performance**, then pick a song: Overture, Otome Anthology, Vital Sign, Garando Flash, Theater
Ikizama or Yuki Mau Sora to Nibyou no Eien. The members on stage are the recording's: their motion, helper bones,
faces, lips, costumes and microphones, at the places the game spawned them, to each song's own cut of the show's audio.
Their walking copies on the campus are hidden while it plays; she stays where she stands, one of the crowd, even in a
song her recorded self sings (playing as Kaho, there are two Kahos: one on stage, you in the crowd). The crowd
on the gate road shows and plays the show's own penlight colours and moves. Each song plays its own timeline from the
game's bundles on the stage (M17b, #65): the lighting of the venue and of the members, the moving lights with their
beams, floor pools and gobos, the follow spots on the singers, the snow, and the projection on the school building.
While the members load, "Getting ready…" shows in the middle of the screen. The song starts with you walking among
the crowd (the user, 2026-12-29). **G** (or the bar's button) goes to the show's view: the song's own cameras, as the
game cut them, then (**V**) the game's Arena and Stand cameras, which a drag turns and the wheel zooms, within the
game's limits, and which stay where you leave them. **G** again goes back to walking. **Esc** (or **Leave**) asks first:
**Enter** or **Leave** leaves, **Esc** or **Stay** plays on. The end of the song or leaving puts her back where she
stood. **N** and **R** play the next song or this one again.
Run `tools/make_manifest.py` again for the concert's costumes, props and timelines, `tools/make_live_audio.py` for its
songs and `tools/make_dmx_forms.py` for its lights' waveforms.

How a song's timeline plays (`SongStage`): the prefab's directors run by hand at the song's time; Unity's own tracks
play natively (the sub-timelines, the camera rigs, gobos, snow and screens), the venue's tracks bound by name as the
game binds them. The game's own tracks (renderer, avatar, lighting console, follow spot, song camera and video tracks)
load as field-only stubs from `dump.cs` (`Assets/Campus/GameScripts/Timeline/`, `Dmx/`; they do nothing on their own,
so stage 38's fixtures stay as they were while you walk) and our code mixes them, ported from hasu-web-reader's viewer:
`TimelineLighting`, `DmxConsole` (the game's own BeamCylinder and BeamDecal shaders on its own fixtures), `LightAim`,
`SongCamera`, `SongScreens`, and `StageLightPasses` (the game renderer's passes for the beams, pools and member gobos,
which URP's own renderer doesn't draw). Left out: the paid Volumetric Light Beam variant (its moments play on the game's
cones) and the lens flares. Leave, Esc, the next song or a failure put every material, light, transform and object of
the venue back as it was.

**The 1st music hall's concerts** (M17d, #67): the four 103期 Fes×LIVEs held in the hall, each from its recording in
the version of the hall it was held in: 10月度 第1部 (2023-10-30, the Halloween hall, 19: Runway, Trick & Cute,
Identity, Take It Over, Sugao no Pixel, Dream Believers), 10月度 第2部 (the same day, the autumn hall, 18: Nonfiction
Hero Show, KNOT, Senpen Banka; its timelines name a stage 20 that isn't in the game, so 18, as the browser's viewer),
12月度 (2023-12-28, the projection-mapping hall, 22: On your mark, Identity, Sparkly Spot, Reflection in the mirror,
Link to the FUTURE) and 2月度 (2024-02-29, the winter hall, 25: Overture, Happy Shijou Shugi!, Pleasure Feather,
Colorfulness, Trick & Cute, Dream Believers). In any version of the hall, walk down off the stage onto the floor in
front of it, where the hall's own audience figures stand, and press **E** or **Start performance**: the list has all
four. One held in another version reloads the hall in that version (you stay where you stood, and the season / date
setting stays as it was), and the season's version comes back when the song ends or you leave. The views, **V**, **G**,
**N**, **R** and **Esc** are as at The Buds' stage. None of the four has song lighting or crowd tracks in the data, so
the hall keeps its own materials, its audience figures stand still, and the bar's chip says so. The 2023 recordings
carry each limb's twist as the game showed it; their performers are posed through their costume's Avatar rebuilt to keep
it (`LivePerformer.TwistKept`), as the browser's solver skips Unity's twist distribution for them (for these four it
changes nothing: their costumes keep 1, 0, 1, 0 and their forearms and shins carry no roll). Where a recording
has a gap the performers hold their last frame under "No recording here" (no song has one). Run
`tools/make_manifest.py` again for the concerts' costumes and props, and `tools/make_live_audio.py` for their songs.

**The 2nd music hall's concerts** (M17c, #66): the eight Fes×LIVEs held in 八重咲ステージ, each from its recording in
the version of the hall its index names: on 26, the undecorated hall, 103期3月度 (2024-03-28), AUTUMN LINKED CARNIVAL
第1部 and 第2部 (2024-10-28) and 蓮華祭 (2025-03-30); 105期OPENING！ (2025-04-30) on 33; 撫子祭 (2025-06-29) on 35; 竜胆祭
(2025-10-31) on 37; Bloom Garden Party (2026-03-30, eleven members; not the field stage of M14) on 39. In any version of
the hall, walk down to the floor right before the stage, the crowd's front block, and press **E** or **Start
performance**: the list has all eight, and one held in another version reloads the hall in it (you stay where you stood,
the season / date stays, and the season's version comes back after), as in the 1st hall. This also reaches stage 26's
four, which fall in months the season picker resolves to 37 (October) or, with Bloom Garden Party on, 39 (March). While a song plays, the hall's own crowd
(`3d_stage_NN_audience.json`, the game's seven rigs and 1,819 seats) shows and plays the show's penlights, body colour
and moves. 竜胆祭 and Bloom Garden Party have their songs' own timelines in the game's bundles, so they play with their
own lighting, moving lights, the hall's laser fans, follow spots, effects and lyric screens, and their song cameras;
their first view is the broadcast's own switcher (**On air**, its `camera.json`: the song cameras, and
the fixed cameras it cut to at each song's start and end), then the song cameras. The other six have no song lighting in
the data: the hall keeps its own materials and the bar's chip says so (the browser borrows partial stand-ins from other
hall stages for 3月度, ALC 第2部 and 撫子祭; they aren't used here). Run `tools/make_manifest.py` again for their
costumes, props and timelines and `tools/make_live_audio.py` for their songs. Inside the halls the campus's members
aren't loaded, so there are no walking copies to hide.

**The off-campus Fes×LIVE venues** (M17e, #68): the seven concerts held away from the school, each at the game's own
stage scene for its venue: 103期11月度 (2023-11-29) at Kanazawa Castle Park (21), 103期1月度 (2024-01-31) at the
prefectural library (23), 104期OPENING！ (2024-04-29) on Mt. Utatsu (04), TWINKLE STAR FESTIVAL!! (2024-07-31) at
Kanazawa Station's east plaza (02), the Love Live! play-off (2025-01-26, eleven members) and its exhibition (the same
day) in the dome (30), and A Day in Summer Light (2025-08-29) on Tokumitsu beach (36). Places (**P**) lists
the six beside the campus's map, under **Off campus · Fes×LIVE venues**, and each loads its stage scene (no spot on the
campus leads there). She arrives behind the audience facing the stage; walk forward to the audience in front of it (where the
scene's own audience figures stand, or the crowd's block before the stage at the dome and the beach) and press **E** or
**Start performance** (the dome lists its two concerts first). The views, **V**, **G**, **N**, **R** and **Esc** are as
in the halls. None of the seven has song lighting in the data, so each venue keeps its own materials and the bar's chip
says so; the dome's LED screens, which the browser rebuilds from the broadcast for its beta, aren't drawn (the chip says
that too), and its post-show dressing, which the browser shows only in the exhibition's AFTER talk, is hidden. The dome
and the beach have crowd layouts: their crowds show while a song plays, in their own colours (the concerts have no crowd
tracks of their own) with the operator's reactions; the other four have none, so their own audience figures stand as
the scene has them. A white **Back to the campus** disc stands behind where she arrives, and Places' **Campus** works
too: both take her back to where she left the campus. Run `tools/make_manifest.py`, `make_collision.py` and
`make_ui_assets.py` again for the venues, and `tools/make_live_audio.py` for their songs.

**Performances in general** (M17.0, #63): Hikari is the first show on a shared framework that M17's recorded
concerts plug into. A place registers its venues as it loads (`PerformanceVenues`: a place, a volume to stand in and
its shows; the campus registers Hikari's at the amphitheater) and drops them when it's unloaded. In reach of one, E
hands the walk to `PerformanceSession`: it locks the walk (the follow camera off, her held and hidden, the living
campus frozen; a show she may walk in starts with her walking among its crowd instead, the user, 2026-12-29), hides the show's performers among the members walking about and turns the crowd on where the show asks
(`CampusCrowd.SetPerformanceActive`), runs the song's track as the clock, lets the audience drag and scroll with the
ease back, and on the song's end, a failure, or Leave or Esc once its question is answered ("Leave the performance?":
Enter or Leave; Esc or Stay plays on) gives back the camera's pose and lens, her, her outfit and
the members, after the show has taken down its song and unloaded what it loaded (`IPerformanceShow.End` and `Unload`).
A show (`IPerformanceShow`) brings its songs, its camera and what it draws, any views to switch (V) and whether the
audience may walk in its crowd (G; the session gives her the walk back and puts her where she stood on leaving). Where a venue has several shows or a show
several songs, the walk's menu picks first; such a show's bar gets **Replay** (R) and **Next song** (N). The bar's
title, subtitle and note chip ("No song lighting in the data") are the song's. `PerformanceAudio` plays a segment of a
file (from a start, for a length) and streams files over 8 MB (a concert's recording) instead of decoding them
whole. A show that loads as it starts says so (`Preparing`): the clock waits for it, "Getting ready…" in the middle of the
screen (up to two minutes, then it fails). Hikari has one song and no crowd, so there's no picker and no Replay, and nothing to prepare: its `End` takes
down the set's show look and then the field. It hides no members, and hiding them (M17's D8) waits for the user.

## Building the Mac app

A macOS app to run and test locally, without Unity open (the user, 2026-12-26; hosting and sharing it come later).
After the setup above (all of it but `make_lake.py`, `make_bgp.py`, `--rodin` and the Hikari / Hana Sakeba files, which the app leaves
out), with the sandbox off as for any Unity run:

    node tools/build_mac.mjs
    open out/build/HasuCampus.app

`HasuCampus.BuildMac.Build` (also the menu **Campus ▸ Build the Mac app**) builds `Assets/Campus/Campus.unity` as a
Universal macOS player (Apple silicon and Intel, Mono) in `out/build/HasuCampus.app`. A player has only the shaders
something in the build uses, so it adds two kinds to Graphics settings' Always Included Shaders: the shaders the
scripts find by name, and the one Unity built-in shader the game's materials use, `Unlit/Texture` (227 materials).
Without it the dorm corridor's door frames and lamps drew magenta. `build_mac.mjs` first clears Bee's player-build
graph, since Bee otherwise keeps the Burst step's result from the last build.

`tools/package_mac.py` then copies the game data the walk reads into the app's `Contents/Resources/Data/StreamingAssets/`:
- the bundles, with a manifest naming them relative to it;
- `Local/` and `data/campus/`;
- the asset store's crowd, faces, props, emotions and live costumes' avatars;
- from the site: The Buds' recording, the scenes the minigames play, `live_costumes.json` and `stageCameras.json`;
- The Buds' songs, from `~/.cache/hasu-campus/live/`.

That's about 2.8 GB. A player reads only that copy and ignores `HASU_WEB_READER` and the other variables
(`HasuPaths.Packaged`).

The bundles are the game's iOS builds, and a macOS player refuses them: "created for another build target that is not
compatible with this platform. File's Build target is: 9". The editor doesn't check. So the app gets copies re-marked
StandaloneOSX, with the user's OK (2026-12-26):
- Each serialized file's target platform goes from 9 to 2. Everything else stays byte for byte: UnityPy re-reads
  every object unchanged.
- They're packed again with LZ4 and without the game's 2-byte prefix.
- Apple silicon draws their Metal shaders and ASTC textures as the editor does.

The copies are kept in `out/mac-bundles/` and redone only when their source changes (about 40 s for all 8,603). The dump
itself is never written. Everything else is cloned on APFS, so it takes no extra space.

**Santa** (this Mac's, in Lockdown mode, 2026-12-26) kills ad-hoc-signed binaries it has no rule for. It blocks two
of them:
- **The app's executable**. Unity re-signs its copy of the player template's `UnityPlayer` with the bundle sealed in,
  so that hash changes with every build. `package_mac.py` therefore puts the template's own binary back as the
  executable: the same code, signed on its own, SHA-256 `60a542bd…925d` for 2022.3.62f2. One approval of that hash
  covers every build. Until it's approved the app exits at once (137). Swapping it in and adding StreamingAssets
  after Unity signed the app breaks the bundle's seal (`codesign --verify --deep` fails). That doesn't matter here, as
  the app isn't quarantined. A copy for other Macs needs signing again (#114), which changes the hash.
- **Unity's own `MonoBleedingEdge/bin/mono`**, which Burst's AOT step runs. While mono is blocked, `build_mac.mjs`
  builds with `--burst-disable-compilation`, so MagicaCloth's jobs run as plain C#, which is slower.

Unity itself is allowed, by its team ID. `santactl fileinfo <path>` tells whether a binary will run.

The app is game data: it stays in the git-ignored `out/`, never committed or uploaded. Left out, and the packaging
fails if one gets in:
- the 蓮を散歩 mirror's lake (`lake.bin`), so fishing and rafting have no door or menu entry;
- the movies' songs and credits (`hikari*`, `hanasakeba*`), so Hikari and Hana Sakeba say what's
  missing as they do without them in the editor;
- FOT-RODIN, so the minigames' HUD falls back to the game's other faces.

To check a build, `node tools/smoke_mac.mjs` waits for the heavy lock, then runs the app with `-campus-smoke <dir>`
(`CampusSmoke`) and none of the walk's variables set. It walks from the gate, goes to the dorm hall and back, and plays
eight seconds of Otome Anthology from the front block. It writes every frame of the screen, HUD included, as a JPEG at
30 fps, then quits. It exits 1, with `CAMPUS smoke failed` in `out/smoke.log`, in three cases:
- a step fails;
- the song's clock (its audio's) falls behind real time;
- a frame is more than 0.2% Unity's error magenta.

ffmpeg joins the frames into `out/smoke.mp4`. It also logs the cameras and the pipeline, and draws the main camera once
into a texture (`out/smoke-main-camera.jpg`), to tell a broken view from a broken way to the screen.

Two problems it caught (2026-12-26):
- **The HUD's panel cleared the screen**, wiping the 3D view: it cleared for the tests' HUD pictures. It now clears
  only while it draws into a texture.
- **A song timed out** when its performers took more than 30 s to load. `PerformanceAudio`'s deadline now starts at
  its first read.

Like the editor, the app needs its own Metal shader cache warmed from Terminal.app (it's kept per app), and again
after a build adds a shader. From a Claude session before that, it crashes or hangs on a shader not yet cached, with
`monolithic_metal.pcm … Operation not permitted` in the log.

## The web build

The walk in a browser, as a Unity WebGL player (M12w, `docs/campus-roadmap.md`; the user chose it over porting the
features to the site's three.js campus, 2026-12-27). It needs the WebGL editor (below), the Android dump and the setup
above. With the sandbox off:

    uv run --with lz4 tools/make_manifest.py --platform android
    UNITY_EDITOR=~/.cache/hasu-campus/unity-2022.3.62f2-webgl/Unity.app/Contents/MacOS/Unity \
      node tools/run_unity.mjs -quit -buildTarget WebGL -executeMethod HasuCampus.WebGLBuild.Walk -logFile "$PWD/out/web-build.log"
    uv run --with UnityPy==1.25.4 --with lz4 python -I tools/package_web.py
    node tools/web_walk_shots.mjs
    node tools/web_live_shots.mjs     # the concerts, from the archive's real bucket (below)
    node tools/web_fail_shots.mjs stage|member   # a bundle that doesn't load (below)

On the site (hasu-web-reader's beta, `campus-full.html`) it's served from a folder of the bucket's `campus-web/`, the
same layout, through the signer's prefix signature for `campus-web/`: each build in its own `campus-web/<build id>/`
(`web_sync.mjs`, below), and before those, the files at `campus-web/`'s top. The small files go up gzipped
(`gcloud storage cp -Z`: about half the bytes, the JSON a seventh), the bundles and the player as they are; after an
upload hasu-web-reader points the page at the new folder and regenerates the version. Nothing in the player names the
folder: its StreamingAssets URL is the page's `streamingAssetsUrl`, and `HasuPaths.Url` adds the page's query to it.

`HasuCampus.WebGLBuild.Walk` builds a boot scene (`WebBoot`) and `Assets/Campus/Campus.unity` into `Build/CampusWeb`
(git-ignored), with the Mac app's always-included shaders, except URP's `Particles/Simple Lit`. That one compiles with
every keyword (153 MB of the player and most of an hour's build), and only the lake (private, not on the web) uses it.
`tools/package_web.py` then writes the game data into its `StreamingAssets/`, laid out as the Mac app's, so
`HasuPaths` reads it the same way. `web_walk_shots.mjs` serves the build, opens it in headless Chrome, waits for the
walk, walks forward and writes `out/web-walk.mp4` and the page's console.

Built as above, the player isn't compressed (`CampusWeb.wasm`, `.data`, `.framework.js`): Brotli was 78 s of the
player's 79 s in Bee in a build without code changes (2026-12-28), and the page's loader undid it in JavaScript on each
local load. `WEBGL_COMPRESSION=brotli` builds it compressed (`….unityweb`), as the bucket serves it. Each build writes
what it is beside the folder (`Build/CampusWeb.json`: compression, `WEBGL_DEV`, GPU skinning), and `web_sync.mjs`
builds again unless that's a Brotli build with its own switches (it always builds with Brotli). Time the start
(`StartUp`, below) on a Brotli build.

**The bundles** are the game's **Android** builds. The iOS ones carry only Metal shaders; the Android ones also carry
GLES3, which WebGL 2 draws with. `make_manifest.py --platform android` finds them: a bundle's file names (CAB-…) are the
same on both platforms, so each iOS file is swapped for the Android one with the same names (read from its header). The
extracted dump lives outside git, in `~/.cache/hasu-campus/android-dump/` (`llll-assets-android.7z` from
hasu-web-reader's `data-inspect/android-dl/`). Each copy is changed in two ways:
- re-marked WebGL (13 → 20), since a player refuses another platform's bundles, as the Mac app's are re-marked;
- every mesh's vertex data copied from its bundle's `.resS` into the mesh. Streamed vertex data drew as spikes and a
  magenta wash in the player (#123).

The copies are kept in `out/web-bundles/` (2.5 GB for 10,078) and redone only when their source changes.

**The player at run time** (`HasuPaths.Web`):
- `WebBoot` copies the small files the walk reads before its first place into the player's in-memory file system at
  `/hasu`, so the walk reads them as files (`WebFiles`; `files.json` lists every small file with its size, a content hash
  and whether it's lazy or for later). That's 46 MB before gzip (617 files). The places' own collision meshes are
  lazy: `BundleStore` fetches one when its place is first entered.
- **The rest comes once the walk is up** (`package_web.py`'s `LATER`): the talks' voices, the costumes' faces, avatars
  and emotion data, the stages' crowds and the story's scenarios, 162 MB (3,125 files) that the start fetched before (it was 208 MB,
  2026-12-29). `WebFiles.FetchLater` fetches them in the background, eight at once so the members' bundles keep part of
  the line, the emotion data first and the voices last (they're fetched in `files.json`'s order), and logs `[campus] web files: the N for later in at … s`. Whatever needs one before that fetches it first
  (`WebFiles.EnsureAll`, which never fetches a file twice): a costume's or a stage's bundle group brings its files with
  it (`BundleStore`), a voice its line (`CampusVoice`), the council room and the minigames their scenarios. Stage 38's
  crowd stays at the start. A talk in the first seconds can still miss a face its cue names (`StoryEmotion`, logged; the
  live face goes on), and a members' chat paces a line without its voice by `ChatLineSeconds`.
- Every request has a 300 s timeout (UnityWebRequest has
  none, and one stalled request froze the loading), 16 run at once, and a file that fails is tried again; the walk
  doesn't open with one missing. Progress goes to the console as `[campus] loading N% of M MB`, for the page around the
  player (hasu-web-reader's `campus-full.html`).
- **The browser keeps a copy.** Each small file is also written to Unity's `persistentDataPath` (IndexedDB) under its
  hash, and the bundles go through Unity's bundle cache, keyed by their names (content hashes). A later visit loads them
  from there; the browser's own HTTP cache never matches, as the signed URLs change every visit.
- **It loads in a background tab too.** The player's main loop runs on animation frames, which a hidden tab doesn't
  get, so a walk opened in a tab left behind stood still until it was shown. Until the walk is ready, a hidden tab's
  frames come from a `MessageChannel` (`HasuWeb.jslib`), which browsers don't throttle the way they throttle timers. Once
  it's ready, a hidden tab rests again; so does one whose start hasn't ended after 10 minutes (an exception can stop a
  start without a word). `WALK_HIDDEN=1 node tools/web_walk_shots.mjs` loads it behind another tab.
- **The start is timed** (`StartUp`): each step logs `[campus] start: <step> at 41.2 s (+3.1 s)`, on the page's clock
  (seconds since it opened), from the page's own load, the signer's signatures and the player's four files (the
  browser's resource timing) to the walk being ready. The small files say where they came from (already there, the
  browser's copy or fetched, with MB and seconds), each bundle group that took a while says how long and what it
  downloaded, and the tab going to the background and back is logged. Steps stop once the walk is ready.
  `web_walk_shots.mjs` keeps them in its numbers (`startUp` in `out/web-walk-check.json`). A local run reads at
  85–100 MB/s, which hides what the start downloads: `WALK_MBPS=50` caps the page at 50 Mbit/s (DevTools' emulation, all
  downloads together, the small files gzipped as the bucket holds them), `WALK_BUILD=<folder>` plays another build (one
  kept from before a change) and `WALK_LATER=1` waits for the files for later. The local server speaks HTTP/1.1, six
  requests at a time, so `WALK_LATENCY` there costs the small files far more than the CDN's HTTP/2 does: time a start
  by bandwidth.
- `BundleStore` fetches the bundles from their URLs, trying each twice (a fetch now and then fails with "Unknown
  Error"). Before a scene opens, it loads the assets of the scene's other bundles: a scene from the game's bundles
  otherwise never finishes opening in the player, its objects waiting on data read in the background (#119).
- **The members near her** are built three at a time, nearest first (one at a time on the Mac, from files). A campus
  costume is 74–214 bundles, so one member after another left those nearby missing for a minute or more, though the
  minimap showed them all along. A member whose costume didn't load is tried again 20 s later, up to three times in all.
- **A bundle that still fails leaves its whole group unloaded** (`[campus] <group>: N of its M bundles didn't load`).
  Opened with pieces missing, the campus drew with its ground and buildings gone, and a member whose costume half loaded
  was never built while her pin stayed on the map (2026-12-28). Now a place that doesn't load isn't opened: the campus
  stops with "Couldn't load the campus. Reload the page to try again." (its start says `[campus] start failed: …` on the
  console, for the page around the player), and another place goes back to the campus, a member's room too (on the Mac
  that ends the walk, as a missing file would every time). A member whose costume didn't load has no pin on the minimap
  till she's built. `tools/web_fail_shots.mjs` checks both in headless Chrome by blocking a bundle: `stage` one of stage
  38's own (the start should stop with the message), `member [s]` Ginko's costume, unblocked after s seconds (default
  30, between the 20 s retries; she should be built at the next try), into `out/web-fail-<mode>/`.
- `WebShaders` switches the URP asset to per-pixel additional lights with shadows. Every GLES3 variant of the members'
  toon shader was built for those, and the game's live asset's per-vertex setting left the members in shade colour with
  their face layers solid (#123).
- `WebShaders` also gives `HasuCampus/Invisible` (draws nothing) to the materials whose game shader has no GLES3
  programs at all, found both in a bundle's materials and in its prefabs' renderers: the costumes' materials come only
  as their prefab's dependencies, so a pass over the bundle's materials alone missed the eyes' highlight (#137). `package_web.py` finds them in `project/web_shaders.json`; it's one shader, the eyes' highlight,
  `Character/ToonShader_CharacterHighlight`. **So on the web the members' eyes have no highlight.** The Android build
  has it only for Vulkan.

**The concerts** (#139): every Fes×LIVE show plays on the web (The Buds at stage 38, both music halls' twelve, the
off-campus venues' seven), its recording and audio **streamed from the archive's bucket** (`live/<id>/`) as the site's
live viewer streams them, never in the build (`package_web.py` fails if any gets in) nor in git. The page signs each
bucket path for the player: `window.hasuAssetUrl(path)` (`HasuWeb.jslib`, `HasuPaths.AssetUrl`) returns a URL the
browser can GET for a path such as `live/fes-20251228/motion/chunk_0003.bin`, as the site's own `assetUrl` builds one
(the CDN, the directory's `v`, the `live/` prefix signature). Without it no concert is offered. `WebLive` writes what it
fetches into the in-memory file system where the Mac reads the local store, so the shows read files as before:
- at the start, after the start-up files, every concert's `index.json` and the lit ones' `camera.json` (23 requests,
  about 0.7 MB decoded): the places list their concerts from them;
- when a song starts, its `expressions.json` and `items.json`, the crowd's tracks where the venue plays them
  (`audience.json` and its timelines), and the motion, helper-bone and lip chunks it spans with one either side
  (`LiveRecording.ChunkRange`; the motion chunks `index.json` lists). The concert bar says "Getting the recording… N%
  (M MB)" meanwhile. They go again when the show is left; the costumes, props, timelines and venues are bundles like any
  other (`BundleStore`).
- **The audio** (`WebAudioTrack`): the concert's whole `audio.m4a` in the browser's own `<audio>` element, from the
  song's start (the browser fetches only what it plays, with range requests), its time the song's clock. Unity's own
  audio can't decode AAC in WebGL, and the Mac's per-song Ogg cuts aren't on the web. The clock is held until the output
  has started, as the site's live viewer holds its own (`src/live/clock.ts`: Chrome's time runs on one buffer, then holds
  while the output starts), then eased onto the audio's time on each fresh sample; it freezes while the audio waits for
  data and fails after 20 s of that (a network's stall, not a disk's 3 s), or if the audio stops before the song's end.
- **The projection on the school building** (The Buds' songs): a WebGL player can't play a `VideoClip`, so `SongScreens`
  plays the archive's export of the same clip, `live/screen/<clip>.mp4`, by URL.
- `tools/web_live_shots.mjs` checks it all in headless Chrome against the real bucket: it serves the build, gets the
  signer's prefix signatures for its page (the signer allows `127.0.0.1`), signs as the site does, and opens the page with
  `livecheck=1`, so `WebLiveCheck` starts a song at stage 38, in each music hall and at the dome, and leaves each. It
  writes the frames, a clip per venue, the console and the download sizes (resource timing) into `out/web-live/<time>/`.
  Each song's audio logs how far the clock read each frame was from the audio's own time (`[campus] audio …`).

**Hikari and Hana Sakeba** aren't playable on the web: their music is private (never in the build), so starting either
says "… music is private, so it isn't on the web."

Left out on the web: what the Mac app leaves out (the mirror's lake, the movies' media, FOT-RODIN).

**The WebGL editor.** The WebGL module's tools are unsigned, and this Mac's Santa (Lockdown) blocks them until approved.
The editor with the module is a `cp -c` clone of the usual one in `~/.cache/hasu-campus/unity-2022.3.62f2-webgl/`, with
the module's package payload in `PlaybackEngines/WebGLSupport`, so hasu-web-reader's copy is untouched. Approved for a
build (2026-12-27): `python3`, `wasm-ld`, `llvm-ar`, `llvm-nm`, `wasm-opt`, `wasm-emscripten-finalize`, `wasm-metadce`,
`brotli` and the editor's `il2cpp`. A development build also needs `llvm-objcopy`, so the stack diagnostics use a release
build with embedded symbols (`WEBGL_DEV=1`).

**Keeping the site's copy in step** (#138). `tools/web_sync.mjs` runs with the sandbox off, in a worktree kept for
the web build (`.claude/worktrees/web-sync`), with `--at origin/main`. A build leaves the Library on WebGL, and a
play-mode run on the Mac then reimports everything. The editor is the WebGL one above (`WEBGL_EDITOR` names another).
After a change merges, the Mac's automatic run (below) does this. By hand it's for a PR's check, or when the user asks.

    node tools/web_sync.mjs --at origin/main   # check the worktree out there, then the plain run below
    node tools/web_sync.mjs              # build if needed, package, check in Chrome, compare with the beta's folder
    node tools/web_sync.mjs --upload <build id> [--no-point]   # once the user has seen the plan and said yes: into a new folder
    node tools/web_sync.mjs --status     # the folder the beta plays, the bucket's folders, the pointer, the versions
    node tools/web_sync.mjs --point <build id>   # check a folder that's up through the CDN, point the beta at it (roll back)
    node tools/web_sync.mjs --remove-old # remove the build folders but the newest 3, the beta's and its rollback
    node tools/web_sync.mjs [--upload | --remove-old] --dry-run   # what the plan, the upload or the removal would do, nothing written

**The automatic run** (#188, the user, 2026-12-29). `tools/web_sync_auto.mjs` is a launchd agent that makes a pass
every 15 minutes:

    node tools/web_sync_auto.mjs --install     # once, from Terminal.app, in the main checkout (whose copy it runs)
    node tools/web_sync_auto.mjs --status      # the last run: its main, build, checks, upload, what it removed, its log
    node tools/web_sync_auto.mjs --now         # a pass now, without waiting out the 3 hours
    node tools/web_sync_auto.mjs --uninstall

A pass starts a run when all of these hold:
- `origin/main` has moved past the last main a run took;
- the last run started 3 hours ago or more (`WEB_SYNC_EVERY_H`);
- no Unity run waits in the heavy lock's line (it gives way for up to an hour, then joins the line: three were waiting
  at 21:00 PT on 2026-12-29);
- no other `web_sync` run has the worktree.

The run does `--at <that main>`, then, if the check passed, `--upload <build id> --no-point` and `--remove-old`.

Why batched and on the Mac, not on every PR:
- the build needs the game's bundles (git-ignored, only on the Mac) and Unity with its license;
- a self-hosted runner on this public repo would let fork PRs run code on the Mac;
- each run holds a Unity place for its build and the Mac for its Chrome check (454 s to load).

Merges come in bursts (7 between 14:21 and 20:15 PT on 2026-12-29), so only the newest main is built.

The upload leaves the beta as it is: **pointing it at the new build waits for the user's OK** (`--point <build id>`;
the user, 2026-12-29). A main whose run failed goes again after the 3 hours, and one stopped partway (the Mac restarting) at the next pass,
up to 3 tries in all. The run holds the worktree's lock from its checkout to its last step, so no session's run can
slip in between its steps. `~/.cache/hasu-campus/web-sync-auto/` holds `status.json`, a log per run
(`runs/`, the last 30) and the agent's log. A notification says when a run fails, and when a build is up waiting for
the OK.

**One run at a time in the worktree** (#187). Every form but `--status` takes the worktree's lock, `out/web-sync.lock`
(`tools/web_sync_lock.mjs`): the run's pid, its start time as `ps` gives it, the commit and the session. A second run
exits 3 and says whose run has the worktree; with `WEB_SYNC_WAIT_MIN=<minutes>` it waits for it instead. A lock whose
process is gone (or whose pid another process has now) is cleared. The heavy lock covers only the Unity build. Checking
out, packaging and the Chrome check all ran outside it, and on 2026-12-29 a session checked out `origin/main` in the
worktree while another's run there was packaging `1434714`. So `--at <commit>` does the checkout under the lock and
then runs that commit's own `web_sync.mjs`, which holds the lock on (adding itself to it as its child). A run that waited for the
lock checks out the ref as it is once it has it. Don't check out there by hand. The plan records the commit the run
started at (`head`). A run whose checkout moved meanwhile writes no plan, the plain run removes the last run's plan when
it starts, and `--upload` refuses a plan whose `head` isn't the checkout's. `--upload` takes the plan's build id and
refuses a plan for another build: one written by a later run, not the one the user saw.

The first form:
- rebuilds the player only when its sources changed since its last build (`out/web-sync.json`; `--rebuild` forces it):
  `Assets`, `Packages` and `ProjectSettings`, committed or not, and MagicaCloth 2;
- puts `ProjectSettings` back as committed after a build, which writes its WebGL-only settings there;
- packages the data every time (`make_manifest.py --platform android` first when the iOS manifest is newer);
- runs `web_walk_shots.mjs`;
- compares the build with the folder the beta plays and writes what would go up to `out/web-sync-plan.json`. That's the
  folder the pointer names (below) once hasu-web-reader's `src/campus/full/main.ts` on its `beta` branch reads it, its
  `FOLDER` until then.

It takes `Local/` and the manifest as the checkout has them, as `build_mac.mjs` does.

`run_unity.mjs` warns about a cold Metal cache on every web build. The warning is about the editor's own drawing in the
batch run. The player's shaders are GLES3 and the check draws in Chrome, so unlike a play-mode run it doesn't void the
check (seen on every build so far, each of them checked with no magenta).

`web_walk_shots.mjs` gives numbers rather than pictures to look at (`out/web-walk-check.json`). It reads them from the
start and end pictures:
- the share of Unity's error magenta, counted as `CampusSmoke` counts it (fails above 0.01%; stage 38's purple lights
  aren't counted);
- how much the ground's brightness varies on either side of the member (fails below 4: a flat colour is no ground);
- the sky's brightness.

It also fails on a crash, a stall or an exception.

`--upload` puts the build in a folder of its own, `campus-web/<build id>/` (the build id is the hash `web_sync` already
keeps of the build's files, 12 hex digits, so the same build always goes to the same folder), and **never writes into
the folder the beta plays** (the user, 2026-12-28). It used to upload in place under `campus-web/`. Under the beta's
version the CDN then kept whatever it already had, so until hasu-web-reader regenerated the version and deployed, it
mixed two builds' files: on 2026-12-28 the beta's previous version (`c5ed16f9`), played after #137's upload, crashed on
start (`TypeError … 'apply'` in `mainThreadEM_ASM`, the framework from one build and the wasm from the other). A new
folder is a new path, so no CDN or browser has any of it, and the beta plays its old folder until its page names the new
one.

It fills the new folder in two steps:
1. The files the build shares with the beta's folder are copied inside the bucket (`gcloud storage rsync --no-clobber`, a
   server-side copy that keeps their gzip and MD5), leaving out the build folders when that's `campus-web/`'s top, the
   files the build doesn't have and the ones it uploads anyway (but `files.json`, which says what the copied small files
   hold until the build's own goes up).
2. The rest go up from the build, compared as the plan compares them:
   - the bundles and the player by MD5;
   - the small files by their hash in `files.json`, since the bucket keeps them gzipped and its MD5 is of the gzip
     (re-uploading an unchanged one would give it a new MD5, as gzip's header holds a time);
   - `files.json` last.

An interrupted run goes on where it stopped (if it stopped before `files.json`, every small file goes again).
`--upload` refuses:
- a plan for another build than the id it's given;
- a plan from anything but a commit on origin/main with nothing uncommitted (a PR's plan is for its check);
- a build that changed since its check;
- when it can't read which folder the beta plays.

A build the beta's folder already holds (all its files, the same content) doesn't go up again. Visitors don't download
the unchanged files again after a move either: the player keeps the bundles by name and the small files by hash,
whatever the URL ("The browser keeps a copy" above).

Since hasu-web-reader #753 (2026-12-30) the signer links every file to Cloudflare R2 (`assets.hasu-archive.com`), which
gets the bucket's files from hasu-web-reader's mirror job, `hasu-r2-sync`, every hour. So it first runs that job over the
new folder and waits (`gcloud run jobs execute hasu-r2-sync --args=--prefixes=campus-web/<build id>/ --wait`, as
hasu-web-reader's `update_asset_versions.py` does; there's no skipping it). A check before that gets R2's 404s, and
Cloudflare keeps them under the build's version: `8e77578cbdb1`'s framework and data stayed broken under
`v=8e77578cbdb1` after R2 had them (2026-12-30).

It then plays the new folder through the CDN, versioned by its build id (`WALK_CDN=<build id> WALK_FOLDER=<build id>`):
a new folder has nothing cached under any version. If that passes, it **points the beta at it**:
`campus-web/current.json`, `{"folder": "campus-web/<build id>/", "build": …, "commit": …, "previous": …, "at": …}` (`previous`: the folder it named before), uploaded
`Cache-Control: no-store`, then put on R2 (`--args=--dirs=campus-web`, the files directly in it), where the beta reads it
through the signer's redirect. Cloudflare keeps `campus-web/current.json` at its edge for up to an hour whatever its
`no-store` (its Cache Rules, hasu-web-reader's), so the beta plays a new pointer within the hour, not on its next load.

The pointer is written only if it hasn't changed since the run read it (`--if-generation-match`), so a newer upload or a
rollback from elsewhere isn't undone. A failed check leaves the pointer where it was.

`--point <build id>` does the same for a folder that's up already. First it checks the folder holds that whole build: its
files, read from the bucket, must make that build id, which a folder an upload stopped in doesn't. Then it syncs the
folder onto R2 (not when this checkout's upload synced it; if the job fails, a folder up for two hours goes on, as the
mirror's hourly runs have it), checks it through the CDN, points at it and puts the pointer on R2. Rolling back is
pointing at an older folder.

**The pointer** (the user, 2026-12-28): with it a release needs nothing from hasu-web-reader. Before it, each upload
needed a hasu-web-reader session to name the new folder in `src/campus/full/main.ts`, regenerate the versions and
deploy. The page reads the pointer through the signer, uncached (`fetch(… { cache: "no-store" })`). It can't go through
the CDN, which caches every file for a week whatever its `Cache-Control` (`FORCE_CACHE_ALL`, hasu-web-reader's
docs/asset-server.md). Without a version, the signer sends the request to the bucket itself. The page versions the
folder's files by `build`: a folder is never written again, so its id is a version, and the whole-folder version in
`assetVersionsBeta.ts` no longer matters to the walk. `web_sync` knows the page follows the pointer when `main.ts` on
`beta` declares `const POINTER = "campus-web/current.json"` (a declaration, as it read `const FOLDER`, so a comment
naming the file doesn't count). Then it reads the pointer for the folder the beta plays, and still never uploads into
that one.

Until the page reads it, `--upload` still writes the pointer (nothing reads it yet). Once the pointer names a checked
folder, `out/web-sync-handoff.md` asks a hasu-web-reader session for the switch, once:
1. read the folder from the pointer in `src/campus/full/main.ts`, instead of `const FOLDER`;
2. version the folder's files by `build`, so `"campus-web"` can leave `WHOLE_FOLDERS`;
3. keep the `const POINTER` declaration;
4. deploy the beta.

After the switch, the handoff names no deploy. The folder the pointer named before stays as the rollback, and tabs that
loaded before still read from it. Older folders are only listed, as maybe removable.

**Old folders** go with `--remove-old`, which the automatic run does after each upload (the user, 2026-12-29: "the run
keeps the last few"). Each costs its size in storage, about 3 GB for a copy of everything.
- It keeps the newest 3 folders (`WEB_SYNC_KEEP`), by when their `files.json` went up (an upload puts it last).
- It also keeps the folder the beta plays and the pointer's rollback. That's the folder it named before, `previous` in
  `current.json`, which `--upload` and `--point` write from 2026-12-29.
- Only folders that hold their whole build count (the test `--point` makes). One that doesn't is an upload going on or one
  that stopped, whose `files.json` may be the seed's, copied in first: it stays, and so does `campus-web/`'s top.

Nothing else here deletes from the bucket.

## What's in it (2026-12-22)

- Stage 38 as the game ships it (its own shaders, the sky's included), drawn with the game's Fes×LIVE URP settings
  ("Renderer settings" below), on a collision mesh made from our export, two-sided.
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
- The Buds' other members in their uniforms, starting at the browser's spots (`data/campus/npcs.json`) and walking
  between places on a 4-slot school day (M6, `CampusNavMesh`, `CampusSchedule`, `CampusLiving`; composed, approved,
  `docs/data-not-from-the-dump.md`). A NavMesh is built at run time from stage 38's collision mesh and the outdoor
  stages' colliders (`NavMeshBuilder.UpdateNavMeshDataAsync`, Unity's built-in AI module: no package), while the
  loading screen is up; it's taken down while she's in a room. The day runs 64 minutes: Morning, Lunch, After school and
  Night, 16 minutes each, as the longest trip between two slots' spots is 274 m on the NavMesh (472 s at the walk's
  0.58 m/s; 196 m before the story's courtyard was laid on the campus, whose ground ends in a step at the 2nd music
  hall's car park) and each slot gives at least as long again there. **K** or the clock chip under the minimap pins a slot or
  pauses it. Members near you walk to their next spot on the same story walk as you (`mot_00_40420@l`) with a
  CharacterController, at the walk's own speed on their body; those not built move along their paths at 0.58 m/s, so
  the minimap and building them near you follow them. One blocked twice near her spot (or four times anywhere) stops
  there until her next goal.
- Meetings: each slot pairs the members up at a campus place where the story has exchanges between the two of them.
  Two built members within 2.6 m stop, face each other and go through one of their exchanges from where they are (the
  background or 3D set its lines are at in the story: `data/campus/npcs-<cid>.json`'s `at` and `meet`, from
  `tools/make_campus_npcs.py`), else one of theirs from elsewhere at school (the log says which), then 45 s before
  either chats again, overheard in a chip at the bottom when you're within 10 m. Before its first line the two close to
  the gap their story first stands them at (usually 0.6–1.2 m), one walking the rest of the way (#164). Talking to either ends it, and the other
  walks on. A chat within 18 m of you (12 m on phones, the near LOD) plays as a talk does (#127, `TalkStaging.BeginChat`):
  each line's story motion, expression and commands on both, from where the line is if it comes into range partway, and
  back to standing and their live faces at its end or as it leaves the range; further off they stand. A motion the game
  describes as seated, walking, running or lying isn't played, in talks with you too: she stays as she is (the site's
  words, `make_campus_npcs.py`'s `NOT_STANDING`: a step or two, 一歩 or 二歩, and someone else seated still play). The one in the
  chip is heard, from the speaker, quieter the further you are (silent at 10 m), and her mouth flaps. Its lines move on
  as the reader's auto mode does: once the voice is over, 0.8 s more (none where the next line goes on in the same
  recording), and not before the line's last command (`CampusLiving.LineSeconds`; 3.2 s where a voice's file is
  missing). While the chip shows, **Q** (named on the chip) or a click on it watches the chat through the story's
  cameras (#164, `TalkCamera.Watch`), from the line it's on: the one of the two nearer you holds her place, the other
  steps to her story place, and you stay out of every shot (the turn keeps you out, or you step aside up to 4 m). Its
  lines go on with its own clock, its voice at full loudness. **Q** again, Esc or the chat's end blends back to the
  follow camera, you back where you stood; moving blends back at once. Composed, rows in
  `docs/data-not-from-the-dump.md`. The day waits while a show plays (members stop where they are; a show's performers
  can be hidden until it's over; Hikari hides none).
- Far members cost less: past 18 m (12 m on phones) their MagicaCloth is off and their helper bones and face shapes
  update every 2nd frame, every 4th past 35 m (each threshold with 1.5 m either way before it switches back; the face
  rig follows the body every frame). Members are built within 48 m and freed past 70 m, one at a time
  (`campusStage.ts` NEAR and FAR; 32 and 48 m on phones).
- Talking (`CampusHud`, `CampusTalks`): within 2.4 m of a member, Talk; she turns to you and the camera looks at her
  over your shoulder (`TALK_VIEW`), and her next talk (kept in PlayerPrefs) shows in the story's message window:
  `[name]` over the line, white Klee One with a thin black outline, the reader's English under it, then "Read this
  scene" (the reader on the site at that line) and Bye. Walking as someone with a `data/campus/npcs-<cid>.json`,
  the talks come from it (exchanges between the two of you, each line's speaker named); else from `npcs.json`.
- Each line plays as the story plays it (M5, `TalkStaging`): its cues (`make_campus_npcs.py` `line_cues`, from the
  story's snapshot of the line) put the story's motion and expression on her, and on you in an exchange. A motion that
  starts on the line crossfades in over the game's 0.5 s from the state its playType picks (`@i`, `@a` or `@l`), with
  the breathing layer at the command's weight or 0.2; one she's been in since an earlier line crossfades in where the
  game's skip seeks it (from its command's time); a line's own commands run at their times. Her face is the story's for the talk (`StoryEmotion`, a port of
  `Tecotec.EmotionHandler`: 0.2 s linear transitions, the story's blink), from what the live face drew. When the talk
  ends she goes back to standing over 0.5 s and her face to NORMAL_TUUJO, then the live face draws again (both composed,
  rows in `docs/data-not-from-the-dump.md`).
- Each line's voice plays as it's shown (M5b, `CampusVoice`: `Local/voice/`), only the part of a recording shared by
  several lines that's its own, and stops at the next line or Bye. While it's audible (the reader's gate: the RMS of its
  last 1024 samples over −45.6 dBFS) the speaker's mouth flaps as the story's does (`StoryEmotion.PlayABLip`: Mouth_A
  among 0, 40 and 70 every 0.125 s, closing 0.2 s after); a line's `[キャラ口パク開始]` flaps a mouth without a voice.
  A speaker the story keeps off screen on a line (no expression, so no flap in the game) flaps with NORMAL_TUUJO's lip
  data (composed, a row in `docs/data-not-from-the-dump.md`).
- Each line's tears and blush (M5c, #128): one who cries in the story cries on the walk. Her tears prefab
  (`3d_tears_<cid>`, `StoryTears`) is put on her as the talk starts, and the game's TearsHandler (`TearsHandler`) drives
  its own Animator: the holds on her lower lids, the random streaks and drops, told her expressions and blinks by her
  story face. Its `TearsSettings` and `TearsController` are the game's Assembly-CSharp scripts, so their field stubs are
  in `Assets/Campus/GameScriptsAssemblyCSharp/` (no asmdef). Her blush is set as the game sets it (`FaceFlush`:
  `_SecondaryColor.a` on the face), and nothing shows, as in the game: the costumes' shader ships no variant that
  draws it. After the talk her tears stop and run out (composed, the talk face's row).
- The fonts are the game's own, from the APK's built-in data (`resources.assets`, where each TextMeshPro font's
  source `Font` ships whole; `tools/make_game_fonts.py` → `Local/fonts/`, opened at run time as dynamic SDF fonts; never
  in the project). The message line and name: Klee One SemiBold, whole (the game's `KleeOne-SemiBold SDF`; without it
  the site's web cut of it, else Hiragino). The message window is TextMeshPro, as the game's (#16): a `1920 × 1080` `Expand` uGUI canvas
  on the camera, the line at 52 with the game's line spacing −26 (TextMeshPro's own units, as `StoryUIWindow`'s
  `Message` has it), and the game's `SDF_ADV` outline (face dilate 0.2, black outline 0.2: the white glyph at its
  true weight, the black 0.05 em outside it, as the game's 32 pt / 4 px atlas gives; ours samples 64 pt / 8 px, the
  same ratio). The rest of the HUD takes, part by part, the face the game sets its nearest part in (counted on
  2026-12-25 over the 5.1.0 APK's built-in data, `resources.assets` and the 65 scenes: the font asset of each of
  its 11,170 TextMeshPro and uGUI texts):
  - Poppins Medium (`Poppins-Medium SDF`) for the Latin labels and buttons: the message window's English, hint and
    buttons (as the story window's `AUTO`, `TEXT` and `OFF`), the prompt, the crowd pill, the menus' titles and Close,
    the map's and doors' labels, the English names (the `Member` scene's `CharaNameEngText`), the concert's title and
    time (the Fes×LIVE / With×MEETS archive player's `SeekTimeLabel`).
  - Noto Sans JP Medium (`NotoSansJP-Medium SDF`) for the Japanese under a name or a card, and the notes there:
    the walk-as tiles (`Member`'s `CharaNameText`), the places' and outfits' cards and the lists' rows (the activity
    record's `PartName`, `Member`'s `TxtCardName`). Klee One is kept for the story's own lines (the message window,
    the overheard lines).
  - Poppins Regular for the season / date picker's months (the activity record's `YearText` and `Month`) and Poppins
    Light for the clock chip (the home header's `HeaderClock`).
  - FOT-RODIN Pro B and EB (`FOT-RODINPRO-B SDF`, `-EB SDF`: 3,721 texts) is the face of the game's rhythm-game side
    only: the live HUD (`RhythmGameMain`'s `SCORE`, `VOLTAGE`), song select, decks, cards, training and grade lives,
    and their popups' OK / Cancel (`TPopupLearning…`, `TPopupConfirmDeck…`). The parts the walk is like (the home,
    the story, the activity record, `Member`, settings, the Fes×LIVE / With×MEETS player) have none of it (they are
    Noto Sans JP Medium and Poppins, which have 4,222 and 2,845 texts in all), so the walk itself doesn't use it.
    The minigames' HUD does, being after the rhythm game's (`make_game_fonts.py --rodin`): B for its labels and
    numbers, EB for its key caps, callouts and rank, white with the rhythm HUD's coloured outline outside the face
    (UI Toolkit's own outline straddles the glyph's edge, so `HudKit.HudText` draws the outlined copy under the face).

  The fallbacks are the game's: Poppins (any weight) and Rodin have none of their own and TMP Settings has no global
  list, so a character they lack comes from TMP Settings' default font asset, Noto Sans JP Medium, whose own table is
  [Poppins Medium]; the UI Toolkit faces here fall back on Noto Sans JP Medium the same way. Klee One falls back on
  Noto Sans JP Medium too, but the whole font has every character of `data/campus/` (2026-12-25), so the log names
  any character of the message window that falls back (`font: … has no U+…`). Without the game's fonts the UI
  Toolkit HUD takes Helvetica Neue Medium from the system (and the story's face for the Japanese: Klee One's web cut,
  else Hiragino), and the message window's
  English and buttons the first system UI face (the Mac's Helvetica Neue opens there as its Regular). The rest of the
  HUD is UI Toolkit (`FontAsset.CreateFontAsset(path, …)`). TextMeshPro's Essential
  Resources (its settings and SDF shaders, Unity's package content under the Unity Companion License, Liberation Sans
  under the OFL: no game data) are committed in `Assets/TextMesh Pro/`; **Campus ▸ Import TMP Essentials**
  (`-executeMethod HasuCampus.CampusSceneSetup.ImportTmpEssentials`) brings them back from the package if they go.
- The minimap (`CampusMap`): the campus drawn once from straight above (orthographic, the gate at the bottom, the
  browser's square), 90 m round her, her arrow, the members as the story's face icons in their colours.
- A character menu: walk as any of The Buds' eight in her series-1006 uniform; she takes your place, and whoever you
  were goes back to her spot.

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
  - A story costume's hair and skirt (Sachi's in the council room) are UTJ SpringBone, not MagicaCloth: the game ships
    UnityChan SpringBone 1.1 as `com.unity.animations.springbone`. `Assets/ThirdParty/UnityChanSpringBone` is that
    package's runtime (MIT, pinned, `THIRD_PARTY_NOTICES.md`) under the same assembly name, so the costume's springs
    and colliders bind to it. `CampusMember` steps it after her face, and its cloth LOD turns it off like MagicaCloth.
    The springs collide with her body only, as in the game. A seated member (`CampusMember.Sit`) also gets a seat
    under her skirt, our own addition (`SeatedCloth`, #88): a sphere topped at her body's lowest point under her, so
    Sachi's skirt stops inside the cushion instead of hanging under it. The skirt's own angle limits keep it from lying
    flat. Uniforms' MagicaCloth skirts don't get it yet.

- The members' rooms (M3, `CampusRooms`): the eleven With×MEETS rooms (livelocations 06 花帆 … 34 セラス), each its
  own place: going in unloads stage 38's scene and the bundles only it uses (and frees the members), coming out
  unloads the room and returns her to the hall. In a room she starts about a metre inside its front door, facing in
  (#58). The rooms are closed boxes drawn from inside, so a room has a second, one-sided collider that stops the
  camera only at faces looking at it, and a box at the front door so it doesn't look through the door's wall.
- Her wardrobe in her own room: Megumi's clothes stand (12, `cloth_stand`) and Izumi's clothes on her wall (32,
  `cloth`) are named in their scenes (the others below); within 0.8 m of it, E opens every exported costume of hers
  (hasu-web-reader's `public/data/live_costumes.json`, named as the character viewer's Outfit list names them), and she walks on in
  the one picked (the gaits are humanoid, so they play on any costume; their speeds are measured again on the new
  body), the old costume's bundles unloaded.

- **Student council room (生徒会室)**. The
  [room at warm dusk](docs/campus-roadmap.md#m4-more-places-and-seasons-4) uses the story's furniture
  and reads its layout from hasu-web-reader's `public/data/scenarios/103-ep12-part7.json`.
- A wardrobe in every room: Megumi's and Izumi's named in their scenes; the other nine spots picked by eye with the user
  (2026-12-23): by the clothes or clothes furniture Ginko's, Hime's, Kosuzu's, Tsuzuri's, Kozue's and Rurino's rooms show,
  and by the bed or shelves in Ceras's, Kaho's and Sayaka's, which show none.
- The Buds' crowd on the gate road (`CampusCrowd`, M7 #7): reads `live/crowd/3d_stage_38_audience.json` at run time from
  `AssetStore.Root` and clones Stage 38's 7 base character Animators with two URP instanced shaders
  (`HasuCampus/AudienceBody` and `HasuCampus/AudiencePenlight`). Kept off while roaming (and off by default on phones even
  during performances), zero colliders (walk-through), toggled with **B** or the top-right Crowd pill. Hooks for the
  Stage 38 performance (#34: `SetPerformanceActive`, `SetBodyColor`, `SetPenlightColors`, `TriggerAnimation`) are in
  place. `PerformanceSession` calls `SetPerformanceActive` for a show that asks for the crowd (none does yet: Hikari
  doesn't); the others wait for M17a, so the crowd plays its controller's default state in the venue's own colours.

Not yet: touch controls,
the show's lighting (its timeline's own tracks don't load).

## Renderer settings: the game's Fes×LIVE pipeline

The game draws stage 38 with its Fes×LIVE URP asset, `InspixLiveURPAsset`, so this project's asset and renderer
(`Assets/ProbeURP.asset`, `Assets/ProbeRenderer.asset`) are set to it and its renderer: `Assets/Campus/Editor/GameUrp.cs`
(menu **Campus ▸ Match the game's URP**, or `node tools/run_unity.mjs -quit -executeMethod HasuCampus.GameUrp.Apply`)
sets them and the global settings' rendering layers, and Unity writes the files, the derived `m_Prefilter*` fields
included. Why that asset (5.1.0 `dump.cs` and
`libil2cpp.so`):

- Stage 38 is the venue of one live, 105期 Fes×LIVE 〜The Buds after Snowmelt〜 (2025-12-28, `liveType` 1 in
  hasu-web-reader's `public/data/live_index.json`). The game loads a stage only in the live scene: every call of
  `LiveLocationsRecord.GetStageAssetAddress` is in `LiveSceneControllerLogic` (`FindLocationPaths`, `Initialize`,
  `LoadLocationAssets`), apart from `TimelineUtility.GetStageSceneName`, which only builds a name.
- `LiveSceneControllerLogic.<Initialize>d__12.MoveNext` (RVA 0x4F6ECD4) calls
  `InLiveSettingChanger.SwitchToLiveSceneSetting(param.InGameOption.schoolLive)` (0x4F5B8E0). That sets 30 fps and calls
  `ApplyURPSetting` with `"InspixLiveURPAsset"` when `schoolLive` is `SchoolLive.Fes` (1), else `"WithLiveURPAsset"`
  (string literals 8616 and 14804). `ApplyURPSetting` (0x4F5B994) `Resources.Load`s it into
  `QualitySettings.renderPipeline` (into `GraphicsSettings.renderPipelineAsset` if the quality level has none), and
  `OnDestroy` puts the old one back. Nothing else in the game sets a pipeline asset: both setters are called only there.
- `CameraManager.SetRenderPipelineDefault` (0x4F4E590) sets each live camera's renderer index to −1, the asset's
  default: renderer 0, `FesLiveURPData`.

`UniversalRP-HighQuality` (`globalgamemanagers.assets`, the asset `GraphicsSettings` and every quality level name) is
what the game draws with outside lives, not what's on screen with stage 38.

The assets are decoded from the APK's `assets/bin/Data/data.unity3d`. It has no type trees, so the fields are read in
`dump.cs` order, and every object reads to its last byte. `InspixLiveURPAsset` is `resources.assets` path id 100552;
its renderers are `FesLiveURPData` (100551) and `InspixLiveURPData_UI` (100553, the UI layer only). Compared with
`UniversalRP-HighQuality`, it has:
- depth and opaque textures on
- 3 shadow cascades over 20 m (split 1/3, border 0.0714), and no soft shadows
- additional lights per vertex (at most 2 per object), with no shadows
- dynamic batching on; mixed lighting and terrain holes off

Everything else is the same: HDR, MSAA 2×, the main light per pixel with 2048 shadows, light cookies, the SRP batcher,
light layers off. `FesLiveURPData`'s own settings are here too: forward, no depth priming, depth copied after opaques,
no transparent shadow receiving, and the default stencil state's pass operation Keep, as in all four of the game's
renderers. The global settings are the game's (`UniversalRenderPipelineGlobalSettings`, `globalgamemanagers.assets`
path id 8464): 8 rendering layers, `Light Layer default` and `Light Layer 1`–`7`.

What still differs from the game's renderer:
- **SH**: `m_ShEvalMode` is PerVertex here. The game's is Auto, which URP resolves to PerVertex where
  `SHADER_API_MOBILE` is defined (the game's iOS and Android builds) and to PerPixel on a Mac
  (`PlatformAutoDetect.ShAutoDetect`).
- **Renderer features**: `FesLiveURPData` has nine, all the game's own scripts (assembly `Core`), and none of them is
  here:
  - Four `Inspix.RenderPipeline.CustomRenderObjects`, which are URP's RenderObjects settings plus render-target,
    keyword and raster options. `Avatar` draws layer 21 (`InspixLiveAvatar`) after opaques with the passes
    `UniversalForward`, `Outline` and `SRPDefaultUnlit`. `AvatarStencil` and `AvatarOutlineStencil` (layer 21) and
    `StageStencil` (layer 25, `IgnoreBeamDecal`) write stencil 1 and 2 with raster and blend off.
  - Four `Inspix.RenderPipeline.LowResolutionRenderFeature`: `IgnoreAvatarDecal`, `AvatarOnlyDecal`,
    `IgnoreStageDecal` and `LowResolutionTransparent`. These draw the passes `BeamDecal`, `AvatarMaskedRender`,
    `MirrorBall`, `BeamCylinder` and `LensFlare` at a reduced resolution.
  - One `Inspix.PostProcessing.InspixPostFXRendererFeature`, `NewInspixBloomRenderPassFeature`: the bloom.

  This project has one URP RenderObjects instead, `Outline`. It draws the `Outline` pass on every layer after opaques.
  The game draws that pass only on layer 21, together with `UniversalForward` and `SRPDefaultUnlit`, and adds the
  stencil writes.
- **Layer masks**: the game's renderer draws layers 0, 5, 22 and 25 as opaque (0x2400021) and 0, 1, 5, 21, 22, 25 and
  26 as transparent (0x6600023). It leaves opaque layer 21 to its `Avatar` pass. Here both masks are every layer,
  since those passes aren't here.
- **Light layers**: off in both the game's asset and here. The 8 layer names come from the global settings, not from
  the asset.
- **Post-processing**: the game's bloom feature (above) isn't here.

**The sky**: `Sky_Moon/sky` (material `Sc_bg036_sky`) has the game's Unlit Shader Graph,
`Shader Graphs/RS_SkyDomeRepeat_MultiTex`; its material bundle ships one pass-0 variant, with no keywords. Sometimes
that shader can't be drawn here: it isn't supported, or one of its variants falls back to Unity's error shader (the log
says so when it's first drawn). Then `CampusBootstrap` gives the sky a stand-in, URP's Unlit with its own texture, and
logs a warning. A run from a Claude session sees this, because the Metal compiler can't write its cache there
(`monolithic_metal.pcm: Operation not permitted`) until `tools/warm_metal.mjs` has warmed it ("Checking it").

## Checking it

`Assets/Campus/Tests/CampusWalkTest.cs` drives her with a scripted stick and writes pictures to `out/`;
`CampusTalkMotionTest.cs` (M5) talks to Ginko as Kaho: each line's story motion and expression on both, Ginko's own
commands 2 s into the second line, and both back to standing and their live faces after; its `GinkoTalkSpeaks` (M5b)
plays the same talk's voices, each as its line is shown, with only the speaker's mouth flapping, closing after it, and
Bye stopping it (clips `talk-voice-ginko` and `talk-voice-ginko-faces`, close on the speaker, with the voices mixed
in), and `OffScreenVoicesFlap` a talk with Sayaka whose lines are off-screen voices in the story (the composed flap:
`talk-voice-sayaka`, `talk-voice-sayaka-faces`), and `WalkingMemberStaysOverHerFeet` talks to Ginko as she walks and
lets her walk on: her hips stay over where she stands as she stops, goes into the talk's motions and walks off after Bye
(clip `talk-walk-off`);
`CampusChatStagingTest.cs` (#127) has Rurino and Hime chat in the morning at the school front: each frame both in the
motion and expression the story has them in by then (the walk-in they start in left out), each voice heard at the
speaker as loud as you are near, only she flapping, each line up past its voice, then both back to standing; their next
chat, begun 30 m off, staged only as you come near (clips `chat-rurino-hime` and `chat-rurino-hime-faces`; with
`CAMPUS_CHAT_BEFORE=1`, as before #127: `-before`);
`StoryEmotionTest` (EditMode) checks the story face and its lip flap against the characters' EmotionData, the voice
gate, the lines' cues and voices, every cued motion in the manifest and every voice in `Local/voice/`.
`CampusStoryCameraTest.cs` (M13) talks to Ginko as Kaho through the story's own cameras: the blend in from the follow
camera, each line's shot through the talk's transform with Kaho at her story place and both at their story yaws, the
depth of field, Next's cut and the blend back (clip `talk-camera-ginko`; with `CAMPUS_CAMERA_BEFORE=1` the walk's own
talk view, `-before`), and Kosuzu's and Ceras's talks' timed cut and turn and a camera move the game seeks into, where
the line's clock puts them (`talk-camera-commands`); `TalkCameraTest` (EditMode) checks the transform, the turns' order, the eases, the shots as read
and the story camera through a line's commands.
`CampusTalkTearsTest.cs` (M5c) plays Sayaka's talk 10 as Kaho. Kaho cries on its first two lines: her tears prefab
binds, its flows fire and its tears show on her face. She's dry from the third, and the prefab goes after Bye (clips
`talk-tears-sayaka` and `talk-tears-sayaka-faces`, close on Kaho). Its `KahoBlushes` plays Rurino's talk 14: the face's
`_SecondaryColor.a` follows the line, and the face draws the same at 0 and at 1. `StoryTearsTest` (EditMode) checks
`TearsHandler` on Kaho's own tears controller, the story face's hook, the `bl` and `tr` cues, and every crying member's
tears in the manifest.
`CampusParityTest.cs` checks the minimap (its click opens Places on the campus's map, the members' faces on it), a talk with Ginko (the prompt, her turning, the window, the camera back),
the character menu and walking as Sayaka, and members freed far away. With `CAMPUS_HUD_SHOTS=1` its pictures include
the HUD (its panel drawn into a texture, and the message window's TextMeshPro canvas drawn by the camera): run that
from Terminal.app, as the HUD's shaders (UI Toolkit's, the SDF text) can't compile in a Claude session, and drawing them
uncompiled crashed Metal. With it, the talk's picture is taken again without the message canvas
(`out/unity_talk_no_text.png`), and the Japanese line's box must differ by white glyphs and a black outline: a
TextMeshPro shader Metal couldn't compile (a cold cache: `tools/warm_metal.mjs`, below) draws nothing there and fails.
Without it the message window isn't drawn, and its check takes the window's laid-out height.
`CampusPlacesTest.EveryPlaceLoads` also checks that no place is open to the void where she can walk: a wall the game
leaves out because its own camera never looks that way (With×MEETS 03, the club room, had no back, where the stream's
camera films from, until the walk stood the story club room's back piece in it, 2026-12-29). In the hallways, every
version of every place, the members' rooms and the venues, it floods her floor from where she arrives (0.5 m steps, up
0.45 m at most, nothing at knee or chest height in the way: the hallways' landings stop it as they stop her) and casts
rays round her eyes from each point (level and 20° up and down, every 5°, out to 200 m) through the place's collider and
its occluders, which between them hold all that's drawn but the lights, effects, sky and crowd. A point sees the void
where 6 of its 216 rays or more get out (fewer are seams between meshes); a place with nothing over her where she
arrives (outdoors) is skipped. Its picture from the point that sees most is `out/unity_void_<place>.png`. Two are known
and waiting on a decision (`KnownOpen`): the dorm corridor's far end (#200) and a gap behind the library venue's stands
(#201). `ClubRoomBack` turns round in the club room and walks at its back
(clip `club-back`; with `CAMPUS_CLUB_BEFORE=1` and the collision mesh of before, the room without it: `club-back-before`).
`CampusRoomsTest.cs` plays Izumi into every room and back (a wide view, a view from straight above and her in each),
then in her own room to her clothes, the wardrobe's list, another outfit, walking and running in it. Run Unity
through `tools/run_unity.mjs`: it waits for the Mac's heavy lock (`scripts/heavy_lock.mjs`: Unity and headless Chrome
across every session and agent, as many as the CPU, GPU and memory have room for), then runs this project in batch mode.
Up to 4 Unity run at once (`HEAVY_UNITY_MAX`), one per project (a second run of the same worktree waits for the first);
a run left inside a session's sandbox, with no Unity runner up (below), runs alone, as its compiler server mustn't take
another's compile (CS2012), and `run_unity.mjs` fails any run whose log shows CS2012 (it tested the old code). It keeps
the Mac awake from the start until it exits (`caffeinate -i`), since the Mac sleeps after a minute idle and a sleep while
runs waited in line once stopped every run the runner had (2026-12-29). To run it:

    node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusWalkTest \
      -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"

(Absolute paths: Unity resolves a relative `-testResults` inside the project.)

**The Metal shader cache** (#90): a Unity run from a Claude session can only draw shaders Metal has already compiled.
The session runs inside the Meta launcher's Seatbelt sandbox (`META_3PAI_SANDBOX_RUNTIME=seatbelt`; the Bash tool's
sandbox switch doesn't lift it), every Unity it starts inherits it, and a sandboxed process can't issue the sandbox
extension Metal's compiler service needs for Unity's cache folder (the log says `sandbox_extension_issue_file failed …
com.apple.metalfe … Operation not permitted`, then `monolithic_metal.pcm … Operation not permitted` for each shader it
couldn't compile). There's no setting that moves the cache out of the way, so Unity runs from a session go outside the
sandbox:

**The Unity runner** (`tools/unity_runner.mjs`) runs them there. The user starts it once from Terminal.app, from the
main checkout, as a launchd agent of theirs (at login, restarted if it stops; `--uninstall` removes it, `--status` shows
it and its runs):

    node tools/unity_runner.mjs --install      # or, until Ctrl-C: node tools/unity_runner.mjs

Inside a sandbox, `run_unity.mjs` then hands each run to it: a folder in `~/.cache/hasu-campus/unity-runner/jobs/` with
the arguments, the folder it was started in and the variables the run reads (the session's, those starting `CAMPUS_`,
`HASU_`, `WEBGL_`, `HANASAKEBA_`, `HIKARI_`, `UNITY_` or `HEAVY_`: a new one needs such a prefix). The runner runs it
through that worktree's own `run_unity.mjs` (the heavy lock as usual), and `run_unity.mjs` prints its output and errors
as they come and exits with its code. Stopping `run_unity.mjs` stops the run, and no run is started twice. The runner
runs the worktree's code unsandboxed, as Terminal.app would, so it's no sandbox for that code: it takes only this
checkout, its `.claude/worktrees/` and the `.worktrees/` beside it, and won't start inside a sandbox. With no runner up,
the run stays in the sandbox, as before, and says so; `HASU_UNITY_RUNNER=0` keeps it there all the same.

Without the runner, after a merge to main, a rebase or a new bundle group the user warms the cache from Terminal.app:

    node tools/warm_metal.mjs [worktree…]

It runs the whole PlayMode suite with `CAMPUS_HUD_SHOTS=1` in each worktree given (default: its own checkout), through
`run_unity.mjs`, into `out/warm-metal.log` and `out/warm-metal.xml`, and prints the tests run and the shader compiles
that failed (0 from Terminal.app; it won't start inside a sandbox). `run_unity.mjs` counts those lines in every run's
log (its `-logFile`, else Unity's `Editor.log`) and says so when there are any, and `node tools/metal_cache.mjs out/unity.log` counts them in a log
already written: then the run's pictures aren't to be trusted, and a session stops and asks for the runner (or the
warm-up).

`CampusFieldStageTest` approaches on foot, sends E through the walk’s interaction handler, checks the curtain,
screen and barrier, climbs to the landing and visits a room. Its views are `out/unity_stage_*.png`.
`CampusHikariStageTest` records the `hikari` clip, checks the blossoms, lighting and speaker colliders, walks
from the terraces to the center of the deck and visits a room. Its pictures are `out/unity_hikari*.png`.
`CampusPerformanceTest` tests the audio sample clock separately and uses a fixed clock for the silent
`hikari-performance` clip, skipping between the opening, reveal, gold wave,
gallery, overhead turns, sunrise and return. It disables the private
lettering and renders the gallery from the miniature sets.
`CampusHanaSakebaTest` (M18) checks that the field in front of the runways starts Hana Sakeba and never overlaps the
curtain's reach, then plays the song on a fixed clock for the silent `hanasakeba` clip: the crowd's view, overhead above
the middle runway, the views out to the field, the curtain closing and parting on the staircase, the day sky, and Leave
giving the walk its set and sky back. With `HANASAKEBA_FILM=1` its `FilmFrames` draws every film frame of the song into
`out/clips/hanasakeba-film/`, to set beside the movie privately.
`CampusDaylightTest` checks the campus by day and through the year (`CampusDaylight`): December's night untouched, the
K clock's Morning, Lunch and After school lighting stage 38 under the yard's dome, April without snow and with its blossom
and petals, June green, a show putting the game's night back and its end the day, and December's night given back
renderer for renderer. Its pictures are `out/unity_day_<month>_<hour>_<view>.png` and its clip `campus-day`.
`CampusPerformanceSessionTest` (M17.0) drives `PerformanceSession` with a fake show and a fake walk, without game
data: out of reach, a menu or the map open, the show and song pickers, cancel while loading, failures giving everything
back, Esc, Replay, Next song, the members hidden and shown, the crowd hook, and `PerformanceAudio`'s segments and
streaming on a generated WAV (and on the private Ogg if it's there). Its `FakeShowOnTheWalk` runs a fake show through
the real walk: its venue by Ginko, the menu's song picker, Ginko hidden and back, the crowd's hook, the concert bar with
its note chip (`out/performance_note.png`) and the `performance-framework` clip.
`LiveChunksTest` (EditMode, M17a) reads The Buds' motion, helper-bone and lip chunks and expression packets and compares
every sample with what hasu-web-reader's own parsers give for the same chunks (`out/live-reference`, above): the frames
kept after the tracking restarts, the body, the 95 muscles, the helper bones, the mouth, the expression's crossfade and
blink, and the crowd's seeded shuffles. `CampusBudsTest` (M17a) plays Otome Anthology through the real walk: the venue on
the front block, the six songs in the picker, Kaho's and Ginko's hips and head at the song's five fixed times against
the browser's LiveStage (within 2 cm), faces and lips moving, microphones in hand, feet on the stage, the crowd's
penlights and triggers, the song camera by default (M17b) and its five fixed times (`unity_buds_songcam_*`, with the
Arena camera's view beside them, `unity_buds_arena_*`, for the browser's at the same times), a follow spot on Kaho and
Ginko, the Arena and Stand cameras and a drag that stays, walking in the crowd and back, Next song, Leave and Esc giving
back her spot, outfit and schedule and the venue bit for bit (`VenueState`); its pictures are `out/unity_buds_*.png`
(`unity_buds_before` is the Arena camera's view without the show) and its clips `buds-otome` and `buds-songs`.
`CampusBudsLightingTest` (M17b) plays The Buds' 13 song and MC timelines on stage 38 and compares, at fixed times of
each, the venue's renderer values, the members' lighting values and the 154 fixtures' states with hasu-web-reader's own
code (`out/live-reference`, above; clip times rounded as its export rounds them), checks the projection's video on the
screens' texture, takes a picture from each timeline's camera and the Arena's (`out/unity_m17b_*.png`) and checks the
venue bit for bit after each. Its `AudioOnTheShowsClock` checks Unity's decode of the
song's Ogg against the show's audio (within one motion frame), the session's clock on the audio's samples, a failure
mid-song, missing audio and Leave.
`CampusHallConcertTest` (M17d) plays the 1st music hall's four through the real walk from December's hall: the four in
every version's list, Start performance only on the floor in front of the stage, three of them reloading the hall in
their own version and the December hall back after (the season unchanged), one song of each on a fixed clock with every
performer's hips, head, elbows and wrists at five fixed times against the browser's LiveStage (within 2 cm) and her
arms' and legs' bones turned within 1° of its (the 2023 ones against Unity's twist distribution too), faces and lips
moving, feet on the stage, the Arena and Stand cameras, walking among the audience, and the walk given back each time;
pictures `out/unity_hall1_*.png` (`_twist_kept` / `_twist_distributed`: a forearm as posed and as the costume's own
Avatar would twist it) and a clip a concert (`hall1-<live>`). `GapsHoldThePose` holds the performers over 10月度 第1部's
gap under "No recording here" (`hall1-gap`); `AudioOnTheShowsClock` checks each concert's song's Ogg against the show's
audio, the clock, a failure mid-song in another version and missing audio (refused before the hall reloads).
`LiveChunksTest` reads the four's chunks against the browser's too, and checks their stages, gaps, twist setting and
2月度's re-packed muscles.
`CampusHall2ConcertTest` (M17c) plays the 2nd music hall's eight through the real walk from December's hall (26):
`EightConcertsStartAndLeave` checks all eight in the list, the crowd's layout and rigs, Start performance only on the
front block, each concert started from the picker (four reloading the hall in their own version, December's back after,
the season unchanged), the crowd shown with the song's penlights, the chip or the game's cameras, the Stand camera,
walking in the crowd, the walk given back each time, then the season picker in the hall (`out/unity_hall2_*.png`, the
`hall2-montage` clip of the six without song lighting); `RindouAndBloomAtTheirFixedTimes` plays 竜胆祭's Hajimari no
Hane Oto on 37 and Bloom Garden Party's Ima, Kako, Mirai no Sangenshoku (reloading into 39) on a fixed clock: every
performer's hips, head, elbows and wrists at five fixed times against the browser's LiveStage (within 2 cm) and her limbs
within 1°, the song's venue and member lighting at the browser's sample times (none may differ), On air's cuts, the
frame time with eleven on stage, and the clips `hall2-rindou` and `hall2-bloom`; `AudioOnTheShowsClock` checks a song of
each concert's Ogg against the show's audio, the clock, a failure mid-song in another version and missing audio.
`CampusVenuesTest` (M17e) plays the off-campus venues' seven through the real walk: `SevenConcertsFromTheirVenues`
opens Places from a spot on the campus, checks the Fes×LIVE venues card after the music halls and its six, then for each
venue: its stage scene (the dome without its post-show dressing), where she arrives (on the floor, facing the stage, out
of reach, the disc behind her), walking its floor into reach, each concert started from the picker on a fixed clock (the
chip, the Arena camera, the dome's and the beach's crowds shown in their own colours), the Stand camera, walking in the
audience, Leave giving the walk back in the venue, then back to the campus by the disc or by Places to the exact spot,
facing, outfit and schedule slot (`out/unity_venues_*.png`, the `venues-montage` clip of the seven and `venues-walk`,
up the dome's arena floor); `OneSongEachAtFixedTimes` plays a song of each on a fixed clock with every performer's hips,
head, elbows and wrists at five fixed times against the browser's LiveStage (within 2 cm) and her limbs within 1° (the
2023 ones' twist shares as in the 1st hall), and the frame time with the play-off's eleven; `AudioOnTheShowsClock` checks
each song's Ogg against the show's audio, the clock, a failure mid-song, missing audio and the disc back.
`CampusHall2LightingTest` runs `CampusBudsLightingTest`'s comparison on 竜胆祭's 14 timelines (stage 37) and Bloom
Garden Party's 21 (stage 39), the fixtures' states included (`out/unity_hall2lit_*.png`).
`CampusCrowdTest` checks the default-off roaming state, toggles The Buds' crowd via `B`, verifies animated rigs,
records `out/unity_crowd_off.png`, `out/unity_crowd_on.png` and the 90-frame `crowd-off` and `crowd` clips (one path, before and after), walks straight through a
dense crowd cluster (zero colliders), checks the desktop/mobile performance truth table and verifies a room round-trip.
`CampusLivingTest` checks the NavMesh at the gate, the courtyard, the 2nd music hall and the gym, measures every trip of
the day on it (the slot must be at least twice the longest at 0.58 m/s), checks that a meeting's exchange comes from
where it is, the clock and the **K** picker, Ginko walking to lunch on her NavMesh path while Hime, not built, moves
along hers, Ginko meeting someone where the story has an exchange of theirs and that exchange with the overheard chip,
talking to Ginko ending it with her partner walking on, the LOD levels, and the NavMesh going in a room, coming back
and being freed with the walk. It writes `out/unity_m6_walking.png`, `out/unity_m6_meeting.png` and the `m6-living`
clip.
`CampusPlacesTest` (M4) goes through every new door: the school's entrance, then from its hall into the hall, the
classroom and the rooftop and back; the dorm hall's lounge and bath; a run across the courtyard to the 1st music hall's
disc, the season changed inside both halls (December's 22 becoming October's 18; October's 37 becoming March's 39); the
club room (`out/unity_m4_club.png`) to the lesson room, the story's set (`out/unity_m4_lesson_room.png`), and the
story's club room. It records the `m4-places` clip
and checks stage 38 keeps its snow and every scene and bundle goes when she leaves. `EveryPlaceLoads` loads every M4
place in every version the seasons pick and checks she's on its floor with a way out: `out/unity_m4_place_<id>.png`,
the campus discs from above (`unity_m4_door_<to>.png`), the halls' new doors (`unity_m4_hall_door_<to>.png`) and all of
the campus's on a map (`unity_m4_doors_map.png`). The halls' shaders are new to the Metal cache: warm it (`tools/warm_metal.mjs`)
before trusting their pictures from a Claude session (magenta there is the cache, not the place).
`CampusStoryGroundTest` checks the story's courtyard and gate on the campus in December (the night courtyard, stage 38's
gate), April, October and February: each version laid, stage 38's pieces under it hidden, its colliders, a NavMesh path
from the gate to the courtyard, the discs on their floor, her staying where she stood as the season changes, and a show
stepping it aside; `out/unity_ground_<month>_<view>.png`, and a run from the gate road into the courtyard in April with it
(the `story-ground` clip) and without it (`story-ground-before`, stage 38 alone).
`CampusTeaTest` (M10a) goes into the club room, to Kozue (her three lines, Not now, then her one-line invitation and Make tea), plays a round (a perfect cup and its guest
drinking, a spilled one, four more), checks the result and the best score (the user's own kept), and goes back to the
club room in front of her: the `tea` clip and `out/unity_tea_*.png`. The tea's rules have EditMode tests of their numbers
(`Tests/EditMode/TeaRulesTest.cs`: `-testPlatform EditMode`); `MinigameHostsTest` checks the hosts (who hosts for
whom, their lines, their expressions in their EmotionData). `CampusBoxesTest` (M10b) goes to the dorm corridor's
host (Sayaka, walking as Kaho), plays a round of boxes (a perfect one, one on the wrong stack, one off-centre, then perfect ones, a full stack
carried in), goes back in front of her, then walks as Ginko for Kaho's own lines: the `boxes` clip and `out/unity_boxes_*.png`; `BoxRulesTest` checks its rules'
numbers. `CampusFishingTest` (M10c) goes from Rurino by the lake to the pier, lands a fish and plays out the session,
then goes back in front of her: the `fishing` clip and `out/unity_fishing_*.png`; `FishRulesTest` checks its rules. `CampusRaftingTest` (M10d) goes from Kosuzu onto the
lake, paddles, capsizes and climbs back on, crosses to the far shore and goes back in front of her: the `rafting` clip and
`out/unity_rafting_*.png`; `RaftRulesTest` checks its rules. Each checks its HUD's words as it goes (the prompts, the
judgements, the first tip, the result's rows: `MinigameHud.HintText`, `FlashText`, `TipText`, `ResultText`); the HUD
itself is in their pictures and clips with `CAMPUS_HUD_SHOTS=1`, as the walk's. Omit
`-testFilter CampusWalkTest` above to run all the play-mode tests together; name several with `;`
(`-testFilter "CampusRoomsTest;CampusWalkTest"`). The whole suite takes 5–13 minutes and holds one of the Mac's Unity
places, so while working run the fixtures a change touches, and the whole suite once before the merge (CLAUDE.md).

`CampusCouncilTest` walks from spawn around the stage to the glass doors, through the school hall to the
council room and back. It checks all eleven dorm door prompts, a visit to Kaho's room, the stair exits, direct
travel and failed scene cleanup. Set `CAMPUS_HUD_SHOTS=1` on the Unity run for the labels and prompts.
Run `uv run python -I tools/make_clip.py council dorm` to join the frames in `out/clips/`.

`CampusWalkTest` also checks the sky. The test fails if stage 38 has no sky dome, if the sky fell back to its stand-in, if more than
0.2% of any of its pictures is the error shader's magenta, or if one colour covers more than 95% of one (nothing
drawn). The sky is in `unity_ginko` and `unity_run_side`. When the run's own log shows that the Metal compiler couldn't write its cache, the test is
inconclusive instead. From a Claude session it stays inconclusive until `tools/warm_metal.mjs` has warmed the cache.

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

**Clips for PRs** (CLAUDE.md: PRs show the change on video). `ClipRecorder` (in the tests) saves every frame a camera draws
between `Begin` and `End` as JPEGs in `out/clips/<name>/`, at the tests' 30 frames a second of game time, with the HUD
over them when `CAMPUS_HUD_SHOTS=1`. It leaves out frames the camera drew elsewhere, and any while its `pause` holds (a
place loading). `python3 tools/make_clip.py [name ...]` joins each into `out/clips/<name>.mp4` with ffmpeg, with
the sounds a test said were heard (`ClipRecorder.Sound`: a file's part from a frame on, at a gain, listed in the
folder's `sound.txt`) mixed in. The tests
record `walk-run` (CampusWalkTest), `talk-ginko` and `minimap-places` (CampusParityTest), `talk-motion-ginko`, `talk-voice-ginko`,
`talk-voice-ginko-faces`, `talk-voice-sayaka` and `talk-voice-sayaka-faces` and, with `CAMPUS_TALK_BEFORE=1`, their
`-before`, and `talk-walk-off` (CampusTalkMotionTest), `talk-tears-sayaka` and `talk-tears-sayaka-faces` (and their
`-before`, CampusTalkTearsTest), `chat-rurino-hime` and `chat-rurino-hime-faces` and, with `CAMPUS_CHAT_BEFORE=1`,
their `-before` (CampusChatStagingTest), `wardrobe` and `dorm-door` (CampusRoomsTest),
`council` and `dorm` (CampusCouncilTest), `hikari` (CampusHikariStageTest), `hikari-performance` (CampusPerformanceTest),
`hanasakeba` (CampusHanaSakebaTest),
`performance-framework` and `performance-flow` (CampusPerformanceSessionTest),
`crowd-off` and `crowd` (CampusCrowdTest), `buds-otome` and `buds-songs` (CampusBudsTest), `hall1-<live>` and `hall1-gap` (CampusHallConcertTest), `hall2-montage`,
`hall2-rindou` and `hall2-bloom` (CampusHall2ConcertTest), `venues-montage` and `venues-walk` (CampusVenuesTest), `m6-living` (CampusLivingTest), `m4-places`, `club-back` and `club-back-before` (CampusPlacesTest), `story-ground` and `story-ground-before` (CampusStoryGroundTest),
`tea` (CampusTeaTest), `boxes` (CampusBoxesTest), `fishing` (CampusFishingTest) and `rafting` (CampusRaftingTest).
A new visible change records its own. Upload the MP4 to the docs bucket and link it in the PR, like the pictures.

A Unity project opens in one process at a time: working in another worktree, give it its own copy (its `Library/`
can be copied from here with `rsync -a` to skip the first import, and `Assets/MagicaCloth2/` copied too). If a batch
compile then fails with "Cannot open … `Library/Bee/artifacts/…/HasuCampus.dll` for writing … denied", delete the
copied `HasuCampus.*` there: files the editor wrote (with `com.apple.provenance`) could be read but not rewritten by
the batch run's compiler (2026-12-23).

It prints `CAMPUS` lines: how far she went, the gaits' speeds, how far her hips get ahead of her, how far her pose
moves per frame (a seam or a hard blend shows as a maximum well over the median: the run must stay under twice it),
where the hedge stopped her.
Renders from a Claude session need the Metal shader cache warmed (`tools/warm_metal.mjs`, above).
