#!/usr/bin/env python3
"""The talks' voices for Unity (M5b), from the local store: Local/voice/<id>.ogg (git-ignored: game data).

Every line in data/campus/ names its voice (tools/make_campus_npcs.py line_voice: the clip's id, or [id, start, end] for
a part of one). The store's clips (story/voice/<id>.webm) are WebM, which Unity can't play: ffmpeg copies each one the
talks use as Ogg Vorbis, which CampusVoice loads. A copy newer than its clip is kept.

Usage: uv run python -I tools/make_talk_voices.py
"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent
LOCAL = REPO / "Local" / "voice"
# the campus data: HASU_CAMPUS_DATA (hasu-web-reader's public/data/campus since the wind-down), else data/campus
DATA = Path(os.environ.get("HASU_CAMPUS_DATA", REPO / "data" / "campus"))
STORE = Path(os.environ.get("HASU_ASSET_STORE", Path(os.environ.get("HASU_WEB_READER", Path.home() / "github" / "hasu-web-reader")) / "public" / "assets"))
QUALITY = "4"  # libvorbis -q:a 4, about 128 kbit/s: speech, a line's clip a few seconds long


def voices(o, out: set[str]):
    """The voice ids of every line ([ja, en, motion, cid, cues, voice]) in a campus file."""
    if isinstance(o, dict):
        for v in o.values():
            voices(v, out)
    elif isinstance(o, list):
        if len(o) > 5 and isinstance(o[0], str) and isinstance(o[3], int):
            out.add(o[5][0] if isinstance(o[5], list) else o[5])
            return
        for x in o:
            voices(x, out)


def main():
    ffmpeg = shutil.which("ffmpeg")
    if not ffmpeg:
        raise SystemExit("no ffmpeg")
    if not (DATA / "npcs.json").exists():
        raise SystemExit(f"no campus data in {DATA}: set HASU_CAMPUS_DATA to hasu-web-reader's public/data/campus (beta)")
    ids: set[str] = set()
    for f in sorted(DATA.glob("npcs*.json")):
        voices(json.loads(f.read_text(encoding="utf-8")), ids)
    LOCAL.mkdir(parents=True, exist_ok=True)
    missing, todo = [], []
    for vid in sorted(ids):
        src = STORE / "story" / "voice" / f"{vid}.webm"
        out = LOCAL / f"{vid}.ogg"
        if not src.exists():
            missing.append(vid)
        elif not out.exists() or out.stat().st_mtime < src.stat().st_mtime:
            todo.append((src, out))

    def convert(job):
        src, out = job
        tmp = out.with_suffix(".tmp.ogg")
        subprocess.run([ffmpeg, "-loglevel", "error", "-y", "-i", str(src), "-vn", "-c:a", "libvorbis", "-q:a", QUALITY, str(tmp)], check=True)
        tmp.replace(out)

    with ThreadPoolExecutor(max_workers=os.cpu_count() or 4) as pool:
        list(pool.map(convert, todo))
    size = sum(f.stat().st_size for f in LOCAL.glob("*.ogg"))
    print(f"{len(ids)} voices in data/campus: {len(todo)} written, {len(ids) - len(todo) - len(missing)} kept; {LOCAL} {size / 1e6:.0f} MB")
    if missing:
        print(f"{len(missing)} not in the store ({STORE / 'story' / 'voice'}): {', '.join(missing[:5])}" + (" …" if len(missing) > 5 else ""))


if __name__ == "__main__":
    main()
