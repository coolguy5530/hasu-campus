#!/usr/bin/env python3
"""The web build's game data (M12w, README "The web build"): what the campus walk reads, into the WebGL player's
StreamingAssets (Build/CampusWeb, git-ignored: it's game data), laid out as the Mac app's (tools/package_mac.py) so
HasuPaths reads it the same way.

- The bundles are the game's Android builds (make_manifest.py --platform android: their shaders carry the GLES3 programs a
  WebGL player draws with; the iOS ones are Metal only), each re-marked WebGL (a player refuses another platform's) and
  with every mesh's vertex data copied out of its bundle's .resS into the mesh (#123: streamed meshes drew as spikes),
  without the game's 2-byte prefix. They go to bundles/<name>, named so in project/campus_manifest.json; the player
  fetches them from their URLs (BundleStore). Patched copies are kept in out/web-bundles/ and redone only when their source
  changes; the dump itself is never written.
- The rest (Local/, data/campus, the site's pieces) is listed in files.json, which WebBoot copies into the player's
  in-memory file system before the walk starts, but for those the walk reads only later (LATER: fetched once it's up)
  and the places' own collision meshes (lazy: fetched when the place is entered). The private pieces stay out as in the
  Mac app.
- The Fes×LIVE concerts' recordings and audio are never in the build (#139): the player streams them from the archive's
  bucket (live/<id>/: WebLive, WebAudioTrack), through URLs the page signs. The packaging fails if any gets in.

Usage: uv run --with UnityPy==1.25.4 --with lz4 python -I tools/package_web.py [--build Build/CampusWeb]
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import package_mac as mac  # noqa: E402  (the shared layout, copy and privacy rules)

ROOT = mac.ROOT
PATCHED = ROOT / "out" / "web-bundles"
ANDROID, WEBGL = 13, 20  # UnityEngine BuildTarget
GLES3 = 9  # ShaderCompilerPlatform
# the collision meshes the walk reads before its first place: the campus's (stage 38, whole and cut under the story
# ground: CampusStoryGround, which fetches the sets' own as it lays them) and the school and dorm halls' (CampusHallway
# checks for those at the start), each with the occluders the story's cameras see beside it (CampusOccluders)
BOOT_COLLISION = {"collision_38.bin", "collision_38_base.bin", "campus_collision.bin", "collision_school.bin", "collision_dorm.bin",
                  "occluders_38.bin", "occluders_38_base.bin", "occluders_school.bin", "occluders_dorm.bin"}
# the files the walk doesn't read before its first place, fetched once it's up (WebFiles.FetchLater) and before that only
# when something asks for one (WebFiles.EnsureAll): the talks' voices (CampusVoice), the costumes' faces, avatars and
# emotion data (with the costume's bundle group, BundleStore), the stages' crowds (with the stage's) and the story's
# scenarios (with the council room or a minigame). Stage 38's crowd stays at the start: the campus is the first place.
LATER = ("project/Local/voice/", "hasu-web-reader/public/assets/live/face/", "hasu-web-reader/public/assets/live/costume/",
         "hasu-web-reader/public/assets/live/crowd/", "hasu-web-reader/public/assets/3d/emotions/",
         "hasu-web-reader/public/data/scenarios/")
FIRST_CROWD = "hasu-web-reader/public/assets/live/crowd/3d_stage_38_"


def remark(src: str, dst: str) -> str:
    """One bundle re-marked WebGL, its meshes' streamed vertex data inlined, into dst unless dst is newer; why it failed, or ""."""
    import UnityPy
    from UnityPy.files import SerializedFile

    s, d = Path(src), Path(dst)
    if d.exists() and d.stat().st_mtime >= s.stat().st_mtime:
        return ""
    data = s.read_bytes()
    env = UnityPy.load(data[2:] if data[2:9] == b"UnityFS" else data)
    for f in list(env.file.files.values()):
        if not isinstance(f, SerializedFile):
            continue
        if f._m_target_platform not in (ANDROID, WEBGL):
            return f"{src}: target {f._m_target_platform}"
        f._m_target_platform = WEBGL
        f.mark_changed()
        for o in f.objects.values():
            if o.type.name != "Mesh":
                continue
            t = o.read_typetree()
            sd = t.get("m_StreamData") or {}
            if not sd.get("size"):
                continue
            res = env.file.files[sd["path"].split("/")[-1]]
            t["m_VertexData"]["m_DataSize"] = bytes(res.bytes[sd["offset"]:sd["offset"] + sd["size"]])
            t["m_StreamData"] = {"offset": 0, "size": 0, "path": ""}
            o.save_typetree(t)
    d.parent.mkdir(parents=True, exist_ok=True)
    tmp = d.with_suffix(".tmp")
    tmp.write_bytes(env.file.save(packer="lz4"))
    os.replace(tmp, d)
    return ""


def no_gles3(path: str) -> list[str]:
    """The shaders in a bundle that have no GLES3 programs (a WebGL player draws them with Unity's error shader)."""
    import UnityPy

    found = []
    env = UnityPy.load(Path(path).read_bytes())
    for o in env.objects:
        if o.type.name != "Shader":
            continue
        t = o.read_typetree()
        plats = t.get("platforms", [])
        sizes = t["decompressedLengths"][plats.index(GLES3)] if GLES3 in plats else [0]
        if sum(sizes if isinstance(sizes, list) else [sizes]) <= 16:  # (an empty blob is 4 bytes)
            found.append(t["m_ParsedForm"]["m_Name"])
    return found


