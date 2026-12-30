#!/usr/bin/env python3
"""The collision meshes for Unity, one per place: Local/collision_NN.bin (git-ignored: game geometry).

The places' meshes come out of the game's bundles unreadable to scripts (91 of stage 38's, 2026-12-22: Unity keeps them
on the GPU only, and the scenes have no colliders), so each collision mesh comes from our own export of the same scene,
public/assets/live/stage/3d_stage_NN.glb (export_live_stage.py): stage 38, the campus, and the members' With×MEETS rooms
(make_manifest.py ROOMS), the music halls' versions and the With×MEETS club rooms (EXTRA_STAGES). The two halls
(school, dorm) use the story's prop exports in 3d/ppadv, and so do the story's sets (STORY_SETS,
public/assets/3d/ppadv/<id>/<id>.glb, without the objects their prefab has inactive). The campus with the story's
courtyard and gate laid on it (CampusStoryGround.cs) has its own cuts (CUTS): collision_38_base, collision_38_gate, collision_38_under and
collision_<set>_campus for each set in STORY_GROUND. Each is cut down as the browser's
floor is (src/campus/ground.ts):
every mesh but the moving lights, beams, effects, the sky's effect set, the crowd, the far base plane under everything
(Ground_outfield_base), additive materials and those Unity draws see-through (_Surface 1 or _ZWrite 0). Inactive
objects aren't in the export.

What a collider leaves out that the walk still draws between a camera and a face (#164: the gate's light strings across
Ginko's in her first talk with Kaho) goes in a second mesh beside it, Local/occluders_NN.bin, which only the story's
cameras see (TalkCamera, through CampusOccluders' physics scene of their own): the additive and see-through meshes, and in the sets laid on the
campus the trees' leaves and the snow on them; not the lights, beams, effects or crowd above, the sky, or the shadow
and moon cards (flat on what they shade, or far off). No file where a place has none.

Format (little-endian): uint32 vertex count, uint32 index count, float32 xyz per vertex (glTF space: Unity mirrors x
and turns the triangles round), uint32 per index.

Usage: uv run --with numpy --with brotli python -I tools/make_collision.py [NN ...]
(no ids: every place)
"""
from __future__ import annotations

import gzip
import json
import os
import re
import struct
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
LOCAL = HERE.parent / "Local"
# our stage exports in the asset store: HASU_ASSET_STORE, else the hasu-web-reader checkout's (HASU_WEB_READER)
STORE = Path(os.environ.get("HASU_ASSET_STORE", Path(os.environ.get("HASU_WEB_READER", Path.home() / "github" / "hasu-web-reader")) / "public" / "assets"))
STAGES = STORE / "live" / "stage"
PPADV = STORE / "3d" / "ppadv"
HALLS = {"school": "ppadv148_schoolhouse_hallway2f", "dorm": "ppadv190_corridor_dorm"}
# the places, as make_manifest.py lists them: the campus, the members' rooms, the two halls, the music halls' versions
# and the With×MEETS club rooms, the story sets (CampusPlaces.cs)
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE))
from make_manifest import EXTRA_STAGES, ROOMS, STORY_GROUND, STORY_SETS, VENUE_STAGES  # noqa: E402

