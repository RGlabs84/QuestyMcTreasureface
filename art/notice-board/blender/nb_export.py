"""ASSET-001 Notice board: export the approved board to FBX for Unity, and check the file by reading it back.

    blender -b --factory-startup --python-exit-code 1 -P nb_export.py -- <ABSOLUTE art\\notice-board dir> <ABSOLUTE proof dir>

Only after the owner approved the final look (art step 4, 2026-12-13: treatment 23, "tar-dark and blood-stained"). The
settings are the ones the war-camp kit was exported and baked with (metres, -Z forward, Y up, transform baked into the
vertices, materials by NAME, no embedded textures). Writes export/notice_board.fbx (six meshes and two empties),
export/notice_board_collider.fbx (three boxes), export/notice_board.json and export/export.json. The proof pictures are
of the FILE as read back, wearing the committed maps.
"""
import json
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import nb_kit as oc  # noqa: E402
import nb_refined as RF  # noqa: E402

TREATMENT = 23
SLOTS = {"Board_Wood": "board_wood", "Board_WoodDark": "board_wooddark", "Board_Iron": "board_iron", "Board_Parchment": "board_parchment",
         "Board_Rope": "board_rope", "Board_Stone": "board_stone"}

# Blender frame: x right, y back (front is -y), z up. name -> (min corner, max corner)
COLLIDERS = {
    "col_post": ((-0.160, -0.130, 0.000), (0.160, 0.130, 2.310)),
    "col_face": ((-0.605, -0.215, 0.000), (0.605, -0.075, 1.870)),
    "col_back": ((-0.420, 0.118, 0.000), (0.450, 0.165, 1.670)),
}
FACE_Y = RF.FY - 0.085
INTERACT = (-0.210, FACE_Y - 0.026, 1.465)                  # the middle of the pinned notices, just proud of the collider
DRAW = {"centre": (0.290, FACE_Y, 1.4425), "width": 0.41, "height": 0.635}


def unity(p):
    return [round(p[0], 4), round(p[2], 4), round(p[1], 4)]


def measure(objs):
    bpy.context.view_layer.update()
    lo, hi = Vector((1e9,) * 3), Vector((-1e9,) * 3)
    tris = verts = degenerate = no_uv = 0
    for o in objs:
        layer = o.data.uv_layers[0].data
        verts += len(o.data.vertices)
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            for i in range(3):
                lo[i], hi[i] = min(lo[i], w[i]), max(hi[i], w[i])
        for p in o.data.polygons:
            tris += len(p.vertices) - 2
            if p.area < 1e-9:
                degenerate += 1
            uv = [layer[i].uv for i in p.loop_indices]
            area = 0.5 * abs(sum(uv[i].x * uv[(i + 1) % len(uv)].y - uv[(i + 1) % len(uv)].x * uv[i].y for i in range(len(uv))))
            if area < 1e-9 and p.area > 1e-6:
                no_uv += 1
    return {"tris": tris, "verts": verts, "lo": lo, "hi": hi, "degenerate": degenerate, "no_uv_area": no_uv}


def export(objs, path, kinds):
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, global_scale=1.0, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_NONE', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             object_types=kinds, mesh_smooth_type='OFF', add_leaf_bones=False, use_mesh_modifiers=True,
                             path_mode='STRIP', embed_textures=False)


def empty(name, at):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.08
    e.location = Vector(at)
    bpy.context.scene.collection.objects.link(e)
    return e


