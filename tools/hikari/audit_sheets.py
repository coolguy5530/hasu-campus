"""Identity-audit sheets: uv run --with numpy --with scipy --with opencv-python python -B tools/hikari/audit_sheets.py SHOT [STEP]   (from the project root)
Writes Local/audit/shot_SS_K.jpg: film frames at 768x432 (true coordinates, grid every 50 px),
each detector track of the shot drawn with its number, 2 tiles per row, up to 8 tiles per sheet."""
import sys
import cv2
import numpy as np
sys.path.insert(0, 'tools/hikari')
from blocking import bounds
from tracks import load

PALETTE = [(255, 80, 80), (80, 255, 80), (80, 160, 255), (255, 255, 80), (255, 80, 255), (80, 255, 255),
           (255, 160, 40), (160, 80, 255), (255, 255, 255), (40, 200, 160)]
s = int(sys.argv[1]); step = int(sys.argv[2]) if len(sys.argv) > 2 else 6
lo, hi = bounds[s:s + 2]
tracks = load()[s]
frames = list(range(lo, hi, step)) + ([hi - 1] if (hi - 1 - lo) % step else [])
tiles = []
for n in frames:
    im = cv2.resize(cv2.imread('Local/hd/%04d.jpg' % n), (768, 432), interpolation=cv2.INTER_AREA)
    for g in range(50, 768, 50): cv2.line(im, (g, 0), (g, 431), (90, 90, 90), 1)
    for g in range(50, 432, 50): cv2.line(im, (0, g), (767, g), (90, 90, 90), 1)
    for i, t in enumerate(tracks):
        if n not in t['frames']:
            continue
        k = t['frames'].index(n)
        x0, y0, x1, y1 = np.array(t['box'][k]).astype(int)
        c = PALETTE[i % len(PALETTE)][::-1]
        cv2.rectangle(im, (x0, y0), (x1, y1), c, 1)
        hx, hy = np.array(t['head'][k]).astype(int)
        cv2.circle(im, (hx, hy), 4, c, -1)
        cv2.putText(im, str(i), (hx + 5, hy - 5), 0, .7, (0, 0, 0), 4)
        cv2.putText(im, str(i), (hx + 5, hy - 5), 0, .7, c, 2)
    cv2.putText(im, f'shot {s} frame {n}', (5, 22), 0, .7, (0, 0, 0), 4)
    cv2.putText(im, f'shot {s} frame {n}', (5, 22), 0, .7, (255, 255, 255), 2)
    tiles.append(im)
for p in range(0, len(tiles), 8):
    part = tiles[p:p + 8]
    if len(part) % 2: part.append(np.zeros_like(part[0]))
    cv2.imwrite('Local/audit/shot_%02d_%d.jpg' % (s, p // 8), np.vstack([np.hstack(part[i:i + 2]) for i in range(0, len(part), 2)]), [1, 82])
print(s, len(frames), 'frames', (len(tiles) + 7) // 8, 'sheets', len(tracks), 'tracks')
