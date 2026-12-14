"""Copy of the war-camp kit's modelling helpers (GuildyMcWarface/art/blender/op_common.py, copied 2026-12-13),
with the notice board's Board_* material slots added. The kit's OP_* slots stay: the lineup builds two kit pieces.
"""
import math
import os
import random

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

V = Vector

SLOTS = {
    "OP_Timber": (0.075, 0.047, 0.033),
    "OP_TimberEnd": (0.60, 0.46, 0.29),
    "OP_Canvas": (0.215, 0.032, 0.03),
    "OP_Hide": (0.40, 0.23, 0.11),
    "OP_Rope": (0.74, 0.67, 0.46),
    "OP_Iron": (0.055, 0.055, 0.065),
    "OP_ClothTint": (0.80, 0.60, 0.20),
    "OP_Bone": (0.78, 0.74, 0.62),
    "OP_Banner": (0.80, 0.60, 0.20),
    "ZZ_Figure": (0.30, 0.42, 0.55),
    "ZZ_Slot": (0.02, 0.62, 0.58),          # previews only: where a stored item will hang (never exported)
    "ZZ_SlotShield": (0.70, 0.20, 0.55),    # previews only: a shield slot
    # the notice board (art/ASSETS.md, ASSET-001): flat shape-pass colours
    "Board_Wood": (0.205, 0.112, 0.048),
    "Board_WoodDark": (0.064, 0.036, 0.023),
    "Board_Iron": (0.050, 0.055, 0.075),
    "Board_Parchment": (0.82, 0.73, 0.50),
    "Board_Rope": (0.56, 0.40, 0.17),
    "Board_Stone": (0.23, 0.24, 0.25),
}


def perp(t):
    t = t.normalized()
    a = V((0, 0, 1)) if abs(t.z) < 0.9 else V((1, 0, 0))
    n = t.cross(a).normalized()
    return n, t.cross(n).normalized()


def rot_to(direction, up=V((0, 0, 1))):
    """4x4 rotation taking +Z to `direction`."""
    return up.rotation_difference(V(direction).normalized()).to_matrix().to_4x4()


def place(loc=(0, 0, 0), rz=0.0, rx=0.0, ry=0.0, scale=None):
    m = Matrix.Translation(V(loc)) @ Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X')
    if scale is not None:
        s = Matrix.Identity(4)
        s[0][0], s[1][1], s[2][2] = scale
        m = m @ s
    return m


def sag_points(p0, p1, sag, n=6):
    p0, p1 = V(p0), V(p1)
    return [p0.lerp(p1, i / n) - V((0, 0, sag * 4 * (i / n) * (1 - i / n))) for i in range(n + 1)]


def arc_points(center, radius, a0, a1, n, plane='XZ'):
    out = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        c, s = math.cos(a) * radius, math.sin(a) * radius
        d = V((c, 0, s)) if plane == 'XZ' else V((0, c, s)) if plane == 'YZ' else V((c, s, 0))
        out.append(V(center) + d)
    return out


