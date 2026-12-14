"""ASSET-001 Notice board, art step 3: its textures, three treatments (seeds 11, 23, 37), written in numpy.

    <blender>/5.3/python/bin/python.exe -I -B nb_textures.py <ABSOLUTE art\\notice-board\\textures> <war-camp kit blender dir>

The timber, rope and iron are the war camp's own recipes, worn as the weapon rack the owner approved ("grimed and stained",
rack treatment 23): imported from the kit's op_textures.py and op_rack_textures.py, read only. Planks use the same recipe on a
paler base, so notices and carving stand out. Parchment and stone are new. Per treatment in <dir>/board_t<seed>/: one set
per slot, <name>_d (albedo, sRGB) _n (normal) _m (metallic in R, smoothness in A), 1024 px, seamless (seams measured).
"""
import json
import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.append(sys.argv[2])
import op_textures as OT  # noqa: E402
import op_rack_textures as RT  # noqa: E402

RACK = RT.TREATMENTS[23]
TREATMENTS = {
    11: dict(RACK, title="as the weapon rack", plank=[(62, 44, 30), (104, 76, 50), (140, 108, 74)], paper=(196, 171, 122), age=0.55, lichen=0.35),
    23: dict(RACK, title="tar-dark and blood-stained", grime=0.78, scorch=0.34, stain=0.80, rust=0.75, fray=0.55, stain_col=(54, 20, 14),
             plank=[(50, 33, 22), (86, 59, 38), (120, 88, 58)], paper=(176, 146, 100), age=0.85, lichen=0.20),
    37: dict(RACK, title="grey-weathered", bleach=0.46, grime=0.50, scorch=0.08, stain=0.40, splits=0.50, rust=0.45,
             plank=[(66, 54, 42), (112, 96, 76), (150, 134, 108)], paper=(198, 182, 144), age=0.45, lichen=0.70),
}
N = 1024


def dark(tr, seed):
    return RT.timber(tr, seed)


def plank(tr, seed):
    """The rack's weathering over a paler timber: the kit's grain heights, recoloured."""
    base = OT.timber

    def pale(n=N):
        s1, s2, s3 = OT.pnoise(n, 90, 11, (1, 16)), OT.pnoise(n, 220, 12, (1, 12)), OT.pnoise(n, 30, 13, (1, 6))
        h = 0.45 * s1 + 0.25 * s2 + 0.30 * s3
        h = (h - h.min()) / np.ptp(h)
        _, nrm, metal, smooth = base(n)
        return OT.ramp(h, tr["plank"]), nrm, metal, smooth
    OT.timber = pale
    try:
        soft = dict(tr, scorch=tr["scorch"] * 0.45, grime=tr["grime"] * 0.62, stain=tr["stain"] * 0.60)
        return RT.timber(soft, seed + 100)
    finally:
        OT.timber = base


def parchment(tr, seed, n=N):
    mottle = 0.6 * OT.pnoise(n, 5, seed + 61) + 0.4 * OT.pnoise(n, 17, seed + 62)
    fibre = OT.pnoise(n, 260, seed + 63, (1, 5))
    fibre2 = OT.pnoise(n, 260, seed + 64, (5, 1))
    col = np.ones((n, n, 3)) * np.array(tr["paper"], float)
    col = OT.mix(col, (132, 100, 58), tr["age"] * OT.smoothstep(0.45, 0.85, mottle))
    col *= (0.90 + 0.10 * (fibre * 0.5 + fibre2 * 0.5))[..., None]
    water = OT.pnoise(n, 7, seed + 65)
    ring = np.clip(1 - np.abs(water - 0.62) / 0.018, 0, 1)
    ring = ring * OT.smoothstep(0.45, 0.70, OT.pnoise(n, 11, seed + 69))                      # broken, never a drawn circle
    col = OT.mix(col, (112, 82, 46), 0.22 * tr["age"] * ring)                                  # tide marks
    d1, _ = OT.voronoi(n, 260, seed + 66)
    fox = np.exp(-(d1 / 0.006) ** 2) * OT.smoothstep(0.45, 0.75, OT.pnoise(n, 9, seed + 67))
    col = OT.mix(col, (96, 58, 28), 0.7 * tr["age"] * fox)
    crease = np.clip(1 - np.abs(OT.pnoise(n, 6, seed + 68, (1, 2)) - 0.5) / 0.006, 0, 1)
    col *= (1 - 0.04 * crease)[..., None]
    h = 0.5 * fibre + 0.5 * fibre2 - 0.35 * crease + 0.6 * mottle
    return col, OT.normal_map(h, 1.6), np.zeros((n, n)), np.full((n, n), 0.08)


