"""ASSET-001 Notice board, shape pass: sheets, close-ups, lineup, 20 m view and the measured audit.

    blender -b --factory-startup --python-exit-code 1 -P nb_render.py -- <ABSOLUTE out dir> <war-camp kit blender dir> [quick]

The war-camp kit's two pieces in the lineup (Palisade Wall, Weapon Rack as picked) are built from the kit's own scripts,
read only. run-shapes.ps1 runs this through the job gate.
"""
import json
import math
import os
import sys

sys.dont_write_bytecode = True                      # the kit's folder belongs to another project: leave nothing in it
HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index("--") + 1:]
sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

import nb_kit as oc  # noqa: E402
import nb_takes as NB  # noqa: E402

sys.path.append(ARGS[1])                            # after ours, so nothing of the kit's shadows a module here
import op_assets_a as KA  # noqa: E402
import op_assets_rack_v2 as R2  # noqa: E402

BUDGET = 6000
SLOT_LIMIT_CARD = ["Board_Wood", "Board_WoodDark", "Board_Iron", "Board_Parchment", "Board_Rope"]


def build(take):
    tag, title, fn, seed = take
    kit = oc.Kit(f"NoticeBoard{tag}", seed)
    info = fn(kit)
    objs, st = kit.finish()
    return objs, st, info


def world_faces(ob):
    me = ob.data
    co = [ob.matrix_world @ v.co for v in me.vertices]
    return co, [list(p.vertices) for p in me.polygons]


def islands(objs, tol=0.0006):
    """Connected shells (vertices welded by position), each as (vertex list, face list, object name)."""
    out = []
    for ob in objs:
        co, faces = world_faces(ob)
        key = {}
        rep = []
        for p in co:
            k = (round(p.x / tol), round(p.y / tol), round(p.z / tol))
            rep.append(key.setdefault(k, len(key)))
        parent = list(range(len(key)))

        def find(a):
            while parent[a] != a:
                parent[a] = parent[parent[a]]
                a = parent[a]
            return a
        for f in faces:
            for i in f[1:]:
                parent[find(rep[i])] = find(rep[f[0]])
        groups = {}
        for f in faces:
            groups.setdefault(find(rep[f[0]]), []).append(f)
        for fs in groups.values():
            used = sorted({i for f in fs for i in f})
            remap = {i: n for n, i in enumerate(used)}
            out.append(([co[i] for i in used], [[remap[i] for i in f] for f in fs], ob.name))
    return out


def floating(objs, reach=0.012):
    """Shells that do not reach the ground through other shells within `reach`: parts hanging in the air."""
    isl = islands(objs)
    trees = [BVHTree.FromPolygons(v, f) for v, f, _ in isl]
    boxes = [(Vector((min(p[i] for p in v) for i in range(3))), Vector((max(p[i] for p in v) for i in range(3)))) for v, _, _ in isl]
    n = len(isl)

    def near(a, b):
        if any(boxes[a][0][i] > boxes[b][1][i] + reach or boxes[b][0][i] > boxes[a][1][i] + reach for i in range(3)):
            return False
        if trees[a].overlap(trees[b]):
            return True
        for s, t in ((a, b), (b, a)):
            for p in isl[s][0]:
                hit = trees[t].find_nearest(p, reach)
                if hit[0] is not None:
                    return True
        return False
    seen = {i for i in range(n) if boxes[i][0].z < 0.02}
    todo = list(seen)
    while todo:
        a = todo.pop()
        for b in range(n):
            if b not in seen and near(a, b):
                seen.add(b)
                todo.append(b)
    loose = [(isl[i][2], [round(c, 2) for c in (boxes[i][0] + boxes[i][1]) / 2]) for i in range(n) if i not in seen]
    return n, loose


def clear_area(objs, rect, face_y):
    """Rays straight into the face over the clear rectangle: how flat and empty it is."""
    verts, faces = [], []
    for ob in objs:
        co, fs = world_faces(ob)
        base = len(verts)
        verts += co
        faces += [[base + i for i in f] for f in fs]
    tree = BVHTree.FromPolygons(verts, faces)
    x0, x1, z0, z1 = rect
    total = flat = proud = 0
    most = 0.0
    for i in range(47):
        for j in range(65):
            p = Vector((x0 + (x1 - x0) * i / 46, -2.0, z0 + (z1 - z0) * j / 64))
            hit = tree.ray_cast(p, Vector((0, 1, 0)))
            total += 1
            if hit[0] is None:
                continue
            ahead = face_y - hit[0].y
            most = max(most, ahead)
            if ahead > 0.004:
                proud += 1
            elif ahead > -0.004:
                flat += 1
    return {"rect_blender_x0_x1_z0_z1": list(rect), "size_m": [round(x1 - x0, 3), round(z1 - z0, 3)],
            "rays": total, "on_the_flat_face": flat, "something_in_front": proud, "most_proud_m": round(most, 4)}


