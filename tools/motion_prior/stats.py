"""How the members move in the Fes×LIVE songs (M19): ranges, speeds, accelerations and couplings of the fit's channels.

    uv run --no-project --with numpy python -I tools/motion_prior/stats.py

Reads export.py's Local/motion-prior/dataset/ and writes out/motion-prior/stats.json and stats.md (git-ignored: they
are measured from game data). Speeds and accelerations are per second on the film's clock, within spans only. They
cover:
- per channel: percentiles of value, |speed| and |acceleration|, on the training songs and on the held-out ones;
- the 30 Hz recordings' speeds and accelerations against the 15 Hz ones', for how much the slower stream understates
  fast motion;
- how the channels move together, and left against right;
- the muscles MovieDance derives instead of fitting (shoulders, feet, chest), against its fixed rules and against a
  least-squares fit on the 22;
- the 2023 recordings' twist muscles, whose twist was already placed (twistDistribution false), against the rest.
"""

import json
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import CHANNEL_NAMES, DERIVED, FIT_MUSCLES, FPS, LOCAL, OUT, PAIRS  # noqa: E402

VALUE_PCT = [0.1, 1, 5, 50, 95, 99, 99.9]
MOTION_PCT = [50, 90, 99, 99.9]
TWISTS = [2, 6, 10, 14]  # arm and leg twist among the fit's channels


def load():
    d = LOCAL / "dataset"
    body = np.load(d / "body.npy", mmap_mode="r")
    root = np.load(d / "root.npy", mmap_mode="r")
    segments = json.loads((d / "segments.json").read_text())
    return body, root, segments


def channels(body, root, s):
    a, n = s["offset"], s["frames"]
    return np.c_[body[a : a + n][:, FIT_MUSCLES] / 1000.0, root[a : a + n]]


def gather(body, root, segments, keep):
    """Values, speeds and accelerations of the spans keep() picks (speeds and accelerations within spans only)."""
    vals, vels, accs = [], [], []
    for s in segments:
        if not keep(s):
            continue
        x = channels(body, root, s)
        vals.append(x)
        if len(x) > 2:
            vels.append(np.diff(x, axis=0) * FPS)
            accs.append(np.diff(x, 2, axis=0) * FPS * FPS)
    cat = lambda xs: np.concatenate(xs) if xs else np.zeros((0, len(CHANNEL_NAMES)))
    return cat(vals), cat(vels), cat(accs)


def pct(x, p):
    return np.percentile(x, p, axis=0).T.round(4).tolist() if len(x) else None


def derived(body, segments):
    """MovieDance's fixed rules for the muscles it derives, against a least-squares fit on the fitted 22."""
    rows = [body[s["offset"] : s["offset"] + s["frames"]] for s in segments if s["split"] == "train"]
    b = np.concatenate(rows)[::4] / 1000.0
    x = b[:, FIT_MUSCLES]
    design = np.c_[x, np.ones(len(x))]

    def rule(j):
        m = b
        if j in (37, 46):  # m[arm - 2] = max(0, m[arm] - 0.25) * 0.43
            return np.maximum(0, m[:, j + 2] - 0.25) * 0.43
        if j in (38, 47):  # m[arm - 1] = m[arm + 1] * 0.17
            return m[:, j + 2] * 0.17
        if j in (26, 34):  # m[leg + 5] = (1 - m[leg + 3]) * -0.35
            return (1 - m[:, j - 2]) * -0.35
        if j in (3, 4, 5):  # chest = spine
            return m[:, j - 3]
        return m[:, j - 6] * 0.5  # upper chest = half the spine

    out = {}
    for j, name in DERIVED.items():
        y = b[:, j]
        coef, *_ = np.linalg.lstsq(design, y, rcond=None)
        fitted = design @ coef
        out[name] = {
            "muscle": j,
            "spread": round(float(y.std()), 4),
            "rule_rms": round(float(np.sqrt(np.mean((rule(j) - y) ** 2))), 4),
            "fit_rms": round(float(np.sqrt(np.mean((fitted - y) ** 2))), 4),
            "coef": coef.round(4).tolist(),
        }
    return out