def tube_bm(points, radii, seg=8, cap0=True, cap1=True, tip0=None, tip1=None, uv_off=(0.0, 0.0)):
    """A swept round tube with deliberate outward winding. tipN = apex point of a pointed end (replaces the cap)."""
    pts = [V(p) for p in points]
    n = len(pts)
    rad = list(radii) if hasattr(radii, '__len__') else [radii] * n
    tang = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    nrm, _ = perp(tang[0])
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    rings, along = [], [0.0]
    for i in range(n):
        if i:
            axis = tang[i - 1].cross(tang[i])
            if axis.length > 1e-8:
                nrm = Matrix.Rotation(tang[i - 1].angle(tang[i]), 3, axis.normalized()) @ nrm
            along.append(along[-1] + (pts[i] - pts[i - 1]).length)
        nrm = (nrm - tang[i] * nrm.dot(tang[i])).normalized()
        bi = tang[i].cross(nrm)
        rings.append([bm.verts.new(pts[i] + (nrm * math.cos(2 * math.pi * k / seg) + bi * math.sin(2 * math.pi * k / seg)) * rad[i])
                      for k in range(seg)])
    u_total = max(1, round(2 * math.pi * max(rad)))
    side = []
    for i in range(n - 1):
        for k in range(seg):
            k2 = (k + 1) % seg
            f = bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]))
            for loop, (kk, ii) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                loop[uv].uv = (kk / seg * u_total + uv_off[0], along[ii] + uv_off[1])
            side.append(f)
    bm.normal_update()
    if side:
        f = side[0]
        if f.normal.dot(f.calc_center_median() - (pts[0] + pts[1]) * 0.5) < 0:
            bmesh.ops.reverse_faces(bm, faces=side)

    def end(ring, centre, outward, r, tip):
        if tip is not None:
            apex = bm.verts.new(V(tip))
            fs = []
            for k in range(seg):
                f = bm.faces.new((ring[k], ring[(k + 1) % seg], apex))
                for loop, u in zip(f.loops, (k / seg * u_total, (k + 1) / seg * u_total, (k + 0.5) / seg * u_total)):
                    loop[uv].uv = (u, 0.0 if loop.vert is not apex else (V(tip) - centre).length)
                fs.append(f)
            bm.normal_update()
            f = fs[0]
            if f.normal.dot(f.calc_center_median() - centre + outward * r) < 0:
                bmesh.ops.reverse_faces(bm, faces=fs)
        else:
            f = bm.faces.new(ring)
            for k, loop in enumerate(f.loops):
                a = 2 * math.pi * k / seg
                loop[uv].uv = (0.5 + math.cos(a) * r, 0.5 + math.sin(a) * r)
            bm.normal_update()
            if f.normal.dot(outward) < 0:
                bmesh.ops.reverse_faces(bm, faces=[f])

    if tip0 is not None or cap0:
        end(rings[0], pts[0], -tang[0], rad[0], tip0)
    if tip1 is not None or cap1:
        end(rings[-1], pts[-1], tang[-1], rad[-1], tip1)
    return bm