def zero_uv(objs):
    """Faces whose unwrap has no area (texturing would smear them)."""
    bad = total = 0
    for ob in objs:
        layer = ob.data.uv_layers[0].data
        for p in ob.data.polygons:
            uv = [layer[i].uv for i in p.loop_indices]
            area = 0.5 * abs(sum(uv[i].x * uv[(i + 1) % len(uv)].y - uv[(i + 1) % len(uv)].x * uv[i].y for i in range(len(uv))))
            total += 1
            if area < 1e-9 and p.area > 1e-6:
                bad += 1
    return bad, total


def figure(at, rz=0.0):
    f = oc.Kit("Figure", 1)
    oc.figure(f, at=at, rz=rz)
    return f.finish()[0]


def sheet(take, out, quick):
    tag, title, fn, seed = take
    oc.new_scene()
    objs, st, info = build(take)
    oc.add_ground()
    lo, hi = Vector(st["min"]), Vector(st["max"])
    n_isl, loose = floating(objs)
    bad_uv, faces = zero_uv(objs)
    audit = {"take": tag, "title": title, "seed": seed, "tris": st["tris"], "budget": BUDGET, "verts": st["verts"],
             "size_w_d_h_m": [st["size"][0], st["size"][1], st["size"][2]], "min": st["min"], "max": st["max"],
             "degenerate_faces": st.get("degenerate", 0), "degenerate_in": [o.name for o in objs if any(p.area < 1e-8 for p in o.data.polygons)],
             "material_slots": st["slots"],
             "slots_beyond_the_card_five": [s for s in st["slots"] if s not in SLOT_LIMIT_CARD],
             "objects": st["objects"], "uv_layers_per_object": sorted({o["uv"] for o in st["objects"]}),
             "faces": faces, "faces_with_no_uv_area": bad_uv, "shells": n_isl, "shells_not_reaching_the_ground": loose,
             "clear_area": clear_area(objs, info["clear"], info["face_y"])}
    figure((hi.x + 0.45, -0.15, 0.0))
    flo = Vector((lo.x, lo.y, 0.0))
    fhi = Vector((hi.x + 0.75, hi.y, hi.z))
    label = f"Notice board take {tag}  {st['size'][0]:.2f} x {st['size'][1]:.2f} x {st['size'][2]:.2f} m  {st['tris']} tris"
    paths = []
    px = 400 if quick else 720
    views = (("a", -34, 14, "  (front-left)"), ("d", 0, 7, "  (front)"), ("s", -90, 8, "  (side)"),
             ("b", 146, 18, "  (back)"), ("t", 0, 89, "  (top)"))
    for v, az, el, note in views:
        oc.aim_camera(flo, fhi, az, el, margin=1.04)
        oc.set_label(label + note)
        p = os.path.join(out, f"_{tag}_{v}.png")
        oc.render(p, px, px)
        paths.append(p)
    oc.clay_and_wire(objs, (hi - lo).length * 0.5)
    oc.aim_camera(flo, fhi, -34, 14, margin=1.04)
    oc.set_label(label + "  (clay + wire)")
    p = os.path.join(out, f"_{tag}_c.png")
    oc.render(p, px, px)
    paths.append(p)
    oc.compose(paths, os.path.join(out, f"sheet_{tag}.png"), 3)
    audit["sheet"] = f"sheet_{tag}.png"
    return audit


