#!/usr/bin/env python3
"""mutations.py - the DEFINITIONS of the mutation checks, and the two file operations run-mutations.ps1 needs (design section 15.1: "every new
test shown to fail without its fix"). Each mutation takes ONE fix out of the shipping code (an exact text replacement in a Quests/Engine file, or in
two places when a rule is guarded twice) and names the offline checks that must then FAIL. The driver (run-mutations.ps1) works on a temp copy of
the repository, builds it through the memory gate and runs the offline checks; this file never builds and never touches a repository by itself.

    mutations.py list                       one line per mutation: id TAB number of expected check names
    mutations.py expect <id>                the check names that must fail, one per line
    mutations.py files <id>                 the files (relative to the repository root) the mutation edits, one per line
    mutations.py apply <root> <id>          makes the edits under <root> (a copy); exit 0 done, 3 does not apply (the text to replace was not
                                            found exactly once), 2 usage
Origin: VALtimaOnline tools/VALtima.Quests.Tests/mutations.py (49 mutations). Changed: the paths are Quests/Engine; the reader mutations are
against QuestFileReader.cs (the JSON reader over Newtonsoft); three anchors moved with the code (max-active, choice-not-required, the
renamed broken-json check); the group names ("loader", "rules", ...) are kept as notes only: the offline rig runs every group each time.
"""
import os
import sys

# mut(id, file under the repo, text to find (exactly once), text to put in its place, groups to run, checks that must fail (substrings of the FAIL line))
M = []


def mut(mid, file, old, new, groups, expect, also=()):
    """also: more (file, old, new) edits made together with the first one (a rule that is guarded in two places needs both guards out)."""
    M.append(dict(id=mid, edits=[(file, old, new)] + list(also), groups=groups, expect=expect))


mut("unknown-field-is-silent", "Quests/Engine/Format/QuestFileReader.cs",
    '''_ctx.Error(keyNode, $"'{key}' is not a field of {context}" + (best != null ? $" (did you mean '{best}'?)" : ""));''', ';',
    ["loader"], ["a misspelt quest field is an error with a suggestion", "a misspelt condition is an error, not an unconditional quest"])
mut("defaults-never-apply", "Quests/Engine/Format/QuestFileReader.cs",
    '''if (_fallback != null && _fallbackKeys != null && _fallbackKeys.Contains(key)) return _fallback.TryGet(key, out p);
            return false;''', 'return false;',
    ["loader"], ["a default fills an absent field"])
mut("game-day-is-a-real-day", "Quests/Engine/Model/QuestDef.cs",
    'internal const int SecondsPerGameDay = 1800;', 'internal const int SecondsPerGameDay = 86400;',
    ["loader"], ["two KG days are an hour of real time"])
mut("duplicate-id-allowed", "Quests/Engine/Format/CatalogCompiler.cs",
    'if (layers[q.Id] == file.Layer)\n            {\n                diags.Error(q.Pos, q.Id,', 'if (false)\n            {\n                diags.Error(q.Pos, q.Id,',
    ["loader"], ["a duplicate id in one layer is an error"])
mut("broken-json-keeps-going", "Quests/Engine/Format/QuestLoader.cs",
    'ParseFailed = catalog.SyntaxErrors > 0', 'ParseFailed = false',
    ["loader"], ["a file that is not JSON fails the load"])
mut("unknown-quest-is-a-warning", "Quests/Engine/Validate/Validator.cs",
    '''diags.Error(kv.Value, q.Id, $"'requires' names the quest''', '''diags.Warn(kv.Value, q.Id, $"'requires' names the quest''',
    ["validator"], ["requires: an unknown quest is an error"])
mut("dependents-stay-on", "Quests/Engine/Validate/Validator.cs",
    'bool changed = true;', 'bool changed = false;',
    ["validator"], ["a quest that requires it is off", "and the one that requires that"])
mut("cycles-undetected", "Quests/Engine/Validate/Validator.cs",
    'else if (s == 1)', 'else if (false)',
    ["validator"], ["every quest on the loop is an error"])
mut("kill-radius-ignored", "Quests/Engine/Rules/KillCredit.cs",
    'if (where == null || where.Value.FlatDistanceTo(site) > attackerRadius) continue;', 'if (where == null) continue;',
    ["rules"], ["an attacker too far away is not"])