class Kit:
    """Collects geometry per (part, material slot) and turns it into one object per pair."""

    def __init__(self, name, seed):
        self.name = name
        self.rng = random.Random(seed)
        self.acc = {}
        self.part = ""
        self.origins = {"": V((0, 0, 0))}

    def set_part(self, part="", origin=(0, 0, 0)):
        self.part = part
        self.origins.setdefault(part, V(origin))

    # ---- the one way geometry gets in ---------------------------------------------------------------------------
    def emit(self, bm, slot, xf=None, uv='keep', recalc=False, sharp=50.0):
        assert slot in SLOTS, slot
        if xf is not None:
            bmesh.ops.transform(bm, matrix=xf, verts=bm.verts[:])
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.normal_update()
        layer = bm.loops.layers.uv.verify()
        if uv == 'box':
            for f in bm.faces:
                n = f.normal
                ax = max(range(3), key=lambda i: abs(n[i]))
                a, b = [i for i in range(3) if i != ax]
                for loop in f.loops:
                    loop[layer].uv = (loop.vert.co[a], loop.vert.co[b])
        edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(sharp)]
        if edges:
            bmesh.ops.split_edges(bm, edges=edges)
        acc = self.acc.setdefault((self.part, slot), {"v": [], "f": [], "uv": []})
        base = len(acc["v"])
        bm.verts.index_update()
        acc["v"].extend(tuple(v.co) for v in bm.verts)
        for f in bm.faces:
            acc["f"].append([base + loop.vert.index for loop in f.loops])
            acc["uv"].append([tuple(loop[layer].uv) for loop in f.loops])
        bm.free()

    # ---- primitives -------------------------------------------------------------------------------------------
    def tube(self, points, radii, slot, seg=8, cap0=True, cap1=True, tip0=None, tip1=None, sharp=50.0):
        self.emit(tube_bm(points, radii, seg, cap0, cap1, tip0, tip1), slot, sharp=sharp)

    def log(self, p0, p1, r0, r1=None, seg=8, sections=2, bend=0.010, end0='flat', end1='flat',
            slot='OP_Timber', endslot='OP_TimberEnd', tip=2.2, vary=True):
        """A slightly crooked, tapering log. Ends: 'flat' pale cut, 'point' pale axe-cut point, 'dark' uncut, 'none'."""
        p0, p1 = V(p0), V(p1)
        r1 = r0 * 0.88 if r1 is None else r1
        length = (p1 - p0).length
        t = (p1 - p0) / length
        n, b = perp(t)
        pts, rad = [], []
        for i in range(sections + 1):
            f = i / sections
            p, r = p0.lerp(p1, f), r0 + (r1 - r0) * f
            if vary and 0 < i < sections:
                p = p + (n * self.rng.uniform(-1, 1) + b * self.rng.uniform(-1, 1)) * bend * length
                r *= self.rng.uniform(0.95, 1.07)
            pts.append(p)
            rad.append(r)
        off = ((p0.x * 0.37 + p0.y * 0.71 + p0.z * 0.13) % 1.0, (p0.x * 0.53 + p0.y * 0.29 + p1.z * 0.17) % 1.0)
        self.emit(tube_bm(pts, rad, seg, cap0=False, cap1=False, uv_off=off), slot, sharp=62.0)
        for kind, p, r, d in ((end0, p0, r0, -t), (end1, p1, r1, t)):
            if kind == 'flat':
                self.emit(tube_bm([p, p + d * r * 0.10], [r, r * 0.80], seg, cap0=False, cap1=True), endslot, sharp=40.0)
            elif kind == 'dark':
                self.emit(tube_bm([p, p + d * r * 0.08], [r, r * 0.84], seg, cap0=False, cap1=True), slot, sharp=40.0)
            elif kind == 'point':
                nn, bb = perp(d)
                apex = p + d * r * tip + (nn * self.rng.uniform(-1, 1) + bb * self.rng.uniform(-1, 1)) * r * 0.22
                self.emit(tube_bm([p, p + d * r * 0.12], [r, r * 0.96], seg, cap0=False, cap1=False, tip1=apex), endslot, sharp=62.0)

    def wrap(self, c, axis, r, width=0.09, slot='OP_Hide', thick=0.016, seg=8):
        """A lashing band round a log of radius r."""
        a, c = V(axis).normalized(), V(c)
        self.emit(tube_bm([c - a * width / 2, c, c + a * width / 2], [r + thick * 0.2, r + thick, r + thick * 0.2], seg,
                          cap0=False, cap1=False), slot, sharp=70.0)

    def xlash(self, p, axis_a, ra, axis_b, rb, slot='OP_Hide', width=0.08):
        """Lashing where two logs cross at p: a band round each."""
        self.wrap(p, axis_a, ra, width, slot)
        self.wrap(p, axis_b, rb, width, slot)

    def rope(self, pts, r=0.014, slot='OP_Rope', seg=5):
        self.emit(tube_bm(pts, r, seg, True, True), slot, sharp=80.0)

    def sheet(self, grid, slot, thick=0.015, sharp=50.0, uvfn=None):
        """A solid cloth sheet from a grid of points (rows of equal length). Closed, so it is seen from both sides."""
        rows, cols = len(grid), len(grid[0])
        g = [[V(p) for p in row] for row in grid]
        bm = bmesh.new()
        layer = bm.loops.layers.uv.new("UVMap")
        du = sum((g[i][j + 1] - g[i][j]).length for i in range(rows) for j in range(cols - 1)) / max(1, rows * (cols - 1))
        dv = sum((g[i + 1][j] - g[i][j]).length for i in range(rows - 1) for j in range(cols)) / max(1, (rows - 1) * cols)
        top, bot = [], []
        for i in range(rows):
            ta, ba = [], []
            for j in range(cols):
                a = g[i][min(j + 1, cols - 1)] - g[i][max(j - 1, 0)]
                b = g[min(i + 1, rows - 1)][j] - g[max(i - 1, 0)][j]
                n = a.cross(b)
                n = n.normalized() if n.length > 1e-9 else V((0, 0, 1))
                ta.append(bm.verts.new(g[i][j]))
                ba.append(bm.verts.new(g[i][j] - n * thick))
            top.append(ta)
            bot.append(ba)

        def quad(vs, uvs):
            f = bm.faces.new(vs)
            for loop, c in zip(f.loops, uvs):
                loop[layer].uv = c
        for i in range(rows - 1):
            for j in range(cols - 1):
                uvs = ((j * du, i * dv), ((j + 1) * du, i * dv), ((j + 1) * du, (i + 1) * dv), (j * du, (i + 1) * dv))
                if uvfn is not None:
                    uvs = (uvfn(g[i][j]), uvfn(g[i][j + 1]), uvfn(g[i + 1][j + 1]), uvfn(g[i + 1][j]))
                quad((top[i][j], top[i][j + 1], top[i + 1][j + 1], top[i + 1][j]), uvs)
                quad((bot[i][j], bot[i + 1][j], bot[i + 1][j + 1], bot[i][j + 1]), (uvs[0], uvs[3], uvs[2], uvs[1]))
        rim = [(top[0][j], bot[0][j], bot[0][j + 1], top[0][j + 1]) for j in range(cols - 1)]
        rim += [(top[-1][j + 1], bot[-1][j + 1], bot[-1][j], top[-1][j]) for j in range(cols - 1)]
        rim += [(top[i + 1][0], bot[i + 1][0], bot[i][0], top[i][0]) for i in range(rows - 1)]
        rim += [(top[i][-1], bot[i][-1], bot[i + 1][-1], top[i + 1][-1]) for i in range(rows - 1)]
        for vs in rim:
            quad(vs, ((0, 0), (thick, 0), (thick, du), (0, du)))
        self.emit(bm, slot, recalc=True, sharp=sharp)

    def box(self, center, size, slot, xf=None, bevel=0.0, sharp=35.0, rot=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=V(size), verts=bm.verts[:])
        if bevel > 0:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES', profile=0.5)
        m = Matrix.Translation(V(center))
        if rot is not None:
            m = m @ rot
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.normal_update()
        layer = bm.loops.layers.uv.verify()
        long_ax = max(range(3), key=lambda i: size[i])
        c = V(center)
        off = ((c.x * 0.37 + c.y * 0.71 + c.z * 0.13) % 1.0, (c.x * 0.53 + c.y * 0.29 + c.z * 0.17) % 1.0)
        for f in bm.faces:
            ax = max(range(3), key=lambda i: abs(f.normal[i]))
            a, b = [i for i in range(3) if i != ax]
            if a == long_ax:
                a, b = b, a
            for loop in f.loops:
                loop[layer].uv = (loop.vert.co[a] + off[0], loop.vert.co[b] + off[1])
        self.emit(bm, slot, xf=(xf @ m) if xf is not None else m, uv='keep', recalc=False, sharp=sharp)

    def plate(self, pts2d, thick, slot, xf=None, sharp=35.0):
        """A flat polygon (local XY, may be concave) given thickness along local Z, centred on Z = 0."""
        bm = bmesh.new()
        top = [bm.verts.new((x, y, thick / 2)) for x, y in pts2d]
        bot = [bm.verts.new((x, y, -thick / 2)) for x, y in pts2d]
        caps = [bm.faces.new(top), bm.faces.new(bot[::-1])]
        n = len(top)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((top[j], top[i], bot[i], bot[j]))
        bmesh.ops.triangulate(bm, faces=caps)
        self.emit(bm, slot, xf=xf, uv='box', recalc=True, sharp=sharp)

    def lathe(self, profile, slot, seg=10, xf=None, sharp=50.0, closed=False, uv='box'):
        """Spin a (radius, z) profile round Z. Open ends are capped, so the result is always closed."""
        bm = bmesh.new()
        rings = []
        for r, z in profile:
            if r < 1e-6:
                rings.append([bm.verts.new((0, 0, z))])
            else:
                rings.append([bm.verts.new((r * math.cos(2 * math.pi * k / seg), r * math.sin(2 * math.pi * k / seg), z))
                              for k in range(seg)])
        pairs = list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if closed else [])
        for a, b in pairs:
            if len(a) == 1 and len(b) == 1:
                continue
            for k in range(seg):
                k2 = (k + 1) % seg
                if len(a) == 1:
                    bm.faces.new((a[0], b[k], b[k2]))
                elif len(b) == 1:
                    bm.faces.new((a[k], a[k2], b[0]))
                else:
                    bm.faces.new((a[k], a[k2], b[k2], b[k]))
        for ring in (() if closed else (rings[0], rings[-1])):
            if len(ring) > 1:
                bm.faces.new(ring)
        if uv == 'cyl':
            layer = bm.loops.layers.uv.verify()
            run, along = 0.0, {}
            for i, (r, z) in enumerate(profile):
                if i:
                    run += math.hypot(r - profile[i - 1][0], z - profile[i - 1][1])
                along[round(z, 5), round(r, 5)] = run
            u_total = max(1, round(2 * math.pi * max(r for r, _ in profile)))
            for f in bm.faces:
                ang = [math.atan2(l.vert.co.y, l.vert.co.x) % (2 * math.pi) for l in f.loops]
                wrap = max(ang) - min(ang) > math.pi
                for l, a in zip(f.loops, ang):
                    rr = math.hypot(l.vert.co.x, l.vert.co.y)
                    if rr < 1e-6:
                        a = sum(x + (2 * math.pi if wrap and x < math.pi else 0) for x in ang) / len(ang)
                    elif wrap and a < math.pi:
                        a += 2 * math.pi
                    l[layer].uv = (a / (2 * math.pi) * u_total, along.get((round(l.vert.co.z, 5), round(rr, 5)), l.vert.co.z))
            self.emit(bm, slot, xf=xf, uv='keep', recalc=True, sharp=sharp)
            return
        self.emit(bm, slot, xf=xf, uv='box', recalc=True, sharp=sharp)

    def blob(self, slot, xf, subdiv=2, jitter=0.0, sharp=60.0, shape=None):
        """An icosphere, optionally reshaped by shape(co) -> co and jittered, then placed by xf."""
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
        for v in bm.verts:
            if shape is not None:
                v.co = V(shape(v.co.copy()))
            if jitter:
                v.co += V((self.rng.uniform(-1, 1), self.rng.uniform(-1, 1), self.rng.uniform(-1, 1))) * jitter
        self.emit(bm, slot, xf=xf, uv='box', recalc=True, sharp=sharp)

    # ---- composite props used by several assets ---------------------------------------------------------------
    def shield(self, xf, r=0.40, rim='OP_Hide'):
        """A round shield lying in local XY, face towards local +Z."""
        self.lathe([(0, 0.0), (r, 0.0), (r, 0.03), (r * 0.5, 0.045), (0, 0.05)], 'OP_Timber', seg=12, xf=xf)
        self.lathe([(r * 1.0, -0.006), (r * 1.035, -0.006), (r * 1.035, 0.036), (r * 0.93, 0.040), (r * 0.93, 0.031)],
                   rim, seg=12, xf=xf, closed=True)
        self.lathe([(0.115, 0.044), (0.105, 0.062), (0.07, 0.10), (0.03, 0.118), (0, 0.122)], 'OP_Iron', seg=10, xf=xf)

    def spear(self, butt, tip, slot='OP_Timber', r=0.022):
        butt, tip = V(butt), V(tip)
        d = (tip - butt).normalized()
        head = 0.34
        self.log(butt, tip - d * head * 0.8, r, r * 0.82, seg=6, sections=1, end0='dark', end1='none', slot=slot)
        leaf = [(0, 0), (0.045, 0.10), (0.03, 0.22), (0, head), (-0.03, 0.22), (-0.045, 0.10)]
        base = tip - d * head
        n, b = perp(d)
        m = Matrix.Translation(base) @ Matrix(((n.x, d.x, b.x, 0), (n.y, d.y, b.y, 0), (n.z, d.z, b.z, 0), (0, 0, 0, 1)))
        self.plate(leaf, 0.012, 'OP_Iron', xf=m)
        self.wrap(base, d, r * 0.9, 0.07, 'OP_Hide', thick=0.008, seg=6)

    def finish(self):
        objs, stats = [], {"tris": 0, "verts": 0, "slots": [], "objects": []}
        lo, hi = V((1e9,) * 3), V((-1e9,) * 3)
        for (part, slot), acc in sorted(self.acc.items()):
            origin = self.origins[part]
            name = f"{self.name}_{part + '_' if part else ''}{slot}"
            me = bpy.data.meshes.new(name)
            me.from_pydata([tuple(V(v) - origin) for v in acc["v"]], [], acc["f"])
            layer = me.uv_layers.new(name="UVMap")
            layer.data.foreach_set("uv", [c for face in acc["uv"] for co in face for c in co])
            me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
            me.materials.append(flat_material(slot))
            me.validate()
            me.update()
            ob = bpy.data.objects.new(name, me)
            ob.location = origin
            bpy.context.scene.collection.objects.link(ob)
            objs.append(ob)
            tris = sum(len(f) - 2 for f in acc["f"])
            stats["degenerate"] = stats.get("degenerate", 0) + sum(1 for p in me.polygons if p.area < 1e-8)
            stats["tris"] += tris
            stats["verts"] += len(me.vertices)
            stats["objects"].append({"name": name, "tris": tris, "uv": len(me.uv_layers)})
            if slot not in stats["slots"]:
                stats["slots"].append(slot)
            for v in acc["v"]:
                for i in range(3):
                    lo[i] = min(lo[i], v[i])
                    hi[i] = max(hi[i], v[i])
        stats["min"], stats["max"] = tuple(round(c, 3) for c in lo), tuple(round(c, 3) for c in hi)
        stats["size"] = tuple(round(hi[i] - lo[i], 3) for i in range(3))
        return objs, stats


