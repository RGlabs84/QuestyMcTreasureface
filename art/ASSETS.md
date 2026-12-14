# QuestyMcTreasureface: art assets

One numbered card per asset, numbered across the project (the `art-pipeline` skill, step 0). The owner's four steps apply
to each: model (shapes only), his approval of the shapes, texture, his approval of the final look. Nothing is baked into a
bundle or wired into the game before the final look is approved.

## ASSET-001 Notice board (bounties and errands)          status: baked and wired (2026-12-14)

- **What it is / where it is seen:** the place where generated bounties and errands are read and taken. A standing board in
  a village or at a crossroads, seen from 2 to 10 m, read by walking up and pressing the use key. Admins put it there;
  players never build it.
- **Reference:** none yet. It should read as a Norse village notice board, not as a vanilla sign: the game's own sign is a
  small plank on a post, and this must be told from it at 10 m.
- **Size:** footprint at most 1.8 x 0.7 m; overall height 2.3 to 2.6 m, so the board's face sits at the eye height of a
  1.8 m figure and its top stands above the head; the face itself about 1.1 x 0.8 m.
- **Budget:** at most 6,000 triangles (the kit's range for a piece is 0.3 to 9k). Material slots, by name: `Board_Wood`,
  `Board_WoodDark`, `Board_Iron`, `Board_Parchment`, `Board_Rope`. Textures: the studio's own, 1024 px, written
  procedurally and seamless; no vanilla mesh is reused.
- **Attach / origin:** pivot at the footprint's centre, lowest point, +Y up (Unity). Collider: convex boxes merged from an
  occupancy grid (posts and face), never one non-convex mesh. **Nothing a player can climb onto or get stuck in:** no ledge at
  walking height, no gap between the posts and the face wide enough to enter, the roof out of reach of a jump.
- **Look:** two squared timber posts with chamfered, weathered edges, set into the ground with a stone or two at each
  foot; a plank face between them, the planks uneven in length; a small pitched roof of overlapping boards above it with
  carved beam ends; iron nails and two strap brackets; three or four parchment notices pinned at slight angles, one
  curling at a corner, one torn; a short rope with a wooden tally hanging from one post. Bold, deep carving on the posts
  (knotwork or runes), never fine scratches. No lettering that reads as a real language: the notices carry blocks and a
  rune or two.
- **It is read with a window open beside it.** The player stands at the board while the journal's bounty tab is open, so
  the board's face must stay readable beside that window: a clear, uncluttered face that is still a notice board when
  half the screen is covered, with its notices grouped rather than scattered.
- **Judged against the studio's own timber:** it should sit beside the war-camp kit without looking like another
  studio's work (`..\GuildyMcWarface\art\ASSETS.md`: the Palisade Wall, the Watch Platform and the Weapon Rack are the
  nearest in material and joinery). The shapes page names those pieces and shows one beside the takes for scale and style.
- **Three takes for the shapes page** (the owner picks one, or sends one back):
  - A. the board above: two posts, a plank face, a small roof;
  - B. one thick carved post with boards nailed around it at three heights, a ring of stones at its foot;
  - C. an open timber frame with two boards hanging from it on chains or rope, the frame's top beam carved.
- **How it comes to be in a world, and who may put it there:** an admin places it with a console command where they stand
  or look; the SERVER decides (it answers only an admin of its own admin list, or the host), writes the board into the
  world, and removes it on an admin's command. It is not in the hammer's build menu, and nothing a player does damages or
  moves it. Its prefab name is permanent from its first release.
- **Until the art is approved:** the generator is built and tested against the admin-marked object (any placed object an
  admin marks as a board); this board swaps in when it exists.
- **Owner's words:** his answer on page 3, question `g02-giver`, saved 2026-12-13 10:40:39 AM, was the button "A new notice
  board with its own model that admins build. Cost: the art steps before it can ship." No note.
- **Shape pass (2026-12-13):** three takes, built by `art\notice-board\blender\` (`nb_takes.py`, run `run-shapes.ps1`);
  sheets, lineup, 20 m view and the measured audit in `art\notice-board\preview\shapes-v1\` (local, not committed). Shape
  only: flat colours, no textures, nothing baked or wired.
- **Shapes page (round 1, 2026-12-13):** https://claude.ai/artifact/XNwqWg5VstFSVzZftjoBHn (collection `picks`), 0 verdicts of 3 when
  published. Built by `art\notice-board\make_page.py`. Measured: A 5,036, B 3,962, C 5,928 triangles.
- **Changed from the card while modelling:** a sixth material slot, `Board_Stone`. The look asks for stones at the feet and
  none of the five named slots fits them (iron would read as metal, wood as wood). If five is firm, the stones move to
  `Board_WoodDark` or are dropped.
- **Planned collider (not built at this step):** one box per post or for the single post, one box filling the face from the
  ground to its top so nobody can walk under or behind a post, nothing on the roof, hood or top beam, nothing on the stones
  or foot timbers (all under 0.2 m high).
- **Clear area for a notice drawn later:** the right half of the face (takes A and B), the right-hand board (take C).
- **Shapes approved (2026-12-13):** take B (one thick carved post, seed 23), his note: "further refine details"
  (`art\notice-board\PICKS.md`). Refined, then textured, both shown on the final-look page before anything is baked.
- **`Board_Stone` accepted with the pick:** from his silence on the page's footer, which named the sixth slot, not from a
  stated yes.
- **Final-look page (round 2, 2026-12-13):** https://claude.ai/artifact/7SiNFXxewCa9hsem8L9Cvd, 0 verdicts of 3 when published.
  Refined shape: 5,790 triangles, 1.40 x 0.64 x 2.59 m, 0 degenerate faces, six `Board_*` slots, 1024 px textures.
- **Final look approved (2026-12-13):** treatment 23 "tar-dark and blood-stained", his note "approved". Export, colliders
  and the hand-over for the mod: `art\notice-board\HANDOVER.md`. **Owner's words:** "approved".
- **Baked and wired (2026-12-14):** `tools\unity-build.ps1` (Unity 6000.0.85f2, the project in `Unity\`, copied from GuildyMcWarface's) bakes the
  prefab `QuestMod_NoticeBoard` (the FBX's six meshes with six Standard materials by name, the hand-over's three boxes, the markers) and a 64 px icon
  into one LZ4 bundle, probes the BUILT file (import 14, materials 7, prefab 6, bundle 15 checks, all PASS; renders in `Unity\Reports\`, local) and
  copies it to `art\notice-board\bundle\questmod_noticeboard`, which `QuestMod.csproj` embeds in the DLL. The facing was measured and rendered: the
  notices face -z. Changed from the hand-over on the owner's word (2026-12-14, "make sure the piece is proper in the build menu too", "Admins only"):
  the board is a hammer piece shown only to admins, at no cost, category Misc; still no WearNTear, and the hammer cannot remove it. In the game:
  NOT ASSESSED until phase B and shot 05 run (the look under Valheim's own light, the prompt and reach, the ghost).
