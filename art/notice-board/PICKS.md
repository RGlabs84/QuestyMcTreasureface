# Notice board: the owner's verdicts, read back from each review page's own database

## ASSET-001, round 1: shapes (2026-12-13)

Page: https://claude.ai/artifact/XNwqWg5VstFSVzZftjoBHn (collection `picks`). Read back 2026-12-13: **1 picked,
0 to change, 0 rejected, 2 still open, of 3.**

| Take | Seed | Verdict | Note on the page |
|---|---|---|---|
| B, one thick carved post with boards nailed round it (3,962 triangles) | 23 | **pick** (saved 2026-12-13 1:17:52 PM) | "further refine details" |
| A, two posts and a roof | 11 | no verdict: a click that was cleared (saved as empty, 1:17:58 PM), not picked | none |
| C, a frame with hanging boards | 37 | no document: not picked | none |

In chat he said "in" (relayed by the lead session).

- The shape is approved: take B as shown, stones at the feet included.
- `Board_Stone` (a sixth material slot) stays. It was named in the page's footer and he picked the take without a word
  against it: accepted with the pick, from his silence on the footer, not from a stated yes.
- "further refine details" came with a Pick, not a Change: no further shapes round. The board is refined inside the picked
  silhouette, textured, and both are shown on the final-look page.
- The source of the picked take: `blender/nb_takes.py`, `take_b` (commit 4ed45df).

## ASSET-001, round 2: refinement and final look (2026-12-13)

Page: https://claude.ai/artifact/7SiNFXxewCa9hsem8L9Cvd (collection `picks`), 0 verdicts of 3 when published.
Take B refined inside the picked silhouette (`blender/nb_refined.py`, 3,962 -> 5,790 triangles), then three texture
treatments (`blender/nb_textures.py`, seeds 11 as the weapon rack, 23 tar-dark and blood-stained, 37 grey-weathered);
renders by `blender/nb_final.py`. The textures are generated, local and not committed until a set is picked. Nothing is
baked or wired.

### Round 2 read back (2026-12-13, from the page's `picks`): **1 picked, 0 to change, 0 rejected, 2 still open, of 3.**

| Treatment | Seed | Verdict | Note on the page |
|---|---|---|---|
| B, "tar-dark, blood-stained" (`textures/board_t23/`) | 23 | **pick** (saved 2026-12-13 1:55:36 PM) | "approved" |
| A, "as the weapon rack" | 11 | no verdict: not picked | none |
| C, "grey-weathered" | 37 | no verdict: not picked | none |

**Art step 4 is approved:** the refined take B with treatment 23 may be made game-ready. The other two treatments' maps are
not committed.

**My notes, shown on the page, which he did not take up** (so nothing was changed after approval): the square nail heads
read as black diamonds; the rope is brighter than the rest; the head is narrow seen from straight ahead.