def figure(kit, at=(0, 0, 0), rz=0.0):
    """A 1.8 m scale figure (previews only, never exported)."""
    s, m = 'ZZ_Figure', place(at, rz=rz)
    kit.lathe([(0, 0.86), (0.15, 0.88), (0.17, 1.10), (0.20, 1.38), (0.16, 1.50), (0.06, 1.54), (0.055, 1.58), (0, 1.58)],
              s, seg=10, xf=m @ place(scale=(1.0, 0.62, 1.0)))
    kit.blob(s, m @ place((0, 0, 1.69), scale=(0.095, 0.105, 0.115)), subdiv=2)
    for sx in (-1, 1):
        kit.emit(tube_bm([V((sx * 0.09, 0, 0.90)), V((sx * 0.10, 0.01, 0.48)), V((sx * 0.10, 0.0, 0.05))], [0.085, 0.06, 0.045], 8),
                 s, xf=m)
        kit.box((sx * 0.10, -0.05, 0.035), (0.10, 0.26, 0.07), s, xf=m, bevel=0.02)
        kit.emit(tube_bm([V((sx * 0.235, 0, 1.44)), V((sx * 0.27, 0.0, 1.14)), V((sx * 0.27, -0.05, 0.84))], [0.055, 0.045, 0.038], 8),
                 s, xf=m)