def recording(rel: Path) -> bool:
    """Whether a path in StreamingAssets is a concert's recording (the store's live/fes-*/: streamed from the bucket instead)."""
    parts = rel.parts
    return any(parts[i:i + 2] == ("assets", "live") and len(parts) > i + 2 and parts[i + 2].startswith("fes-") for i in range(len(parts)))


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--build", type=Path, default=ROOT / "Build" / "CampusWeb")
    ap.add_argument("--bundles-only", action="store_true", help="only patch the bundles into out/web-bundles (no build needed)")
    ap.add_argument("--workers", type=int, default=None)
    args = ap.parse_args()
    if not args.bundles_only:
        mac.need(args.build / "index.html", "build it first: WebGLBuild.Walk")
    sa = args.build / "StreamingAssets"
    sizes: dict[str, int] = {}

    manifest = json.loads(mac.need(ROOT / "campus_manifest.android.json",
                                   "uv run --with lz4 tools/make_manifest.py --platform android").read_text())
    files = sorted({f for g in manifest["groups"] for f in g["files"]})
    for f in files:
        mac.need(Path(f), "the extracted Android dump")
    names = {f: Path(f).name for f in files}
    if len(set(names.values())) != len(names):
        sys.exit("package_web: two bundles share a name")
    patched = {f: PATCHED / names[f] for f in files}
    with ProcessPoolExecutor(args.workers) as pool:
        errors = [e for e in pool.map(remark, files, map(str, patched.values()), chunksize=32) if e]
    if errors:
        sys.exit("package_web: bundles not for Android:\n  " + "\n  ".join(errors[:5]))
    if args.bundles_only:
        print(f"package_web: {len(files)} bundles patched in {PATCHED}")
        return
    if sa.exists():
        shutil.rmtree(sa)
    sizes["bundles"] = sum(mac.copy(patched[f], sa / "bundles" / names[f]) for f in files)
    for g in manifest["groups"]:
        g["main"] = f"bundles/{names[g['main']]}"
        g["files"] = [f"bundles/{names[f]}" for f in g["files"]]
    manifest["outDir"] = ""
    (sa / "project").mkdir(parents=True, exist_ok=True)
    (sa / "project" / "campus_manifest.json").write_text(json.dumps(manifest, ensure_ascii=False))

    # the game's shaders a WebGL player can't draw: WebShaders makes their materials draw nothing (README, "The web build")
    with ProcessPoolExecutor(args.workers) as pool:
        missing = sorted({n for names_ in pool.map(no_gles3, map(str, patched.values()), chunksize=32) for n in names_})
    (sa / "project" / "web_shaders.json").write_text(json.dumps({"noGles3": missing}, ensure_ascii=False))
    print(f"package_web: shaders with no GLES3 programs: {', '.join(missing) or 'none'}")

    mac.copy_data(sa, sizes, recording=False)

    leaked = [f for f in sa.rglob("*") if f.is_file() and mac.private(f.relative_to(sa))]
    if leaked:
        shutil.rmtree(sa)
        sys.exit("package_web: private files got in (removed StreamingAssets): " + ", ".join(map(str, leaked[:5])))
    # (the concerts' recordings and audio come from the archive's bucket at run time, #139: never in the build)
    recorded = [f for f in sa.rglob("*") if f.is_file() and (recording(f.relative_to(sa)) or f.suffix.lower() in (".m4a", ".mp4")
                                                              or f.relative_to(sa).parts[:2] == ("cache", "live"))]
    if recorded:
        shutil.rmtree(sa)
        sys.exit("package_web: recordings or audio got in (removed StreamingAssets): " + ", ".join(map(str, recorded[:5])))
    small = [f for f in sorted(sa.rglob("*")) if f.is_file() and f.relative_to(sa).parts[0] != "bundles"]
    # Each with a hash of its content, so the player keeps a copy in the browser and fetches it again only when it
    # changes (WebBoot), and the places' own collision meshes marked lazy: fetched when the place is first entered
    # (WebFiles, BundleStore), not before the walk starts. The campus's and the two halls' are needed at the start.
    def lazy(rel: str) -> bool:
        name = rel.rsplit("/", 1)[-1]
        # (and the gate sets' cut ground, fetched as CampusStoryGround lays them)
        return (rel.startswith(("project/Local/collision_", "project/Local/occluders_")) and name not in BOOT_COLLISION) \
            or rel.startswith("project/Local/ground_")
    def later(rel: str) -> bool:
        return rel.startswith(LATER) and not rel.startswith(FIRST_CROWD)
    listing = {"files": [{"path": rel, "size": f.stat().st_size, "hash": hashlib.sha1(f.read_bytes()).hexdigest()[:16],
                          "lazy": lazy(rel), "later": later(rel)} for f in small for rel in [f.relative_to(sa).as_posix()]]}
    (sa / "files.json").write_text(json.dumps(listing))
    for k, v in sizes.items():
        print(f"  {k}: {v / 1e6:.0f} MB")
    boot = [e for e in listing["files"] if not e["lazy"] and not e["later"]]
    after = [e for e in listing["files"] if e["later"]]
    print(f"package_web: {len(files)} bundles and {len(small)} files ({len(boot)}, {sum(e['size'] for e in boot) / 1e6:.0f} MB "
          f"before gzip, fetched at start; {len(after)}, {sum(e['size'] for e in after) / 1e6:.0f} MB, once the walk is up), "
          f"{sum(sizes.values()) / 1e9:.2f} GB in {sa}")


if __name__ == "__main__":
    main()
