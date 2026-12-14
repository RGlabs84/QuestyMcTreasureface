"""ASSET-001 Notice board: take B, picked 2026-12-13 ("further refine details"), refined inside the same silhouette.

nb_takes.take_b stays as it was picked; this is the board that goes to textures. What changed: the post's carving is cut
into the timber (pockets and V grooves), the beast head is carved in the round, the hood's boards have ragged ends and a
ridge beam, the joints are pegged and lashed, the iron has flaps and corner plates, one plank is cracked and held by an
iron stitch, and every member's UVs run its grain along its length (1 UV unit = 1 metre).
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

import nb_kit as oc
import nb_takes as NB
from nb_kit import V, rot_to, tube_bm
from nb_takes import WOOD, DARK, IRON, PARCH, ROPE, STONE, MARKS, frame

PW, PD, TOP = 0.30, 0.235, 2.235
FY = -PD / 2


# ---- unwrapping: the grain runs along v ----------------------------------------------------------------------------------
def grain(bm, axis, off=(0.0, 0.0)):
    """Box-projected UVs with v along `axis` (world metres), so a timber texture's grain follows the member."""
    a = V(axis).normalized()
    bm.normal_update()
    layer = bm.loops.layers.uv.verify()
    p, q = oc.perp(a)
    for f in bm.faces:
        n = f.normal
        if abs(n.dot(a)) > 0.75:                       # an end face
            u_ax, v_ax = p, q
        else:
            u_ax, v_ax = n.cross(a).normalized(), a
        for loop in f.loops:
            loop[layer].uv = (loop.vert.co.dot(u_ax) + off[0], loop.vert.co.dot(v_ax) + off[1])


def emit(k, bm, slot, axis, sharp=38.0):
    grain(bm, axis, (k.rng.random(), k.rng.random()))
    k.emit(bm, slot, uv='keep', sharp=sharp)


def emit_two(k, bm, slot0, slot1, axis, sharp=38.0):
    """A mesh whose faces carry material index 0 or 1, into two slots."""
    other = bm.copy()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == 1], context='FACES')
    bmesh.ops.delete(other, geom=[f for f in other.faces if f.material_index == 0], context='FACES')
    off = (k.rng.random(), k.rng.random())
    for mesh, slot in ((bm, slot0), (other, slot1)):
        grain(mesh, axis, off)
        k.emit(mesh, slot, uv='keep', sharp=sharp)


def beam(k, p0, p1, w, h=None, slot=DARK, endslot=WOOD, **kw):
    bm = NB.beam(k, p0, p1, w, h, ret=True, slot=slot, endslot=endslot, **kw)
    emit_two(k, bm, slot, endslot, V(p1) - V(p0))


def slab(k, pts2d, thick, slot, xf, grain_axis, sharp=36.0):
    """A flat outline (local XY) with thickness, placed by xf, grain along the world direction `grain_axis`."""
    bm = bmesh.new()
    top = [bm.verts.new((x, y, thick / 2)) for x, y in pts2d]
    bot = [bm.verts.new((x, y, -thick / 2)) for x, y in pts2d]
    caps = [bm.faces.new(top), bm.faces.new(bot[::-1])]
    n = len(top)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[j], top[i], bot[i], bot[j]))
    bmesh.ops.triangulate(bm, faces=caps)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bmesh.ops.transform(bm, matrix=xf, verts=bm.verts[:])
    emit(k, bm, slot, grain_axis, sharp)


