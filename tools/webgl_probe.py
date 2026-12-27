#!/usr/bin/env python3
"""The M12w spike's bundles: stage 38 and one costume, laid out for the WebGL probe (Assets/Campus/Scripts/WebGLProbe.cs).

For each group, the bundle and everything it depends on, from a manifest (tools/make_manifest.py: campus_manifest.json
for iOS, campus_manifest.android.json for Android). The game's 2-byte prefix is stripped, since a player fetching
bundles over HTTP can't skip it. A probe.json lists each group's files and its main bundle. The output is game data and
stays git-ignored (under Build/).

--patch-target N rewrites each serialized file's build target (20 = WebGL), for the case where a player refuses
another platform's bundles. It needs UnityPy; run it with hasu-web-reader's venv:
    ~/github/hasu-web-reader/.venv/bin/python -I tools/webgl_probe.py --platform android --patch-target 20

Usage: python3 tools/webgl_probe.py --platform ios|android [--patch-target N] [--out DIR]
(default DIR: Build/WebGLProbe/bundles-<platform>[-target<N>])
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

PROJECT = Path(__file__).resolve().parent.parent
GROUPS = ["3d_stage_38", "3d_costume_1006103101"]  # the campus, and Kaho in her campus uniform


def patched(data: bytes, target: int) -> bytes:
    import UnityPy
    from UnityPy.enums import BuildTarget

    env = UnityPy.load(data)
    for f in env.file.files.values():
        if hasattr(f, "target_platform"):
            f.target_platform = BuildTarget(target)
            f._m_target_platform = target  # (what SerializedFile.save writes)
            f.mark_changed()
    return env.file.save(packer="lz4")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--platform", choices=["ios", "android"], required=True)
    ap.add_argument("--patch-target", type=int)
    ap.add_argument("--out", type=Path)
    a = ap.parse_args()
    manifest = PROJECT / ("campus_manifest.android.json" if a.platform == "android" else "campus_manifest.json")
    groups = {g["name"]: g for g in json.loads(manifest.read_text(encoding="utf-8"))["groups"]}
    out = a.out or PROJECT / "Build" / "WebGLProbe" / (f"bundles-{a.platform}" + (f"-target{a.patch_target}" if a.patch_target else ""))
    out.mkdir(parents=True, exist_ok=True)
    listing, written, total = [], set(), 0
    for name in GROUPS:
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
                data = patched(data, a.patch_target)
            (out / base).write_bytes(data)
            written.add(base)
            total += len(data)
        listing.append({"name": name, "main": Path(g["main"]).name, "files": [Path(f).name for f in g["files"]]})
        print(f"{name}: {len(g['files'])} bundles")
    (out / "probe.json").write_text(json.dumps({"groups": listing}, indent=1), encoding="utf-8")
    print(f"{out}: {len(written)} files, {total / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
