# QuestyMcTreasureface: design, as built

Written 2026-12-13 from what the code does TODAY, not from what the mod will become. What it will become is the owner's to
say (the decisions page, twelve questions, none answered when this was written), and nothing in this file runs ahead of an
answer. Each numbered line is one promise; `DESIGN-CHECK.tsv` checks each with evidence, by the same number (`D3.2` = section
3, the second line). A promise nobody has checked is `not_assessed`, never dropped.

**Stale when:** an answer on the decisions page changes what the mod is, or any file under `Quests\`, `UI\` or
`Configuration\` changes what a line here says.

## 1. What the mod is today

1. One DLL, `QuestMod.dll`, that loads on a client and on a dedicated server (BepInEx, no Jotunn).
2. On a dedicated server it patches nothing that draws: only the words, the quest channel and the console commands.
3. The mod's name, its plugin id and its version are in one file, `ModInfo.cs`; the assembly, the translation keys, the
   window ids, the channel's method names and the console commands do not carry the name.

## 2. The quest giver's dialog and the journal

1. The giver's dialog lists one entry per quest the giver has for this player, each in one of five states: an offer (Accept
   and Decline), in progress, ready to hand in (Complete), locked (with the reason), or on cooldown (with the time left).
2. An entry shows the quest's text, its objectives with a count and a bar, and its rewards; a reward that is a choice is
   drawn as options to pick from, and the option picked is the number sent with the hand-in.
3. The journal lists the player's active quests and, on a second tab, the finished ones; the quest picked shows its giver,
   where to hand it in, its text, objectives, rewards and time left.
4. The journal opens and closes on the journal key (J unless changed) and on the console command `quest_journal`.
5. Abandon asks for a second click before it sends anything.
6. A click only sends a request: the picture changes when the server's answer arrives, never before.
7. With no quest source in the world, no window opens and the journal key says why at the top left of the screen.
8. A document the reader cannot read switches the windows off for the session instead of guessing.
9. A window that is open but not drawn for 20 frames over 1.5 seconds is closed, so the cursor and the keyboard come back.
10. A tooltip is drawn only while the pointer rests on its control in the window that is open: a window that has shut never
    leaves its tip to the next one (Menus schema rule 7, as amended 2026-12-13).

## 3. Pinned quests on the screen

1. A quest ticked in the journal is pinned: its name, up to 4 objectives with their counts, and a status line stand on the
   screen on a see-through panel. At most 8 quests are drawn; more are counted in a last line.
2. The pins are kept with the character (in the character's own save data) and never leave the player's machine.
3. A quest that leaves the journal (finished, abandoned, failed) is no longer pinned.
4. The readout can be dragged while the cursor is free; its spot is written once, when the button is let go, and it is kept
   on the screen.
5. The readout is not drawn while the HUD is hidden, in the pause menu or on the map.

## 4. Where quests come from: the quest source

1. The windows speak to one interface, `IQuestSource`, and know nothing of where quests come from.
2. The source in use is the first one that can serve the world the player is in: the mod's own channel to the server. (The
   VALtimaOnline bridge that came second was REMOVED on 2026-12-13 by the owner's answer q11.)
3. ~~The VALtimaOnline bridge does nothing unless that mod is loaded.~~ REMOVED 2026-12-13 (q11): the bridge files are deleted.
   The number is kept so the checklist's ids do not move.
4. When the source in use changes or goes away under an open window, the window shuts and the player's input comes back.

## 5. The server's half (hard rule 3)

1. Quest state (what is taken, how far along, what is finished) exists only on the server: a dedicated server, or the
   player's own game when it hosts the world. A client holds a copy of two documents and nothing else.
2. The channel is a method on each connection (`ZRpc`), not a routed RPC. A request carries no sender: the server takes the
   player from the connection the request arrived on, and that player's key from the connection's platform id.
3. A request on a connection that is not a peer, or from a peer that has not finished the handshake, is dropped unanswered.
4. Every request is checked against the book's own state: an unknown or over-long quest id, a quest not on offer, a hand-in
   before the objectives are done, a hand-in away from the giver, and a reward choice outside the list are all refused.
5. One connection cannot read or change another connection's quests.
6. A packet of another protocol version, a cut-short packet and an over-long one are dropped without an error.
7. More than 60 requests in ten seconds from one player are dropped past the 60th; other players are still served.
8. A client without the mod is never sent to, and a server without the mod never answers: the client then stays without quests.
9. When the server stops serving quests, every connected client is told at once.

## 6. The test book (a fixture, not a feature)

1. With the server-owned setting `Test Quests` on, the server offers three made-up quests from a test giver; with it off
   (the default) the server serves no quests at all.
2. The three quests put every shape the windows draw on the screen: an offer, progress, a report, a cooldown, a locked
   quest, a time limit and a choice of reward.
3. The test book pays nothing: a reward is shown and never given.
4. A timed test quest whose time runs out leaves the journal and cannot be handed in.
5. Progress comes only from the test request `quest_test advance`, which the server refuses unless its test book is on.
6. Nothing in the test book is saved: it is gone when the world closes.

## 7. Settings (hard rule 4)

1. `Lock Configuration`, `Quest Book`, `Test Quests`, `Kill Credit Range` and `Kill Wait Seconds` are synced through ServerSync and locked by the server by default.
2. The journal key, the windows' places, and the pinned quests' switch, place, size and opacity are local to each player.
3. Two installed copies of different versions refuse each other through ServerSync's version check, and a client without
   the mod is refused by a server that has it (the owner's answer to q09: required on both).

## 8. Console commands

1. `quest_check` says what each quest source, the server half and the windows are doing, and runs the reader's self-test.
2. `quest_test talk` asks the server to open the test giver's dialog; `quest_test advance` asks it to move a test quest on.

## 9. QuestingQuestAPI: the one door for other mods

1. One public class, `QuestMod.QuestingQuestAPI`, has exactly the members of `docs\QUESTINGQUEST-API.contract.txt`, and every
   build is checked against that file.
2. This build does the journal and the pinned quests; the giver, mark, outside-quest and outside-task members are present
   and answer false, null and no mark, and `Has` says which is which.
3. A host that claims the pinned quests draws them through the API and this mod's own readout stands down; another owner
   is refused; the claim is given back on release, when the world ends, and after two seconds and ten frames of silence.
4. `Changed` fires when what a caller can read has changed, from Update, never every frame.
5. This mod looks for no other mod and calls none.
6. A host that draws from the journal document (VikingOS 0.13) shows the same counts this mod shows, the collect steps filled from the player's own pack.

## 10. Kills (milestone 3; the owner's answer q07, "old-plus-death")

1. A creature's death is seen by the machine that owns it, which reports it to the server as a pointer: the creature's id, what it
   says it is, and whether the reporter hit it. The server takes nothing else from the report.
2. The server reads everything that counts from its own copy of the creature: what it is, where it was, its level, who owned it,
   and which players hit it (vanilla's own per-player flags on the creature, which the owner syncs). A report that disagrees about
   what the creature is, or about a creature the server holds no copy of, counts for nobody.
3. The reporter must own the creature or stand within 400 m of it (LordsLadies' rule).
4. A kill counts only once the server has seen the creature go. A report for a creature that is still there waits (8 s by default,
   the server-owned setting `Kill Wait Seconds`) and is then dropped; a report that comes within 15 s after the server saw the
   creature go is counted, a later one is not.
5. Every connected player the server itself places within `Kill Credit Range` of where the creature died is credited, whether
   they hit it or not: the owner's rule of 2026-12-13, "radius from death, configable", "like BWH" (BlightedHeart counts every player
   within 100 m of a death: `BlightedHeart\BlightedWorldHeartAI.cs:299-305`). The radius is server-owned and synced; it defaults to
   100 m, the figure BlightedHeart and LordsLadies (`Kill Credit Radius`) use, because a fight in Valheim spreads well past one
   swing and a group's archers stand back. Positions and the death are the server's own data: a report only says which creature to
   look at, and who it names changes nothing.
6. A creature counts once for a player however many times it is reported or by whom.
7. A kill report is a request like any other: it carries no sender (the connection decides who sent it), and it is counted by
   the request budget.
8. A character is credited at most 40 kills in 10 seconds.
9. Kill quests are on: the starter set's boars quest is served.
10. The party hook (who counts as a player's party) defaults to the player alone.

## 11. The real book (milestone 2)

1. The server serves the quests in the quest folder's JSON files; the starter set is written there once, when the folder is first made.
2. A player's progress is kept per character: the key is the connection's platform id and the character the server's own table says that connection owns; a claim to another character is never served under it.
3. A hand-in of items is two-step: the server asks, the player's own pack takes the items all or nothing, and a pack that cannot leaves the quest as it was.
4. Rewards are numbered grants, kept until the player's client says it applied them, and applied once.
5. The quest state is saved in <world>.questmod.json beside the world's folder with every world save and at shutdown.
6. The quest admin commands run only for an admin on the server's own admin list.
7. A player who disconnects is forgotten (open dialog, waiting hand-in, resend timers); their progress stays.
8. A collect step shows what the player's own pack holds, counted on the client with the quest's quality rule; the server still decides at the hand-in.
9. A collect quest reads in progress while a counted step is short, and ready to hand in (the Complete button enabled) when every step is done.
10. The journal names the person who gave the quest by the name the dialog showed, or their role, never by an id.

## 12. Givers (milestone 4)

1. Another mod registers givers on the server through QuestingQuestAPI; the server's directory serves them.
2. Each player is told which givers have work for them (the marks table). A quest set that no quest-sets.json entry and no registered area maps is open: every giver whose job a quest of it names offers it, wherever they stand, with no quest-sets.json at all; a mapped set is offered only by the givers inside its towns and areas.
3. A player must stand within Giver Range (8 m by default) of a giver, by the server's own place for both, to open it, take a quest or hand one in.
4. quest-sets.json is optional and only narrows: it maps quest sets to towns and areas; a wrong entry switches off that entry only (a file that cannot be read maps nothing, so every set is open); quest_sets lists the sets, which are open, the file's mistakes and the areas other mods registered, with their owners, for an admin.
5. An object an admin bound as a giver shows its work on the crosshair line, and the use key opens its dialog.
6. A Peons & Peasants townsperson whose job a quest names gives that quest (Peons & Peasants 0.1.2 calls the API).
7. A giver's mark reads in progress, not ready, while the player's only reason for it is a collect quest still short by its own count; the client refines the server's mark and never raises it.
8. Peons & Peasants people placed and saved in a world give their quests after the world is loaded again, with no placing again.
9. An admin places the notice board (ASSET-001), and it is a giver: quest_board_place binds it as the giver named, and one built from the hammer's menu (shown only to an admin, at no cost) is bound to its own default giver noticeboard.<zdo id> with the job Board. Its hover, its use key, taking and handing in are the bound-object path's; quest_board_remove takes it away; no player removes or damages it, and a board a non-admin puts up is removed by the server and never a giver. Its art is one LZ4 bundle embedded in QuestMod.dll.
10. Another mod registers areas on the server through QuestingQuestAPI.RegisterAreas(owner, areasJson): a registered area maps its set exactly as an area entry of quest-sets.json does, a call replaces that owner's areas and an empty list clears them, where the file maps the same set the file's entries win, a call from a client answers false and changes nothing, and a document with any mistake is refused whole and leaves the owner's old areas.

## 13. Treasure maps (milestone 5)

1. A treasure map's dig spot is chosen by the server from the world itself: the level's biome, above water, not steep, away from the start, from players' buildings and from other spots; the same seed gives the same spot.
2. A map is a numbered grant to one player; reading it pins its spot for that player only.
3. Digging is refused from far away and without a read map; the configured blows at the spot put a chest the server makes into the ground.
4. The chest is set into the dug ground at once, as the game's own buried chest is (the owner's decision of 2026-12-14, "vanilla buried chest"): there is no rise. It stands half sunk in the live ground at the dug spot, leaning as the vanilla prefab does, and the game's loot-spawn effect plays when it appears.
5. Guardians come for the chest by its level, on dry ground, about two seconds after the chest appears.
6. Only the digger opens the chest, once; its loot arrives as numbered grants; anyone else is refused.
7. The treasure state is saved in <world>.questmod-treasure.json beside the world.

## The standards every mod carries

- **S1** Every in-game window meets the Menus schema v2.1 (framing A, the gilt frame): the journal and the giver's dialog.
- **S2** Every string a player sees is in the mod's 9L set, in English and nine languages.
- **S3** The server decides anything that affects the world or another player.
- **S4** Gameplay settings are synced and server-locked through ServerSync.

## What this design does not promise yet

None of these exist, and each waits on an answer from the decisions page (the question is named):

- real quests, and where they come from (q02, q03, q08);
- rewards that are actually given (q05);
- quest givers in the world (q06), and any model for one (the owner's art steps);
- objectives the world moves on: reaching a place, and the other kinds the old engine never ran (talk, kill and collect run; kills are section 10);
- quest state saved per world, and whether it belongs to a character or an account (q12);
- admin tools (reload, give, reset, inspect);
- anything about treasure (q04);
- joining VikingOS when it is there (q10: answered yes, for VikingOS 0.13; the surface it needs is asked of the VikingOS worker);
- a store page, an icon, a package.

## Known limits, said plainly

- The test book's text is English only. It is test data behind a server setting that is off by default, not the mod's words.
- The quest documents carry a quest's own text as sent: a quest written in one language is shown in that language to everyone.
- A time limit counts down on the server; the client asks again every ten seconds, so the time shown can be up to ten seconds old.