# ---- the post, carved --------------------------------------------------------------------------------------------------
def _mesh_object(name, verts, faces, mats):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    for m in mats:
        me.materials.append(m)
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def _solid(name, verts, faces, mat):
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        bm.faces.new([vs[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def carve(bm, cutters):
    """Take the cutters out of bm (material index 0 = dark timber, 1 = pale). Each cutter: (verts, faces, index)."""
    mats = [bpy.data.materials.new("carve_dark"), bpy.data.materials.new("carve_pale")]
    bm.verts.index_update()
    verts = [v.co.copy() for v in bm.verts]
    faces = [[v.index for v in f.verts] for f in bm.faces]
    ids = [f.material_index for f in bm.faces]
    bm.free()
    post = _mesh_object("post", verts, faces, mats)
    for p, i in zip(post.data.polygons, ids):
        p.material_index = i
    for n, (cv, cf, index) in enumerate(cutters):
        cut = _solid(f"cut{n}", cv, cf, mats[index])
        mod = post.modifiers.new("cut", 'BOOLEAN')
        mod.operation = 'DIFFERENCE'
        mod.solver = 'EXACT'
        mod.material_mode = 'TRANSFER'
        mod.object = cut
        dg = bpy.context.evaluated_depsgraph_get()
        new = bpy.data.meshes.new_from_object(post.evaluated_get(dg), depsgraph=dg)
        post.modifiers.clear()
        post.data = new
        bpy.data.objects.remove(cut, do_unlink=True)
    names = [m.name for m in post.data.materials]
    out = bmesh.new()
    out.from_mesh(post.data)
    for f in out.faces:
        f.material_index = 1 if names[f.material_index].startswith("carve_pale") else 0
    bpy.data.objects.remove(post, do_unlink=True)
    bmesh.ops.remove_doubles(out, verts=out.verts[:], dist=0.0002)
    bmesh.ops.dissolve_degenerate(out, dist=0.0002, edges=out.edges[:])
    bmesh.ops.triangulate(out, faces=[f for f in out.faces if len(f.verts) > 4])
    slivers = [f for f in out.faces if f.calc_area() < 2e-8]                  # the solver's leftovers: no area to see
    bmesh.ops.delete(out, geom=slivers, context='FACES_ONLY')
    bmesh.ops.recalc_face_normals(out, faces=out.faces[:])
    return out


BOX = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def box_cutter(x0, x1, y0, y1, z0, z1, index):
    v = [V((x, y, z)) for z in (z0, z1) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
    return v, BOX, index


def groove_cutter(a, b, out, width, depth, index=1):
    """A V groove from a to b on a face whose outward normal is `out`."""
    a, b, out = V(a), V(b), V(out).normalized()
    d = (b - a).normalized()
    side = out.cross(d).normalized()
    a, b = a - d * width * 0.35, b + d * width * 0.35
    lift = depth * 0.6
    half = width / 2 * (depth + lift) / depth
    v = [p + s for p in (a, b) for s in (out * lift - side * half, out * lift + side * half, -out * depth)]
    return v, [(0, 1, 2), (3, 5, 4), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)], index


def post_face(z, half):
    """The beam tapers five percent from foot to head: where its face is at height z."""
    return half * (1.0 - 0.05 * z / TOP)


def carved_post(k):
    bm = NB.beam(k, (0, 0, 0), (0, 0, TOP), PW, PD, sections=6, rough=0.04, chip=0.5, ret=True)
    cutters = []
    # front pockets for the plaits, 22 mm deep
    for x, z0, z1 in ((0.092, 0.180, 0.600),):
        y = -post_face((z0 + z1) / 2, PD / 2)
        cutters.append(box_cutter(-x, x, y - 0.03, y + 0.022, z0, z1, 0))
    # one large stave mark cut into the neck, between the face and the hood
    y = -post_face(1.97, PD / 2)
    for (x0, y0), (x1, y1) in MARKS[1]:
        a, b = V((-0.055 + x0 * 0.110, y, 1.895 + y0 * 0.155)), V((-0.055 + x1 * 0.110, y, 1.895 + y1 * 0.155))
        cutters.append(groove_cutter(a, b, (0, -1, 0), 0.022, 0.013))
    # runes cut into both sides, one column each
    for sx, which in ((-1, [0, 2, 1, 4]), (1, [3, 1, 0, 2])):
        for n, m in enumerate(which):
            z = 1.50 - n * 0.205
            surf = sx * post_face(z + 0.07, PW / 2)
            right = V((0, sx, 0))
            base = V((surf, 0, z)) - right * 0.040
            for (x0, y0), (x1, y1) in MARKS[m]:
                a = base + right * x0 * 0.080 + V((0, 0, y0 * 0.150))
                b = base + right * x1 * 0.080 + V((0, 0, y1 * 0.150))
                cutters.append(groove_cutter(a, b, (sx, 0, 0), 0.022, 0.013))
    emit_two(k, carve(bm, cutters), DARK, WOOD, (0, 0, 1), sharp=34.0)


def plait(k, start, along, side, length, half, links, strand, depth=0.010):
    """Two strands weaving in a pocket, their crests level with the face round it."""
    start, along, side, out = V(start), V(along).normalized(), V(side).normalized(), V((0, -1, 0))
    seg = links * 5
    step = length / links
    for s in (1, -1):
        path = []
        for i in range(seg + 1):
            u = i / seg * length
            x = math.sin(math.pi * u / step) * half * s
            lift = math.cos(math.pi * u / step) * depth * 0.55 * s
            path.append(start + along * u + side * x + out * (depth * 0.9 + lift))
        emit(k, NB.strip_bm(path, strand, depth * 1.5, side, out), WOOD, along, sharp=34.0)


# ---- the beast head, carved in the round ---------------------------------------------------------------------------------
def loft(k, stations, slot=DARK, sharp=42.0):
    """An eight-sided carving swept along a spine in the XZ plane. stations: (x, z, half width, half height)."""
    bm = bmesh.new()
    rings = []
    pts = [V((x, 0, z)) for x, z, _, _ in stations]
    for i, (_, _, hw, hh) in enumerate(stations):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        up = V((-t.z, 0, t.x))
        ring = []
        for a, b in ((1, -0.45), (1, 0.45), (0.55, 1), (-0.55, 1), (-1, 0.45), (-1, -0.45), (-0.55, -1), (0.55, -1)):
            ring.append(bm.verts.new(pts[i] + V((0, a * hw, 0)) + up * b * hh))
        rings.append(ring)
    for a, c in zip(rings, rings[1:]):
        for i in range(8):
            bm.faces.new((a[i], a[(i + 1) % 8], c[(i + 1) % 8], c[i]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    emit(k, bm, slot, pts[-1] - pts[0], sharp)


def cone(k, at, direction, r, length, slot):
    k.lathe([(r, 0), (0, length)], slot, seg=4, xf=Matrix.Translation(V(at)) @ rot_to(direction, up=V((0, 0, 1))))


def head(k):
    # neck, skull, brow and upper jaw in one sweep; the lower jaw apart, so the mouth stands open
    loft(k, [(-0.040, 2.285, 0.078, 0.088), (-0.055, 2.355, 0.062, 0.070), (-0.042, 2.428, 0.060, 0.062), (-0.004, 2.482, 0.076, 0.062),
             (0.058, 2.506, 0.092, 0.060), (0.112, 2.502, 0.078, 0.046), (0.172, 2.482, 0.052, 0.032), (0.232, 2.482, 0.046, 0.032),
             (0.262, 2.504, 0.030, 0.018)])
    loft(k, [(-0.010, 2.448, 0.058, 0.030), (0.085, 2.414, 0.048, 0.020), (0.165, 2.394, 0.034, 0.016), (0.222, 2.402, 0.022, 0.012)])
    for sy in (-1, 1):
        y = sy * 0.090
        k.lathe([(0.027, 0), (0.022, 0.012), (0, 0.016)], WOOD, seg=6, xf=Matrix.Translation((0.064, y - sy * 0.004, 2.515)) @ rot_to((0, sy, 0)))
        k.lathe([(0.012, 0), (0, 0.010)], IRON, seg=6, xf=Matrix.Translation((0.068, y + sy * 0.008, 2.515)) @ rot_to((0, sy, 0)))
        beam(k, (0.008, sy * 0.082, 2.548), (0.132, sy * 0.066, 2.532), 0.032, 0.030, sections=1, chip=0.2, front=(0, sy, 0))
        k.box((0.236, sy * 0.045, 2.492), (0.022, 0.012, 0.016), IRON)                      # nostril
        for x, z in ((0.140, 2.452), (0.182, 2.450), (0.224, 2.452)):
            cone(k, (x, sy * 0.032, z), (0, 0, -1), 0.011, 0.030, WOOD)
        for x, z in ((0.110, 2.424), (0.160, 2.408)):
            cone(k, (x, sy * 0.026, z), (0, 0, 1), 0.009, 0.026, WOOD)
        # three chisel cuts down the neck
        for n, (x, z) in enumerate(((-0.060, 2.405), (-0.052, 2.372), (-0.058, 2.338))):
            k.box((x + 0.012, sy * 0.061, z), (0.050, 0.008, 0.012), WOOD, rot=Matrix.Rotation(0.62 - n * 0.08, 4, 'Y'))
    crest = [V((0.030, 0, 2.548)), V((-0.030, 0, 2.566)), V((-0.092, 0, 2.556)), V((-0.128, 0, 2.515)), V((-0.118, 0, 2.466)),
             V((-0.084, 0, 2.462)), V((-0.074, 0, 2.492))]
    bm = tube_bm(crest, [0.031, 0.029, 0.025, 0.021, 0.017, 0.012, 0.006], 6)
    emit(k, bm, DARK, (-1, 0, 0), sharp=50.0)


# ---- planks, boards, joints ------------------------------------------------------------------------------------------------
def hplank(k, x0, x1, z0, z1, y_front, thick, slot=WOOD, notches=2, split=False):
    """A horizontal plank: flat front, split uneven ends, a few chips knocked out of its long edges."""
    rng = k.rng
    zs = [z0 + (z1 - z0) * i / 4 for i in range(5)]
    left = [x0 + rng.uniform(-0.030, 0.022) for _ in zs]
    right = [x1 + rng.uniform(-0.022, 0.030) for _ in zs]
    if split:
        right[2] -= 0.14
    left[1] += 0.028

    def edge(z, inward, a, b):
        xs = [a + (b - a) * i / 7 for i in range(1, 7)]
        pts = [(x, z + inward * rng.uniform(0, 0.010)) for x in xs]
        for _ in range(notches):
            i = rng.randrange(len(pts))
            pts[i] = (pts[i][0], z + inward * rng.uniform(0.018, 0.028))
        return pts
    pts = [(left[0], z0)] + edge(z0, 1, x0, x1) + [(right[i], zs[i]) for i in range(5)]
    pts += edge(z1, -1, x0, x1)[::-1] + [(left[i], zs[i]) for i in range(4, 0, -1)]
    xf = Matrix.Translation((0, y_front + thick / 2, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    slab(k, pts, thick, slot, xf, (1, 0, 0))


def hood_board(k, a, b, width, thick, slot, side_axis=(0, 1, 0)):
    """A board from the ridge end a down to the eave end b, its lower end ragged."""
    a, b = V(a), V(b)
    d = (b - a).normalized()
    across = V(side_axis)
    nrm = d.cross(across).normalized()
    if nrm.z < 0:
        nrm = -nrm
    across = nrm.cross(d).normalized()
    length = (b - a).length
    h = width / 2
    rng = k.rng
    pts = [(0, -h), (length - rng.uniform(0.0, 0.04), -h), (length + rng.uniform(0.0, 0.035), -h * 0.45), (length - rng.uniform(0.02, 0.06), -h * 0.1),
           (length + rng.uniform(0.0, 0.03), h * 0.5), (length - rng.uniform(0.0, 0.04), h), (0, h)]
    xf = Matrix.Translation(a) @ frame(d, across, d.cross(across))
    slab(k, pts, thick, slot, xf, d)
    return nrm


def nail(k, p, out=(0, -1, 0), r=0.018):
    """A forged nail: a square washer and a faceted head, turned a little each time."""
    out = V(out).normalized()
    turn = Matrix.Rotation(k.rng.uniform(-0.6, 0.6), 4, 'Z')
    k.lathe([(r * 1.20, -0.003), (r * 1.00, 0.005), (0, 0.019)], IRON, seg=4,
            xf=Matrix.Translation(V(p)) @ rot_to(out, up=V((0, 0, 1))) @ turn)


def peg(k, p, d, length=0.05, w=0.032):
    p, d = V(p), V(d).normalized()
    beam(k, p, p + d * length, w, sections=1, chip=0.6, slot=WOOD, endslot=WOOD, front=oc.perp(d)[0])


def lashing(k, c, axis, r, turns=4, width=0.085, knot_at=None):
    axis, c = V(axis).normalized(), V(c)
    for i in range(turns):
        at = c + axis * (i - (turns - 1) / 2) * width / turns
        tilt = V((k.rng.uniform(-0.07, 0.07), k.rng.uniform(-0.07, 0.07), 0))       # no two turns lie quite alike
        k.wrap(at, axis + tilt, r, width / turns * 0.94, ROPE, thick=0.015, seg=6 if r < 0.1 else 8)
    if knot_at is not None:
        p = V(knot_at)
        k.blob(ROPE, oc.place(p, scale=(0.030, 0.024, 0.026)), subdiv=1, sharp=50.0)
        for dx, ln in ((-0.022, 0.13), (0.018, 0.09)):
            k.rope([p, p + V((dx, -0.010, -ln * 0.55)), p + V((dx * 1.5, -0.008, -ln))], r=0.010, slot=ROPE)


def tag(k, hang):
    """The hanging tally: a thick notched stave on a doubled cord, its marks cut and darkened."""
    hang = V(hang)
    low = hang + V((0.03, -0.012, -0.230))
    for dx in (-0.018, 0.018):
        k.rope([hang + V((dx * 0.4, 0, 0.012)), hang + V((dx + 0.009, -0.012, -0.11)), low + V((dx * 0.3, 0, 0))], r=0.0095, slot=ROPE)
    k.lathe([(0.022, -0.022), (0.029, 0.0), (0.022, 0.022)], ROPE, seg=6, xf=Matrix.Translation(low))
    c = low + V((0.004, 0, -0.135))
    pts = [(-0.048, 0.10), (-0.026, 0.132), (0.026, 0.132), (0.048, 0.10), (0.048, -0.035), (0.020, -0.052), (0.048, -0.072),
           (0.048, -0.112), (0.028, -0.130), (-0.030, -0.130), (-0.048, -0.110), (-0.048, -0.020), (-0.024, -0.002), (-0.048, 0.016)]
    xf = Matrix.Translation(c) @ Matrix.Rotation(math.radians(90), 4, 'X')
    slab(k, pts, 0.036, WOOD, xf, (0, 0, 1))
    NB.marks(k, c + V((-0.022, -0.019, -0.105)), (1, 0, 0), (0, 0, 1), (0, -1, 0), (0.044, 0.075), [1], (0, 0, 0), slot=DARK, width=0.010, proud=0.004)
    k.box(c + V((0, -0.019, 0.055)), (0.060, 0.005, 0.009), DARK, rot=Matrix.Rotation(0.12, 4, 'Y'))
    k.lathe([(0.012, -0.020), (0.012, 0.020)], DARK, seg=6, xf=Matrix.Translation(c + V((0, 0, 0.098))) @ rot_to((0, 1, 0)))


def crack(k, x0, x1, z, y_front, wide=0.016):
    """A split running in from a plank's end."""
    n = 7
    top, bot = [], []
    for i in range(n):
        f = i / (n - 1)
        x = x0 + (x1 - x0) * f
        zz = z + (0.012 if i % 2 else -0.004) * (1 - f) + 0.012 * f
        half = wide / 2 * (1 - f) + 0.0012
        top.append((x, zz + half))
        bot.append((x, zz - half))
    xf = Matrix.Translation((0, y_front - 0.0002, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    slab(k, bot + top[::-1], 0.004, DARK, xf, (1, 0, 0))


def take_b2(k):
    rng = k.rng
    carved_post(k)
    plait(k, (0, -post_face(0.39, PD / 2) + 0.022, 0.195), (0, 0, 1), (1, 0, 0), 0.39, 0.046, 3, 0.042)
    # stones: nine big ones and the small stuff wedged between them
    for i in range(8):
        a = 2 * math.pi * (i + 0.3 * rng.uniform(-1, 1)) / 8
        r = rng.uniform(0.84, 1.10)
        NB.stone(k, (math.cos(a) * 0.268, math.sin(a) * 0.238), 0.084 * r, 0.072 * r, 0.092 * rng.uniform(0.75, 1.35), rz=a, subdiv=1 if i % 3 == 2 or i == 0 else 2)
    for a in (0.5, 2.6, 3.9, 5.4):
        NB.stone(k, (math.cos(a) * 0.195, math.sin(a) * 0.168), 0.050, 0.044, 0.044, rz=a, subdiv=1)
    # iron bands round the post, each with its lapped end and nails
    for z, h, side in ((2.095, 0.062, 1), (0.655, 0.052, -1)):
        k.box((0, 0, z), (post_face(z, PW / 2) * 2 + 0.022, post_face(z, PD / 2) * 2 + 0.022, h), IRON, bevel=0.006)
        k.box((side * (post_face(z, PW / 2) + 0.016), -0.040, z), (0.012, 0.085, h * 0.82), IRON, bevel=0.003)
        nail(k, (side * (post_face(z, PW / 2) + 0.022), -0.055, z), out=(side, 0, 0), r=0.014)
        for x in (-0.085, 0.085):
            nail(k, (x, -post_face(z, PD / 2) - 0.012, z), r=0.015)
    # the cap under the head: two stepped blocks
    beam(k, (0, 0, 2.195), (0, 0, 2.262), 0.345, 0.275, sections=1, rough=0.05, chip=0.4)
    beam(k, (0, 0, 2.262), (0, 0, 2.305), 0.255, 0.210, sections=1, rough=0.05, chip=0.3)
    head(k)

    # the face: three broad planks on two battens
    face_y = FY - 0.085
    rows = ((1.050, 1.318), (1.326, 1.585), (1.593, 1.855))
    for i, (z0, z1) in enumerate(rows):
        hplank(k, -0.575, 0.575, z0, z1, face_y, 0.062, split=(i == 0))
    slab(k, [(-0.535, 1.085), (0.535, 1.085), (0.535, 1.82), (-0.535, 1.82)], 0.012, DARK,
         Matrix.Translation((0, face_y + 0.050, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X'), (1, 0, 0))
    for sx in (-1, 1):
        beam(k, (sx * 0.525, face_y + 0.092, 1.01), (sx * 0.525, face_y + 0.092, 1.89), 0.085, 0.070, sections=2, chip=1.2)
        for z0, z1 in rows:
            for dz in (0.055, -0.055):
                nail(k, (sx * 0.525, face_y - 0.004, (z0 + z1) / 2 + dz))
        # struts up to the battens, pegged at both ends
        a, b = V((sx * 0.11, face_y + 0.116, 0.70)), V((sx * 0.51, face_y + 0.116, 1.10))
        beam(k, a, b, 0.085, 0.064, sections=2, chip=0.8)
        for f in (0.10, 0.90):
            p = a.lerp(b, f)
            peg(k, (p.x, p.y - 0.026, p.z), (0, -1, 0), 0.030, 0.030)
    for z in (1.19, 1.72):
        nail(k, (0.055, face_y - 0.004, z), r=0.023)
    # one plank cracked at its end, stitched with iron
    crack(k, -0.600, -0.285, 1.092, face_y)
    k.box((-0.505, face_y - 0.008, 1.108), (0.046, 0.014, 0.135), IRON, rot=Matrix.Rotation(0.14, 4, 'Y'), bevel=0.003)
    for z in (1.160, 1.058):
        nail(k, (-0.505 + (z - 1.108) * 0.14, face_y - 0.016, z), r=0.013)
    # corner plates on three corners of the face
    for x, z, sx, sz in ((-0.55, 1.832, 1, -1), (0.55, 1.832, -1, -1), (0.55, 1.074, -1, 1)):
        k.box((x + sx * 0.033, face_y - 0.006, z), (0.095, 0.012, 0.030), IRON, bevel=0.003)
        k.box((x, face_y - 0.006, z + sz * 0.033), (0.030, 0.012, 0.095), IRON, bevel=0.003)
        nail(k, (x, face_y - 0.011, z), r=0.011)
    # tool marks and weapon cuts, off the clear area
    for x, z, a, ln in ((0.44, 1.800, -0.55, 0.12), (0.468, 1.772, -0.50, 0.09), (0.20, 1.098, 0.22, 0.16), (-0.515, 1.44, 1.0, 0.09),
                        (-0.49, 1.46, 0.95, 0.06), (0.525, 1.40, 1.35, 0.07), (-0.10, 1.83, 0.12, 0.13)):
        NB.slash(k, x, z, a, ln, face_y)

    # the hood: two boards a side on a ridge beam, barge strips with curled ends, two arms
    for sx in (-1, 1):
        for n, (yc, dy) in enumerate(((-0.055, 0.0), (-0.207, -0.008))):
            a = V((sx * 0.015, yc + dy, 2.150 - n * 0.007))
            b = V((sx * (0.655 + rng.uniform(-0.02, 0.02)), yc + dy, 1.915 - n * 0.007))
            nrm = hood_board(k, a, b, 0.160, 0.034, WOOD if (sx + n) % 2 == 0 else DARK)
            nail(k, a.lerp(b, 0.84) + nrm * 0.018, out=nrm, r=0.016)
        beam(k, (sx * 0.005, -0.297, 2.152), (sx * 0.645, -0.297, 1.916), 0.042, 0.054, sections=2, chip=1.0, front=(0, 0, 1))
        curl = [V((sx * 0.630, -0.297, 1.921)), V((sx * 0.668, -0.297, 1.918)), V((sx * 0.682, -0.297, 1.945)), V((sx * 0.665, -0.297, 1.966)), V((sx * 0.648, -0.297, 1.952))]
        emit(k, tube_bm(curl, [0.022, 0.019, 0.015, 0.011, 0.006], 5), DARK, (sx, 0, 0), sharp=55.0)
        beam(k, (sx * 0.49, 0.02, 1.950), (sx * 0.49, -0.270, 1.944), 0.062, 0.050, sections=1, chip=0.8, front=(0, 0, 1))
        beam(k, (sx * 0.525, face_y + 0.092, 1.87), (sx * 0.515, face_y + 0.11, 1.955), 0.055, sections=1, chip=0.3)
        lashing(k, (sx * 0.525, face_y + 0.092, 1.868), (0, 0, 1), 0.052, turns=2, width=0.048)
    beam(k, (0, 0.035, 2.170), (0, -0.318, 2.162), 0.062, 0.052, sections=2, chip=0.9, front=(0, 0, 1))
    k.box((0, -0.150, 2.196), (0.078, 0.046, 0.016), IRON, bevel=0.003)
    for x in (-0.024, 0.024):
        nail(k, (x, -0.150, 2.204), out=(0, 0, 1), r=0.009)

    # the low board on the front, the board on the back
    hplank(k, -0.30, 0.28, 0.700, 0.815, FY - 0.040, 0.038, notches=1)
    hplank(k, -0.31, 0.27, 0.822, 0.932, FY - 0.040, 0.038, notches=1, split=True)
    for x in (-0.09, 0.09):
        for z in (0.757, 0.877):
            nail(k, (x, FY - 0.042, z), r=0.018)
    k.box((-0.215, FY - 0.046, 0.816), (0.040, 0.014, 0.17), IRON, rot=Matrix.Rotation(-0.10, 4, 'Y'), bevel=0.003)
    for z in (0.875, 0.755):
        nail(k, (-0.215, FY - 0.053, z), r=0.011)
    hplank(k, -0.38, 0.42, 1.25, 1.45, PD / 2 + 0.002, 0.042)
    hplank(k, -0.39, 0.40, 1.46, 1.66, PD / 2 + 0.002, 0.042, split=True)
    for z in (1.35, 1.56):
        for x in (-0.09, 0.09):
            nail(k, (x, PD / 2 + 0.046, z), out=(0, 1, 0))
    # a rope lashing under the face, knotted, its ends hanging
    lashing(k, (0, 0, 0.985), (0, 0, 1), 0.176, turns=3, width=0.082, knot_at=(-0.085, -0.172, 0.985))

    # the notices: where they were on the picked take; the right of the face stays clear
    NB.notice(k, (-0.350, 1.625), 0.265, 0.345, math.radians(4), face_y, rows=4, mark=2, seal=True)
    NB.notice(k, (-0.085, 1.665), 0.210, 0.255, math.radians(-7), face_y, curl=(1, -1), rows=3)
    NB.notice(k, (-0.320, 1.252), 0.310, 0.250, math.radians(-2), face_y, torn=True, rows=2)
    NB.notice(k, (-0.035, 1.330), 0.185, 0.270, math.radians(6), face_y, rows=3, mark=4)
    peg(k, (0.535, face_y, 1.135), (0, -1, 0.1), 0.075, 0.034)
    tag(k, (0.535, face_y - 0.052, 1.142))
    return {"clear": (0.085, 0.495, 1.125, 1.76), "face_y": face_y}