PLACES = ["38", *ROOMS, *HALLS, *EXTRA_STAGES, *VENUE_STAGES, *STORY_SETS]
SKIP = re.compile(r"fixture|movingspot|beam|effect|skyeffect|flare|laser|outfield_base|audience|mob_", re.I)
# a set the walk hides (CampusPlaces' venues, PlaceDef.hide: by name, at any depth): the dome's post-show dressing, which
# the browser shows only in the エキシビション's AFTER talk (its venueSets.ts), never in a song; static-batched nodes name
# their renderer's path
HIDDEN = {"30": ("Sc_bg030_AkibaDome_AfterMC",)}
# a story set's piece a place adds where the set has it (CampusPlaces' PlaceDef.borrow): the club room's back, which
# With×MEETS 03 leaves out for its stream's camera and the story's club room has on the same room
BORROW = {"03": ("ppadv101_clubroom", "Art_pp019_BackFurnitureA")}
# and at the venues the pale light's glow over the audience floor (VFX_pale_light*/powa_Floor, an effect mesh curving up
# to 2.8 m over it, which the material checks don't catch); the 1st hall's versions have it too and keep it for now
VENUE_SKIP = re.compile(r"powa_floor", re.I)
# but the beach's sand where its crowd stands is a floor, not the crowd ("beach_Audience (batched)")
KEEP = re.compile(r"/beach_Audience")
# The story's courtyard and gate sets laid on the campus (CampusStoryGround.cs, whose lists these mirror): stage 38's
# pieces under them, by (group under Sc_bg038_Gakuen_all_00, name; None for the whole group), and the December dressing
# on the gate road (roots). collision_38_base is stage 38 without either, collision_38_gate its gate pieces (at Halloween
# and in December, when the gate is stage 38's own), and collision_<set>_campus each set without its pieces the walk hides
# (paths under its scene root, CampusStoryGround's Frame.hide)
UNDER_COURTYARD = {("ground", "Ground_main"), ("ground", "Ground_main_kaidan"), ("ground", "Ground_main_nakaniwa"),
                   ("ground", "Ground_main_Snow"), ("kousya", None), ("snow_kousya", None), ("prop", "bush"),
                   ("prop", "polelight_plane"), ("prop", "tesuri"), ("prop", "tree_cross"), ("prop", "ueki_plane"),
                   ("tyuukei", "06_watarirouka"), ("enkei", "tree_flat")}
UNDER_GATE = {("seimon", None), ("snow_seimon", None), ("prop", "seimon_bush"), ("ground", "Ground_outfield_seimon")}
GATE_DRESSING = {"Densyoku_2512", "VFX_pale_light_Gakuen"}
COURTYARD_SETS = [s for s in STORY_GROUND if "courtyard" in s]
GATE_SETS = [s for s in STORY_GROUND if "schoolgate" in s]
CAMPUS_HIDE = {**{s: ("trees/tree_big",) for s in COURTYARD_SETS}, **{s: ("shcool", "watari", "trees/tree", "trees/tree_far") for s in GATE_SETS}}
STAGE_ROOT = "Sc_bg038_Gakuen_all_00"


def piece_of(path: str, renderer: str):
    """A stage 38 node's (group, name) under Sc_bg038_Gakuen_all_00/Sc_bg038_Gakuen_all_00 (a static-batched node names
    its renderer's path), or None."""
    for s in (renderer, path):
        parts = [x for x in s.split("/") if x]
        for i in range(len(parts) - 2):
            if parts[i] == parts[i + 1] == STAGE_ROOT:
                return parts[i + 2], parts[i + 3] if i + 3 < len(parts) else parts[i + 2]
    return None


def under(pieces, path: str, renderer: str) -> bool:
    pc = piece_of(path, renderer)
    return pc is not None and any(g == pc[0] and (n is None or n == pc[1]) for g, n in pieces)


def gate_dressing(path: str) -> bool:
    parts = [x for x in path.split("/") if x]
    return len(parts) > 1 and parts[1] in GATE_DRESSING


