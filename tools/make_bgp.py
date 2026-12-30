#!/usr/bin/env python3
"""The Bloom Garden Party's field stage and festival, from the private backup of the 蓮を散歩 mirror: Local/bgp.bin.

Not from the game: the game has no outdoor Bloom Garden Party stage, and no festival on the campus. The user's source
order (CLAUDE.md, the user 2026-12-24): the game first, then the mirror's backup, then our own; and the user's decision
(2026-12-29, #177): with the Bloom Garden Party switch on, the mirror's field stage replaces M14's composed one, and its
stage banners and screens, festival and fairy lights come with it. Never committed: it stays in Local/ (git-ignored), as
the game's data does (docs/data-not-from-the-dump.md, "outside the game").

What it takes, by the mirror's own names (its site built them in code: app.js's Lb and Kb):
- the stage (`live-set`), its three sets' own pieces (the site's sceneStates: the opening set's picture `live-theme`;
  the closed curtain `live-sceneB`; the open set's staircase `live-sceneC` and the windows' picture `live-window`), the
  emblem `live-medal`, the banners along the track `live-banners`, and the flowers on and around it;
- the festival (`festival`, the stalls' wares `market-goods`, their signs `signs`, the gate's `title`, the
  `info-board`s, the avenue's `banners`, the stalls, posts, urns, pillars, lanterns and open hatches `prop-*`, and the
  flowers on them), with the lit hatches (`prop-lit`) and `fairy-lights` the mirror shows only at night (its viewer's
  setMood). The shut hatches (`prop-shut`) stay out: the mirror never shows them. The cars (`prop-sedan` and the rest)
  aren't the festival's.

Where (the mirror's scene/raw: scene.json and its gzip packs; scene/inst.json for the instanced props' full
placements, which the scene's own capture only has for those near its camera): its space is stage 38 exported as glTF,
x mirrored and raised 1.28 m (its outfield is at y −15.345, the walk's −16.625; 26 of 60 points across the campus differ
by exactly that, the rest where the game's collision isn't its drawn ground), so each point becomes (−x, y − 1.28, z) and
each triangle's winding is turned back. A mesh drawn in several pieces (the site split big ones for culling) is one mesh.

Colours, as the site's shaders give them by day, without shadows (its day light: `light()` with its m1 material's
uniforms, occlusion 1): the stage's `pigment` × light × its daytime occlusion (`baked`.y, as 0.48 + 0.64 × it); the
festival's `tone` × light, its glowing kind (5) unlit; the pictures' textures × light × 0.45 plus their glow (Cb's), or ×
light; then the mirror viewer's tone curve to the screen (its pipeline's `tone()`: the walk draws in gamma space). The
walk draws them unlit (Assets/Campus/Shaders/MirrorUnlit.shader). The flowers keep the site's atlas and tints
(MirrorFlower.shader), with their light per flower (its flower shader's); the fairy lights the site's billboards
(MirrorFairyLight.shader).

Local/bgp.bin, little-endian: "BGP1", u32 textures; per texture: u16 name length, name, u32 PNG length, PNG. Then u32
meshes; per mesh: u16 name length, name (utf-8), u8 group (0 the stage, 1 the opening set, 2 the closed curtain, 3 the
open set, 4 the festival, 5 the festival at night), u8 shading (0 colour, 1 texture, 2 texture's alpha with the colour,
3 flower, 4 fairy light, 5 colour lit in the shader: a placed prop's, at gamma 2.2), i8 texture (−1 none), u8 collides, f32 alpha cut, u32 vertices, f32 xyz × n, f32 normal × n,
u8 rgba × n, [f32 uv × n with a texture], [f32 × 4 × n for flowers (light rgb, cell) and fairy lights (corner xy,
phase)], u32 indices, u32 × indices, u32 placements, f32 × 16 × placements (Unity's column-major matrices; none: the
mesh is where it stands).

Usage: python3 -I tools/make_bgp.py [--list]
"""
from __future__ import annotations

import gzip
import json
import math
import os
import struct
import sys
import zlib
from array import array
from pathlib import Path