mut("kill-credits-two-objectives-of-one-quest", "Quests/Engine/Rules/Progress.cs",
    'events.Add(Advance(q, a, o, a.Counter(o.Id) + 1));\n                    break;', 'events.Add(Advance(q, a, o, a.Counter(o.Id) + 1));',
    ["rules"], ["two objectives for one creature: one objective per quest per kill"])
mut("met-objective-takes-another-kill", "Quests/Engine/Rules/Progress.cs",
    'if (o.Kind != ObjectiveKind.Kill || IsMet(o, a)) continue;', 'if (o.Kind != ObjectiveKind.Kill) continue;',
    ["rules"], ["a finished objective sends no more notices", "the first is full: the next kill goes to the second"])
# Advance() also clamps (defence in depth: nothing reaches it with more than the need), so the clamp alone cannot be seen from outside; both out can
mut("counter-passes-its-need", "Quests/Engine/Rules/Progress.cs",
    'if (o.Kind != ObjectiveKind.Kill || IsMet(o, a)) continue;', 'if (o.Kind != ObjectiveKind.Kill) continue;',
    ["rules"], ["a counter never passes its need"],
    also=[("Quests/Engine/Rules/Progress.cs", 'int have = Math.Min(to, o.Need);', 'int have = to;')])
mut("min-stars-ignored", "Quests/Engine/Rules/Progress.cs",
    '|| stars < o.MinStars) continue;', ') continue;',
    ["rules"], ["a one-star objective ignores a no-star boar"])
mut("repeat-opens-a-second-late", "Quests/Engine/Rules/Clock.cs",
    'if (now >= next) return RepeatState.Available;', 'if (now > next) return RepeatState.Available;',
    ["rules"], ["to the second, it is open again"])
mut("one-time-quest-repeats", "Quests/Engine/Rules/Clock.cs",
    'if (quest.Repeat.Never) return RepeatState.Closed;', '',
    ["rules"], ["a one-time quest never opens again"])
mut("max-active-ignored", "Quests/Engine/Rules/QuestEngine.cs",
    'if (c.Active.Count >= Options.MaxActive) return Outcome.Deny(EngineText.Make(Options.MaxActive == 1', 'if (false) return Outcome.Deny(EngineText.Make(Options.MaxActive == 1',
    ["rules"], ["the third is refused: the active-quest limit"])
mut("old-token-survives-a-new-hand-in", "Quests/Engine/Rules/QuestEngine.cs",
    'c.TurnIn = token;', 'if (c.TurnIn == null) c.TurnIn = token;',
    ["rules"], ["the old one no longer works"])
mut("token-never-expires", "Quests/Engine/Rules/QuestEngine.cs",
    'if ((now - t.IssuedUtc).TotalSeconds > Options.TokenGraceSeconds)\n            {', 'if (false)\n            {',
    ["rules"], ["after ten minutes the confirmation is refused"])
mut("refused-token-survives", "Quests/Engine/Rules/QuestEngine.cs",
    '''            c.TurnIn = null;
            if (!ok) return Outcome.Deny(''', '''            if (!ok) return Outcome.Deny(''',
    ["rules"], ["and the token is spent", "a refused token cannot be confirmed afterwards"])
mut("chance-always-succeeds", "Quests/Engine/Rules/RewardResolver.cs",
    'if (r.Chance < 100 && rng.NextDouble() * 100.0 >= r.Chance) return;', '',
    ["rules"], ["a 50 % reward is not given when the roll is 0.70"])
mut("choice-not-required", "Quests/Engine/Rules/QuestEngine.cs",
    'if (choices > 0 && (choice < 0 || choice >= choices)) return Outcome.Deny("qst_eng_choose_first");', '',
    ["rules"], ["a hand-in with no choice is refused"])
mut("no-handoff-offer", "Quests/Engine/Rules/QuestEngine.cs",
    'c.ChainOffers.Add(new ChainOffer { QuestId = next.Id, AtGiver = takers.Count > 0 ? takers[0] : null });', ';',
    ["rules"], ["the next quest waits at the NPC who took the last one in"])
mut("auto-handoff-over-the-limit", "Quests/Engine/Rules/QuestEngine.cs",
    'if (c.Active.Count >= Options.MaxActive) return;\n                StartQuest(c, next', 'StartQuest(c, next',
    ["rules"], ["an automatic hand-off still respects the most quests a player may hold"])
