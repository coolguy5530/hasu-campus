"""Correct a shot's camera height from the named dancers' feet.

python tools/hikari/camera_lift.py SHOT [SHOT ...] [--write]

For each named detection with both eyes and ankles in view, apparent size
gives her depth along the ray to her feet; at that depth the feet must reach
the deck. The difference is how far the eye must move up or down. Moving the
eye straight up keeps its orientation, so the horizon and the far gallery stay
where the camera fit put them. Each key of the shot gets the median of the
detections nearest it (at least MIN of them); keys without enough are
interpolated between their neighbours, or left alone outside them. --write
adds the lift to each key's height in Assets/Campus/Scripts/HikariCamera.cs.
Run on a track fitted with the current camera (camera.txt from the
HIKARI_CALIBRATE run).
"""

import argparse
import re
from pathlib import Path

import numpy as np

from blocking import N, bounds, foc
from labels import identities, keypoints
from paths import destination
import place

SOURCE = Path(__file__).resolve().parents[2] / "Assets/Campus/Scripts/HikariCamera.cs"
KEY = re.compile(r"new Key\(([^)]*)\)")
MIN = 8


def samples():
    """(frame, lift in m) for every usable named detection."""
    pick, _ = identities()
    k = keypoints(pick)
    track = np.fromfile(destination, np.float32, offset=4).reshape(N, 276)
    E = place.camera(track[:, 275])
    out = []
    for n, j in zip(*np.nonzero(pick >= 0)):
        kk = k[n, j]
        if min(kk[1, 2], kk[2, 2], kk[15, 2], kk[16, 2]) < 0.6:
            continue
        foot = kk[15:17, :2].mean(0)
        span = np.linalg.norm(kk[1:3, :2].mean(0) - foot)
        if not (14 < foot[1] < 418 and 14 < foot[0] < 754) or span < 25:
            continue
        d = place.ray(n, foot, E)[1]
        depth = foc[n] * place.SPANS[j, 0] * np.sqrt(1 - min(0.9, (d[1] / np.linalg.norm(d)) ** 2)) / span
        out.append((n, 0.07 - (E[n] + depth * d)[1]))
    return np.array(out)


def keys(text):
    """Every Key in the file: (match, frame, pitch, range, height)."""
    found = []
    for m in KEY.finditer(text):
        a = [float(v.strip().rstrip("f")) for v in m.group(1).split(",")]
        found.append((m, int(a[0]), a[2], a[3], a[6]))
    return found


def lifts(shot, found, data):
    lo, hi = bounds[shot : shot + 2]
    mine = [f for f in found if lo <= f[1] < hi]
    frames = [f[1] for f in mine]
    edges = [lo] + [(a + b) / 2 for a, b in zip(frames, frames[1:])] + [hi]
    lift = []
    for i in range(len(mine)):
        v = data[(data[:, 0] >= edges[i]) & (data[:, 0] < edges[i + 1]), 1]
        lift.append(np.median(v) if len(v) >= MIN else np.nan)
    lift = np.array(lift)
    known = ~np.isnan(lift)
    if known.any():
        idx = np.arange(len(lift))
        inside = (idx > np.flatnonzero(known)[0]) & (idx < np.flatnonzero(known)[-1])
        # After the last measured key, while the camera still looks down from
        # above (eye 1.5 m or more) and the track lasts, hold the correction.
        # Lower keys, where the feet say nothing, and the crane into the stars
        # after the track keep the camera fit's values.
        eyes = np.array([h + r * np.sin(np.deg2rad(p)) for _, _, p, r, h in mine])
        held = (idx > np.flatnonzero(known)[-1]) & (np.array(frames) < N) & (eyes >= 1.5)
        fill = np.interp(idx, np.flatnonzero(known), lift[known])
        lift = np.where(known | inside | held, fill, 0.0)
    else:
        lift[:] = 0
    # Keep the eye above the flowers.
    for i, (_, _, pitch, rng, height) in enumerate(mine):
        eye = height + rng * np.sin(np.deg2rad(pitch))
        lift[i] = max(lift[i], 0.3 - eye)
    return mine, lift


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("shots", type=int, nargs="+")
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    text = SOURCE.read_text()
    found = keys(text)
    data = samples()
    edits = []
    for shot in args.shots:
        mine, lift = lifts(shot, found, data)
        for (m, frame, pitch, rng, height), dz in zip(mine, lift):
            print(f"shot {shot:2d} key {frame:4d}: height {height:.3f} -> {height + dz:.3f} ({dz:+.3f} m)")
            if abs(dz) >= 0.005:
                parts = m.group(1).split(",")
                parts[6] = f" {round(height + dz, 2):g}f"
                edits.append((m.start(1), m.end(1), ",".join(parts)))
    if args.write:
        for start, end, body in sorted(edits, reverse=True):
            text = text[:start] + body + text[end:]
        SOURCE.write_text(text)
        print(f"wrote {len(edits)} keys to {SOURCE.name}")


if __name__ == "__main__":
    main()
