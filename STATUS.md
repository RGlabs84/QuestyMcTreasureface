<!-- CHECKPOINT -->
- **Updated:** 2026-12-14, by the worker session W6.
- **The name:** QuestyMcTreasureface (`ModInfo.cs`). The folder keeps the old name `QuestieMcTreasure` on the lead's word.
- **Current task:** releasing 0.1.0. The build under test: `bin\Release\net48\QuestMod.dll` = `HexiumDist\plugins\QuestMod.dll`, sha256 `14c2eabb...a183`, 4.7 MB (the notice board baked in, its textures crunched; quests work with no quest-sets.json; RegisterAreas, contract 46). Stale when any compiled file changes.
- **Shown on 14c2eabb:** offline 418 of 418 (A5/A6 46 of 46); client `runs\20261214-094621` PASS 68 of 68 (B the board end to end incl. a real menu build; J incl. J2b no quest-sets.json; shot 05). On 8c029e7e: smoke 49 of 49, T 14 of 14 (the buried chest). Mutations: 75 + 5 chest + 9 open-set killed.
- **Carried, diff named:** Q, U, R and J from `runs\20261214-071513` (53edf9e2, 107 of 109); two-player 55 of 55 (46d57156; channel, keys and admin untouched since); mutations 75 + 5 chest of 80 killed.
- **Design check:** 87 claims, 60 pass, 0 broken, 0 missing, 27 not assessed (D13.4 waits for the shots run's T evidence to be cited).
- **RELEASED 0.1.0 (2026-12-14), on the owner's word "you do it all public mit":** public repo https://github.com/RGlabs84/QuestyMcTreasureface (one squashed commit 95f77c1, tag v0.1.0; local branch release/0.1.0), Thunderstore and Hexium SUBMITTED under team Wubarrk (Hexium upload 3673), GitHub release v0.1.0. Zip sha256 504cbb7a...80b3, served identical (Hexium rewrites manifest.json). Pictures live 9 of 9. Next: confirm both store APIs list the package (404 right after the submit, the known lag); the Discord post only on the owner's word. A released zip is frozen: any change is 0.1.1.
- **Picks so far:** round 2 (slug `e3d9fb60...`): 7 approved, 1 change, 1 retake, 0 open of 9; six kept in `screenshots\` (PICKS.md). 01 is retaken with VikingOS's clock hidden (the owner: "Hide it in shots"), 04 is the buried chest, 05 is restaged (the owner: "Easier to see").
- **Owner's decisions today:** collect counts and "ready" fixed ("Fix now, run today"); the mark refined on the client; the vanilla buried chest (0.40 m in, vanilla's lean, guardians at 2 s; the depth is for the owner to judge on 04); 03's English quest texts and 05's two hover lines on the next-version list (`PLAN.md`).
- **Blocked on:** nothing. Milestone 6 waits on the author's leave; milestone 8 is not in 0.1.0.
- **No junctions, ever:** worktrees find libs-Tools through the project files; count reparse points before removing any worktree. Count on 2026-12-14: 0 in each removed worktree.
- **Files in progress:** none uncommitted.
- **Open questions for the owner:** only on pages or the pop-up. The questions page "givers and treasure maps" (slug `4d0fe0fc...`) is read back before the release.
- **Never:** no edit to VikingOS or Peons & Peasants; nothing to TheWall but reading the upload token in place; never rename, delete or privatise the public repo (the store page's pictures live there).
- **Waiting for the next version (owner, 2026-12-14: "Wait for the next change"):** README.src.md corrected (b9c80cc): Peons & Peasants 0.1.2 and VikingOS 0.13.0 call the API and were tested with 0.1.0; the store pages still show 0.1.0's frozen README until the next release.
- **0.1.1 built, not released (2026-12-14):** DLL `0310004e...41da`; the bound-giver fix (a no-town bound giver takes the set of the area it stands in) and the README's partner lines. Offline 423 of 423; mutation bound-giver-ignores-areas killed; shown in a real game by TerritorySmellatory's client run `autotest-terroritysmellatory\runs\20261214-113957` (PASS 22 of 22, Q08 and Q09, with the published TerritorySmellatory 0.7.3). Left to release: date the CHANGELOG, fold, the publish steps, on the owner's word. Open question: the `quest_sets` report still lists bound givers by their bound town.
<!-- /CHECKPOINT -->

# QuestyMcTreasureface: status

## What this is

The quest system taken out of VikingOS (`..\BarrkUI`, commit `27dc978`) on the owner's verdict of 2026-12-13, now the start of
a mod of its own. The first commit (`411b7e2`) is the export exactly as it left VikingOS. `SURVEY.md` says what was exported,
what it leaned on and what a quest mod still needs, and (part 2) what VALtimaOnline's own quest and treasure-map server code did,
by reading; `DESIGN.md` says what the code does today; `INTEGRATION.md` is the
VikingOS worker's list of every hook the code had there.

## What exists now

| Part | Where | State |
|:--|:--|:--|
| The project | `QuestMod.csproj` (modelled on AwayFromHome's): ServerSync, GiltFrameTheme and UIFocus linked from libs-Tools, warnings as errors | builds |
| The name, in one place | `ModInfo.cs` | done |
| The plugin and the ServerSync handshake | `Plugin.cs`, `Configuration\QuestConfig.cs` | built; a real client against a real server is not shown (no two-player rig) |
| The window class and its registry | `UI\QuestWindow.cs`, `UI\QuestWindowRegistry.cs` (copied from VikingOS's port of Njord's `NjordWindow`) | built; not run in a client |
| 9L | `Localization\QuestLocalization.cs` (copied from VikingOS's port of Njord's loader), `Localization\English\`, `Translations\<10 languages>\quests.json`: 71 keys each, prefix `qst_` | checker passes; phase L not run |
| The quest source interface | `Quests\IQuestSource.cs`: `ServerQuestSource` (the mod's own channel), the only source since the old VALtima bridge was removed (q11, 2026-12-13) | built |
| The server's half | `Quests\Server\`: `QuestServer` (the channel, per connection), `QuestRules` (who a player is, what a request may do, the budget), `IQuestBook`, `TestQuestBook` | checked offline and on a dedicated server with stand-in connections |
| The windows | `Quests\QuestWindows.cs`, rewired from the VALtima bridge to the interface | built; not run in a client |
| The pinned quests | `UI\QuestTrackerReadout.cs`, ported from the extract as a plain readout | built; not run in a client |
| Console commands | `quest_check`, `quest_journal`, `quest_test talk / advance` | built; not run |
| Rigs | `tools\check_translations.py`, `tools\quest-offline\`, `tools\quest-autotest\` (driver: server role and client phases A W Q U L), `tools\server-smoke.ps1`, `tools\quest-autotest\run-autotest.ps1`, `tools\gate-run.ps1` | see "Checks" |
| Design | `DESIGN.md`, `DESIGN-CHECK.tsv` (45 rows) | written; validated with the design-check script after the chain |

## The owner's answers (page 1, read from its database 2026-12-13: 11 by button, 1 by note, 0 open of 12)

| Key | Saved answer | Done so far |
|:--|:--|:--|
| q01-name | note "QuestyMcTreasureface" | renamed in `ModInfo.cs` |
| q02-quest-source | `generated`; then "Both in the first version" to the lead's pop-up (relayed) | designed (`docs\GENERATOR-DESIGN.md`), page 3 asks its five choices; nothing built |
| q03-valtima-engine | `port-engine-json` | planned: milestones 1 to 3 |
| q04-treasure | `first-version` | planned: milestone 5 |
| q05-first-version | `what-ran` | planned: milestones 1 to 3 |
| q06-quest-givers | `old-townsfolk`, note "Peons and Peasant mod" | surveyed (`SURVEY.md` part 3); page 2 asks what is left |
| q07-kills | `old-plus-death` | written (milestone 3, worktree branch): `Quests\Server\KillRules.cs`, `KillGame.cs`; offline X1-X20; not run in a game |
| q08-starter-quests | `community-reworked` | planned: milestone 6; nothing of the author's is touched before his leave |
| q09-client-and-server | `both-required` | `ModRequired = true` |
| q10-vikingos | `join-when-present`, note "target 0.13 confer" | the request is written: `docs\VIKINGOS-SURFACE-REQUEST.md` |
| q11-valtima-bridge | `keep-until-own` | REMOVED 2026-12-13 (worktree branch): `ValtimaQuestBridge.cs`, `ValtimaQuestSource.cs` deleted |
| q12-progress-belongs-to | `per-character` | planned: milestone 2 (the test book still keys by the connection alone) |

## What is still as the groundwork left it

- **The player key** is the connection's platform id alone (the test book). Per character (q12) comes with the engine.
- **Rewards** are listed and never given (the test book). **Givers:** none; the test giver is opened by a console command.
- **The token prefix** is `qst_`, on purpose not the mod's name: the rename to QuestyMcTreasureface touched no translation file.

## Checks

Filled in from the last chain run; each line carries its denominator. The DLL's sha256 is beside the verdict.

<!-- CHECKS -->
**QuestyMcTreasureface 0.1.0, DLL sha256 `46d5715661a189845e021b846c2a31f0acf6c5ed36146bb303e54b07a6a088f4`** (merge `4d9ef3e`). Built, staged
and tested: the same file. Stale when any compiled file changes.

| Step | Verdict | Count | Run |
|:--|:--|:--|:--|
| 1 build, Release, warnings as errors | PASS | 0 warnings, 0 errors | |
| 2 reference check, client and dedicated server | PASS, PASS | 9,166 references, 34 Harmony targets each | |
| 3 translation checker | PASS | 0 failed of 9,987 checks; 182 keys in each of ten languages | |
| 3 offline checks | PASS | 368 pass of 368 (contract 45 of 45; engine 920; guards G1-G4: the engine apart, the manifest at 0.1.0, 36 of 36 settings on the page, 0 of 24 borrowed names); C29b NOT ASSESSED by design | |
| 4 stage | PASS | staged = built = shared-notes copy | |
| 5 driver | PASS | 0 warnings, 0 errors | |
| 6 server smoke | PASS | 0 failed, 0 not assessed of 49 checks (treasure S22-S29, givers S30-S34); 0 error lines naming the mod | `server-20261214-051659` |
| 7 joint test | not applicable | no partner build that calls the API exists yet (VikingOS 0.13, Peons & Peasants 0.1.2) | |
| 8 client autotest, all phases | PASS | 109 pass, 0 fail, 0 skipped of 109; 0 error lines (phases A W Q U P L R G T) | `runs\20261214-051809` |
| 9 two-player test | PASS, carried | 55 of 55 plus MS3 and MS4 carried on the first server session's log (`server-out\driver.log`: "PASS MS3 ... saves=1>2", "PASS MS4 ... admin before True, after False"); the restart had overwritten results.tsv, rig fix `e9f5b71`; the second player is the server's stand-in | `autotest-questmod-mp\runs\20261214-052154` |
| 10 pictures on a review page | NOT ASSESSED | 9 shots planned, none taken | |
| 11 design check | NOT ASSESSED | the rows for milestones 2-5 are not written yet | |
| 12 fold and the zip's hash | NOT ASSESSED | the forge refuses until the shots exist | |

**Overall: NOT ASSESSED** (everything that ran passed; steps 10-12 did not run).
<!-- /CHECKS -->

## Known gaps (each is a gap under a standard, to close before any release)

- **No two-player rig** (`run-mp.ps1`): hard rule 3's own evidence, the server refusing a REAL client's claim, is not shown.
  The server's refusals are shown offline and on a real dedicated server with stand-in connections.
- **The journal KEY (J)** is pressed by no rig yet: the command and the API's toggle are shown, the key is not.
- **The engine is called by nothing** (milestone 2 wires it in); its evidence is offline only.
- **The test book's text is English only.** It is test data behind a server setting that is off by default.
- **The nine translations are VikingOS's machine translations;** no native speaker has read them.
- **No store page, icon, package or fold script.** Steps 10 and 12 of the chain have nothing to do yet.
- **The window class is a third copy** (Njord's, VikingOS's, this one). The Menus schema says to lift it into `SharedUI` when
  a third mod takes it: that is now, and it is a job for whoever owns libs-Tools, not done here.

## Sources read for the groundwork

libs-Tools: `CURRENT-GAME-VERSION.md` (1.0.32), `STANDARDS.md`, `ORDER-OF-OPS-v1.md`, `AUTOTESTER-STANDARD-v2.md`,
`IMPLEMENTATIONS\MENUS-SCHEMA-V2.md`, `IMPLEMENTATIONS\9L-LOCALIZATION.md`, `IMPLEMENTATIONS\VALtimaOnline.md`,
`ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md`, `PLAYER-IDENTITY-FACTS.md`, `CONSOLE-COMMAND-ROUTING-FACTS.md`,
`SharedUI\UIFocus.cs`, `review-kit\`. Decompile 1.0.32, only to confirm: `ZRpc.cs:211-274` (an unknown method is dropped;
Register, Invoke), `ZNet.cs:850` (OnNewConnection), `ZNet.cs:1730` (GetPeer by ZRpc), `ZNet.cs:2118` (the character id is the
client's claim), `ZNet.cs:1005` (the socket's host name is the platform id), `Terminal.cs:337` (InitTerminal).