mut("no-time-limit", "Quests/Engine/Rules/QuestEngine.cs",
    'ExpiresUtc = q.TimeLimitSeconds > 0 ? now.AddSeconds(q.TimeLimitSeconds) : (DateTime?)null', 'ExpiresUtc = null',
    ["rules"], ["the deadline is set at accept, in real time"])
mut("retired-quest-looks-active", "Quests/Engine/Rules/QuestEngine.cs",
    'State = !live ? JournalStates.Retired : a.Ready ? JournalStates.Ready : JournalStates.Active,', 'State = a.Ready ? JournalStates.Ready : JournalStates.Active,',
    ["rules"], ["the journal shows it as retired"])
mut("keep-does-not-clamp", "Quests/Engine/Rules/QuestEngine.cs",
    'kept[obj.Id] = Math.Min(a.Counter(obj.Id), obj.Need);', 'kept[obj.Id] = a.Counter(obj.Id);',
    ["rules"], ["keep: progress is cut down to the new count"])
mut("renamed-counts-lost", "Quests/Engine/Rules/QuestEngine.cs",
    'nd.Count += od.Count;', ';',
    ["rules"], ["done records move and merge: 2 + 1 = 3"])
mut("hidden-shows-as-locked", "Quests/Engine/Rules/Eligibility.cs",
    'if (quest.Visibility == Visibility.Hidden) return new OfferView { State = OfferState.Hidden, Reason = req.Reason };', '',
    ["rules"], ["not_completed fails once it is done"])
mut("kill-counted-twice", "Quests/Engine/Rules/ServerGuards.cs",
    'if (_seen.TryGetValue(key, out DateTime at) && now - at <= _keep) return false;', '',
    ["server"], ["the same creature again does not"])
mut("no-kill-rate-cap", "Quests/Engine/Rules/ServerGuards.cs",
    'if (q.Count >= _max) return false;', '',
    ["server"], ["the sixth in ten seconds is refused"])
mut("reach-off-by-a-hair", "Quests/Engine/Rules/ServerGuards.cs",
    'a.FlatDistanceTo(b) <= meters', 'a.FlatDistanceTo(b) < meters',
    ["server"], ["exactly 10 m is within"])
mut("room-never-checked", "Quests/Engine/Rules/PackPlanner.cs",
    'if (newStacks > free) return', 'if (false) return',
    ["server"], ["a full pack has no room"])
mut("ack-not-idempotent", "Quests/Engine/State/GrantLedger.cs",
    'if (id != null && c.Grants.Remove(id)) removed.Add(id);', 'if (id != null) { c.Grants.Remove(id); removed.Add(id); }',
    ["state"], ["an acknowledgement that arrives twice does nothing the second time"])
mut("grant-applied-twice", "Quests/Engine/State/ClientLedger.cs",
    'if (ledger.Has(g.Id))', 'if (false)',
    ["state"], ["is not applied twice"])
mut("read-only-store-writes", "Quests/Engine/State/StoreFile.cs",
    'if (ReadOnly)\n            {\n                error = ', 'if (false)\n            {\n                error = ',
    ["state"], ["a save is refused", "nothing at all is written"])
mut("corrupt-store-not-quarantined", "Quests/Engine/State/StoreFile.cs",
    'if (isMain) quarantinedMain = Quarantine(candidate, now);', '',
    ["state"], ["the unreadable file is kept as .corrupt-<time>"])
mut("other-world-inherits", "Quests/Engine/State/StoreFile.cs",
    'if (loaded.WorldUid != 0 && worldUid != 0 && loaded.WorldUid != worldUid)', 'if (false)',
    ["state"], ["a new world of the same name starts empty"])
mut("no-backup-kept", "Quests/Engine/State/StoreFile.cs",
    'File.Replace(tmp, Path, bak);', 'File.Replace(tmp, Path, null);',
    ["state"], ["the second save keeps the first as .bak"])
mut("protocol-not-checked", "Quests/Engine/Net/Protocol.cs",
    'return found == Version;', 'return true;',
    ["net"], ["a package from another protocol is refused"])
mut("list-size-unbounded", "Quests/Engine/Net/Protocol.cs",
    'if (n < 0 || n > max) throw new ProtocolException("a list of " + n + " entries is not allowed");', '',
    ["net"], ["a list of a million entries is refused"])
mut("secret-texts-sent", "Quests/Engine/Format/ClientCatalog.cs",
    'if (q.Secret) o["secret"] = true;\n            else\n            {', 'if (q.Secret) o["secret"] = true;\n            {',
    ["api"], ["a secret quest is sent without its texts"])


