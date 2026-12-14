"""ASSET-001 Notice board, art step 3 to step 4: the picked shape beside the refined one, then three texture treatments.

    blender -b --factory-startup --python-exit-code 1 -P nb_final.py -- <ABSOLUTE out dir> <war-camp kit blender dir> <what>

what: shape (the flat-colour comparison and the measured audit), look (textured sheets, lineup, 20 m), or all.
The weapon rack beside the board is the one the owner approved, with its own textures (treatment 23), built from the war-camp
kit's scripts and read only. Studio = the neutral light the kit was approved in; game = AN APPROXIMATION of the game's
daylight in Blender, not the game's shaders.
"""
import json
import math
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index("--") + 1:]
sys.path.insert(0, HERE)

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import nb_kit as oc  # noqa: E402
import nb_takes as NB  # noqa: E402
import nb_refined as RF  # noqa: E402
import nb_render as R  # noqa: E402  (also puts the kit's folder on the path)
import op_assets_rack_v2 as R2  # noqa: E402

BOARD = os.path.dirname(HERE)
KIT_ART = os.path.dirname(os.path.abspath(ARGS[1]))
SEEDS = (11, 23, 37)
TITLES = {11: "as the weapon rack", 23: "tar-dark and blood-stained", 37: "grey-weathered"}
SLOTS = {"Board_Wood": "board_wood", "Board_WoodDark": "board_wooddark", "Board_Iron": "board_iron", "Board_Rope": "board_rope",
         "Board_Parchment": "board_parchment", "Board_Stone": "board_stone"}
RACK_SLOTS = {"OP_Timber": "op_racktimber", "OP_TimberEnd": "op_rackend", "OP_Rope": "op_rackrope", "OP_Iron": "op_rackiron"}


def textured(seed):
    """Materials made from now on: the board's set `seed` and the rack's approved set; None = flat colours."""
    oc._mats.clear()
    oc.TEX.clear()
    oc.MODE["textured"] = seed is not None
    if seed is None:
        return
    for slot, name in SLOTS.items():
        oc.TEX[slot] = (os.path.join(BOARD, "textures", f"board_t{seed}", name), 1.0)     # an absolute base: tex_dir is ignored
    for slot, name in RACK_SLOTS.items():
        oc.TEX[slot] = (os.path.join(KIT_ART, "textures", "rack_t23", name), 1.0)


def board(x=0.0, refined=True):
    kit = oc.Kit("NoticeBoard", 23)
    info = (RF.take_b2 if refined else NB.take_b)(kit)
    objs, st = kit.finish()
    for ob in objs:
        ob.location.x += x
    return objs, st, info


def rack(x):
    kit = oc.Kit("Rack", 37)
    R2.rack_c2(kit, 11, style=R2.STYLES[11], wear=dict(R2.WEAR[37]))
    objs, _ = kit.finish()
    for ob in objs:
        ob.location.x += x
    return objs


def scene(light):
    oc.new_scene()
    ground = oc.add_ground()
    sc = bpy.context.scene
    if light == "game":                                     # op_rack_final.game_light's numbers
        sc.view_settings.view_transform = 'AgX'
        sc.view_settings.look = 'AgX - Medium High Contrast'
        bg = sc.world.node_tree.nodes["Background"]
        bg.inputs["Color"].default_value = (0.42, 0.52, 0.66, 1)
        bg.inputs["Strength"].default_value = 0.55
        for ob in sc.objects:
            if ob.type == 'LIGHT' and ob.name == "key":
                ob.data.color, ob.data.energy = (1.0, 0.86, 0.68), 4.2
                ob.rotation_euler = (math.radians(62), math.radians(6), math.radians(40))
            elif ob.type == 'LIGHT' and ob.name == "fill":
                ob.data.color, ob.data.energy = (0.62, 0.72, 0.92), 0.6
        mat = ground.data.materials[0]
        mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.09, 0.08, 0.05, 1)
        mat.diffuse_color = (0.09, 0.08, 0.05, 1)
    return ground


def look_at(location, target, lens):
    cam = bpy.context.scene.camera
    cam.data.lens = lens
    cam.location = Vector(location)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()


def shot(out, name, location, target, lens, w, h, label=""):
    look_at(location, target, lens)
    bpy.context.scene.camera.data.lens = lens
    oc.set_label("")
    if label:
        bpy.context.scene.camera.data.lens = lens
        oc.set_label(label)
        ob = oc._label["ob"]
        k = 50.0 / lens                                     # the label was placed for a 50 mm lens
        ob.location.x *= k
        ob.location.y *= k
        ob.data.size *= k
        if bpy.context.scene.view_settings.view_transform == 'AgX':               # dark ground: the label in white
            ob.data.materials[0] = oc._principled("ZZ_LabelLight", (0.9, 0.9, 0.9), emission=True)
    p = os.path.join(out, name)
    oc.render(p, w, h)
    return p