HERE = Path(__file__).resolve().parent
LOCAL = HERE.parent / "Local"
SITE = Path(os.environ.get("HASU_MIRROR_BACKUP", Path.home() / ".cache" / "hasu-campus" / "site-mirror-backup")) / "site" / "scene"
MIRROR = SITE / "raw"
# the mirror's space above the walk's (above)
RAISED = 1.28
# the site's day (its m1 material's uniforms)
SUN_DIR = (-0.561782291626881, 0.7248803762927497, 0.3986842069610123)
SUN = (0.86, 0.8, 0.66)
SKY = (0.325, 0.426, 0.57)
GROUND = (0.25, 0.287, 0.263)

SET, OPENING, CLOSED, OPEN, FESTIVAL, NIGHT = range(6)
COLOUR, TEXTURE, TEXTURE_ALPHA, FLOWER, FAIRY, LIT = range(6)
# the stage's pieces: group, whether she collides with it
STAGE = {"live-set": (SET, True), "live-theme": (OPENING, True), "live-sceneB": (CLOSED, True),
         "live-sceneC": (OPEN, True), "live-window": (OPEN, False), "live-medal": (SET, False),
         "live-banners": (SET, False)}
FESTIVAL_MESHES = ["festival", "market-goods", "signs", "title", "info-board", "banners"]
FESTIVAL_PROPS = ["prop-stall", "prop-post", "prop-urn", "prop-pillar", "prop-lantern", "prop-open"]
# the pictures' materials (the site's Cb, W8, p2 and the gate's): the light's share, their glow, the alpha cut, whether the
# texture gives only the alpha (the signs' backs, grey)
PICTURES = {"m113": (0.45, 0.62, 0.3, False), "m114": (0.45, 0.62, 0.3, False), "m115": (0.45, 0.46, 0.3, False),
            "m116": (0.45, 0.4, 0.3, False), "m117": (1, 0, 0.5, False), "m118": (1, 0, 0.5, False),
            "m119": (1, 0.05, 0, False), "m120": (1, 0, 0.4, False), "m121": (1, 0, 0.5, False),
            "m122": (1, 0, 0.5, True)}
SIGN_BACK = (0.62, 0.66, 0.72)
# the stage's region in the walk's space (x, z): its set spans x 154.7 to 209.1, z −15.3 to 62.3; flowers in it are its
STAGE_REGION = (150.0, -20.0, 214.0, 66.0)
# a festival flower is one within this of the festival's geometry (m): the roses on its urns, stalls and arches, its
# hedges' beds (the site puts every flower in one instanced mesh, cut into 45 m squares, not by what they dress)
NEAR = 0.75


class Packs:
    def __init__(self, root: Path):
        self.root = root
        self.index = json.loads((root / "packs" / "index.json").read_text(encoding="utf-8"))["packs"]
        self.cache: dict[str, bytes] = {}

    def read(self, name: str) -> bytes | None:
        for p in self.index:
            if name in p["entries"]:
                if p["file"] not in self.cache:
                    self.cache[p["file"]] = gzip.decompress((self.root / p["file"]).read_bytes())
                off, n = p["entries"][name]
                return self.cache[p["file"]][off:off + n]
        loose = self.root / name
        return loose.read_bytes() if loose.exists() else None


def floats(b: bytes) -> array:
    a = array("f")
    a.frombytes(b)
    return a


def mul(m, x, y, z, w=1.0):
    # column-major 4×4 (three.js Matrix4.elements)
    return (m[0] * x + m[4] * y + m[8] * z + m[12] * w,
            m[1] * x + m[5] * y + m[9] * z + m[13] * w,
            m[2] * x + m[6] * y + m[10] * z + m[14] * w)


def compose(a, b):
    return [sum(a[r + 4 * k] * b[k + 4 * c] for k in range(4)) for c in range(4) for r in range(4)]


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def light(n):
    """The site's light() by day on a surface facing n (its space), without shadows."""
    d = smoothstep(-0.08, 0.42, n[0] * SUN_DIR[0] + n[1] * SUN_DIR[1] + n[2] * SUN_DIR[2])
    up = n[1] * 0.5 + 0.5
    vertical = 1 - abs(n[1])
    fill = (0.078, 0.093, 0.117)
    return tuple(GROUND[i] + (SKY[i] - GROUND[i]) * up + vertical * (1 - d) * fill[i] + SUN[i] * d for i in range(3))