mut("party-radius-ignored", "Quests/Engine/Rules/KillCredit.cs",
    'if (at == null || at.Value.FlatDistanceTo(site) > partyRadius) continue;', 'if (at == null) continue;',
    ["rules"], ["the party within 100 m is credited too; the one 150 m away is not"])
mut("random-offer-takes-the-first", "Quests/Engine/Rules/QuestEngine.cs",
    'QuestDef pick = randomPool[Random.Next(randomPool.Count)];', 'QuestDef pick = randomPool[0];',
    ["rules"], ["the dice say the middle one", "the dice say the last one"])
mut("auto-accept-ignores-gates", "Quests/Engine/Rules/QuestEngine.cs",
    '''if (Eligibility.Check(Catalog, q, c, facts, now).State != OfferState.Offer) continue;
                StartQuest(c, q, "", facts, o, 0);''', 'StartQuest(c, q, "", facts, o, 0);',
    ["rules"], ["only the eligible first_spawn quest starts"])
mut("newer-store-is-moved-aside", "Quests/Engine/State/StoreFile.cs",
    'catch (StoreTooNewException e)', 'catch (StoreTooNewException e) when (false)',
    ["state"], ["and its file is left exactly as it was"])
mut("party-provider-error-costs-credit", "Quests/Engine/Rules/KillCredit.cs",
    'catch (Exception)', 'catch (InvalidCastException)',
    ["rules"], ["party provider broke"])

mut("finished-hand-in-is-sent-again", "Quests/Engine/State/PendingHandIn.cs",
    'if (!active) return PendingAction.Clear;', '',
    ["state"], ["a finished hand-in clears the note, and does not send the token a second time", "the server had finished it before the connection died"])
mut("saved-note-never-resent", "Quests/Engine/State/PendingHandIn.cs",
    'return string.Equals(token, sentThisSession, StringComparison.Ordinal) ? PendingAction.None : PendingAction.Resend;', 'return PendingAction.None;',
    ["state"], ["a note from an earlier session, the quest still open: send the token again"])
mut("sent-again-at-every-journal", "Quests/Engine/State/PendingHandIn.cs",
    'return string.Equals(token, sentThisSession, StringComparison.Ordinal) ? PendingAction.None : PendingAction.Resend;', 'return PendingAction.Resend;',
    ["state"], ["sent in this session and the quest is still open: the answer is on its way"])



# ---- ADDED HERE (2026-12-13), not in the old mod: the milestones after the engine (the server's rules, the channel, the pack). Each takes one
# fix out of the shipping code and names the offline check (its id, as the rig prints it: "FAIL  C17  ...") that must then fail.
mut("owner-check-removed", "Quests/Server/QuestRules.cs",
    'if (peerUid == 0 || zdoOwner != peerUid || playerId == 0) return 0;', 'if (peerUid == 0 || playerId == 0) return 0;',
    ["serve"], ["FAIL  V7  "])
mut("server-reads-a-protocol-1-frame", "Quests/Server/QuestChannel.cs",
    'if (protocol != QuestRules.Protocol)\n                {\n                    result.Status = RequestStatus.WrongProtocol;', 'if (false)\n                {\n                    result.Status = RequestStatus.WrongProtocol;',
    ["channel"], ["FAIL  C17  "])
mut("request-budget-not-counted", "Quests/Server/QuestChannel.cs",
    'if (counted && !_budget.Allow(player)) { result.Status = RequestStatus.OverBudget; return result; }', '',
    ["channel"], ["FAIL  C21  "])
mut("reward-resent-at-every-pump", "Quests/Server/QuestChannel.cs",
    'now - sent.GrantsAt >= ResendSeconds', 'true',
    ["channel"], ["FAIL  C11  "])
mut("take-request-never-resent", "Quests/Server/QuestChannel.cs",
    ' || now - sent.TakeAt >= ResendSeconds)', ')',
    ["channel"], ["FAIL  C14  "])
mut("unapplied-reward-acknowledged", "Quests/Server/QuestChannel.cs",
    'if (ok && !string.IsNullOrEmpty(g.Id)) applied.Add(g.Id);', 'if (!string.IsNullOrEmpty(g.Id)) applied.Add(g.Id);',
    ["channel"], ["FAIL  C27  "])