# what a laid set's collider leaves out besides its hidden pieces: its sky dome (an invisible bowl round the walk) and its
# trees' leaves and the snow on them (the avenue's cherries hang to 0.95 m over the road): under trees/, only the trunks
# (their "Wood" material) and the low hedges (groves) stay
GROUND_SKIP = re.compile(r"/sky(/|$)")
LEAF_SNOW = re.compile(r"/Snow/(Snow|L02)(/|$)")
# the see-through cards that don't stand between a camera and a face: shadows laid on what they shade, and the moon
UNSEEN = re.compile(r"shadow|/moon(/|$)", re.I)
TRUNK = re.compile(r"Wood", re.I)
# the campus's cut versions: output id → (source place, which meshes it keeps: (path, renderer) → bool)
CUTS = {
    "38_base": ("38", lambda p, r: not under(UNDER_COURTYARD | UNDER_GATE, p, r) and not gate_dressing(p)),
    "38_gate": ("38", lambda p, r: under(UNDER_GATE, p, r) or gate_dressing(p)),
    # and all of stage 38 under the sets, up instead while a show steps them aside (CampusStoryGround.Shown)
    "38_under": ("38", lambda p, r: under(UNDER_COURTYARD | UNDER_GATE, p, r) or gate_dressing(p)),
    **{f"{s}_campus": (s, lambda p, r, s=s: not GROUND_SKIP.search(p) and not any(
        "/".join([x for x in p.split("/") if x][2:] + [""]).startswith(h + "/") for h in CAMPUS_HIDE[s]))
       for s in CAMPUS_HIDE},
}
CT = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}
NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def load_glb(src: Path):
    """A GLB's JSON and a reader of its accessors."""
    b = src.read_bytes()
    if b[:2] == b"\x1f\x8b":
        b = gzip.decompress(b)
    if b[:4] != b"glTF":
        import brotli  # noqa: PLC0415 (the store keeps GLBs Brotli-encoded since #196)
        b = brotli.decompress(b)
    n = struct.unpack("<I", b[12:16])[0]
    j = json.loads(b[20:20 + n])
    off = 20 + n
    blen = struct.unpack("<I", b[off:off + 4])[0]
    binc = b[off + 8: off + 8 + blen]

    def acc(i):
        a = j["accessors"][i]
        bv = j["bufferViews"][a["bufferView"]]
        k, dt = NC[a["type"]], np.dtype(CT[a["componentType"]])
        o = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        st = bv.get("byteStride") or dt.itemsize * k
        raw = np.frombuffer(binc, np.uint8, st * (a["count"] - 1) + dt.itemsize * k, o)
        rows = np.lib.stride_tricks.as_strided(raw, (a["count"], dt.itemsize * k), (st, 1))
        return np.ascontiguousarray(rows).view(dt).reshape(a["count"], k)

    return j, acc


def local(nd):
    if "matrix" in nd:
        return np.array(nd["matrix"], dtype=np.float64).reshape(4, 4).T
    t = nd.get("translation", [0, 0, 0])
    x, y, z, w = nd.get("rotation", [0, 0, 0, 1])
    s = nd.get("scale", [1, 1, 1])
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4)
    m[:3, :3] = r * np.array(s)
    m[:3, 3] = t
    return m


# The gate sets model the courtyard side coarsely, and their ground (lawns, roads, the snow on them) lies over the
# courtyard set's, up to 0.8 m above its banks and steps, which walls the courtyard off. So the walk draws cut copies of
# those pieces (Local/ground_<set>.bin; CampusStoryGround draws them with the game's own materials: the lightmap is a
# material texture read through the second UV set), without their triangles over the courtyard set's ground, and the
# avenue's paving only where it lies on it (within ON_IT). Their triangles are split to SEAM first, and one is kept
# where any corner is off the courtyard's ground, so the seam has no gaps. The gate sets' colliders take the same cuts.
GATE_GROUND = {"ground/grass": False, "ground/road1": False, "ground/polySurface1694": False, "Snow/snow_ground2": False,
               "ground/brick": True, "ground/asphalt1": True, "Snow/brick_snow": True}  # path → whether it's paving
COURTYARD_GROUND = ("ground/grass", "ground/road", "shcool/ground")
# where the sets stand on stage 38 (CampusStoryGround's frames in glTF space: x mirrored, so the turn reversed)
FRAMES = {"courtyard": ((-35.532, -4.497, 35.865), -77.351), "gate": ((0.057, -1.268, 6.174), 0.0)}
CELL, SEAM, ON_IT = 0.5, 1.0, 0.15
# the row of low bollards across the avenue's south end in the gate sets (objexts: 0.35 to 0.45 m tall, 1.2 m apart), left
# out of their colliders: a person passes between them, the NavMesh's 0.3 m agent on 0.25 m voxels doesn't, and the
# members' way from the avenue to the school would go out of the gate and round (stage 38 has two posts there)
BOLLARDS = ("objexts", 10.0, 11.0, 6.0)  # piece, world z from, to, |x| under