def shape(out):
    """The picked take beside the refined one, both in the same flat colours from the same places."""
    views = (("full", (-1.9, -4.4, 2.0), (0.0, 0.0, 1.32), 58), ("side", (-5.1, 0.05, 1.9), (0.0, 0.0, 1.32), 58),
             ("head", (-0.55, -1.75, 2.42), (0.05, 0.0, 2.27), 70), ("foot", (-1.25, -1.9, 1.15), (0.0, 0.0, 0.62), 62))
    tiles = {}
    for refined, word in ((False, "as picked"), (True, "refined")):
        textured(None)
        scene("studio")
        board(refined=refined)
        for v, loc, tgt, lens in views:
            tiles[v, refined] = shot(out, f"_s_{v}_{int(refined)}.png", loc, tgt, lens, 600, 600, f"{word}")
    order = [tiles[v, r] for v in ("full", "side") for r in (False, True)] + [tiles[v, r] for v in ("head", "foot") for r in (False, True)]
    oc.compose(order, os.path.join(out, "compare.png"), 4)

    textured(None)
    scene("studio")
    objs, st, info = board()
    n_isl, loose = R.floating(objs)
    bad_uv, faces = R.zero_uv(objs)
    audit = {"take": "B refined", "tris": st["tris"], "budget": R.BUDGET, "verts": st["verts"], "size_w_d_h_m": st["size"],
             "min": st["min"], "max": st["max"], "degenerate_faces": st.get("degenerate", 0), "faces": faces,
             "faces_with_no_uv_area": bad_uv, "material_slots": st["slots"], "shells": n_isl,
             "degenerate_in": [o.name for o in objs if any(p.area < 1e-8 for p in o.data.polygons)],
             "shells_not_reaching_the_ground": loose, "clear_area": R.clear_area(objs, info["clear"], info["face_y"])}
    with open(os.path.join(out, "audit.json"), "w", encoding="utf-8") as f:
        json.dump(audit, f, indent=1)
    c = audit["clear_area"]
    print(f"NB_STAT refined: {st['tris']} tris, {st['verts']} verts, size {st['size']}, min {st['min']}, max {st['max']}, degen {audit['degenerate_faces']} {audit['degenerate_in']}, "
          f"nouv {bad_uv}, shells {n_isl}, loose {loose[:10]} ({len(loose)}), slots {st['slots']}, clear flat {c['on_the_flat_face']}/{c['rays']} "
          f"proud {c['something_in_front']} most {c['most_proud_m']}")


def look(out, px):
    for seed in SEEDS:
        tag = "ABC"[SEEDS.index(seed)]
        paths = []
        for light in ("studio", "game"):
            textured(seed)
            scene(light)
            board()
            beside = rack(-2.10)
            man = R.figure((-1.18, -0.62, 0))

            def company(rack_on, man_on):
                for ob in beside:
                    ob.hide_render = not rack_on
                for ob in man:
                    ob.hide_render = not man_on
            where = "studio" if light == "studio" else "game-like daylight (approximation)"
            company(True, True)
            paths.append(shot(out, f"_{seed}_{light}_a.png", (-2.1, -6.1, 2.25), (-0.92, 0.0, 1.28), 56, px, px, f"{tag}  {where}"))
            company(False, False)
            paths.append(shot(out, f"_{seed}_{light}_b.png", (-0.55, -2.25, 1.68), (0.02, 0.0, 1.55), 34, px, px, f"{tag}  where you read it"))
            paths.append(shot(out, f"_{seed}_{light}_c.png", (2.4, 3.3, 2.0), (0.0, 0.0, 1.38), 50, px, px, f"{tag}  back"))
        oc.compose(paths, os.path.join(out, f"final_{tag}.png"), 3)
        # the close views again, on their own, at full size
        textured(seed)
        scene("game")
        board()
        shot(out, f"close_{tag}.png", (-1.05, -1.55, 1.95), (0.02, 0.0, 1.80), 38, px + 280, px + 280)
    # the rack and the three treatments together, game light
    scene("game")
    textured(11)
    rack(-3.1)
    R.figure((-1.65, -0.3, 0))
    for seed, x in zip(SEEDS, (-0.35, 1.45, 3.25)):
        textured(seed)
        board(x)
    w = 2400 if px >= 600 else 1200
    shot(out, "lineup.png", (-3.6, -13.4, 2.9), (-0.35, 0.0, 1.25), 56, w, w * 13 // 32)
    # from 20 m, as a 1080-line screen with a 65 degree vertical view draws it
    paths = []
    for seed in SEEDS:
        textured(seed)
        scene("game")
        board()
        rack(-2.3)
        R.figure((1.45, -0.1, 0))
        cam = bpy.context.scene.camera
        cam.data.sensor_fit = 'VERTICAL'
        cam.data.angle_y = 2 * math.atan(math.tan(math.radians(65) / 2) * 260 / 1080)
        a = math.radians(-18)
        cam.location = Vector((-0.4 + math.sin(a) * 20, -math.cos(a) * 20, 1.68))
        cam.rotation_euler = (Vector((-0.4, 0.0, 1.3)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(out, f"_far_{seed}.png")
        oc.render(p, 420, 260)
        paths.append(p)
        cam.data.sensor_fit = 'AUTO'
    oc.compose(paths, os.path.join(out, "far20.png"), 3)
    print("NB_LOOK done")


def main():
    out, what = ARGS[0], ARGS[2]
    os.makedirs(out, exist_ok=True)
    if what in ("shape", "all"):
        shape(out)
    if what in ("look", "quicklook", "all"):
        look(out, 360 if what == "quicklook" else 720)
    print("NB_DONE")


if __name__ == "__main__":
    main()