mut("refusal-reason-not-cut-on-the-client", "Quests/Server/QuestChannel.cs",
    'if (reason != null && reason.Length > QuestRules.MaxReasonChars) reason = reason.Substring(0, QuestRules.MaxReasonChars);', '',
    ["channel"], ["FAIL  C28  "])
mut("pack-room-never-checked", "Quests/Client/PackPlan.cs",
    'if (newStacks > free) return Fail(plan, PackProblem.NoRoom, g.Name, 0, g.Count);', '',
    ["pack"], ["FAIL  P16  "])
mut("keep-line-takes-the-item", "Quests/Client/PackPlan.cs",
    'if (t == null || t.Keep || t.Count <= 0) continue;', 'if (t == null || t.Count <= 0) continue;',
    ["pack"], ["FAIL  P8  "])

# ---- ADDED HERE (2026-12-14): the guards of the milestones after the channel and the pack (kills, givers, the treasure maps, the starter and the names).
# The check ids are the offline rig's own ("FAIL  X6  "); each mutation names every check that must fail for the mutation to count as killed.

# kills (Quests/Server/KillRules.cs: who is credited, decided by the server)
mut("kill-near-players-loop-removed", "Quests/Server/KillRules.cs",
    '''            foreach (PlayerView p in _world.Online())
                if (p != null && !string.IsNullOrEmpty(p.Key) && !cs.Credited.Contains(p.Key) && !candidates.Contains(p.Key)) candidates.Add(p.Key);
''', '',
    ["kills"], ["FAIL  X1  ", "FAIL  X21  "])
mut("kill-radius-removed-on-the-server", "Quests/Server/KillRules.cs",
    'c.Site, lim.Range, KillRules.PartyRangeMeters);', 'c.Site, float.MaxValue, KillRules.PartyRangeMeters);',
    ["kills"], ["FAIL  X1  ", "FAIL  X13  ", "FAIL  X21  "])
mut("kill-reporter-400m-rule-removed", "Quests/Server/KillRules.cs",
    'if (!owns && !near) return Refuse("the reporter neither owns the creature nor is near it");', '',
    ["kills"], ["FAIL  X6  "])
mut("kill-counted-while-alive", "Quests/Server/KillRules.cs",
    'if (c.Gone)\n            {\n                if (cs.Waiting) { cs.Waiting = false; _waiting--; }', 'if (true)\n            {\n                if (cs.Waiting) { cs.Waiting = false; _waiting--; }',
    ["kills"], ["FAIL  X3  ", "FAIL  X5  "])

# givers (Quests/Server)
mut("giver-reach-not-checked", "Quests/Server/EngineQuestBook.cs",
    'if (v == ReachVerdict.Ok) return true;', 'return true;',
    ["givers"], ["FAIL  N10  ", "FAIL  N11  "])
mut("client-registration-accepted", "Quests/Server/QuestChannel.cs",
    'result.Accepted = QuestRules.Apply(book, player, kind, id, arg);', 'result.Accepted = QuestRules.Apply(book, player, kind, id, arg);\n                        GiverHub.Instance.Givers.Register("client " + player, () => "[" + id + "]", null);',
    ["givers"], ["FAIL  N19  "])
# UNMAPPED MEANS EVERYWHERE (2026-12-14). The old mutation of this name made an unmapped set offered; the rule is the other way round now (an unmapped set is OPEN to every
# giver of its jobs), so this one puts the OLD rule back: an unmapped set offered by NO giver.
mut("unmapped-set-offered", "Quests/Server/QuestSets.cs",
    'if (!mapped.Contains(s)) open.Add(s);', 'if (false) open.Add(s);',
    ["givers"], ["FAIL  N3  ", "FAIL  N6  ", "FAIL  N28  "])
mut("mapped-set-not-narrowed", "Quests/Server/QuestSets.cs",
    'if (!mapped.Contains(s)) open.Add(s);', 'open.Add(s);',
    ["givers"], ["FAIL  N3  ", "FAIL  N6  ", "FAIL  N29  ", "FAIL  N30  ", "FAIL  N34  "])
mut("open-set-ignores-the-job", "Quests/Engine/Model/ObjectiveDef.cs",
    'if (npc == null || !string.Equals(npc.Role ?? "", Role, StringComparison.OrdinalIgnoreCase)) return false;',
    'if (npc == null || !(string.Equals(npc.Role ?? "", Role, StringComparison.OrdinalIgnoreCase) || (npc.OpenSets != null && Town != null && npc.OpenSets.Contains(Town)))) return false;',
    ["givers"], ["FAIL  N28  ", "FAIL  N29  "])