def frame(kind: str):
    (x, y, z), yaw = FRAMES[kind]
    c, s = np.cos(np.radians(yaw)), np.sin(np.radians(yaw))
    m = np.eye(4)
    m[:3, :3] = [[c, 0, s], [0, 1, 0], [-s, 0, c]]
    m[:3, 3] = (x, y, z)
    return m


def set_pieces(set_id: str, wanted):
    """A story set's pieces (paths under its scene root) in its root's frame: path → [(material, pos, normal, uv0, uv1, indices)]."""
    j, acc = load_glb(PPADV / set_id / f"{set_id}.glb")
    out = {}

    def walk(i, parent, parts, is_root=False):
        nd = j["nodes"][i]
        if not is_root and (nd.get("extras") or {}).get("active") is False:
            return
        m = parent if is_root else parent @ local(nd)
        parts = parts + [nd.get("name", "")]
        path = "/".join(parts[2:])
        if "mesh" in nd and path in wanted:
            for pr in j["meshes"][nd["mesh"]]["primitives"]:
                a = pr["attributes"]
                pos = acc(a["POSITION"]).astype(np.float64)
                nrm = acc(a["NORMAL"]).astype(np.float64) if "NORMAL" in a else np.tile([0.0, 1.0, 0.0], (len(pos), 1))
                uv0 = acc(a["TEXCOORD_0"]).astype(np.float64) if "TEXCOORD_0" in a else np.zeros((len(pos), 2))
                uv1 = acc(a["TEXCOORD_1"]).astype(np.float64) if "TEXCOORD_1" in a else uv0
                ind = acc(pr["indices"]).reshape(-1, 3).astype(np.int64) if "indices" in pr else np.arange(len(pos)).reshape(-1, 3)
                pos = (np.c_[pos, np.ones(len(pos))] @ m.T)[:, :3]
                nrm = nrm @ m[:3, :3].T
                nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
                out.setdefault(path, []).append((pr.get("material"), pos, nrm, uv0, uv1, ind))
        for c in nd.get("children", []):
            walk(c, m, parts)

    for root in j["scenes"][j.get("scene", 0)]["nodes"]:
        walk(root, np.eye(4), [], is_root=True)
    return out


_cover = None


def courtyard_cover():
    """The courtyard set's ground from above, on stage 38: its height in each CELL (NaN off it), and the grid's corner."""
    global _cover
    if _cover is None:
        # (the courtyard's versions share their ground: the gate sets are cut once, against the day's)
        courtyards = [s for s in STORY_GROUND if "courtyard" in s]
        first = set_pieces(courtyards[0], COURTYARD_GROUND)
        for other in courtyards[1:]:
            theirs = set_pieces(other, COURTYARD_GROUND)
            same = first.keys() == theirs.keys() and all(
                len(a) == len(b) and all(np.allclose(x[1], y[1]) and np.array_equal(x[5], y[5]) for x, y in zip(a, b))
                for a, b in zip((first[k] for k in sorted(first)), (theirs[k] for k in sorted(first))))
            if not same:
                sys.exit(f"{other}'s ground isn't {courtyards[0]}'s: the gate sets' cut would be wrong beside it")
        world = frame("courtyard")
        tris = []
        for prims in first.values():
            for _, pos, _, _, _, ind in prims:
                tris.append(((np.c_[pos, np.ones(len(pos))] @ world.T)[:, :3])[ind])
        t = np.concatenate(tris)
        x0, z0 = t[..., 0].min() - 1, t[..., 2].min() - 1
        w, h = int((t[..., 0].max() + 1 - x0) / CELL) + 1, int((t[..., 2].max() + 1 - z0) / CELL) + 1
        grid = np.full((h, w), np.nan)
        for a, b, c in t:
            lo = np.floor((np.minimum(np.minimum(a, b), c) - [x0, 0, z0]) / CELL).astype(int)
            hi = np.ceil((np.maximum(np.maximum(a, b), c) - [x0, 0, z0]) / CELL).astype(int)
            xs, zs = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[2], hi[2] + 1))
            px, pz = x0 + (xs + 0.5) * CELL, z0 + (zs + 0.5) * CELL
            d = (b[2] - c[2]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[2] - c[2])
            if abs(d) < 1e-12:
                continue
            l1 = ((b[2] - c[2]) * (px - c[0]) + (c[0] - b[0]) * (pz - c[2])) / d
            l2 = ((c[2] - a[2]) * (px - c[0]) + (a[0] - c[0]) * (pz - c[2])) / d
            l3 = 1 - l1 - l2
            inside = (l1 >= -1e-6) & (l2 >= -1e-6) & (l3 >= -1e-6) & (xs >= 0) & (zs >= 0) & (xs < w) & (zs < h)
            y = l1 * a[1] + l2 * b[1] + l3 * c[1]
            gz, gx = zs[inside], xs[inside]
            grid[gz, gx] = np.fmax(grid[gz, gx], y[inside])
        _cover = grid, x0, z0
    return _cover