def main():
    body, root, segments = load()
    train = gather(body, root, segments, lambda s: s["split"] == "train")
    val = gather(body, root, segments, lambda s: s["split"] == "validation")
    fast = gather(body, root, segments, lambda s: s["split"] == "train" and s["rate"] >= 25)
    slow = gather(body, root, segments, lambda s: s["split"] == "train" and s["rate"] < 25)
    placed = gather(body, root, segments, lambda s: s["split"] == "train" and not s["twist"])
    spread = gather(body, root, segments, lambda s: s["split"] == "train" and s["twist"])
    v, sp, ac = train
    corr = np.corrcoef(v[::4, :22].T)
    speed_corr = np.corrcoef(sp[::4, :22].T)
    stats = {
        "channels": CHANNEL_NAMES,
        "frames": {"train": len(v), "validation": len(val[0]), "30 Hz": len(fast[0]), "15 Hz": len(slow[0])},
        "value_pct": VALUE_PCT,
        "motion_pct": MOTION_PCT,
        "value": {"train": pct(v, VALUE_PCT), "validation": pct(val[0], VALUE_PCT)},
        "speed": {"train": pct(np.abs(sp), MOTION_PCT), "validation": pct(np.abs(val[1]), MOTION_PCT),
                  "30 Hz": pct(np.abs(fast[1]), MOTION_PCT), "15 Hz": pct(np.abs(slow[1]), MOTION_PCT)},
        "acceleration": {"train": pct(np.abs(ac), MOTION_PCT), "validation": pct(np.abs(val[2]), MOTION_PCT),
                         "30 Hz": pct(np.abs(fast[2]), MOTION_PCT), "15 Hz": pct(np.abs(slow[2]), MOTION_PCT)},
        "std": v.std(0).round(4).tolist(),
        "speed_std": sp.std(0).round(4).tolist(),
        "acceleration_std": ac.std(0).round(4).tolist(),
        "correlation": corr.round(3).tolist(),
        "speed_correlation": speed_corr.round(3).tolist(),
        "symmetry": [{"left": CHANNEL_NAMES[a], "right": CHANNEL_NAMES[b],
                      "median": [round(float(np.median(v[:, a])), 3), round(float(np.median(v[:, b])), 3)],
                      "p99_speed": [round(float(np.percentile(np.abs(sp[:, a]), 99)), 3),
                                    round(float(np.percentile(np.abs(sp[:, b]), 99)), 3)],
                      "correlation": round(float(corr[a, b]), 3)} for a, b in PAIRS],
        "derived": derived(body, segments),
        "twist_2023": {CHANNEL_NAMES[c]: {"placed": pct(placed[0][:, c], [1, 50, 99]),
                                          "spread": pct(spread[0][:, c], [1, 50, 99])} for c in TWISTS},
    }
    # The fit's limits from the data: each muscle's 0.1 and 99.9 percentiles on the training songs.
    p = np.array(stats["value"]["train"])
    stats["limits"] = {"low": p[:22, 0].tolist(), "high": p[:22, -1].tolist()}
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / "stats.json").write_text(json.dumps(stats, ensure_ascii=False, indent=1))
    report(stats)
    print("wrote", OUT / "stats.json", "and", OUT / "stats.md")


def report(s):
    names = s["channels"]
    vt, st, at = (np.array(s[k]["train"]) for k in ("value", "speed", "acceleration"))
    lines = [f"# How the members move in the concerts' songs\n",
             f"{s['frames']['train']} training frames, {s['frames']['validation']} held out, at {FPS:.3f} fps. "
             "Muscles in Unity's units, speeds per second. The first three root channels are already rates (deg/s, "
             "m/s), so their speed and acceleration columns are those rates' first and second changes.\n",
             "| channel | 0.1% | 50% | 99.9% | speed 50% | 99% | 99.9% | accel 99% | 99.9% |",
             "|---|---|---|---|---|---|---|---|---|"]
    for i, n in enumerate(names):
        lines.append(f"| {n} | {vt[i, 0]:.2f} | {vt[i, 3]:.2f} | {vt[i, 6]:.2f} | {st[i, 0]:.2f} | {st[i, 2]:.2f} | "
                     f"{st[i, 3]:.2f} | {at[i, 2]:.1f} | {at[i, 3]:.1f} |")
    f, sl = np.array(s["acceleration"]["30 Hz"]), np.array(s["acceleration"]["15 Hz"])
    fs, ss = np.array(s["speed"]["30 Hz"]), np.array(s["speed"]["15 Hz"])
    lines += ["\n## 30 Hz against 15 Hz recordings (median over the 22 muscles of the ratio)\n",
              f"- 99th-percentile speed: {np.median(fs[:22, 2] / ss[:22, 2]):.2f}x",
              f"- 99th-percentile acceleration: {np.median(f[:22, 2] / sl[:22, 2]):.2f}x",
              f"- 99.9th-percentile acceleration: {np.median(f[:22, 3] / sl[:22, 3]):.2f}x",
              "\n## Derived muscles: MovieDance's rule against a linear fit on the 22 (RMS, muscle units)\n",
              "| muscle | spread | rule | fit |", "|---|---|---|---|"]
    for n, d in s["derived"].items():
        lines.append(f"| {n} | {d['spread']:.3f} | {d['rule_rms']:.3f} | {d['fit_rms']:.3f} |")
    lines += ["\n## Left against right\n", "| pair | medians | 99% speeds | correlation |", "|---|---|---|---|"]
    for p in s["symmetry"]:
        lines.append(f"| {p['left']} / {p['right']} | {p['median']} | {p['p99_speed']} | {p['correlation']} |")
    lines += ["\n## Twist in the 2023 recordings (1/50/99%)\n"]
    for n, d in s["twist_2023"].items():
        lines.append(f"- {n}: placed {d['placed']}, spread {d['spread']}")
    (OUT / "stats.md").write_text("\n".join(lines) + "\n")


if __name__ == "__main__":
    main()