def tone(v):
    """The mirror's viewer's tone curve (its pipeline's `tone()`, exposure 1): a shoulder over 0.78, then gamma 2.2 to the
    screen. The walk draws in gamma space, so the colours it's given are already the screen's."""
    if v > 0.78:
        v = 0.78 + 0.30 * (1 - math.exp(-(v - 0.78) / 0.30))
    return max(v, 0.0) ** (1 / 2.2)


def screen(r, g, b):
    return bytes((byte(tone(r)), byte(tone(g)), byte(tone(b)), 255))


def flower_light(n, x, z):
    """The site's flower shader's light by day on a flower facing n (its space) at site (x, z): the sky's and ground's
    (a little more), the sun's from a wide side, and a lift within 46 m of the field stage's middle."""
    d = 0.42 + 0.58 * smoothstep(-0.4, 0.6, n[0] * SUN_DIR[0] + n[1] * SUN_DIR[1] + n[2] * SUN_DIR[2])
    up = n[1] * 0.5 + 0.5
    lift = 0.42 if math.hypot(x + 163.9, z - 23) < 46 else 0.0
    return tuple((GROUND[i] + (SKY[i] - GROUND[i]) * up) * 1.15 + SUN[i] * d + lift for i in range(3))


def unit(x, y, z):
    l = math.sqrt(x * x + y * y + z * z) or 1.0
    return x / l, y / l, z / l


def byte(v):
    return max(0, min(255, int(round(v * 255))))


def png(width: int, height: int, rgba: bytes) -> bytes:
    """A PNG of rows top to bottom (the raw texture's first row first)."""
    rows = b"".join(b"\x00" + rgba[y * width * 4:(y + 1) * width * 4] for y in range(height))
    chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))


class Mesh:
    def __init__(self, name, group, shading, texture=-1, collides=False, cut=0.0):
        self.name, self.group, self.shading, self.texture, self.collides, self.cut = name, group, shading, texture, collides, cut
        self.verts, self.norms, self.cols, self.uvs, self.extra = array("f"), array("f"), bytearray(), array("f"), array("f")
        self.tris = array("I")
        self.places: list[list[float]] = []

    @property
    def count(self):
        return len(self.verts) // 3


class Scene:
    def __init__(self):
        self.scene = json.loads((MIRROR / "scene.json").read_text(encoding="utf-8"))
        self.packs = Packs(MIRROR)
        self.inst = json.loads((SITE / "inst.json").read_text(encoding="utf-8"))
        self.mats = {m["id"]: m for m in self.scene["mats"]}
        # each instanced mesh's full placements: inst.json lists the instanced meshes in the scene's order
        self.full = {}
        n = -1
        for i, m in enumerate(self.scene["meshes"]):
            if m.get("cap") is not None:
                n += 1
                self.full[i] = self.inst[n]
        self.textures: list[tuple[str, bytes]] = []
        self.flipped: dict[str, bool] = {}
        self.texture_ids: dict[str, int] = {}

    def attr(self, geo, name):
        a = geo["attrs"].get(name)
        b = self.packs.read(a["file"]) if a else None
        return (floats(b), a["size"]) if b else (None, 0)

    def index(self, geo):
        b = self.packs.read(geo["index"]["file"]) if geo.get("index") else None
        if b is None:
            return None
        t = array("I")
        t.frombytes(b)
        return t

    def texture(self, mat_id) -> int:
        """The material's map, added to the file once (its index there)."""
        tid = self.mats[mat_id]["uniforms"]["map"]["tex"]
        if tid in self.texture_ids:
            return self.texture_ids[tid]
        t = self.scene["texs"][tid]
        path = MIRROR / "tex" / f"{tid}.png"
        if path.exists():
            data = path.read_bytes()
        else:
            raw = self.packs.read(t["file"])
            data = png(t["w"], t["h"], raw)
        self.texture_ids[tid] = len(self.textures)
        self.textures.append((tid, data))
        # (a texture three.js uploads unflipped has its first row at v 0; Unity's PNG has its top row at v 1)
        self.flipped[tid] = not t["flipY"]
        return self.texture_ids[tid]

    def flip(self, texture: int) -> bool:
        return self.flipped[self.textures[texture][0]]

    def meshes(self, name):
        return [(i, m) for i, m in enumerate(self.scene["meshes"]) if m["name"] == name]


