"""The motion prior's terms for a film dance's fit (M19; tools/movie/fit.py --prior).

- **Natural.** The fitted channels pass through the prior (model.py) in 2 s windows: each member, every 12 frames,
  once per arm as the free one. The term is how far they move: motion like the concerts' barely moves. The windows run
  across cuts, because the dance goes on. Only the root's rates are hidden for a frame either side of a cut, where a
  take's mark changes. The film's spine is the game's spine times score.py's torso scale.
- **Unison.** An arm the film doesn't show is pulled toward what the shown members' arms do (unison.py: same or
  mirrored per take, weighted by how far the shown members agree).
- **Limits.** The muscles' limits are the concerts' 0.1 and 99.9 percentiles. The arms' come from the free arm. The
  spine's are scaled to the film's.

The prior runs on Metal when there is one (about 0.13 s a step for all eleven), the rest of the fit on the CPU.
"""

import json
import sys
from pathlib import Path

import numpy as np
import torch as th

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import FPS, LOCAL, OUT  # noqa: E402
from model import CHANNELS, NEGATE, SWAP, WINDOW, load  # noqa: E402
from unison import guess, weight  # noqa: E402

STRIDE = 12


def torso_scale(stats):
    from score import torso_scale as scale
    return scale(stats)


def limits(stats):
    """The fit's 22 muscles' (low, high) from the concerts, in the film's units."""
    p = np.array(stats["value"]["train"])
    low, high = p[:22, 0].copy(), p[:22, -1].copy()
    low[0:4], high[0:4] = low[4:8], high[4:8]  # both arms as the free (right) one
    torso = torso_scale(stats)
    low[16:19] /= torso
    high[16:19] /= torso
    return low.astype(np.float32), high.astype(np.float32)


class Natural:
    def __init__(self, N, M, bounds, device=None):
        stats = json.loads((OUT / "stats.json").read_text())
        self.device = th.device(device or ("mps" if th.backends.mps.is_available() else "cpu"))
        self.model = load(LOCAL / "prior.pt", self.device)
        for p in self.model.parameters():
            p.requires_grad_(False)
        self.torso = th.as_tensor(torso_scale(stats), dtype=th.float32)
        self.N, self.M = N, M
        self.starts = list(range(0, N - WINDOW + 1, STRIDE))
        # the root's rates are hidden a frame either side of a cut
        seen = np.ones((N, len(CHANNELS)), np.float32)
        for c in bounds[1:-1]:
            seen[max(c - 2, 0) : c + 2, 18:] = 0
        self.mask = th.as_tensor(np.stack([seen[a : a + WINDOW] for a in self.starts]), device=self.device)
        swap = th.as_tensor(SWAP[:25])
        sign = th.ones(25)
        sign[NEGATE] = -1
        self.swap, self.sign, self.channels = swap, sign, th.as_tensor(CHANNELS)

    def layout(self, muscles, xz, yaw):
        """The span layout (N, M, 25) of the fit's muscles (N, M, 22), stage positions (N, M, 2) and yaw (N, M, rad)."""
        m = th.cat([muscles[..., :16], muscles[..., 16:19] * self.torso, muscles[..., 19:]], -1)
        rate = lambda x: th.cat([x[1:2] - x[:1], (x[2:] - x[:-2]) / 2, x[-1:] - x[-2:-1]]) * FPS
        turn = th.rad2deg(rate(yaw))
        v = rate(xz)
        c, s = th.cos(yaw), th.sin(yaw)
        forward = v[..., 0] * s + v[..., 1] * c
        side = v[..., 0] * c - v[..., 1] * s
        return th.cat([m, turn[..., None], forward[..., None], side[..., None]], -1)

    def windows(self, muscles, xz, yaw):
        x = self.layout(muscles, xz, yaw).to(self.device)  # (N, M, 25)
        w = x.unfold(0, WINDOW, STRIDE)[: len(self.starts)]  # (W, M, 25, WINDOW)
        w = w.permute(1, 0, 3, 2).reshape(-1, WINDOW, 25)
        right = w[..., self.channels.to(self.device)]
        left = (w[..., self.swap.to(self.device)] * self.sign.to(self.device))[..., self.channels.to(self.device)]
        mask = self.mask.repeat(self.M, 1, 1)
        return th.cat([right, left]), th.cat([mask, mask])

    def __call__(self, muscles, xz, yaw):
        """The summed energy of every window (each the mean squared change in spreads over what it sees)."""
        x, mask = self.windows(muscles, xz, yaw)
        n = self.model.normalize(x)
        y, _, _ = self.model(n, mask)
        e = ((y - n) ** 2 * mask).sum((1, 2)) / mask.sum((1, 2))
        return e.sum().cpu()

    @th.no_grad()
    def per_window(self, muscles, xz, yaw):
        x, mask = self.windows(muscles, xz, yaw)
        n = self.model.normalize(x)
        y, _, _ = self.model(n, mask)
        return (((y - n) ** 2 * mask).sum((1, 2)) / mask.sum((1, 2))).cpu().numpy()


class Unison:
    """Targets for the arms the film doesn't show, from the shown members' arms (update() with the fit's current
    arms); loss() pulls each hidden arm toward its target by the target's weight."""

    def __init__(self, bounds, scale):
        self.bounds = bounds
        self.scale = th.as_tensor(scale, dtype=th.float32)  # the arm muscles' spreads in the concerts
        self.target = None

    def update(self, arms, seen):
        """arms: (N, M, 8) fitted arm muscles; seen: (N, M, 2) how surely the film shows each arm (0-1)."""
        N, M = seen.shape[:2]
        a = arms.reshape(N, M, 2, 4).astype(float)
        shown = seen > 0.5
        target = np.zeros_like(a)
        w = np.zeros((N, M, 2))
        for lo, hi in zip(self.bounds[:-1], self.bounds[1:]):
            best = None
            for mirrored in (False, True):
                g, n, spread = guess(a[lo:hi], shown[lo:hi], mirrored)
                wt = weight(n, spread)
                ok = shown[lo:hi] & (n >= 1)
                err = np.nanmean(((g - a[lo:hi]) ** 2).sum(-1)[ok]) if ok.any() else np.inf
                if best is None or err < best[0]:
                    best = (err, np.nan_to_num(g), wt)
            target[lo:hi], w[lo:hi] = best[1], best[2]
        self.target = th.as_tensor(target.reshape(N, M, 8), dtype=th.float32)
        self.weight = th.as_tensor(np.repeat(w * (1 - seen), 4, -1), dtype=th.float32)
        return float((w * (1 - seen) > 0.5).mean())

    def loss(self, arms):
        if self.target is None:
            return th.zeros(())
        return (self.weight * ((arms - self.target) / self.scale) ** 2).sum()


def arm_spread(stats):
    s = np.array(stats["std"][4:8])
    return np.tile(s, 2).astype(np.float32)