def close(take, out, quick):
    """What a player sees standing at the board: eye height 1.68 m, about 1.6 m away, a little to one side."""
    tag = take[0]
    oc.new_scene()
    build(take)
    oc.add_ground()
    cam = bpy.context.scene.camera
    cam.data.lens = 34
    cam.location = Vector((-0.55, -2.15, 1.68))
    cam.rotation_euler = (Vector((0.04, 0.0, 1.50)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    px = 500 if quick else 1000
    oc.render(os.path.join(out, f"close_{tag}.png"), px, px)
    cam.data.lens = 50


def lineup(out, quick):
    oc.new_scene()
    oc.add_ground()

    def put(objs, x):
        for ob in objs:
            ob.location.x += x
    wall = oc.Kit("Wall", 2)
    KA.palisade_wall(wall)
    put(wall.finish()[0], -4.6)
    rack = oc.Kit("Rack", 37)
    R2.rack_c2(rack, 11, style=R2.STYLES[11], wear=dict(R2.WEAR[37]))
    put(rack.finish()[0], -2.45)
    figure((-0.92, -0.3, 0))
    for take, x in zip(NB.TAKES, (0.3, 2.3, 4.35)):
        put(build(take)[0], x)
    w, h = (960, 390) if quick else (2400, 975)
    cam = bpy.context.scene.camera
    cam.data.lens = 56.5
    cam.location = Vector((-3.2, -17.4, 3.3))
    target = Vector((-0.30, 0.0, 1.22))
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    oc.render(os.path.join(out, "lineup.png"), w, h)
    cam.data.lens = 50


def far(out):
    """Each take from 20 m as a 1080-line game screen with a 65 degree vertical view would draw it: the middle 420 x 260 pixels."""
    paths = []
    for take in NB.TAKES:
        tag = take[0]
        oc.new_scene()
        build(take)
        oc.add_ground()
        figure((1.45, -0.1, 0))
        cam = bpy.context.scene.camera
        full_h, crop_w, crop_h = 1080, 420, 260
        tan_v = math.tan(math.radians(65) / 2)
        cam.data.sensor_fit = 'VERTICAL'
        cam.data.angle_y = 2 * math.atan(tan_v * crop_h / full_h)
        a = math.radians(-18)
        target = Vector((0.25, 0.0, 1.3))
        cam.location = target + Vector((math.sin(a) * 20, -math.cos(a) * 20, 0.38))
        cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
        oc.set_label("")
        p = os.path.join(out, f"_far_{tag}.png")
        oc.render(p, crop_w, crop_h)
        paths.append(p)
        cam.data.sensor_fit = 'AUTO'
    oc.compose(paths, os.path.join(out, "far20.png"), 3)


def write_readme(out, audit):
    lines = ["# ASSET-001 Notice board: shape pass, three takes", "",
             "Measured by `art/notice-board/blender/nb_render.py` (Blender, EEVEE). Shape only: flat colours, no textures.",
             "Size is width x depth x height in metres (card: footprint at most 1.8 x 0.7, height 2.3 to 2.6).", "",
             "| Take | Tris (budget) | Verts | Size m | Degenerate faces | Faces with no UV area | Shells not reaching the ground |",
             "|---|---|---|---|---|---|---|"]
    for a in audit:
        s = a["size_w_d_h_m"]
        lines.append(f"| {a['take']} {a['title']} | {a['tris']} ({a['budget']}) | {a['verts']} | {s[0]:.2f} x {s[1]:.2f} x {s[2]:.2f} | "
                     f"{a['degenerate_faces']} of {a['faces']} | {a['faces_with_no_uv_area']} of {a['faces']} | "
                     f"{len(a['shells_not_reaching_the_ground'])} of {a['shells']} |")
    lines += ["", "| Take | Material slots | UV layers per object | Clear area for a drawn notice (w x h) | Rays on the flat face | Rays with something in front |",
              "|---|---|---|---|---|---|"]
    for a in audit:
        c = a["clear_area"]
        lines.append(f"| {a['take']} | {', '.join(a['material_slots'])} | {a['uv_layers_per_object']} | {c['size_m'][0]:.2f} x {c['size_m'][1]:.2f} m | "
                     f"{c['on_the_flat_face']} of {c['rays']} | {c['something_in_front']} of {c['rays']} |")
    lines += ["", "`Board_Stone` is a sixth slot, not one of the card's five: the card asks for stones and none of the five fits them.",
              "The other rays of the clear area fall in the narrow joints between planks, behind the face.", "",
              "NOT ASSESSED: the look in Unity and in the game; the collider (not built at this step)."]
    with open(os.path.join(out, "README.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def main():
    out, quick = ARGS[0], "quick" in ARGS[2:]
    os.makedirs(out, exist_ok=True)
    audit = []
    for take in NB.TAKES:
        audit.append(sheet(take, out, quick))
        close(take, out, quick)
    lineup(out, quick)
    far(out)
    with open(os.path.join(out, "audit.json"), "w", encoding="utf-8") as f:
        json.dump(audit, f, indent=1)
    write_readme(out, audit)
    for a in audit:
        c = a["clear_area"]
        print(f"NB_STAT {a['take']}: {a['tris']} tris, {a['verts']} verts, size {a['size_w_d_h_m']}, min {a['min']}, max {a['max']}, "
              f"degen {a['degenerate_faces']} {a['degenerate_in']}, nouv {a['faces_with_no_uv_area']}, shells {a['shells']}, loose {a['shells_not_reaching_the_ground'][:12]} "
              f"({len(a['shells_not_reaching_the_ground'])}), clear flat {c['on_the_flat_face']}/{c['rays']} proud {c['something_in_front']} most {c['most_proud_m']}")
    print("NB_DONE")


if __name__ == "__main__":
    main()