def mirrored(x, y, z):
    return -x, y - RAISED, z


def add_geometry(sc: Scene, out: Mesh, mesh, colour, local=False, indices=None):
    """A geometry's vertices into `out`, each one's colour from colour(i, n), and its triangles: those of every draw of it
    (`indices`), or its own. Where it stands, or in its own space (local: a prop placed more than once)."""
    geo = sc.scene["geos"][mesh["geo"]]
    pos, _ = sc.attr(geo, "position")
    nrm, _ = sc.attr(geo, "normal")
    uv, _ = sc.attr(geo, "uv")
    n = len(pos) // 3
    if indices is None:
        indices = [sc.index(geo) or array("I", range(n))]
    m = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1] if local else mesh["m"]
    base = out.count
    flip = out.texture >= 0 and sc.flip(out.texture)
    for i in range(n):
        x, y, z = mul(m, pos[3 * i], pos[3 * i + 1], pos[3 * i + 2])
        out.verts.extend((-x, y, z) if local else mirrored(x, y, z))
        a, b, c = unit(*mul(m, nrm[3 * i], nrm[3 * i + 1], nrm[3 * i + 2], 0.0)) if nrm else (0.0, 1.0, 0.0)
        out.norms.extend((-a, b, c))
        out.cols += colour(i, (a, b, c))
        if out.shading in (TEXTURE, TEXTURE_ALPHA):
            u, v = (uv[2 * i], uv[2 * i + 1]) if uv else (0.0, 0.0)
            out.uvs.extend((u, 1 - v if flip else v))
    for idx in indices:
        for t in range(0, len(idx) - 2, 3):
            # (mirrored: the winding turned back, so each face's front is still on the side its normals give)
            out.tris.extend((base + idx[t], base + idx[t + 2], base + idx[t + 1]))


def stage_colour(sc, geo):
    pigment, _ = sc.attr(geo, "pigment")
    baked, _ = sc.attr(geo, "baked")

    def colour(i, n):
        l = light(n)
        ao = 0.48 + 0.64 * baked[4 * i + 1]
        return screen(pigment[3 * i] * l[0] * ao, pigment[3 * i + 1] * l[1] * ao, pigment[3 * i + 2] * l[2] * ao)
    return colour


def tone_colour(sc, geo):
    tone, _ = sc.attr(geo, "tone")

    def colour(i, n):
        r, g, b, k = tone[4 * i:4 * i + 4]
        if int(k + 0.5) == 5:
            # (its glow: lamps, lanterns' paper)
            return screen(r * 0.95, g * 0.95, b * 0.95)
        l = light(n)
        return screen(r * l[0], g * l[1], b * l[2])
    return colour


def picture_colour(mat_id):
    share, glow, _, back = PICTURES[mat_id]

    def colour(i, n):
        l = light(n)
        if back:
            # (a flat grey, the picture only cutting it out: the screen's colour)
            return screen(*(SIGN_BACK[k] * (l[k] * share + glow) for k in range(3)))
        # (the light on the picture, halved to fit a byte: the shader takes the picture to linear, doubles this, and tones it)
        return bytes((byte((l[0] * share + glow) / 2), byte((l[1] * share + glow) / 2), byte((l[2] * share + glow) / 2), 255))
    return colour