def box(name, lo, hi):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(tuple(lo[i] if v.co[i] < 0 else hi[i] for i in range(3)))
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def build():
    oc.new_scene()
    kit = oc.Kit("NoticeBoard", 23)
    RF.take_b2(kit)
    objs, _ = kit.finish()
    for o in objs:
        # Blender's own triangles go in the file, so Unity cannot triangulate a chipped end its own way
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-9], context='FACES_ONLY')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        bm.to_mesh(o.data)
        bm.free()
        o.data.update()
    return objs


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    board, shots = os.path.abspath(args[0]), os.path.abspath(args[1])
    out = os.path.join(board, "export")
    os.makedirs(out, exist_ok=True)
    os.makedirs(shots, exist_ok=True)

    objs = build()
    built = measure(objs)
    names = sorted(o.name for o in objs)
    marks = [empty("InteractionPoint", INTERACT), empty("NoticeDrawArea", DRAW["centre"])]
    main_fbx = os.path.join(out, "notice_board.fbx")
    export(objs + marks, main_fbx, {'MESH', 'EMPTY'})
    cols = [box(n, lo, hi) for n, (lo, hi) in COLLIDERS.items()]
    col_fbx = os.path.join(out, "notice_board_collider.fbx")
    export(cols, col_fbx, {'MESH'})

    # ---- read both files back into an empty scene ---------------------------------------------------------------------
    oc.new_scene()
    bpy.ops.import_scene.fbx(filepath=main_fbx)
    back = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    got = measure(back)
    empties = {o.name: o.matrix_world.translation.copy() for o in bpy.context.scene.objects if o.type == 'EMPTY'}
    mats = sorted({m.name for o in back for m in o.data.materials if m})
    drift = max(max(abs(a - b) for a, b in zip(built["lo"], got["lo"])), max(abs(a - b) for a, b in zip(built["hi"], got["hi"])))
    point_drift = max((empties[n] - Vector(at)).length for n, at in (("InteractionPoint", INTERACT), ("NoticeDrawArea", DRAW["centre"])))
    bpy.ops.import_scene.fbx(filepath=col_fbx)
    col_back = {o.name: o for o in bpy.context.scene.objects if o.type == 'MESH' and o not in back}
    col_drift = 0.0
    for n, (lo, hi) in COLLIDERS.items():
        o = col_back[n]
        pts = [o.matrix_world @ v.co for v in o.data.vertices]
        col_drift = max(col_drift, max(abs(min(p[i] for p in pts) - lo[i]) for i in range(3)), max(abs(max(p[i] for p in pts) - hi[i]) for i in range(3)))

    one_uv = all(len(o.data.uv_layers) == 1 for o in back)
    size = [round(got["hi"][i] - got["lo"][i], 3) for i in range(3)]
    ok = (got["tris"] == built["tris"] and sorted(o.name for o in back) == names and mats == sorted(SLOTS) and one_uv
          and drift <= 0.002 and point_drift <= 0.002 and col_drift <= 0.002 and got["degenerate"] == 0 and got["no_uv_area"] == 0
          and got["tris"] <= 6000 and abs(got["lo"].z) <= 0.002)
    maps = [f"board_{s.split('_', 1)[1]}_{t}.png" for s in SLOTS.values() for t in ("d", "n", "m")]
    missing = [m for m in maps if not os.path.isfile(os.path.join(board, "textures", f"board_t{TREATMENT}", m))]
    ok = ok and not missing

    info = {
        "frame": "Unity: x right, y up, z back; the face (the front) looks to -z. Origin: the post's axis, on the ground.",
        "size_w_h_d_m": [size[0], size[2], size[1]],
        "materials": {s: {tag: f"textures/board_t{TREATMENT}/{stem}_{tag}.png" for tag in ("d", "n", "m")} for s, stem in SLOTS.items()},
        "colliders_boxes": {n: {"center": unity([(a + b) / 2 for a, b in zip(lo, hi)]), "size": unity([b - a for a, b in zip(lo, hi)])}
                            for n, (lo, hi) in COLLIDERS.items()},
        "interaction_point": unity(INTERACT),
        "notice_draw_area": {"centre": unity(DRAW["centre"]), "width": DRAW["width"], "height": DRAW["height"], "faces": [0, 0, -1]},
    }
    with open(os.path.join(out, "notice_board.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(info, f, indent=1)
    report = {"ok": ok, "tris": got["tris"], "tris_built": built["tris"], "verts_built": built["verts"], "verts_read_back": got["verts"],
              "objects": len(back), "materials": mats, "size_blender_xyz": size, "min_blender": [round(c, 4) for c in got["lo"]],
              "max_blender": [round(c, 4) for c in got["hi"]], "degenerate_faces": got["degenerate"], "faces_with_no_uv_area": got["no_uv_area"],
              "one_uv_layer": one_uv, "bounds_drift_m": round(drift, 6), "empties_drift_m": round(point_drift, 6),
              "collider_drift_m": round(col_drift, 6), "maps": len(maps) - len(missing), "maps_missing": missing,
              "bytes": os.path.getsize(main_fbx), "collider_bytes": os.path.getsize(col_fbx)}
    with open(os.path.join(out, "export.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(report, f, indent=1)
    print("NB_STAT export", json.dumps(report))

    # ---- proof pictures of the file as read back -----------------------------------------------------------------------
    for o in list(col_back.values()):
        o.hide_render = True
    oc._mats.clear()
    oc.TEX.clear()
    oc.MODE["textured"] = True
    for slot, stem in SLOTS.items():
        oc.TEX[slot] = (os.path.join(board, "textures", f"board_t{TREATMENT}", stem), 1.0)
    for o in back:
        slot = o.data.materials[0].name
        o.data.materials[0] = oc.flat_material(slot)
    sc = bpy.context.scene
    oc.add_ground()
    dot = oc.Kit("Dot", 1)
    dot.blob("ZZ_SlotShield", oc.place((empties["InteractionPoint"]), scale=(0.030, 0.030, 0.030)), subdiv=2)
    dot.finish()
    paths = []
    lo, hi = got["lo"], got["hi"]
    for name, az, el, cage in (("front", 0, 6, False), ("side", -90, 6, True), ("quarter", -34, 16, True)):
        extra = []
        if cage:                                    # the boxes' edges, drawn from the vertices of the file as read back
            k = oc.Kit("Cage", 1)
            for o in col_back.values():
                pts = [o.matrix_world @ v.co for v in o.data.vertices]
                a0 = [min(p_[i] for p_ in pts) for i in range(3)]
                a1 = [max(p_[i] for p_ in pts) for i in range(3)]
                corners = [Vector((x, y, z)) for x in (a0[0], a1[0]) for y in (a0[1], a1[1]) for z in (a0[2], a1[2])]
                for i, c0 in enumerate(corners):
                    for c1 in corners[i + 1:]:
                        if sum(1 for j in range(3) if abs(c0[j] - c1[j]) > 1e-4) == 1:
                            k.rope([c0, c1], r=0.007, slot="ZZ_Slot", seg=4)
            oc.MODE["textured"] = False
            extra = k.finish()[0]
            oc.MODE["textured"] = True
        oc.aim_camera(lo, hi, az, el, margin=1.0)
        p = os.path.join(shots, f"_x_{name}.png")
        oc.render(p, 800, 900)
        paths.append(p)
        for c in extra:
            bpy.data.objects.remove(c, do_unlink=True)
    oc.compose(paths, os.path.join(shots, "export_proof.png"), 3)
    print("NB_DONE" if ok else "NB_FAILED")
    if not ok:
        raise SystemExit(1)


main()