def stone(tr, seed, n=N):
    big = OT.pnoise(n, 7, seed + 71)
    mid = OT.pnoise(n, 28, seed + 72)
    fine = OT.pnoise(n, 150, seed + 73)
    t = 0.45 * big + 0.35 * mid + 0.20 * fine
    col = OT.ramp(t, [(58, 58, 56), (104, 102, 96), (148, 144, 134)])
    d1, d2 = OT.voronoi(n, 420, seed + 74)
    fleck = np.exp(-(d1 / 0.004) ** 2)
    col = OT.mix(col, (180, 176, 164), 0.5 * fleck)
    e1, e2 = OT.voronoi(n, 40, seed + 75)
    crack = np.clip(1 - (e2 - e1) / 0.006, 0, 1) * OT.smoothstep(0.5, 0.65, OT.pnoise(n, 6, seed + 76))
    col *= (1 - 0.55 * crack)[..., None]
    lich = OT.smoothstep(0.62, 0.80, 0.7 * OT.pnoise(n, 6, seed + 77) + 0.3 * OT.pnoise(n, 60, seed + 78)) * tr["lichen"]
    col = OT.mix(col, (126, 132, 84), np.clip(lich, 0, 0.85))
    grime = OT.smoothstep(0.5, 0.95, OT.pnoise(n, 3, seed + 79)) * tr["grime"]
    col = OT.mix(col, (34, 28, 20), 0.55 * grime)
    h = 0.55 * big + 0.55 * mid + 0.12 * fine - 0.6 * crack
    return col, OT.normal_map(h, 7.0), np.zeros((n, n)), np.clip(0.14 - 0.08 * lich, 0.04, 0.2)


SETS = [("board_wooddark", dark), ("board_wood", plank), ("board_iron", lambda tr, s: RT.iron(tr, s, N)),
        ("board_rope", lambda tr, s: RT.rope(tr, s, N)), ("board_parchment", parchment), ("board_stone", stone)]


def main():
    root = os.path.abspath(sys.argv[1])
    report = []
    for seed, tr in TREATMENTS.items():
        out = os.path.join(root, f"board_t{seed}")
        os.makedirs(out, exist_ok=True)
        cells = []
        for name, fn in SETS:
            col, nrm, metal, smooth = fn(tr, seed)
            d = np.clip(col, 0, 255).astype(np.uint8)
            n8 = np.clip(nrm * 255, 0, 255).astype(np.uint8)
            m8 = np.zeros(d.shape[:2] + (4,), np.uint8)
            m8[..., 0], m8[..., 3] = np.clip(metal * 255, 0, 255), np.clip(smooth * 255, 0, 255)
            for tag, arr in (("d", d), ("n", n8), ("m", m8)):
                OT.save_png(os.path.join(out, f"{name}_{tag}.png"), arr)
            ratio = OT.seam_ratio(d.astype(float))
            report.append({"treatment": seed, "title": tr["title"], "name": name, "size": d.shape[1], "seam_ratio": ratio})
            print(f"NB_TEX t{seed} {name} {d.shape[1]} seam_ratio={ratio}")
            t3 = np.tile(d, (3, 3, 1)).astype(float)
            k = t3.shape[0] // 384
            cells.append(t3.reshape(384, k, 384, k, 3).mean((1, 3)).astype(np.uint8))
        OT.save_png(os.path.join(out, "proof_tiling.png"), np.hstack(cells))
    with open(os.path.join(root, "textures.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1)
    print("NB_DONE")


if __name__ == "__main__":
    main()