def material_mesh(sc: Scene, name, group, collides, meshes) -> Mesh:
    """One mesh of every draw named `name` (the same geometry drawn in pieces, or several geometries)."""
    first = meshes[0][1]
    mat = first["mat"][0]
    if any(m["mat"][0] != mat for _, m in meshes):
        sys.exit(f"make_bgp: {name} is drawn with more than one material; split it as the festival's meshes are")
    geo = sc.scene["geos"][first["geo"]]
    if mat in PICTURES:
        shading = TEXTURE_ALPHA if PICTURES[mat][3] else TEXTURE
        out = Mesh(name, group, shading, sc.texture(mat), collides, PICTURES[mat][2])
    else:
        out = Mesh(name, group, COLOUR, -1, collides)
    # (the draws of one geometry: its vertices once, every draw's triangles)
    by_positions: dict[str, list] = {}
    for _, mesh in meshes:
        g = sc.scene["geos"][mesh["geo"]]
        by_positions.setdefault(g["attrs"]["position"]["file"], []).append(mesh)
    for draws in by_positions.values():
        mesh = draws[0]
        g = sc.scene["geos"][mesh["geo"]]
        colour = (picture_colour(mesh["mat"][0]) if mesh["mat"][0] in PICTURES else
                  stage_colour(sc, g) if "pigment" in g["attrs"] else tone_colour(sc, g))
        add_geometry(sc, out, mesh, colour, indices=[sc.index(sc.scene["geos"][d["geo"]]) for d in draws])
    return out


def placement(m):
    """A three.js instance matrix (world) in Unity's space: S M S with S the mirror, lowered."""
    s = [-1, 1, 1, 1]
    u = [m[c * 4 + r] * s[r] * s[c] for c in range(4) for r in range(4)]
    u[13] -= RAISED
    return u


def albedo_colour(sc, geo):
    """A placed prop's own colour without the light (the shader lights each placement by its own normal: Shading LIT), at
    gamma 2.2 in a byte: the stage's `pigment` × its daytime occlusion, or the festival's `tone`."""
    if "pigment" in geo["attrs"]:
        pigment, _ = sc.attr(geo, "pigment")
        baked, _ = sc.attr(geo, "baked")
        get = lambda i: [pigment[3 * i + k] * (0.48 + 0.64 * baked[4 * i + 1]) for k in range(3)]
    else:
        tone, _ = sc.attr(geo, "tone")
        get = lambda i: tone[4 * i:4 * i + 3]
    return lambda i, n: bytes([byte(max(0.0, min(1.0, c)) ** (1 / 2.2)) for c in get(i)] + [255])


def prop_meshes(sc: Scene, name, group) -> list[Mesh]:
    """The prop's geometry once, in its own space, and each placement the mirror has (inst.json's), lit in the shader by
    its own normal where it stands; a placed picture (the avenue's banners) is laid out where each one stands instead, its
    light baked as the other pictures'. A crowd prop (the stalls, urns…) comes as two meshes, detailed and simplified,
    with the placements filled in on one of them: the detailed one's geometry is kept, with those placements."""
    out: dict = {}
    entries = sc.meshes(name)
    k = 0
    while k < len(entries):
        i, mesh = entries[k]
        full = sc.full[i]
        if full.get("crowd"):
            pair = entries[k:k + 2]
            k += 2
            filled = [sc.full[j] for j, _ in pair if any(v != 0 for n, v in enumerate(sc.full[j]["m"] or []) if n % 16 in (12, 13, 14))]
            if not filled:
                continue
            places, count, key = filled[0]["m"], filled[0]["best"], (name, full["cap"])
        else:
            k += 1
            # (the shut hatches: never shown by the mirror)
            if mesh.get("hidden") and name != "prop-lit":
                continue
            places, count, key = full["m"] or mesh["im"], full.get("best") or mesh["inst"], mesh["geo"]
        if not places or not count:
            continue
        geo = sc.scene["geos"][mesh["geo"]]
        mat = mesh["mat"][0]
        worlds = [compose(mesh["m"], places[16 * j:16 * j + 16]) for j in range(count)]
        if mat in PICTURES:
            if key not in out:
                out[key] = Mesh(name, group, TEXTURE_ALPHA if PICTURES[mat][3] else TEXTURE, sc.texture(mat), False, PICTURES[mat][2])
            for w in worlds:
                add_geometry(sc, out[key], dict(mesh, m=w), picture_colour(mat))
            continue
        if key not in out:
            m = Mesh(name, group, LIT)
            add_geometry(sc, m, mesh, albedo_colour(sc, geo), local=True)
            out[key] = m
        out[key].places += [placement(w) for w in worlds]
    return list(out.values())


