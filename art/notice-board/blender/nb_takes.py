"""ASSET-001 Notice board, shape pass: three takes (seeds 11, 23, 37). See art/ASSETS.md.

FRAME: metres. Blender x/y/z = Unity x/z/y. Origin = footprint centre at the lowest point, front (the face) towards -y.
Slots: one object per material, Board_*. UVs: 1 UV unit = 1 metre.

The hewn beam and the battle wear are the war-camp rack's (GuildyMcWarface/art/blender/op_assets_rack_v2.py, the shape
the owner picked), copied here with the board's slots and with the cut ends split into their own slot.
"""
import math

import bmesh
from mathutils import Matrix, Vector

import nb_kit as oc
from nb_kit import V, perp, place, rot_to, tube_bm

WOOD, DARK, IRON, PARCH, ROPE, STONE = "Board_Wood", "Board_WoodDark", "Board_Iron", "Board_Parchment", "Board_Rope", "Board_Stone"


def frame(x, y, z):
    """4x4 whose local x, y, z are the given world directions."""
    return Matrix((V(x).normalized(), V(y).normalized(), V(z).normalized())).transposed().to_4x4()


# ---- timber ------------------------------------------------------------------------------------------------------------
def beam(k, p0, p1, w, h=None, rough=0.11, sections=3, chip=1.6, slot=DARK, endslot=WOOD, front=(0, -1, 0), ret=False):
    """A hewn, squared beam from p0 to p1: w across, h towards `front`. Four broad faces, narrow chamfers, corners that
    wander, a slight taper, ends cut off-square with one corner chipped. The cut ends go to `endslot`."""
    rng = k.rng
    p0, p1 = V(p0), V(p1)
    h = w if h is None else h
    axis = p1 - p0
    length = axis.length
    t = axis / length
    b = V(front) - t * V(front).dot(t)
    b = b.normalized() if b.length > 1e-5 else perp(t)[1]
    n = b.cross(t).normalized()
    ch = 0.14
    square = [(0.5, -0.5 + ch), (0.5, 0.5 - ch), (0.5 - ch, 0.5), (-0.5 + ch, 0.5), (-0.5, 0.5 - ch), (-0.5, -0.5 + ch), (-0.5 + ch, -0.5), (0.5 - ch, -0.5)]
    bm = bmesh.new()
    rings = []
    for si in range(sections + 1):
        f = si / sections
        c = p0 + axis * f
        if 0 < si < sections:
            c += (n * rng.uniform(-1, 1) + b * rng.uniform(-1, 1)) * 0.004 * length
        ring = []
        for x, y in square:
            j = rough * 0.25
            x += rng.uniform(-j, j)
            y += rng.uniform(-j, j)
            taper = 1.0 - 0.05 * f
            ring.append(bm.verts.new(c + n * x * w * taper + b * y * h * taper))
        rings.append(ring)
    for a, c in zip(rings, rings[1:]):
        for i in range(8):
            bm.faces.new((a[i], a[(i + 1) % 8], c[(i + 1) % 8], c[i]))
    caps = []
    for ring, sign in ((rings[0], -1), (rings[-1], 1)):
        tilt = rng.uniform(-0.22, 0.22) * w
        base = p0 if sign < 0 else p1
        for v in ring:
            v.co += t * sign * ((v.co - base).dot(n) / w) * tilt
        chip_at = rng.randrange(8)
        for i, amount in ((chip_at, 0.30), ((chip_at + 1) % 8, 0.16)):
            ring[i].co -= t * sign * min(w, h) * rng.uniform(0.6, 1.0) * amount * chip
        if sign < 0 and abs(p0.z) < 1e-4:                    # an end on the ground stays flat on it
            for v in ring:
                v.co.z = 0.0
        caps.append(bm.faces.new(ring if sign > 0 else ring[::-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for f in caps:
        f.material_index = 1
    if ret:
        return bm                                            # closed: side faces index 0, cut ends index 1
    ends = bm.copy()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == 1], context='FACES_ONLY')
    bmesh.ops.delete(ends, geom=[f for f in ends.faces if f.material_index == 0], context='FACES')
    k.emit(bm, slot, uv='box', recalc=False, sharp=38.0)
    k.emit(ends, endslot, uv='box', recalc=False, sharp=38.0)


def cuts(k, p0, p1, w, h, count, front=(0, -1, 0), slot=WOOD, rough=0.11, span=(0.12, 0.88)):
    """Weapon and axe cuts: thin pale slashes across one face of a beam, sunk so only the cut shows."""
    rng = k.rng
    p0, p1 = V(p0), V(p1)
    t = (p1 - p0).normalized()
    b = (V(front) - t * V(front).dot(t)).normalized()
    n = b.cross(t).normalized()
    for _ in range(count):
        ang = math.radians(rng.uniform(-32, 32))
        a = (n * math.cos(ang) + t * math.sin(ang)).normalized()
        g = rng.uniform(*span)
        face = h * 0.5 * (1.0 - 0.05 * g) - h * rough * 0.25
        c = p0.lerp(p1, g) + b * (face - 0.009)
        k.box(c, (w * rng.uniform(0.45, 0.68), 0.013, 0.022), slot, rot=frame(a, b.cross(a), b))


def gouge(k, p0, p1, w, h, at, sx, front=(0, -1, 0), slot=WOOD):
    """A corner chopped away: a pale chunk set into the front corner of a beam."""
    p0, p1 = V(p0), V(p1)
    t = (p1 - p0).normalized()
    b = (V(front) - t * V(front).dot(t)).normalized()
    n = b.cross(t).normalized()
    corner = (n * sx + b).normalized()
    c = p0.lerp(p1, at) + n * sx * (w * 0.5 - 0.028) + b * (h * 0.5 - 0.028)
    k.box(c, (w * 0.30, k.rng.uniform(0.10, 0.18), 0.044), slot, rot=frame(t.cross(corner), t, corner))


def lash(k, c, axis, w, width=0.085, turns=3):
    """Rope lashing round a squared member of width w: `turns` separate turns, so it reads as rope."""
    axis, c = V(axis).normalized(), V(c)
    for i in range(turns):
        at = c + axis * (i - (turns - 1) / 2) * width / turns
        k.wrap(at, axis, w * 0.60, width / turns * 0.96, ROPE, thick=0.017, seg=8)


def nail(k, p, out=(0, -1, 0), r=0.019):
    k.lathe([(r, -0.003), (r * 0.75, 0.011), (0, 0.018)], IRON, seg=4,
            xf=Matrix.Translation(V(p)) @ rot_to(out, up=V((0, 0, 1))))


def peg(k, p, d, length=0.09, w=0.032):
    p, d = V(p), V(d).normalized()
    beam(k, p, p + d * length, w, sections=1, chip=0.6, slot=WOOD, endslot=DARK, front=perp(d)[0])


def strip_bm(path, widths, thicks, across, out):
    """A rectangular section swept along a path; `across` is the width direction, thickness follows path x across."""
    pts = [V(p) for p in path]
    if (pts[1] - pts[0]).cross(V(across)).dot(V(out)) < 0:
        across = -V(across)
    bm = bmesh.new()
    rings = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = V(across) - t * V(across).dot(t)
        a.normalize()
        d = t.cross(a).normalized()
        w, th = widths / 2, thicks / 2
        rings.append([bm.verts.new(p + a * w - d * th), bm.verts.new(p + a * w * 0.6 + d * th),
                      bm.verts.new(p - a * w * 0.6 + d * th), bm.verts.new(p - a * w - d * th)])
    sides = []
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(3):                       # the back lies against the timber and is left open
            sides.append(bm.faces.new((r0[i], r0[i + 1], r1[i + 1], r1[i])))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    bm.normal_update()
    if sides[1].normal.dot(V(out)) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    return bm


def braid(k, start, along, side, out, length, half, links, strand=0.030, depth=0.010, slot=WOOD, frame_slot=DARK):
    """A carved two-strand plait standing in a frame on a face. `start` = centre of the face at the band's first end;
    along / side / out = the band's length, width and outward directions. The strands pass over and under by turns,
    and two raised borders stand beside them, so it reads as deep carving."""
    start, along, side, out = V(start), V(along).normalized(), V(side).normalized(), V(out).normalized()
    seg = links * 5
    step = length / links
    for s in (1, -1):
        path = []
        for i in range(seg + 1):
            u = i / seg * length
            x = math.sin(math.pi * u / step) * half * s
            lift = math.cos(math.pi * u / step) * depth * 0.55 * s
            path.append(start + along * u + side * x + out * (depth * 0.9 + lift))
        k.emit(strip_bm(path, strand, depth * 1.5, side, out), slot, uv='box', sharp=34.0)
    for s in (1, -1):
        c = start + along * (length / 2) + side * s * (half + strand * 0.95) + out * (depth * 0.7)
        k.box(c, (0.020, length + 0.05, depth * 2.2), frame_slot, rot=frame(side, along, out))
    for u in (-0.028, length + 0.028):
        k.box(start + along * u + out * (depth * 0.7), (half * 2 + strand * 1.9 + 0.020, 0.024, depth * 2.2), frame_slot,
              rot=frame(side, along, out))


# Invented stave marks, not letters of any language: strokes in a unit cell (x 0..1, y 0..1).
MARKS = [
    [((0.3, 0), (0.3, 1)), ((0.3, 0.95), (0.9, 0.65)), ((0.3, 0.55), (0.9, 0.25))],
    [((0.5, 0), (0.5, 1)), ((0.5, 0.55), (0.05, 0.95)), ((0.5, 0.55), (0.95, 0.95))],
    [((0.2, 0), (0.2, 1)), ((0.8, 0), (0.8, 1)), ((0.2, 0.75), (0.8, 0.3))],
    [((0.5, 0), (0.5, 1)), ((0.1, 0.3), (0.9, 0.7))],
    [((0.25, 0), (0.25, 1)), ((0.25, 1), (0.85, 0.72)), ((0.85, 0.72), (0.25, 0.45)), ((0.25, 0.45), (0.85, 0))],
]


def marks(k, origin, right, up, out, size, which, gap, slot=WOOD, width=0.017, proud=0.010):
    """A column or row of carved marks. origin = lower-left of the first; `gap` = the step vector to the next."""
    origin, right, up, out = V(origin), V(right).normalized(), V(up).normalized(), V(out).normalized()
    for n, m in enumerate(which):
        base = origin + V(gap) * n
        for (x0, y0), (x1, y1) in MARKS[m]:
            a = base + right * x0 * size[0] + up * y0 * size[1]
            b = base + right * x1 * size[0] + up * y1 * size[1]
            d = b - a
            k.box((a + b) / 2 + out * (proud * 0.3), (d.length + width * 0.5, width, proud * 1.5), slot,
                  rot=frame(d, out.cross(d), out))


# ---- stone, rope, parchment --------------------------------------------------------------------------------------------
def stone(k, at, sx, sy, sz, rz=0.0, subdiv=2):
    rng = k.rng
    def shape(co):
        f = 1.0 + rng.uniform(-0.20, 0.14)
        return (co.x * f, co.y * f, max(co.z * f, -0.45))
    k.blob(STONE, place((at[0], at[1], sz * 0.45), rz=rz, scale=(sx, sy, sz)), subdiv=subdiv, sharp=28.0, shape=shape)


def tally(k, hang, length=0.34, swing=0.05):
    """A wooden tally on a short rope from a peg: a notched stave with a hole."""
    hang = V(hang)
    low = hang + V((swing, -0.012, -length))
    for dx in (-0.018, 0.018):
        k.rope([hang + V((dx * 0.4, 0, 0.012)), hang + V((dx + swing * 0.3, -0.012, -length * 0.45)), low + V((dx * 0.3, 0, 0.0))], r=0.0095, slot=ROPE)
    k.lathe([(0.022, -0.02), (0.027, 0.0), (0.022, 0.02)], ROPE, seg=8, xf=Matrix.Translation(low))
    c = low + V((0.004, 0, -0.125))
    pts = [(-0.045, 0.11), (-0.02, 0.135), (0.02, 0.135), (0.045, 0.11), (0.045, -0.04), (0.022, -0.055), (0.045, -0.07),
           (0.045, -0.115), (-0.045, -0.125), (-0.045, -0.02), (-0.022, -0.004), (-0.045, 0.012)]
    k.plate(pts, 0.028, WOOD, xf=Matrix.Translation(c) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    for i in range(3):
        k.box(c + V((0.006, -0.016, 0.055 - i * 0.045)), (0.048, 0.006, 0.010), DARK, rot=Matrix.Rotation(0.2, 4, 'Y'))


def notice(k, centre, w, h, ang, face_y, curl=None, torn=False, rows=3, mark=None, seal=False):
    """A pinned parchment on the face plane y = face_y (front -y): a thin sheet, its blocks of 'writing', its nail."""
    rng = k.rng
    cx, cz = centre
    ca, sa = math.cos(ang), math.sin(ang)
    nx, nz = 5, 5

    def at(u, v, lift=0.0):          # u, v in -0.5..0.5
        x, z = u * w, v * h
        return V((cx + x * ca - z * sa, face_y - 0.010 - lift, cz + x * sa + z * ca))

    def lift_of(u, v):
        if curl is None:
            return 0.0
        su, sv = curl
        d = max(0.0, (u * su + v * sv) - 0.45) / 0.55
        return d * d * 0.085
    grid = []
    tear = [rng.uniform(0.0, 0.17) for _ in range(nx)]
    if torn:
        tear[2], tear[3] = 0.19, 0.04
    for j in range(nz):
        v = -0.5 + j / (nz - 1)
        row = []
        for i in range(nx):
            u = -0.5 + i / (nx - 1)
            vv = v + (tear[i] if torn and j == 0 else 0.0) + rng.uniform(-0.008, 0.008)
            uu = u + rng.uniform(-0.012, 0.012)
            lf = lift_of(uu, vv)
            p = at(uu, vv, lf)
            if lf > 0:
                p = p.lerp(at(uu * (1 - lf * 3.2), vv * (1 - lf * 3.2), lf), 0.8)
            row.append(p)
        grid.append(row)
    k.sheet(grid, PARCH, thick=0.006, sharp=50.0)
    ink_y = face_y - 0.0175

    def ink(u, v, uw, vh):
        p = at(u, v)
        hx, hz = uw * w / 2, vh * h / 2
        bm = bmesh.new()
        bm.faces.new([bm.verts.new((p.x + x * ca - z * sa, ink_y - 0.0015, p.z + x * sa + z * ca))
                      for x, z in ((-hx, -hz), (hx, -hz), (hx, hz), (-hx, hz))])
        k.emit(bm, DARK, uv='box')
    top = 0.24
    for r in range(rows):
        v = top - r * 0.155
        u = -0.34
        while u < 0.20:
            seg_w = rng.uniform(0.13, 0.30)
            ink(u + seg_w / 2, v, seg_w, 0.050)
            u += seg_w + 0.075
    if mark is not None:
        p = at(0.16, -0.36)
        marks(k, (p.x, ink_y + 0.002, p.z), (ca, 0, sa), (-sa, 0, ca), (0, -1, 0), (w * 0.14, h * 0.15), [mark], (0, 0, 0),
              slot=DARK, width=0.009, proud=0.003)
    if seal:
        p = at(-0.24, -0.33)
        k.lathe([(0.026, 0), (0.026, 0.006), (0.016, 0.011), (0, 0.011)], ROPE, seg=8,
                xf=Matrix.Translation((p.x, ink_y + 0.004, p.z)) @ rot_to((0, -1, 0)))
    n = at(0.0, 0.40)
    nail(k, (n.x, face_y - 0.016, n.z), r=0.016)


def plank(k, x0, x1, z0, z1, y_front, thick, slot=WOOD, rough_edge=0.014, split=False):
    """One vertical plank: a flat front, uneven split ends (the end faces dark), edges not quite straight."""
    rng = k.rng
    n = 4
    xs = [x0 + (x1 - x0) * i / n for i in range(n + 1)]
    top = [z1 + rng.uniform(-rough_edge * 2.2, rough_edge) for _ in xs]
    bot = [z0 + rng.uniform(-rough_edge, rough_edge * 2.2) for _ in xs]
    if split:
        top[2] -= 0.11
    mid = (z0 + z1) / 2
    pts = [(x0 + rng.uniform(0, 0.006), bot[0]), *[(xs[i], bot[i]) for i in range(1, n)], (x1 - rng.uniform(0, 0.006), bot[n]),
           (x1 - rng.uniform(0, 0.012), mid + rng.uniform(-0.15, 0.15)),
           (x1 - rng.uniform(0, 0.006), top[n]), *[(xs[i], top[i]) for i in range(n - 1, 0, -1)], (x0 + rng.uniform(0, 0.006), top[0]),
           (x0 + rng.uniform(0, 0.012), mid + rng.uniform(-0.15, 0.15))]
    xf = Matrix.Translation((0, y_front + thick / 2, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    k.plate(pts, thick, slot, xf=xf)


def hplank(k, x0, x1, z0, z1, y_front, thick, slot=WOOD, rough_edge=0.014, split=False):
    """One horizontal plank, the same way."""
    rng = k.rng
    n = 5
    zs = [z0 + (z1 - z0) * i / 3 for i in range(4)]
    left = [x0 + rng.uniform(-rough_edge * 2.5, rough_edge * 1.5) for _ in zs]
    right = [x1 + rng.uniform(-rough_edge * 1.5, rough_edge * 2.5) for _ in zs]
    if split:
        right[1] -= 0.13
    pts = [(left[0], z0)]
    pts += [(x0 + (x1 - x0) * i / n, z0 + rng.uniform(0, 0.012)) for i in range(1, n)]
    pts += [(right[i], zs[i]) for i in range(4)]
    pts += [(x0 + (x1 - x0) * i / n, z1 - rng.uniform(0, 0.012)) for i in range(n - 1, 0, -1)]
    pts += [(left[i], zs[i]) for i in range(3, 0, -1)]
    xf = Matrix.Translation((0, y_front + thick / 2, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    k.plate(pts, thick, slot, xf=xf)


def slash(k, x, z, ang, length, y_front, slot=DARK, width=0.014):
    """A cut in a plank face."""
    k.box((x, y_front + 0.002, z), (length, 0.007, width), slot, rot=Matrix.Rotation(ang, 4, 'Y'))


def beast_end(k, at, direction, size, thick, slot=DARK, eye=WOOD):
    """A carved beast head on a beam end, in profile to the front: brow, open jaws, a curled crest. `direction` +-1 = the
    way it looks along x."""
    s, d = size, direction
    outline = [(-0.08, -0.34), (0.38, -0.34), (0.36, -0.10), (0.50, 0.00), (0.76, -0.08), (1.04, -0.18), (1.10, -0.01),
               (0.60, 0.16), (0.98, 0.20), (1.18, 0.12), (1.26, 0.30), (1.10, 0.44), (0.84, 0.44), (0.64, 0.62),
               (0.42, 0.62), (0.36, 0.82), (0.16, 0.92), (-0.08, 0.86), (-0.18, 0.66), (-0.02, 0.56), (0.06, 0.72),
               (0.18, 0.70), (0.12, 0.54), (-0.08, 0.32), (-0.12, 0.00)]
    pts = [(x * s * d, z * s) for x, z in outline]
    if d < 0:
        pts = pts[::-1]
    xf = Matrix.Translation(V(at)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    k.plate(pts, thick, slot, xf=xf)
    for sy in (-1, 1):
        k.lathe([(0.11 * s, 0), (0.09 * s, 0.014), (0, 0.020)], eye, seg=7,
                xf=Matrix.Translation(V(at) + V((0.62 * s * d, sy * thick / 2, 0.40 * s))) @ rot_to((0, sy, 0)))
        k.box(V(at) + V((0.30 * s * d, sy * (thick / 2 + 0.002), 0.16 * s)), (0.48 * s, 0.009, 0.080 * s), eye,
              rot=Matrix.Rotation(-0.55 * d, 4, 'Y'))


def chain(k, top, bottom, link=0.072, r=0.0085):
    """A hanging chain: oval links, alternately turned."""
    top, bottom = V(top), V(bottom)
    d = bottom - top
    n = max(2, round(d.length / (link * 0.70)))
    t = d.normalized()
    s0, s1 = perp(t)
    for i in range(n):
        c = top.lerp(bottom, (i + 0.5) / n)
        side = s0 if i % 2 == 0 else s1
        pts = []
        for j in range(7):
            a = 2 * math.pi * j / 6
            pts.append(c + t * math.cos(a) * link * 0.5 + side * math.sin(a) * link * 0.30)
        bm = tube_bm(pts, r, 3, cap0=False, cap1=False)
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.0004)
        k.emit(bm, IRON, sharp=80.0)


# ---- take A: two posts, a plank face, a small roof ---------------------------------------------------------------------
def take_a(k):
    rng = k.rng
    px, pw, post_top = 0.665, 0.17, 2.16
    for sx in (-1, 1):
        x = sx * px
        beam(k, (x, 0, 0), (x, 0, post_top), pw, sections=4)
        fy = -pw / 2
        braid(k, (x, fy + 0.008, 1.17), (0, 0, 1), (1, 0, 0), (0, -1, 0), 0.72, 0.030, 6)
        marks(k, (x - 0.032, fy + 0.006, 0.78), (1, 0, 0), (0, 0, 1), (0, -1, 0), (0.064, 0.12),
              [1, 0, 3] if sx < 0 else [4, 2, 1], (0, 0, -0.17))
        cuts(k, (x, 0, 0.15), (x, 0, 0.95), pw, pw, 2, front=(sx, 0, 0))
        gouge(k, (x, 0, 0), (x, 0, post_top), pw, pw, 0.30 if sx < 0 else 0.93, sx)
        # two stones at each foot, low: nothing to step up on
        stone(k, (x + sx * 0.085, -0.115), 0.115, 0.095, 0.105, rz=rng.uniform(0, 3))
        stone(k, (x - sx * 0.085, 0.115), 0.095, 0.085, 0.085, rz=rng.uniform(0, 3))
    # plank face, uneven in width and length, held by a sill and a cap rail
    widths = [0.215, 0.165, 0.245, 0.185, 0.16, 0.20]
    x = -sum(widths) / 2
    face_y = -0.050
    for i, w in enumerate(widths):
        plank(k, x + 0.004, x + w - 0.004, 1.035 + rng.uniform(-0.035, 0.02), 1.905 + rng.uniform(-0.02, 0.045), face_y, 0.062,
              split=(i == 4))
        x += w
    k.box((0, face_y + 0.046, 1.47), (1.15, 0.016, 0.80), DARK)
    beam(k, (-px, 0.008, 1.010), (px, 0.008, 1.012), 0.105, 0.150, sections=4, chip=0.3)
    cuts(k, (-px, 0.008, 1.010), (px, 0.008, 1.012), 0.105, 0.150, 4)
    beam(k, (-px, 0.050, 1.90), (px, 0.050, 1.90), 0.095, 0.075, sections=3, chip=0.3)
    for z in (1.010,):
        for xx in (-0.40, -0.12, 0.17, 0.43):
            nail(k, (xx, -0.069, z))
    # two strap brackets, post to face
    for sx in (-1, 1):
        z = 1.085
        k.box((sx * (px - 0.02), -pw / 2 - 0.008, z), (0.15, 0.016, 0.062), IRON, bevel=0.004)
        k.box((sx * 0.495, face_y - 0.007, z), (0.17, 0.014, 0.055), IRON, bevel=0.004)
        k.box((sx * (px + pw / 2 + 0.004), 0.0, z), (0.014, pw + 0.02, 0.062), IRON, bevel=0.004)
        for xx, yy in ((sx * (px - 0.055), -pw / 2 - 0.016), (sx * (px + 0.04), -pw / 2 - 0.016), (sx * 0.45, face_y - 0.014)):
            nail(k, (xx, yy, z), r=0.015)
    # braces under the face, pegged, and a low tie: the frame reads closed below
    for sx in (-1, 1):
        a, b = (sx * (px - 0.05), 0.015, 0.42), (sx * 0.06, 0.015, 0.965)
        beam(k, a, b, 0.085, 0.075, sections=2, chip=0.6)
        peg(k, (sx * (px - 0.11), -0.015, 0.475), (0, -1, 0), 0.055)
    beam(k, (-px, 0.01, 0.34), (px, 0.012, 0.345), 0.09, 0.085, sections=3, chip=0.4)
    for sx in (-1, 1):
        lash(k, (sx * px, 0, 0.345), (0, 0, 1), pw, 0.10)
    # plate beam with carved ends, rafters, roof boards, crossed barge boards
    beam(k, (-0.80, -0.0, 2.135), (0.80, 0.0, 2.135), 0.125, 0.185, sections=5, chip=0.5)
    for sx in (-1, 1):
        beast_end(k, (sx * 0.765, 0.0, 2.125), sx, 0.098, 0.105)
        peg(k, (sx * px, -0.085, 2.135), (0, -1, 0), 0.05, 0.036)
        beam(k, (sx * px, 0, 2.20), (sx * px, 0, 2.43), 0.10, sections=1, chip=0.3)
        for sy in (-1, 1):
            beam(k, (sx * px, sy * 0.285, 2.205), (sx * px, sy * 0.0, 2.425), 0.065, sections=2, chip=0.4, front=(sx, 0, 0))
    beam(k, (-0.855, 0, 2.462), (0.855, 0, 2.466), 0.085, 0.085, sections=4, chip=1.2)
    for sy in (-1, 1):
        ridge, eave = V((0, sy * 0.008, 2.492)), V((0, sy * 0.285, 2.268))
        d = (eave - ridge).normalized()
        nrm = V((0, -d.z, d.y)) if sy > 0 else V((0, d.z, -d.y))
        nrm = nrm if nrm.z > 0 else -nrm
        x = -0.80
        i = 0
        while x < 0.79:
            w = min(rng.uniform(0.185, 0.245), 0.80 - x)
            if 0.80 - (x + w) < 0.11:
                w = 0.80 - x
            over = (i % 2) * 0.022
            length = (eave - ridge).length + rng.uniform(-0.02, 0.05)
            if sy < 0 and i == 3:
                length -= 0.085                      # one broken short
            c = V((x + w / 2, 0, ridge.z)) + V((0, ridge.y, 0)) + d * (length / 2) + nrm * (0.012 + over)
            k.box(c, (w + 0.028, length, 0.028), WOOD if (i == 2 and sy < 0) or (i == 5 and sy > 0) else DARK,
                  rot=frame(d.cross(nrm), d, nrm))
            low = V((x + w / 2, ridge.y, ridge.z)) + d * (length - 0.05) + nrm * (0.028 + over)
            if i % 2:
                nail(k, low, out=nrm, r=0.014)
            x += w
            i += 1
    for sx in (-1, 1):
        x = sx * 0.835
        for sy in (-1, 1):
            beam(k, (x + sy * 0.012, sy * 0.290, 2.232), (x + sy * 0.012, -sy * 0.085, 2.556), 0.070, 0.040, sections=2,
                 chip=1.3, slot=DARK, front=(sx, 0, 0))
        nail(k, (x + sx * 0.035, 0.0, 2.49), out=(sx, 0, 0), r=0.022)
    # the notices, grouped on the left; the right of the face is kept clear
    notice(k, (-0.350, 1.660), 0.245, 0.350, math.radians(3.5), face_y, rows=4, mark=1, seal=True)
    notice(k, (-0.092, 1.690), 0.215, 0.265, math.radians(-6), face_y, curl=(1, -1), rows=3)
    notice(k, (-0.315, 1.290), 0.305, 0.245, math.radians(-3), face_y, torn=True, rows=2)
    notice(k, (-0.030, 1.355), 0.180, 0.260, math.radians(5), face_y, rows=3, mark=4)
    for x, z, a, ln in ((0.42, 1.80, -0.6, 0.11), (0.45, 1.775, -0.55, 0.08), (0.21, 1.10, 0.35, 0.14), (-0.50, 1.47, 0.9, 0.08)):
        slash(k, x, z, a, ln, face_y)
    peg(k, (px + 0.02, -pw / 2, 1.80), (0.0, -1, 0.15), 0.085, 0.036)
    tally(k, (px + 0.025, -pw / 2 - 0.062, 1.81), 0.33, 0.045)
    return {"clear": (0.085, 0.545, 1.12, 1.76), "face_y": face_y}


# ---- take B: one thick carved post, boards nailed round it -------------------------------------------------------------
def take_b(k):
    rng = k.rng
    pw, pd, top = 0.30, 0.235, 2.235
    fy = -pd / 2
    beam(k, (0, 0, 0), (0, 0, top), pw, pd, sections=6, rough=0.08, chip=0.5)
    for i in range(9):                                       # a ring of stones at the foot
        a = 2 * math.pi * (i + 0.3 * rng.uniform(-1, 1)) / 9
        r = rng.uniform(0.82, 1.12)
        stone(k, (math.cos(a) * 0.268, math.sin(a) * 0.238), 0.082 * r, 0.074 * r, 0.090 * rng.uniform(0.8, 1.35), rz=a)
    # carving: a plait below, marks down both sides, a plait in the neck
    braid(k, (0, fy + 0.006, 0.245), (0, 0, 1), (1, 0, 0), (0, -1, 0), 0.34, 0.058, 3, strand=0.044, depth=0.014)
    for sx in (-1, 1):
        marks(k, (sx * (pw / 2 - 0.004), sx * -0.038, 1.50), (0, sx, 0), (0, 0, 1), (sx, 0, 0), (0.076, 0.14),
              [0, 2, 1, 4] if sx < 0 else [3, 1, 0, 2], (0, 0, -0.20), width=0.020)
        cuts(k, (0, 0, 0.3), (0, 0, 0.9), pd, pw, 2, front=(sx, 0, 0))
    gouge(k, (0, 0, 0), (0, 0, top), pw, pd, 0.45, -1)
    gouge(k, (0, 0, 0), (0, 0, top), pw, pd, 0.31, 1)
    # the carved head of the post, an iron band under it
    for z, h in ((2.10, 0.060), (0.66, 0.050)):
        k.box((0, 0, z), (pw + 0.022, pd + 0.022, h), IRON, bevel=0.006)
        for x in (-0.085, 0.085):
            nail(k, (x, fy - 0.012, z), r=0.017)
    beam(k, (0, 0, 2.20), (0, 0, 2.305), 0.34, 0.27, sections=1, rough=0.06, chip=0.3)
    beast_end(k, (-0.115, 0.0, 2.375), 1, 0.242, 0.170)
    # the face: three broad planks across the front of the post, on two battens
    face_y = fy - 0.085
    rows = ((1.050, 1.318), (1.326, 1.585), (1.593, 1.855))
    for i, (z0, z1) in enumerate(rows):
        hplank(k, -0.575, 0.575, z0, z1, face_y, 0.055, split=(i == 0))
    k.box((0, face_y + 0.044, 1.452), (1.07, 0.014, 0.74), DARK)
    for sx in (-1, 1):
        beam(k, (sx * 0.525, face_y + 0.090, 1.01), (sx * 0.525, face_y + 0.090, 1.89), 0.085, 0.070, sections=2, chip=0.8)
        for z0, z1 in rows:
            for dz in (0.055, -0.055):
                nail(k, (sx * 0.525, face_y - 0.004, (z0 + z1) / 2 + dz))
        # a strut from the post up to each batten
        beam(k, (sx * 0.11, face_y + 0.115, 0.70), (sx * 0.51, face_y + 0.115, 1.10), 0.078, 0.062, sections=2, chip=0.6)
        k.box((sx * 0.135, face_y + 0.075, 0.735), (0.075, 0.020, 0.12), IRON, rot=Matrix.Rotation(sx * 0.77, 4, 'Y'), bevel=0.004)
    for z in (1.19, 1.72):
        nail(k, (0.055, face_y - 0.004, z), r=0.022)
    # a gabled plank hood over the face: two boards a side, falling from the post to past the face, on two arms
    for sx in (-1, 1):
        for n, (yc, dy) in enumerate(((-0.055, 0.0), (-0.205, -0.008))):
            a = V((sx * 0.02, yc + dy, 2.150 - n * 0.006))
            b = V((sx * (0.655 + rng.uniform(-0.02, 0.025)), yc + dy, 1.915 - n * 0.006 + rng.uniform(-0.008, 0.008)))
            d = (b - a).normalized()
            nrm = V((-d.z * sx, 0, d.x * sx))
            nrm = nrm if nrm.z > 0 else -nrm
            k.box((a + b) / 2, ((b - a).length, 0.158, 0.034), WOOD if (sx + n) % 2 == 0 else DARK, rot=frame(d, nrm.cross(d), nrm))
            nail(k, a.lerp(b, 0.82) + nrm * 0.018, out=nrm, r=0.017)
        # the barge strip along the gable's front edge, and the arm under the eave
        beam(k, (sx * 0.005, -0.296, 2.150), (sx * 0.640, -0.296, 1.916), 0.040, 0.052, sections=2, chip=1.0, front=(0, 0, 1))
        beam(k, (sx * 0.49, 0.02, 1.950), (sx * 0.49, -0.270, 1.944), 0.062, 0.050, sections=1, chip=0.8, front=(0, 0, 1))
        beam(k, (sx * 0.525, face_y + 0.09, 1.87), (sx * 0.515, face_y + 0.11, 1.955), 0.055, sections=1, chip=0.3)
    k.box((0, -0.13, 2.172), (0.075, 0.34, 0.040), IRON)
    # the third height: a small board low on the front, a second board on the back
    for z0, z1, tilt in ((0.700, 0.815, 0.0), (0.822, 0.930, 0.0)):
        hplank(k, -0.30, 0.27, z0, z1, fy - 0.040, 0.036, slot=WOOD, rough_edge=0.017, split=(z0 > 0.8))
    for x in (-0.09, 0.09):
        nail(k, (x, fy - 0.042, 0.757))
        nail(k, (x, fy - 0.042, 0.877))
    for z0, z1 in ((1.25, 1.45), (1.46, 1.66)):
        hplank(k, -0.38, 0.42, z0, z1, pd / 2 + 0.002, 0.040, split=(z0 > 1.4))
        for x in (-0.09, 0.09):
            nail(k, (x, pd / 2 + 0.044, (z0 + z1) / 2), out=(0, 1, 0))
    notice(k, (-0.350, 1.625), 0.265, 0.345, math.radians(4), face_y, rows=4, mark=2, seal=True)
    notice(k, (-0.085, 1.665), 0.210, 0.255, math.radians(-7), face_y, curl=(1, -1), rows=3)
    notice(k, (-0.320, 1.245), 0.310, 0.250, math.radians(-2), face_y, torn=True, rows=2)
    notice(k, (-0.035, 1.330), 0.185, 0.270, math.radians(6), face_y, rows=3, mark=4)
    for x, z, a, ln in ((0.45, 1.79, -0.55, 0.12), (0.475, 1.76, -0.5, 0.09), (0.18, 1.11, 0.3, 0.15), (-0.52, 1.44, 1.0, 0.08)):
        slash(k, x, z, a, ln, face_y)
    peg(k, (0.535, face_y, 1.075), (0, -1, 0.1), 0.075, 0.034)
    tally(k, (0.535, face_y - 0.052, 1.082), 0.25, 0.03)
    return {"clear": (0.085, 0.500, 1.12, 1.76), "face_y": face_y}


# ---- take C: an open frame, two boards hanging from it -----------------------------------------------------------------
def take_c(k):
    rng = k.rng
    px, pw, post_top = 0.695, 0.165, 2.20
    for sx in (-1, 1):
        x = sx * px
        beam(k, (x, 0, 0), (x, 0, post_top), pw, sections=4)
        # a foot timber front to back, two knees to the post: the frame stands on the ground, not in it
        beam(k, (x, -0.325, 0.066), (x, 0.325, 0.066), 0.135, 0.120, sections=2, chip=0.9, front=(0, 0, 1))
        for sy in (-1, 1):
            beam(k, (x, sy * 0.275, 0.10), (x, sy * 0.055, 0.47), 0.080, sections=2, chip=0.5, front=(sx, 0, 0))
            peg(k, (x + sx * 0.040, sy * 0.245, 0.150), (sx, 0, 0), 0.05)
        stone(k, (x - sx * 0.135, -0.19), 0.085, 0.075, 0.070, rz=rng.uniform(0, 3))
        stone(k, (x + sx * 0.095, 0.17), 0.095, 0.08, 0.080, rz=rng.uniform(0, 3))
        fy = -pw / 2
        braid(k, (x, fy + 0.008, 1.20), (0, 0, 1), (1, 0, 0), (0, -1, 0), 0.60, 0.034, 4)
        marks(k, (x - 0.032, fy + 0.006, 0.80), (1, 0, 0), (0, 0, 1), (0, -1, 0), (0.064, 0.12),
              [2, 4] if sx < 0 else [0, 3], (0, 0, -0.18))
        cuts(k, (x, 0, 0.45), (x, 0, 1.10), pw, pw, 2, front=(sx, 0, 0))
        gouge(k, (x, 0, 0), (x, 0, post_top), pw, pw, 0.29 if sx > 0 else 0.90, -sx)
        k.box((x, 0, 2.135), (pw + 0.022, pw + 0.022, 0.050), IRON, bevel=0.005)
    # the carved top beam
    beam(k, (-0.80, 0, 2.27), (0.80, 0, 2.272), 0.215, 0.185, sections=6, rough=0.08, chip=0.4)
    braid(k, (-0.56, -0.088, 2.27), (1, 0, 0), (0, 0, 1), (0, -1, 0), 1.12, 0.044, 5, strand=0.040, depth=0.012)
    for sx in (-1, 1):
        beast_end(k, (sx * 0.757, 0.0, 2.29), sx, 0.108, 0.150)
        peg(k, (sx * px, -0.094, 2.27), (0, -1, 0), 0.045, 0.040)
        # knee braces in the upper corners
        beam(k, (sx * (px - 0.06), 0.02, 1.99), (sx * (px - 0.25), 0.02, 2.18), 0.075, 0.070, sections=1, chip=0.4)
    # two boards on chains, roped to the posts so they hang still
    face_y = -0.055
    for sx, widths in ((-1, (0.19, 0.17, 0.18)), (1, (0.16, 0.205, 0.175))):
        x0 = -0.570 if sx < 0 else 0.030
        x = x0
        for i, w in enumerate(widths):
            plank(k, x + 0.004, x + w - 0.004, 1.040 + rng.uniform(-0.03, 0.02), 1.860 + rng.uniform(-0.015, 0.035), face_y, 0.055,
                  split=(sx > 0 and i == 0))
            x += w
        x1 = x
        cx = (x0 + x1) / 2
        k.box((cx, face_y + 0.040, 1.45), (x1 - x0 - 0.04, 0.014, 0.75), DARK)
        for z in (1.135, 1.775):
            beam(k, (x0 - 0.008, face_y + 0.082, z), (x1 + 0.008, face_y + 0.082, z), 0.070, 0.055, sections=2, chip=0.6, slot=DARK)
            for xx in (x0 + 0.06, cx, x1 - 0.06):
                nail(k, (xx, face_y - 0.004, z), r=0.015)
        for ex in (x0 + 0.075, x1 - 0.075):
            k.box((ex, face_y - 0.006, 1.835), (0.050, 0.014, 0.13), IRON, bevel=0.004)
            k.box((ex, face_y + 0.025, 1.885), (0.050, 0.070, 0.016), IRON, bevel=0.004)
            nail(k, (ex, face_y - 0.012, 1.805), r=0.016)
            chain(k, (ex, 0.0, 2.175), (ex, face_y + 0.035, 1.895), link=0.092, r=0.010)
            k.lathe([(0.024, -0.010), (0.030, 0.0), (0.024, 0.010)], IRON, seg=8, xf=Matrix.Translation((ex, 0, 2.170)))
        outer = x0 if sx < 0 else x1
        for z in (1.135, 1.66):
            k.rope([(outer - sx * 0.035, face_y + 0.082, z), (outer + sx * 0.030, face_y + 0.075, z - 0.028),
                    (sx * (px - pw / 2), 0.0, z - 0.035)], r=0.012, slot=ROPE)
            lash(k, (sx * px, 0, z - 0.04), (0, 0, 1), pw, 0.055, 2)
    # a crossed brace below, lashed where the two cross
    beam(k, (-px + 0.04, 0.040, 0.30), (px - 0.04, 0.040, 0.93), 0.078, 0.060, sections=3, chip=0.5)
    beam(k, (-px + 0.04, -0.020, 0.93), (px - 0.04, -0.020, 0.30), 0.078, 0.060, sections=3, chip=0.5)
    axis = V((px * 2 - 0.08, 0, 0.63)).normalized()
    for s in (1, -1):
        ax = V((axis.x, 0, axis.z * s))
        for i in (-0.5, 0.5):
            k.wrap(V((0, 0.010, 0.615)) + ax * i * 0.030, ax, 0.070, 0.025, ROPE, thick=0.015, seg=8)
    notice(k, (-0.425, 1.630), 0.225, 0.320, math.radians(4), face_y, rows=4, mark=0, seal=True)
    notice(k, (-0.175, 1.655), 0.200, 0.250, math.radians(-6), face_y, curl=(1, -1), rows=3)
    notice(k, (-0.385, 1.270), 0.285, 0.235, math.radians(-3), face_y, torn=True, rows=2)
    notice(k, (-0.135, 1.335), 0.170, 0.250, math.radians(5), face_y, rows=3, mark=4)
    for x, z, a, ln in ((0.49, 1.74, -0.6, 0.09), (0.12, 1.19, 0.4, 0.11), (-0.52, 1.46, 0.9, 0.07)):
        slash(k, x, z, a, ln, face_y)
    peg(k, (px + 0.02, -pw / 2, 2.02), (0, -1, 0.15), 0.085, 0.036)
    tally(k, (px + 0.025, -pw / 2 - 0.062, 2.03), 0.34, 0.045)
    return {"clear": (0.075, 0.525, 1.19, 1.72), "face_y": face_y}


TAKES = [
    ("A", "Two posts, a plank face and a small roof", take_a, 11),
    ("B", "One thick carved post, boards nailed round it", take_b, 23),
    ("C", "An open frame with two hanging boards", take_c, 37),
]