# ---- scene, materials, renders -----------------------------------------------------------------------------------
_mats = {}


def _principled(name, colour, emission=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    if emission:
        nodes.remove(bsdf)
        em = nodes.new("ShaderNodeEmission")
        em.inputs["Color"].default_value = (*colour, 1)
        mat.node_tree.links.new(em.outputs[0], nodes["Material Output"].inputs["Surface"])
    else:
        bsdf.inputs["Base Color"].default_value = (*colour, 1)
        bsdf.inputs["Roughness"].default_value = 1.0
        mat.use_backface_culling = True          # an inside-out face shows as a hole in every preview
        for key in ("Specular IOR Level", "Specular"):
            if key in bsdf.inputs:
                bsdf.inputs[key].default_value = 0.0
    mat.diffuse_color = (*colour, 1)
    return mat


# tint: the standard's cloth and the pennants. canvas: tents, tarp, groundsheet (default oxblood). Linear RGB multipliers.
OXBLOOD = (0.165, 0.011, 0.010)
MODE = {"textured": False, "tex_dir": "", "tint": (0.85, 0.62, 0.18), "canvas": OXBLOOD}
# slot -> (texture base name, tiling). Tiling is what the Unity material must repeat (1 UV unit = 1 m on the meshes).
TEX = {"OP_Timber": ("op_timber", 1.0), "OP_TimberEnd": ("op_timberend", 1.0), "OP_Canvas": ("op_canvas", 0.5),
       "OP_Hide": ("op_hide", 1.0), "OP_Rope": ("op_rope", 1.0), "OP_Iron": ("op_iron", 1.0), "OP_Bone": ("op_bone", 1.0),
       "OP_ClothTint": ("op_clothtint", 1.0), "OP_Banner": ("op_banner", 1.0)}
TINTED = ("OP_ClothTint", "OP_Banner", "OP_Canvas")


def textured_material(slot):
    base, tiling = TEX[slot]
    mat = bpy.data.materials.new(slot)
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    coord = nt.nodes.new("ShaderNodeTexCoord")
    mapping = nt.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (tiling, tiling, 1.0)
    nt.links.new(coord.outputs["UV"], mapping.inputs["Vector"])

    def image(tag, data):
        node = nt.nodes.new("ShaderNodeTexImage")
        img = bpy.data.images.load(os.path.join(MODE["tex_dir"], f"{base}_{tag}.png"), check_existing=True)
        img.name = f"{base}_{tag}"
        if data:
            img.colorspace_settings.name = 'Non-Color'
        node.image = img
        nt.links.new(mapping.outputs["Vector"], node.inputs["Vector"])
        return node
    d, n, m = image("d", False), image("n", True), image("m", True)
    if slot in TINTED:
        tint = nt.nodes.new("ShaderNodeVectorMath")
        tint.operation = 'MULTIPLY'
        tint.inputs[1].default_value = MODE["canvas"] if slot == "OP_Canvas" else MODE["tint"]
        nt.links.new(d.outputs["Color"], tint.inputs[0])
        nt.links.new(tint.outputs["Vector"], bsdf.inputs["Base Color"])
    else:
        nt.links.new(d.outputs["Color"], bsdf.inputs["Base Color"])
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(n.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(m.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    rough = nt.nodes.new("ShaderNodeMath")
    rough.operation = 'SUBTRACT'
    rough.inputs[0].default_value = 1.0
    nt.links.new(m.outputs["Alpha"], rough.inputs[1])
    nt.links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    return mat


def flat_material(slot):
    key = (slot, MODE["textured"], (MODE["canvas"] if slot == "OP_Canvas" else MODE["tint"]) if slot in TINTED else None)
    if key not in _mats or _mats[key].name not in bpy.data.materials:
        _mats[key] = textured_material(slot) if MODE["textured"] and slot in TEX else _principled(slot, SLOTS[slot])
    return _mats[key]


def new_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _mats.clear()
    _label.clear()
    sc = bpy.context.scene
    try:
        sc.render.engine = 'BLENDER_EEVEE_NEXT'
    except Exception:
        sc.render.engine = 'BLENDER_EEVEE'
    sc.view_settings.view_transform = 'Standard'
    sc.render.image_settings.file_format = 'PNG'
    sc.render.film_transparent = False
    try:
        sc.eevee.taa_render_samples = 24
    except Exception:
        pass
    w = bpy.data.worlds.new("w")
    w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.86, 0.87, 0.90, 1)
    bg.inputs["Strength"].default_value = 0.85
    sc.world = w
    for name, energy, rot in (("key", 3.4, (50, 8, 35)), ("fill", 1.1, (68, 0, -140))):
        light = bpy.data.lights.new(name, 'SUN')
        light.energy = energy
        ob = bpy.data.objects.new(name, light)
        ob.rotation_euler = tuple(math.radians(a) for a in rot)
        sc.collection.objects.link(ob)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.lens = 50
    cam.data.clip_end = 500
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc


def add_ground(z=0.0, size=120.0):
    me = bpy.data.meshes.new("ground")
    h = size / 2
    me.from_pydata([(-h, -h, z), (h, -h, z), (h, h, z), (-h, h, z)], [], [(0, 1, 2, 3)])
    me.materials.append(_principled("ZZ_Ground", (0.50, 0.49, 0.46)))
    ob = bpy.data.objects.new("ground", me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def aim_camera(lo, hi, az, el, aspect=1.0, margin=1.12):
    """Frame the box lo..hi. az: degrees round Z from the front (-y); el: degrees above the horizon."""
    sc = bpy.context.scene
    cam = sc.camera
    lo, hi = V(lo), V(hi)
    centre = (lo + hi) * 0.5
    radius = (hi - lo).length * 0.5
    wide = math.atan(18.0 / cam.data.lens)
    half = math.atan(math.tan(wide) / aspect) if aspect >= 1.0 else math.atan(math.tan(wide) * aspect)
    dist = radius / math.sin(half) * margin
    a, e = math.radians(az), math.radians(el)
    cam.location = centre + V((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (centre - cam.location).to_track_quat('-Z', 'Y').to_euler()


_label = {}


def set_label(text, aspect=1.0):
    """Text fixed to the camera's lower-left corner (50 mm lens)."""
    sc = bpy.context.scene
    if "ob" in _label and _label["ob"].name in bpy.data.objects:
        bpy.data.objects.remove(_label["ob"], do_unlink=True)
    cu = bpy.data.curves.new("label", 'FONT')
    cu.body = text
    cu.size = 0.019
    cu.materials.append(_principled("ZZ_Label", (0.02, 0.02, 0.02), emission=True))
    ob = bpy.data.objects.new("label", cu)
    ob.parent = sc.camera
    ob.location = (-0.345, -0.345 / aspect + 0.012 + 0.024 * text.count("\n"), -1.0)
    ob.visible_shadow = False
    sc.collection.objects.link(ob)
    _label["ob"] = ob


def render(path, w, h):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, 100
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def clay_and_wire(objs, radius):
    """Swap to a pale clay material and lay a dark wire cage over it (the wireframe view of the shape pass)."""
    clay = _principled("ZZ_Clay", (0.72, 0.70, 0.66))
    wire = _principled("ZZ_Wire", (0.03, 0.03, 0.04), emission=True)
    extra = []
    for ob in objs:
        ob.data.materials.clear()
        ob.data.materials.append(clay)
        cage = bpy.data.objects.new(ob.name + "_wire", ob.data.copy())
        cage.location = ob.location
        cage.data.materials.clear()
        cage.data.materials.append(wire)
        mod = cage.modifiers.new("wire", 'WIREFRAME')
        mod.thickness = max(0.004, radius * 0.0022)
        mod.use_replace = True
        cage.visible_shadow = False
        bpy.context.scene.collection.objects.link(cage)
        extra.append(cage)
    return extra


def compose(paths, out, cols):
    """Glue PNGs of equal size into one sheet, row-major from the top-left."""
    tiles = []
    for p in paths:
        im = bpy.data.images.load(p)
        w, h = im.size
        a = np.empty(w * h * 4, np.float32)
        im.pixels.foreach_get(a)
        tiles.append(a.reshape(h, w, 4))
        bpy.data.images.remove(im)
    h, w = tiles[0].shape[:2]
    rows = (len(tiles) + cols - 1) // cols
    canvas = np.ones((rows * h, cols * w, 4), np.float32)
    for i, t in enumerate(tiles):
        r, c = divmod(i, cols)
        y0 = (rows - 1 - r) * h
        canvas[y0:y0 + h, c * w:(c + 1) * w] = t
    img = bpy.data.images.new("sheet", cols * w, rows * h, alpha=False)
    img.pixels.foreach_set(canvas.ravel())
    img.filepath_raw = out
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    for p in paths:
        os.remove(p)