def flower_meshes(sc: Scene, keep_stage, keep_festival) -> tuple[Mesh, Mesh]:
    """The flowers on the stage and on the festival: each one's quad where it stands, its atlas cell, tint and light."""
    tex = None
    stage = festival = None
    for i, mesh in sc.meshes("flowers"):
        geo = sc.scene["geos"][mesh["geo"]]
        if tex is None:
            tex = sc.texture(mesh["mat"][0])
            stage = Mesh("stage-flowers", SET, FLOWER, tex)
            festival = Mesh("festival-flowers", FESTIVAL, FLOWER, tex)
            stage.cut = festival.cut = 0.4
        pos, _ = sc.attr(geo, "position")
        uv, _ = sc.attr(geo, "uv")
        cells, _ = sc.attr(geo, "cell")
        full = sc.full[i]
        places, tints = full["m"], full["c"]
        flip = sc.flip(tex)
        for k in range(full["best"]):
            M = compose(mesh["m"], places[16 * k:16 * k + 16])
            x, y, z = mirrored(M[12], M[13], M[14])
            if STAGE_REGION[0] <= x <= STAGE_REGION[2] and STAGE_REGION[1] <= z <= STAGE_REGION[3]:
                out = stage if keep_stage(x, y, z) else None
            else:
                out = festival if keep_festival(x, y, z) else None
            if out is None:
                continue
            cell = cells[k]
            n = unit(M[8], M[9], M[10])
            l = flower_light(n, M[12], M[14])
            base = out.count
            for v in range(4):
                px, py, pz = mul(M, pos[3 * v], pos[3 * v + 1], pos[3 * v + 2])
                out.verts.extend(mirrored(px, py, pz))
                out.norms.extend((-n[0], n[1], n[2]))
                # (its tint, linear as three.js keeps colours, in a byte at gamma 2.2: the shader takes it back)
                out.cols += bytes((byte(tints[3 * k] ** (1 / 2.2)), byte(tints[3 * k + 1] ** (1 / 2.2)), byte(tints[3 * k + 2] ** (1 / 2.2)), 255))
                # (the site's vertex shader: the cell's square in the atlas, 4 across and 3 down)
                u = uv[2 * v] + (cell % 4) * 0.25
                w = uv[2 * v + 1] + (2 - cell // 4) / 3
                out.uvs.extend((u, 1 - w if flip else w))
                out.extra.extend((l[0], l[1], l[2], cell))
            out.tris.extend((base, base + 2, base + 1, base, base + 3, base + 2))
    return stage, festival


def fairy_lights(sc: Scene) -> Mesh:
    (_, mesh), = sc.meshes("fairy-lights")
    geo = sc.scene["geos"][mesh["geo"]]
    pos, _ = sc.attr(geo, "position")
    corner, _ = sc.attr(geo, "corner")
    idx = sc.index(geo)
    out = Mesh("fairy-lights", NIGHT, FAIRY)
    for i in range(len(pos) // 3):
        out.verts.extend(mirrored(*mul(mesh["m"], pos[3 * i], pos[3 * i + 1], pos[3 * i + 2])))
        out.norms.extend((0.0, 1.0, 0.0))
        out.cols += b"\xff\xff\xff\xff"
        # (its corner, in the view's space, and its twinkle's phase)
        out.extra.extend((corner[3 * i], corner[3 * i + 1], corner[3 * i + 2], 0.0))
    for t in range(0, len(idx) - 2, 3):
        out.tris.extend((idx[t], idx[t + 2], idx[t + 1]))
    return out


class Grid:
    """Which 0.5 m cells the festival's geometry passes through (its triangles' surfaces sampled), for its flowers."""
    CELL = 0.5

    def __init__(self):
        self.cells = set()

    def add(self, verts, tris, places=None):
        local = [(verts[i], verts[i + 1], verts[i + 2]) for i in range(0, len(verts), 3)]
        for M in places or [None]:
            pts = local if M is None else [mul(M, *p) for p in local]
            for t in range(0, len(tris), 3):
                a, b, c = pts[tris[t]], pts[tris[t + 1]], pts[tris[t + 2]]
                size = max(abs(a[k] - b[k]) + abs(a[k] - c[k]) for k in range(3))
                steps = max(1, int(size / self.CELL) + 1)
                for i in range(steps + 1):
                    for j in range(steps + 1 - i):
                        u, v = i / steps, j / steps
                        self.cells.add(tuple(int(math.floor((a[k] + (b[k] - a[k]) * u + (c[k] - a[k]) * v) / self.CELL)) for k in range(3)))

    def near(self, x, y, z):
        r = int(math.ceil(NEAR / self.CELL))
        cx, cy, cz = (int(math.floor(v / self.CELL)) for v in (x, y, z))
        return any((cx + i, cy + j, cz + k) in self.cells for i in range(-r, r + 1) for j in range(-r, r + 1) for k in range(-r, r + 1))


def main():
    listing = "--list" in sys.argv
    sc = Scene()
    out: list[Mesh] = []
    for name, (group, collides) in STAGE.items():
        meshes = sc.meshes(name)
        if not meshes:
            sys.exit(f"make_bgp: no {name} in the mirror's scene")
        out.append(material_mesh(sc, name, group, collides, meshes))
    festival = []
    for name in FESTIVAL_MESHES:
        meshes = sc.meshes(name)
        if name == "banners":
            festival += prop_meshes(sc, name, FESTIVAL)
            continue
        # (several geometries under one name, the signs' fronts and backs, the two info boards: one mesh each)
        by_mat: dict[str, list] = {}
        for i, m in meshes:
            by_mat.setdefault(m["mat"][0], []).append((i, m))
        for group_meshes in by_mat.values():
            festival.append(material_mesh(sc, name, FESTIVAL, False, group_meshes))
    for name in FESTIVAL_PROPS:
        festival += prop_meshes(sc, name, FESTIVAL)
    out += festival
    out += prop_meshes(sc, "prop-lit", NIGHT)
    grid = Grid()
    for m in festival:
        grid.add(m.verts, m.tris, m.places or None)
    stage_flowers, festival_flowers = flower_meshes(sc, lambda x, y, z: True, grid.near)
    out += [stage_flowers, festival_flowers, fairy_lights(sc)]

    LOCAL.mkdir(exist_ok=True)
    path = LOCAL / "bgp.bin"
    with path.open("wb") as f:
        f.write(b"BGP1")
        f.write(struct.pack("<I", len(sc.textures)))
        for name, data in sc.textures:
            nb = name.encode("utf-8")
            f.write(struct.pack("<H", len(nb)) + nb + struct.pack("<I", len(data)) + data)
        f.write(struct.pack("<I", len(out)))
        for m in out:
            nb = m.name.encode("utf-8")
            f.write(struct.pack("<H", len(nb)) + nb)
            f.write(struct.pack("<BBbBfI", m.group, m.shading, m.texture, int(m.collides), m.cut, m.count))
            f.write(m.verts.tobytes())
            f.write(m.norms.tobytes())
            f.write(bytes(m.cols))
            if m.shading in (TEXTURE, TEXTURE_ALPHA, FLOWER):
                f.write(m.uvs.tobytes())
            if m.shading in (FLOWER, FAIRY):
                f.write(m.extra.tobytes())
            f.write(struct.pack("<I", len(m.tris)))
            f.write(m.tris.tobytes())
            f.write(struct.pack("<I", len(m.places)))
            for p in m.places:
                f.write(struct.pack("<16f", *p))
    if listing:
        groups = ["stage", "opening", "closed", "open", "festival", "night"]
        for m in out:
            xs, zs = m.verts[0::3], m.verts[2::3]
            where = f"x {min(xs):7.1f}..{max(xs):7.1f}  z {min(zs):7.1f}..{max(zs):7.1f}" if not m.places else f"{len(m.places)} placed"
            print(f"{m.name:18} {groups[m.group]:8} {m.count:7} verts {len(m.tris) // 3:7} tris  {where}")
    print(f"{path}: {len(out)} meshes, {len(sc.textures)} textures, {sum(m.count for m in out)} vertices, {path.stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
