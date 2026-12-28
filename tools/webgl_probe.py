#!/usr/bin/env python3
"""The M12w spike's bundles: stage 38 and one costume, laid out for the WebGL probe (Assets/Campus/Scripts/WebGLProbe.cs).

For each group, the bundle and everything it depends on, from a manifest (tools/make_manifest.py: campus_manifest.json
for iOS, campus_manifest.android.json for Android). The game's 2-byte prefix is stripped, since a player fetching
bundles over HTTP can't skip it. A probe.json lists each group's files and its main bundle. The output is game data and
stays git-ignored (under Build/).

--inline-meshes (with --patch-target) copies each mesh's vertex data from the bundle's .resS into the mesh (#123).

--patch-target N rewrites each serialized file's build target (20 = WebGL), for the case where a player refuses
another platform's bundles. It needs UnityPy; run it with hasu-web-reader's venv:
    ~/github/hasu-web-reader/.venv/bin/python -I tools/webgl_probe.py --platform android --patch-target 20

#119's experiments: --from DIR --deactivate TYPE[,TYPE…] --out DIR2 copies a laid-out folder (hard links) with stage 38's
scene bundle changed: every GameObject carrying a component of those types is made inactive (and a VideoPlayer's clip
cleared), to find what keeps the scene from opening in the WebGL player.

Usage: python3 tools/webgl_probe.py --platform ios|android [--patch-target N] [--out DIR]
       python3 tools/webgl_probe.py --from DIR [--deactivate TYPES] [--clear Type.field,…] --out DIR2
(default DIR: Build/WebGLProbe/bundles-<platform>[-target<N>])
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

PROJECT = Path(__file__).resolve().parent.parent
GROUPS = ["3d_stage_38", "3d_costume_1006103101"]  # the campus, and Kaho in her campus uniform


def patched(data: bytes, target: int, inline_meshes: bool = False) -> bytes:
    import UnityPy
    from UnityPy.enums import BuildTarget

    env = UnityPy.load(data)
    for f in list(env.file.files.values()):
        if hasattr(f, "target_platform"):
            f.target_platform = BuildTarget(target)
            f._m_target_platform = target  # (what SerializedFile.save writes)
            f.mark_changed()
        if not inline_meshes:
            continue
        # #123: a mesh whose vertex data streams from the bundle's .resS drew as spikes in the WebGL player (those in the
        # scene's own static batches, inline, drew right): the data copied into the mesh itself
        for o in getattr(f, "objects", {}).values():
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
    return env.file.save(packer="lz4")


def deactivated(data: bytes, types: set[str], clear: list[str] = ()) -> tuple[bytes, int]:
    """A scene bundle with every GameObject carrying a component of `types` inactive, and each Type.field in `clear` (a
    reference) set to nothing; how many objects it changed."""
    import UnityPy

    env = UnityPy.load(data)
    changed = 0
    for f in env.file.files.values():
        objects = getattr(f, "objects", None)
        if not objects:
            continue
        for o in objects.values():
            for c in clear:
                kind, field = c.split(".")
                if o.type.name == kind:
                    t = o.read_typetree()
                    t[field] = {"m_FileID": 0, "m_PathID": 0}
                    o.save_typetree(t)
                    changed += 1
        hosts = set()
        for o in objects.values():
            if o.type.name in types:
                t = o.read_typetree()
                hosts.add(t["m_GameObject"]["m_PathID"])
                if o.type.name == "VideoPlayer":
                    t["m_VideoClip"] = {"m_FileID": 0, "m_PathID": 0}
                    o.save_typetree(t)
        for pid in hosts:
            o = objects.get(pid)
            if o is None:
                continue
            t = o.read_typetree()
            if t.get("m_IsActive"):
                t["m_IsActive"] = False
                o.save_typetree(t)
                changed += 1
    return env.file.save(packer="lz4"), changed


def experiment(src: Path, out: Path, types: set[str], clear: list[str]):
    import os

    listing = json.loads((src / "probe.json").read_text(encoding="utf-8"))
    scene = next(g["main"] for g in listing["groups"] if g["name"] == "3d_stage_38")
    out.mkdir(parents=True, exist_ok=True)
    for f in src.iterdir():
        if f.name != scene and not (out / f.name).exists():
            os.link(f, out / f.name)
    data, n = deactivated((src / scene).read_bytes(), types, clear)
    (out / scene).write_bytes(data)
    print(f"{out}: {n} objects changed ({', '.join(sorted(types | set(clear)))})")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--platform", choices=["ios", "android"])
    ap.add_argument("--patch-target", type=int)
    ap.add_argument("--inline-meshes", action="store_true", help="with --patch-target: meshes' streamed vertex data copied in (#123)")
    ap.add_argument("--out", type=Path)
    ap.add_argument("--groups", default=",".join(GROUPS), help="the manifest groups to lay out, comma-separated")
    ap.add_argument("--from", dest="src", type=Path)
    ap.add_argument("--deactivate", default="")
    ap.add_argument("--clear", default="", help="Type.field references to clear, comma-separated")
    a = ap.parse_args()
    if a.src:
        if not ((a.deactivate or a.clear) and a.out):
            raise SystemExit("--from needs --deactivate or --clear, and --out")
        experiment(a.src, a.out, set(filter(None, a.deactivate.split(","))), list(filter(None, a.clear.split(","))))
        return
    if not a.platform:
        raise SystemExit("--platform ios|android")
    manifest = PROJECT / ("campus_manifest.android.json" if a.platform == "android" else "campus_manifest.json")
    groups = {g["name"]: g for g in json.loads(manifest.read_text(encoding="utf-8"))["groups"]}
    out = a.out or PROJECT / "Build" / "WebGLProbe" / (f"bundles-{a.platform}" + (f"-target{a.patch_target}" if a.patch_target else "") + ("-inline" if a.inline_meshes else ""))
    out.mkdir(parents=True, exist_ok=True)
    listing, written, total = [], set(), 0
    for name in a.groups.split(","):
        g = groups.get(name)
        if g is None:
            raise SystemExit(f"{name}: not in {manifest.name} (run tools/make_manifest.py)")
        for f in g["files"]:
            base = Path(f).name
            if base in written:
                continue
            data = Path(f).read_bytes()
            if data[2:9] == b"UnityFS":
                data = data[2:]
            if a.patch_target:
                data = patched(data, a.patch_target, a.inline_meshes)
            (out / base).write_bytes(data)
            written.add(base)
            total += len(data)
        listing.append({"name": name, "main": Path(g["main"]).name, "files": [Path(f).name for f in g["files"]]})
        print(f"{name}: {len(g['files'])} bundles")
    (out / "probe.json").write_text(json.dumps({"groups": listing}, indent=1), encoding="utf-8")
    print(f"{out}: {len(written)} files, {total / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