mut("marked-object-not-open", "Quests/Engine/Rules/NpcDirectory.cs",
    'n.OpenSets = OpenSets();', 'n.OpenSets = null;',
    ["givers"], ["FAIL  N28  "])
# A marked object bound with NO town takes the set its place falls in (found in a real game, 2026-12-14): this one puts the old reading back, the bound object keeps its empty town.
mut("bound-giver-ignores-areas", "Quests/Engine/Rules/NpcDirectory.cs",
    'if (string.IsNullOrEmpty(b.Town) || b.Town == "-")', 'if (false)',
    ["givers"], ["FAIL  N36  ", "FAIL  N37  ", "FAIL  N40  "])
mut("registered-area-beats-file", "Quests/Server/QuestSets.cs",
    'if (byFile.Contains(spelling))', 'if (false)',
    ["givers"], ["FAIL  N34  "])
mut("areas-from-a-client", "Quests/Server/AreaRegistry.cs",
    'if (!isServer) return false;', '',
    ["givers"], ["FAIL  N32  "])
mut("bad-areas-clear-the-old", "Quests/Server/AreaRegistry.cs",
    'out string problem))\n            {', 'out string problem))\n            {\n                _by.Remove(owner); _order.Remove(owner); _signature.Remove(owner); Rebuild();',
    ["givers"], ["FAIL  N33  "])
mut("areas-add-instead-of-replace", "Quests/Server/AreaRegistry.cs",
    '_by[owner] = list;', 'if (_by.TryGetValue(owner, out List<RegisteredArea> oldList)) list.InsertRange(0, oldList);\n            _by[owner] = list;',
    ["givers"], ["FAIL  N31  "])
mut("areas-feature-word-missing", "QuestingQuestAPI.cs",
    ' || feature == "areas";', ';',
    ["givers"], ["FAIL  A2  ", "FAIL  N32  "])
mut("outside-coin-ceiling-ignored", "Quests/Server/OutsideQuests.cs",
    'if (coins > ceiling) diags.Error(', 'if (false) diags.Error(',
    ["givers"], ["FAIL  N22  ", "FAIL  N23  "])
mut("outside-id-prefix-not-checked", "Quests/Server/OutsideQuests.cs",
    'if (mine.Length > 0 && !q.Id.StartsWith(mine, StringComparison.Ordinal))', 'if (false)',
    ["givers"], ["FAIL  N22  "])

# the treasure maps (Quests/Treasure)
mut("map-read-by-any-holder", "Quests/Treasure/TreasureBook.cs",
    'if (m.Level != level || !string.Equals(m.Holder, player, StringComparison.Ordinal)) continue;', 'if (m.Level != level) continue;',
    ["treasure"], ["FAIL  Z25  ", "FAIL  Z32  "])
mut("dig-distance-ignored", "Quests/Treasure/TreasureBook.cs",
    'if (Flat(here.X, here.Z, map.X, map.Z) > limit || Flat(hitX', 'if (Flat(hitX',
    ["treasure"], ["FAIL  Z39  "])   # Z31's far case is also refused by the 10 m reach of a blow from the digger, so Z39 (a digger 9 m off with the blow 1 m from him) is the check that sees this rule alone
mut("chest-opened-by-anyone", "Quests/Treasure/TreasureBook.cs",
    'if (!MayOpen(chest, player)) { result.Key = TreasureRules.KeyNotYours; return result; }', '',
    ["treasure"], ["FAIL  Z42  "])
mut("chest-pays-twice", "Quests/Treasure/TreasureBook.cs",
    'if (chest == null || chest.Opened) { result.Key = TreasureRules.KeyGone; return result; }', 'if (chest == null) { result.Key = TreasureRules.KeyGone; return result; }',
    ["treasure"], ["FAIL  Z41  "])
mut("swamp-dry-margin-for-every-level", "Quests/Treasure/TreasureSpots.cs",
    'float floor = water + (swamp ? limits.SwampDryMargin : limits.DryMargin);', 'float floor = water + limits.SwampDryMargin;',
    ["treasure"], ["FAIL  Z64  "])
mut("guardians-placed-in-water", "Quests/Treasure/TreasureSpots.cs",
    'float floor = water + margin;', 'float floor = float.MinValue;',
    ["treasure"], ["FAIL  Z66  "])