def split(pos, nrm, uv0, uv1, ind, longest):
    """Triangles split at their longest edge's middle until no edge is longer than `longest` (a shared edge splits at
    the same point from both sides, so no cracks)."""
    pos, nrm, uv0, uv1 = [list(a) for a in (pos, nrm, uv0, uv1)]
    todo, done = [tuple(t) for t in ind], []
    while todo:
        a, b, c = todo.pop()
        edges = [(np.linalg.norm(np.subtract(pos[a], pos[b])), a, b, c), (np.linalg.norm(np.subtract(pos[b], pos[c])), b, c, a),
                 (np.linalg.norm(np.subtract(pos[c], pos[a])), c, a, b)]
        length, p, q, r = max(edges)
        if length <= longest:
            done.append((a, b, c))
            continue
        k = len(pos)
        pos.append((np.add(pos[p], pos[q])) / 2)
        n = np.add(nrm[p], nrm[q])
        nrm.append(n / max(np.linalg.norm(n), 1e-9))
        uv0.append(np.add(uv0[p], uv0[q]) / 2)
        uv1.append(np.add(uv1[p], uv1[q]) / 2)
        todo += [(p, k, r), (k, q, r)]  # (the winding kept: p→q→r becomes p→k→r and k→q→r)
    return np.array(pos), np.array(nrm), np.array(uv0), np.array(uv1), np.array(done, dtype=np.int64)


def cut_ground(set_id: str):
    """A gate set's ground pieces cut off the courtyard set's (GATE_GROUND), in its root's frame: path → [(material, pos,
    normal, uv0, uv1, indices)]."""
    grid, x0, z0 = courtyard_cover()
    world = frame("gate")
    out = {}
    for path, prims in set_pieces(set_id, GATE_GROUND).items():
        for mat, pos, nrm, uv0, uv1, ind in prims:
            pos, nrm, uv0, uv1, ind = split(pos, nrm, uv0, uv1, ind, SEAM)
            w = (np.c_[pos, np.ones(len(pos))] @ world.T)[:, :3]
            gx = np.clip(((w[:, 0] - x0) / CELL).astype(int), 0, grid.shape[1] - 1)
            gz = np.clip(((w[:, 2] - z0) / CELL).astype(int), 0, grid.shape[0] - 1)
            inside = (w[:, 0] >= x0) & (w[:, 2] >= z0) & (w[:, 0] < x0 + grid.shape[1] * CELL) & (w[:, 2] < z0 + grid.shape[0] * CELL)
            under = np.where(inside, grid[gz, gx], np.nan)  # the courtyard's ground under each corner
            off = np.isnan(under)
            keep = off[ind].any(axis=1)
            if GATE_GROUND[path]:
                keep |= (np.abs(w[:, 1] - np.nan_to_num(under, nan=1e9))[ind] <= ON_IT).all(axis=1)
            ind = ind[keep]
            used = np.unique(ind)
            remap = np.full(len(pos), -1)
            remap[used] = np.arange(len(used))
            out.setdefault(path, []).append((mat, pos[used], nrm[used], uv0[used], uv1[used], remap[ind]))
    return out


