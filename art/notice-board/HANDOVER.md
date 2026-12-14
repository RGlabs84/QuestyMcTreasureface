# Notice board: hand-over to the quest mod's worker (ASSET-001)

Written 2026-12-13. The board is approved through all four art steps: take B (shapes), treatment 23 "tar-dark and
blood-stained" (final look, his note "approved"). The record is `PICKS.md`. Baking the bundle and wiring the piece are yours,
at the plan's milestone for the board; nothing here touches the csproj, the plugin, `tools\` or an embedded bundle.

## Files (all under `art\notice-board\`)

| File | What it is |
|---|---|
| `export\notice_board.fbx` | the board: six meshes `NoticeBoard_<Slot>`, one material each, and two empties (`InteractionPoint`, `NoticeDrawArea`) |
| `export\notice_board_collider.fbx` | three boxes `col_post`, `col_face`, `col_back` (collision only: add BoxColliders, draw nothing) |
| `export\notice_board.json` | the same numbers as below, in Unity's frame |
| `export\export.json` | the measured audit of the exported file |
| `textures\board_t23\` | the eighteen maps (1024 px) |
| `blender\nb_refined.py`, `nb_export.py` | the model and the export, to rebuild (needs the war-camp kit's scripts beside this repo) |

## Measured on the file as read back (`export\export.json`): PASS

5,789 triangles of at most 6,000 (the approved model's 5,790 less one triangle of no area), 8,696 vertices, six meshes, one
UV layer each, 0 degenerate faces, 0 faces without UV area, bounds, empties and collider drift 0.000 mm, 18 of 18 maps present.

## Slot to maps (assign Unity materials by NAME: Unity reorders slots)

| Material | Albedo (sRGB) | Normal (import as normal map) | Metal R / smoothness A (linear) |
|---|---|---|---|
| `Board_Wood` | `board_wood_d.png` | `board_wood_n.png` | `board_wood_m.png` |
| `Board_WoodDark` | `board_wooddark_d.png` | `board_wooddark_n.png` | `board_wooddark_m.png` |
| `Board_Iron` | `board_iron_d.png` | `board_iron_n.png` | `board_iron_m.png` |
| `Board_Parchment` | `board_parchment_d.png` | `board_parchment_n.png` | `board_parchment_m.png` |
| `Board_Rope` | `board_rope_d.png` | `board_rope_n.png` | `board_rope_m.png` |
| `Board_Stone` | `board_stone_d.png` | `board_stone_n.png` | `board_stone_m.png` |

Tiling is 1 (1 UV unit = 1 m), wrap mode repeat, one UV channel. No tint, no emission.

## Frame, size, colliders, points (Unity: x right, y up, z back)

- **Size 1.40 x 0.64 x 2.59 m** (width x depth x height). Origin on the post's axis at ground level.
- **The face looks to -z.** To place it facing the admin, give it the admin's own yaw (its +z points away from them).
- Colliders (boxes, centre and size):

| Box | Centre | Size |
|---|---|---|
| `col_post` | (0, 1.155, 0) | 0.32 x 2.31 x 0.26 |
| `col_face` | (0, 0.935, -0.145) | 1.21 x 1.87 x 0.14 |
| `col_back` | (0.015, 0.835, 0.1415) | 0.87 x 1.67 x 0.047 |

  The face box runs from the ground to the top of the planks on purpose: nobody can walk or crouch under the board. Nothing
  on the head, the hood (out of reach) or the stones (under 0.2 m). Nothing to stand on.
- **Interaction point** (-0.21, 1.465, -0.228): the middle of the pinned notices, just in front of `col_face`. A player
  stands about 0.5 to 2 m in front (the -z side) and presses use.
- **Clear area for a drawn notice:** centre (0.29, 1.4425, -0.2025), 0.41 m wide x 0.635 m high, facing -z. This is the
  plank face itself: put a drawn quad 5 mm in front of it.

## Build cost

**None suggested: players do not build it.** The spec card says an admin places it with a console command, it is not in the
hammer's build menu, and nothing a player does damages or moves it. So: no `Piece` recipe, no `WearNTear` damage, no
removal by hammer. If the owner ever makes it player-buildable, a starting point to put to him (not decided): 10 wood,
4 core wood (the post), 2 bronze nails' worth of metal, at a workbench: it is a mid-sized village piece with iron on it.

## Game-side notes

- Vanilla donors for components and materials only; take the piece shader from a vanilla wooden piece and set the maps
  above by name. Outdoor object: `m_noRoofWear = false` if a `WearNTear` is kept at all.
- The prefab name is permanent from its first release (spec card).
- Seen from 2 to 20 m: no LODs were made (5,790 triangles).

## NOT ASSESSED

The import into Unity (axis, scale, normals, material binding, smoothness under the game's shader), the bundle, the
colliders in the game, the prompt and reach, and the look in Valheim under its own daylight and night: the approved
pictures were lit in Blender. Check the facing in Unity with a render before anything else: the export uses the war-camp
kit's settings, and this file has only been read back in Blender.