# the buried chest (owner, 2026-12-14: there at once, set into the ground, guardians after two seconds; the old rise mutations did not exist, so none is dropped)
mut("chest-refused-for-a-while-after-the-dig", "Quests/Treasure/TreasureBook.cs",
    'if (at == null || Flat(at.Value.X, at.Value.Z, chest.X, chest.Z) > OpenReach) { result.Key = TreasureRules.KeyChestFar; return result; }',
    'if (at == null || Flat(at.Value.X, at.Value.Z, chest.X, chest.Z) > OpenReach) { result.Key = TreasureRules.KeyChestFar; return result; } if (now - chest.RaisedAt < 8.0) { result.Key = TreasureRules.KeyGuarded; return result; }',
    ["treasure"], ["FAIL  Z69  ", "FAIL  Z71  "])   # the old eight-second wait put back (under another key, which the old rise key no longer exists to be)
mut("guardians-after-eight-seconds", "Quests/Treasure/TreasureRules.cs",
    'internal const double GuardianDelaySeconds = 2.0;', 'internal const double GuardianDelaySeconds = 8.0;',
    ["treasure"], ["FAIL  Z72  "])
mut("chest-set-on-the-ground-not-in-it", "Quests/Treasure/TreasureGround.cs",
    'internal static float ChestFootHeight(float ground) => ground - ChestSunkMetres;', 'internal static float ChestFootHeight(float ground) => ground;',
    ["treasure"], ["FAIL  Z68  "])
mut("chest-buried-out-of-sight", "Quests/Treasure/TreasureGround.cs",
    'internal const float ChestSunkMetres = 0.40f;', 'internal const float ChestSunkMetres = 1.5f;',
    ["treasure"], ["FAIL  Z68  "])   # the prefab's own root offset (-1.5 m) hides the 0.79 m chest wholly: the check wants about half the body
mut("chest-stands-upright", "Quests/Treasure/TreasureGround.cs",
    'internal const float ChestLeanDegrees = 15.6f;', 'internal const float ChestLeanDegrees = 0f;',
    ["treasure"], ["FAIL  Z68  "])

# the starter and the names (G4 reads the built DLL for every Ultima-derived name the owner took out, d05)
mut("borrowed-map-name-ships", "Localization/English/English.Treasure.cs",
    '{ "qst_tr_map_0", "Meadows Treasure Map" }', '{ "qst_tr_map_0", "Plainly Drawn Treasure Map" }',
    ["names"], ["FAIL  G4  "])
mut("borrowed-starter-name-ships", "Quests/Server/StarterQuests/first-steps.json",
    '"name": "The Herald",', '"name": "Gwen the Crier",',
    ["names"], ["FAIL  G4  "])


def by_id(mid):
    for m in M:
        if m["id"] == mid:
            return m
    return None


def read(path):
    with open(path, encoding="utf-8", newline="") as fh:
        return fh.read()


def apply(root, mid):
    m = by_id(mid)
    if m is None:
        print("no such mutation: " + mid)
        return 2
    staged = {}
    for (file, old, new) in m["edits"]:
        path = os.path.join(root, *file.split("/"))
        if not os.path.isfile(path):
            print("the file " + file + " does not exist any more")
            return 3
        text = staged[path] if path in staged else read(path)
        if "\r\n" in text:   # the anchors are written with \n
            old, new = old.replace("\n", "\r\n"), new.replace("\n", "\r\n")
        n = text.count(old)
        if n != 1:
            print("the text to replace occurs " + str(n) + " times in " + file + " (it must occur once): the code has moved")
            return 3
        staged[path] = text.replace(old, new)
    for path, text in staged.items():   # written only when every edit found its place
        with open(path, "w", encoding="utf-8", newline="") as fh:
            fh.write(text)
    return 0


def main(argv):
    if len(argv) >= 2 and argv[1] == "list":
        for m in M:
            print(m["id"] + "\t" + str(len(m["expect"])))
        return 0
    if len(argv) == 3 and argv[1] in ("expect", "files"):
        m = by_id(argv[2])
        if m is None:
            print("no such mutation: " + argv[2])
            return 2
        for line in (m["expect"] if argv[1] == "expect" else sorted(set(e[0] for e in m["edits"]))):
            print(line)
        return 0
    if len(argv) == 4 and argv[1] == "apply":
        return apply(argv[2], argv[3])
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