def write_ground(set_id: str):
    """Local/ground_<set>.bin: uint32 pieces; each: uint16 path length, the path (UTF-8), uint32 submeshes; each: uint32
    vertices, uint32 indices, float32 position xyz, normal xyz, uv0 uv, uv1 uv per vertex (glTF space, the set's root
    frame: Unity mirrors x), uint32 per index."""
    pieces = cut_ground(set_id)
    out = LOCAL / f"ground_{set_id}.bin"
    tris = 0
    with out.open("wb") as f:
        f.write(struct.pack("<I", len(pieces)))
        for path, prims in pieces.items():
            pb = path.encode()
            f.write(struct.pack("<H", len(pb)) + pb + struct.pack("<I", len(prims)))
            for _, pos, nrm, uv0, uv1, ind in prims:
                f.write(struct.pack("<II", len(pos), ind.size))
                f.write(np.c_[pos, nrm, uv0, uv1].astype("<f4").tobytes())
                f.write(ind.astype("<u4").tobytes())
                tris += len(ind)
    print(f"{out}: {len(pieces)} pieces, {tris} triangles, {out.stat().st_size / 1e6:.1f} MB")
    return pieces


def write(name: str):
    stage, keep = CUTS.get(name, (name, None))
    is_story = stage.startswith("ppadv")
    prop = HALLS.get(stage, stage if is_story else None)
    src = PPADV / prop / f"{prop}.glb" if prop else STAGES / f"3d_stage_{stage}.glb"
    if not src.exists():
        print(f"WARNING: {name}: {src} not found in local store, skipping", file=sys.stderr)
        return
    out = LOCAL / f"collision_{name}.bin"
    occ_out = LOCAL / f"occluders_{name}.bin"
    # (rewritten below where the place has any: none left from an earlier run)
    occ_out.unlink(missing_ok=True)
    j, acc = load_glb(src)
    # a gate set laid on the campus: its ground cut off the courtyard's (written for the walk to draw, and collided with)
    ground = write_ground(stage) if name.endswith("_campus") and stage in GATE_SETS else {}

    def solid(mat_index):
        if mat_index is None:
            return True
        m = j["materials"][mat_index]
        ex = m.get("extras") or {}
        f = (ex.get("unity") or {}).get("floats") or {}
        return not ex.get("additive") and f.get("_Surface", 0) != 1 and f.get("_ZWrite", 1) != 0

    def leafy(path, mat_index):
        mat = j["materials"][mat_index].get("name", "") if mat_index is not None else ""
        return ("/trees/" in path and "/groves" not in path and not TRUNK.search(mat)) or bool(LEAF_SNOW.search(path))

    def placed(pr, m):
        """A primitive's vertices placed by m, and its indices."""
        pos = acc(pr["attributes"]["POSITION"]).astype(np.float64)
        ind = acc(pr["indices"]).reshape(-1).astype(np.uint32) if "indices" in pr else np.arange(len(pos), dtype=np.uint32)
        return (np.c_[pos, np.ones(len(pos))] @ m.T)[:, :3], ind

    verts, idx, used, left = [], [], 0, 0
    base = 0
    # the occluders: (vertices, indices) and their count
    occ, occ_base, occ_used = ([], []), 0, 0

    def walk(i, parent, path, is_root=False):
        nonlocal base, used, left, occ_base, occ_used
        nd = j["nodes"][i]
        extras = nd.get("extras") or {}
        if is_story and not is_root and extras.get("active") is False:
            return
        # a story set's root goes at the origin in Unity, scaled there as the story scales it (CampusPlaces.SpawnStorySet)
        m = parent if (is_story and is_root) else (parent @ local(nd))
        p = f"{path}/{nd.get('name', '')}"
        if any(f"/{h}/" in p + "/" or f"/{h}/" in "/" + str(extras.get("renderer", "")) for h in HIDDEN.get(stage, ())):
            return
        if "mesh" in nd and not nd.get("skin") and (KEEP.search(p) or not SKIP.search(p)) and not (stage in VENUE_STAGES and VENUE_SKIP.search(p)) \
                and (keep is None or keep(p, str(extras.get("renderer", "")))):
            piece = "/".join([x for x in p.split("/") if x][2:])
            for pr in j["meshes"][nd["mesh"]]["primitives"]:
                if pr.get("mode", 4) != 4 or not solid(pr.get("material")) or (name.endswith("_campus") and leafy(p, pr.get("material"))) \
                        or piece in ground:
                    left += 1
                    # (drawn, but not walked into: seen by the story's cameras)
                    if pr.get("mode", 4) == 4 and piece not in ground and not UNSEEN.search(p):
                        w, ind = placed(pr, m)
                        occ[0].append(w.astype(np.float32))
                        occ[1].append(ind + occ_base)
                        occ_base += len(w)
                        occ_used += 1
                    continue
                w, ind = placed(pr, m)
                if ground and piece == BOLLARDS[0]:
                    c = ((np.c_[w, np.ones(len(w))] @ frame("gate").T)[:, :3])[ind.reshape(-1, 3)].mean(axis=1)
                    row = (c[:, 2] >= BOLLARDS[1]) & (c[:, 2] <= BOLLARDS[2]) & (np.abs(c[:, 0]) < BOLLARDS[3])
                    ind = ind.reshape(-1, 3)[~row].reshape(-1)
                verts.append(w.astype(np.float32))
                idx.append(ind + base)
                base += len(w)
                used += 1
        for c in nd.get("children", []):
            walk(c, m, p, is_root=False)

    for root in j["scenes"][j.get("scene", 0)]["nodes"]:
        walk(root, np.eye(4), "", is_root=True)
    # a story set's piece the walk adds to the scene (CampusPlaces' PlaceDef.borrow): where the set has it, its root at
    # the origin (the helpers above read the set's file once j and acc are rebound to it)
    story, wanted = BORROW.get(name, (None, None))
    borrowed = PPADV / story / f"{story}.glb" if story else None
    if borrowed and not borrowed.exists():
        print(f"WARNING: {name}: {borrowed} not found in local store: written without {wanted}, which the walk draws", file=sys.stderr)
        borrowed = None
    if borrowed:
        j, acc = load_glb(borrowed)
        is_story = True
        parents = {c: i for i, nd in enumerate(j["nodes"]) for c in nd.get("children", [])}
        at = next((i for i, nd in enumerate(j["nodes"]) if nd.get("name") == wanted), None)
        if at is None:
            print(f"WARNING: {name}: no {wanted} in {borrowed}: written without it, which the walk draws", file=sys.stderr)
    if borrowed and at is not None:
        chain = [at]
        while chain[-1] in parents:
            chain.append(parents[chain[-1]])
        m = np.eye(4)
        for i in reversed(chain[1:-1]):  # (below the set's root, above the piece)
            m = m @ local(j["nodes"][i])
        walk(at, m, f"/{story}/{story}")
    for prims in ground.values():
        for _, pos, _, _, _, ind in prims:
            verts.append(pos.astype(np.float32))
            idx.append(ind.reshape(-1).astype(np.uint32) + base)
            base += len(pos)
            used += 1
    if not verts:
        print(f"WARNING: {name}: no solid primitives found, skipping", file=sys.stderr)
        return
    LOCAL.mkdir(exist_ok=True)
    save(out, verts, idx)
    print(f"{out}: {used} primitives ({left} left out), {sum(map(len, verts))} vertices, {sum(map(len, idx)) // 3} triangles, {out.stat().st_size / 1e6:.1f} MB")
    if occ_used:
        save(occ_out, *occ)
        print(f"{occ_out}: {occ_used} primitives, {sum(map(len, occ[1])) // 3} triangles")


def save(out: Path, verts: list, idx: list):
    """A mesh in the format above."""
    v = np.concatenate(verts)
    ix = np.concatenate(idx)
    with out.open("wb") as f:
        f.write(struct.pack("<II", len(v), len(ix)))
        f.write(v.astype("<f4").tobytes())
        f.write(ix.astype("<u4").tobytes())


def main():
    for name in sys.argv[1:] or [*PLACES, *HALLS, *CUTS]:
        write(name)


if __name__ == "__main__":
    main()
