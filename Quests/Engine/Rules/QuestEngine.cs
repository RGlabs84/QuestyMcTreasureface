// Came from VALtimaOnline, Quests/Core/Rules/QuestEngine.cs.
// Changed: namespace; and (2026-12-13, 9L) the player-visible English is engine tokens now (EngineText, Localization/English/English.Engine.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QuestMod.Quests.Engine
{
    internal sealed class EngineOptions
    {
        /// <summary>The most quests a character can have active at once.</summary>
        internal int MaxActive = 10;

        /// <summary>How long a hand-in that was started can still be confirmed (a confirmation lost to a disconnect arrives at the next join).</summary>
        internal int TokenGraceSeconds = 600;

        /// <summary>What a giver with nothing to offer says (the giver's own `nothing_text` overrides it). Our own words. A TOKEN
        /// (EngineText), drawn in the player's language by the client; a server that sets its own plain words here sends them as they are.</summary>
        internal string NothingText = "qst_eng_nothing";
    }

    // THE QUEST RULES, FOR ONE WORLD: the catalog, the store, the clock. Every operation takes a character's record and changes it, then says what
    // happened as an Outcome (notices, a changed journal, grants to send, a hand-in to run on the client). Nothing here knows about Valheim, peers
    // or messages, so every rule can be tested alone. The server (Quests/Game/QuestServer.cs) decides WHO may ask, from where; this decides what
    // the answer is.
    internal sealed class QuestEngine
    {
        private const int MaxActionDepth = 4;

        internal Catalog Catalog;
        internal readonly QuestStore Store;
        internal readonly IClock Clock;
        internal readonly IRandom Random;
        internal readonly EngineOptions Options;

        internal QuestEngine(Catalog catalog, QuestStore store, IClock clock, IRandom random, EngineOptions options)
        {
            Catalog = catalog ?? Catalog.Empty;
            Store = store;
            Clock = clock ?? SystemClock.Instance;
            Random = random ?? new SystemRandom();
            Options = options ?? new EngineOptions();
        }

        // ---- the dialog -----------------------------------------------------------------------------------------------------------------

        // What this NPC shows this character, in this order: a quest in progress with them (report back first), then what they can offer; a quest
        // that is locked or waiting is listed with the reason; and with nothing at all, the giver's "nothing for you" line.
        internal DialogState BuildDialog(CharacterRecord c, NpcInfo npc, IFacts facts)
        {
            DateTime now = Clock.UtcNow;
            var dialog = new DialogState { NpcId = npc.Id ?? "", NpcName = npc.Name ?? "", NpcRole = npc.Role ?? "", NpcTown = npc.Town ?? "" };
            List<GiverDef> givers = Catalog.GiversMatching(npc);

            var report = new List<DialogEntry>();
            var progress = new List<DialogEntry>();
            var offers = new List<DialogEntry>();
            var locked = new List<DialogEntry>();
            var cooldown = new List<DialogEntry>();
            var added = new HashSet<string>(StringComparer.Ordinal);

            foreach (ActiveQuest a in OrderedActive(c))
            {
                QuestDef q = Catalog.Find(a.Id);
                if (q == null || !q.Enabled) continue;
                bool takesIn = Catalog.TakesInAt(q, npc);
                if (!takesIn && !Catalog.OffersFrom(q, npc)) continue;
                added.Add(q.Id);
                var entry = NewEntry(q, takesIn && a.Ready ? EntryState.Report : EntryState.Progress);
                (takesIn && a.Ready ? report : progress).Add(entry);
            }

            // random-mode givers show one eligible quest per talk, and nothing locked
            var randomPool = new List<QuestDef>();
            foreach (QuestDef q in Catalog.Quests)
            {
                if (added.Contains(q.Id) || !Catalog.OffersFrom(q, npc)) continue;
                OfferView view = Eligibility.Check(Catalog, q, c, facts, now);
                bool random = IsRandomOnly(q, npc);
                switch (view.State)
                {
                    case OfferState.Offer:
                        if (random) randomPool.Add(q);
                        else
                        {
                            offers.Add(NewEntry(q, EntryState.Offer));
                            added.Add(q.Id);
                        }
                        break;
                    case OfferState.Locked:
                        if (random) break;
                        var le = NewEntry(q, EntryState.Locked);
                        le.Reason = view.Reason ?? "";
                        locked.Add(le);
                        added.Add(q.Id);
                        break;
                    case OfferState.Cooldown:
                        if (random) break;
                        var ce = NewEntry(q, EntryState.Cooldown);
                        ce.SecondsLeft = view.SecondsLeft;
                        cooldown.Add(ce);
                        added.Add(q.Id);
                        break;
                }
            }
            if (randomPool.Count > 0)
            {
                QuestDef pick = randomPool[Random.Next(randomPool.Count)];
                offers.Add(NewEntry(pick, EntryState.Offer));
                added.Add(pick.Id);
            }

            // a next quest waiting for this NPC (the chain offer), even when its own giver is somebody else
            foreach (ChainOffer offer in c.ChainOffers)
            {
                if (added.Contains(offer.QuestId)) continue;
                QuestDef q = Catalog.Find(offer.QuestId);
                if (q == null || !q.Enabled) continue;
                bool here = !string.IsNullOrEmpty(offer.AtGiver) ? Catalog.NpcMatchesAny(npc, new[] { offer.AtGiver }) : Catalog.OffersFrom(q, npc);
                if (!here) continue;
                if (Eligibility.Check(Catalog, q, c, facts, now).State != OfferState.Offer) continue;
                offers.Add(NewEntry(q, EntryState.Offer));
                added.Add(q.Id);
            }

            dialog.Entries.AddRange(report);
            dialog.Entries.AddRange(progress);
            dialog.Entries.AddRange(offers);
            dialog.Entries.AddRange(locked);
            dialog.Entries.AddRange(cooldown);

            string nothing = null;
            foreach (GiverDef g in givers)
                if (!string.IsNullOrEmpty(g.NothingText)) nothing = g.NothingText;
            dialog.NothingText = dialog.Entries.Count == 0 ? (nothing ?? Options.NothingText) : "";
            return dialog;
        }

        // Every giver that offers this quest to this NPC is in random mode.
        private bool IsRandomOnly(QuestDef q, NpcInfo npc)
        {
            bool any = false;
            foreach (string id in q.GiverIds)
            {
                GiverDef g = Catalog.FindGiver(id);
                if (g == null || !g.Matches(npc)) continue;
                if (g.Offer != OfferMode.Random) return false;
                any = true;
            }
            return any;
        }

        private static DialogEntry NewEntry(QuestDef q, string state)
        {
            var e = new DialogEntry { QuestId = q.Id, State = state, Choices = RewardResolver.ChoiceCount(q) };
            if (q.Secret)
            {
                e.Title = q.Title;
                e.Text = state == EntryState.Offer ? q.Text.Offer : state == EntryState.Report ? q.Text.Complete ?? q.Text.Progress : q.Text.Progress;
            }
            return e;
        }

        // ---- requests -------------------------------------------------------------------------------------------------------------------

        // The player spoke with an NPC: talk objectives move on. The caller sends the dialog afterwards.
        internal Outcome Talk(CharacterRecord c, NpcInfo npc, IFacts facts)
        {
            var o = new Outcome();
            List<ProgressEvent> events = Progress.OnTalk(Catalog, c, npc);
            ReportProgress(c, events, o, facts);
            return o;
        }

        internal Outcome Accept(CharacterRecord c, string questId, NpcInfo npc, IFacts facts)
        {
            QuestDef q = Catalog.Find(questId);
            if (q == null || !q.Enabled) return Outcome.Deny("qst_eng_not_available");
            if (c.IsActive(q.Id)) return Outcome.Deny("qst_eng_have_it");

            if (npc == null) return Outcome.Deny("qst_eng_ask_giver");
            ChainOffer offer = c.FindOffer(q.Id);
            bool fromGiver = Catalog.OffersFrom(q, npc);
            bool fromHandoff = offer != null && (string.IsNullOrEmpty(offer.AtGiver) ? false : Catalog.NpcMatchesAny(npc, new[] { offer.AtGiver }));
            if (!fromGiver && !fromHandoff) return Outcome.Deny("qst_eng_not_giver");

            DateTime now = Clock.UtcNow;
            OfferView view = Eligibility.Check(Catalog, q, c, facts, now);
            switch (view.State)
            {
                case OfferState.Offer:
                    break;
                case OfferState.Cooldown:
                    return Outcome.Deny(EngineText.Make("qst_eng_wait", Arg.Secs(view.SecondsLeft)));
                case OfferState.Closed:
                    return Outcome.Deny("qst_eng_done_already");
                case OfferState.Active:
                    return Outcome.Deny("qst_eng_have_it");
                default:
                    return Outcome.Deny(string.IsNullOrEmpty(view.Reason) ? "qst_eng_not_yet" : view.Reason);
            }
            if (c.Active.Count >= Options.MaxActive) return Outcome.Deny(EngineText.Make(Options.MaxActive == 1 ? "qst_eng_too_many_one" : "qst_eng_too_many", Options.MaxActive));

            var result = new Outcome { JournalChanged = true, RefreshDialog = true };
            StartQuest(c, q, npc.Id, facts, result, 0, GiverShownName(npc));
            return result;
        }

        // The player turned a quest down. A chain offer stays with its NPC (a refused offer waits there).
        internal Outcome Decline(CharacterRecord c, string questId, NpcInfo npc)
        {
            return new Outcome { RefreshDialog = true };
        }

        internal Outcome Abandon(CharacterRecord c, string questId)
        {
            if (!c.Active.TryGetValue(questId ?? "", out ActiveQuest a)) return Outcome.Deny("qst_eng_not_on");
            var o = new Outcome { JournalChanged = true, RefreshDialog = true };
            RemoveActive(c, a);
            if (c.TurnIn != null && c.TurnIn.QuestId == a.Id) c.TurnIn = null;
            QuestDef q = Catalog.Find(a.Id);
            o.Say(NoticeKind.Abandoned, a.Id, "");
            if (q != null && q.Enabled)
            {
                var lines = new List<GrantLine>();
                RunActions(c, q.OnAbandon, o, lines, NoFacts.Instance, 0);
                MakeGrant(c, q.Id, lines, o);
            }
            return o;
        }

        // Step one of handing a quest in (or the whole of it, when no items move). A quest with items to hand in, or with items among its rewards, is
        // confirmed by the client first (the hand-in token): the items are taken only after every check, and the claim is refused when the reward
        // would not fit, ("your backpack is full").
        internal Outcome TurnIn(CharacterRecord c, string questId, NpcInfo npc, int choice, IFacts facts)
        {
            if (!c.Active.TryGetValue(questId ?? "", out ActiveQuest a)) return Outcome.Deny("qst_eng_not_on");
            QuestDef q = Catalog.Find(a.Id);
            if (q == null || !q.Enabled) return Outcome.Deny("qst_eng_not_available");
            if (npc == null || !Catalog.TakesInAt(q, npc)) return Outcome.Deny("qst_eng_not_takes_in");
            if (!a.Ready) return Outcome.Deny("qst_eng_unfinished");

            int choices = RewardResolver.ChoiceCount(q);
            if (choices > 0 && (choice < 0 || choice >= choices)) return Outcome.Deny("qst_eng_choose_first");

            bool needsClient = q.HasCollectObjective() || q.OffersItems();
            if (!needsClient)
            {
                var done = new Outcome { JournalChanged = true, RefreshDialog = true };
                CompleteQuest(c, q, a, choice, facts, done, 0);
                return done;
            }

            DateTime now = Clock.UtcNow;
            var token = new TurnInToken { Token = NewToken(), QuestId = q.Id, NpcId = npc.Id ?? "", IssuedUtc = now, Choice = choice };
            var request = new TakeRequest { Token = token.Token, QuestId = q.Id, NpcId = token.NpcId };
            foreach (ObjectiveDef obj in q.Objectives)
            {
                if (!obj.IsSettledAtTurnIn) continue;
                var line = new GrantLine { Kind = GrantKind.Item, Name = obj.Prefab, Count = obj.Need, Quality = obj.Quality ?? obj.MinQuality ?? 1, Keep = obj.Keep, Exact = obj.Quality != null };
                token.Takes.Add(line);
                request.Takes.Add(line);
            }
            foreach (GrantLine item in PossibleItems(q, choice)) request.MayGive.Add(item);
            c.TurnIn = token;
            return new Outcome { Take = request };
        }

        // Step three: the client says it took the items (or could not). A confirmation that comes late, after a disconnect, still counts within the
        // grace window, because the items are already gone from the player's inventory.
        internal Outcome Taken(CharacterRecord c, string tokenText, bool ok, string reason, IFacts facts)
        {
            TurnInToken t = c.TurnIn;
            if (t == null || !string.Equals(t.Token, tokenText, StringComparison.Ordinal)) return Outcome.Deny("qst_eng_handin_invalid");
            DateTime now = Clock.UtcNow;
            if ((now - t.IssuedUtc).TotalSeconds > Options.TokenGraceSeconds)
            {
                c.TurnIn = null;
                return Outcome.Deny("qst_eng_handin_late");
            }
            c.TurnIn = null;
            if (!ok) return Outcome.Deny(string.IsNullOrEmpty(reason) ? "qst_eng_handin_failed" : reason);

            if (!c.Active.TryGetValue(t.QuestId, out ActiveQuest a)) return Outcome.Deny("qst_eng_no_longer_on");
            QuestDef q = Catalog.Find(a.Id);
            if (q == null || !q.Enabled) return Outcome.Deny("qst_eng_not_available");
            var done = new Outcome { JournalChanged = true, RefreshDialog = true };
            CompleteQuest(c, q, a, t.Choice, facts, done, 0);
            return done;
        }

        // One credited kill, for one character.
        internal Outcome Kill(CharacterRecord c, string prefab, int stars, IFacts facts)
        {
            var o = new Outcome();
            ReportProgress(c, Progress.OnKill(Catalog, c, prefab, stars), o, facts);
            return o;
        }

        // Another mod's report on its own task (QuestingQuestAPI.ReportProgress). The caller has already checked WHO may report it; this moves the count.
        internal Outcome Outside(CharacterRecord c, string questId, string objectiveId, int amount, IFacts facts)
        {
            var o = new Outcome();
            ProgressEvent e = Progress.OnOutside(Catalog, c, questId, objectiveId, amount);
            if (e == null) return Outcome.Deny("qst_eng_not_on");
            ReportProgress(c, new List<ProgressEvent> { e }, o, facts);
            return o;
        }

        // The grants the client says it applied: they leave the ledger.
        internal Outcome Ack(CharacterRecord c, IEnumerable<string> ids)
        {
            var o = new Outcome();
            o.AckedIds.AddRange(GrantLedger.Ack(c, ids));
            return o;
        }

        // Time limits that ran out, and hand-ins that were never confirmed.
        internal Outcome Tick(CharacterRecord c, IFacts facts)
        {
            var o = new Outcome();
            DateTime now = Clock.UtcNow;
            if (c.TurnIn != null && (now - c.TurnIn.IssuedUtc).TotalSeconds > Options.TokenGraceSeconds) c.TurnIn = null;

            List<ActiveQuest> expired = null;
            foreach (ActiveQuest a in c.Active.Values)
                if (a.ExpiresUtc != null && a.ExpiresUtc.Value <= now)
                    (expired ?? (expired = new List<ActiveQuest>())).Add(a);
            if (expired == null) return o;

            foreach (ActiveQuest a in expired)
            {
                RemoveActive(c, a);
                if (c.TurnIn != null && c.TurnIn.QuestId == a.Id) c.TurnIn = null;
                o.JournalChanged = true;
                o.RefreshDialog = true;
                o.Say(NoticeKind.Failed, a.Id, "");
                QuestDef q = Catalog.Find(a.Id);
                if (q != null && q.Enabled)
                {
                    var lines = new List<GrantLine>();
                    RunActions(c, q.OnFail, o, lines, facts, 0);
                    MakeGrant(c, q.Id, lines, o);
                }
            }
            return o;
        }

        // The first time a character spawns in a session: the quests that start by themselves (the offer regions).
        internal Outcome AutoAcceptFirstSpawn(CharacterRecord c, IFacts facts)
        {
            var o = new Outcome();
            DateTime now = Clock.UtcNow;
            foreach (QuestDef q in Catalog.Quests)
            {
                if (q.AutoAccept != AutoAccept.FirstSpawn || !q.Enabled) continue;
                if (c.Active.Count >= Options.MaxActive) break;
                if (Eligibility.Check(Catalog, q, c, facts, now).State != OfferState.Offer) continue;
                StartQuest(c, q, "", facts, o, 0);
                o.JournalChanged = true;
                o.RefreshDialog = true;
            }
            return o;
        }

        // The player's tracked quest (the tracker's three lines).
        internal Outcome Track(CharacterRecord c, string questId, bool on)
        {
            if (on)
            {
                if (!c.IsActive(questId ?? "")) return Outcome.Deny("qst_eng_not_on");
                c.Tracked = questId;
            }
            else if (c.Tracked == questId) c.Tracked = null;
            return new Outcome { JournalChanged = true };
        }

        // ---- starting and finishing -----------------------------------------------------------------------------------------------------

        // The name to remember for the NPC who gave a quest: its name (what the dialog showed), else its role; "" when it has neither (a name that is only the NPC's id is no name).
        private static string GiverShownName(NpcInfo npc)
        {
            if (npc == null) return "";
            if (IsName(npc.Name, npc.Id)) return npc.Name;
            return IsName(npc.Role, npc.Id) ? npc.Role : "";
        }

        // Words a player can read, as opposed to nothing or the id the words were made from.
        private static bool IsName(string name, string id) => !string.IsNullOrWhiteSpace(name) && !string.Equals(name.Trim(), (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        private void StartQuest(CharacterRecord c, QuestDef q, string npcId, IFacts facts, Outcome o, int depth, string npcName = "")
        {
            DateTime now = Clock.UtcNow;
            var a = new ActiveQuest
            {
                Id = q.Id,
                Version = q.Version,
                Title = q.Title,
                AcceptedUtc = now,
                GiverNpc = npcId ?? "",
                GiverName = npcName ?? "",
                ExpiresUtc = q.TimeLimitSeconds > 0 ? now.AddSeconds(q.TimeLimitSeconds) : (DateTime?)null
            };
            foreach (ObjectiveDef obj in q.Objectives)
                if (!obj.IsSettledAtTurnIn) a.Objectives[obj.Id] = 0;
            a.Ready = Progress.ComputeReady(q, a);
            c.Active[q.Id] = a;
            c.ChainOffers.RemoveAll(x => x.QuestId == q.Id);
            if (c.Tracked == null) c.Tracked = q.Id;
            o.Say(NoticeKind.Accepted, q.Id, "");
            o.JournalChanged = true;

            var lines = new List<GrantLine>();
            RunActions(c, q.OnAccept, o, lines, facts, depth);
            MakeGrant(c, q.Id, lines, o);

            if (a.Ready && q.AutoComplete && !q.HasCollectObjective() && c.Active.ContainsKey(q.Id))
            {
                o.Say(NoticeKind.Ready, q.Id, "");
                CompleteQuest(c, q, a, 0, facts, o, depth);
            }
        }

        private void CompleteQuest(CharacterRecord c, QuestDef q, ActiveQuest a, int choice, IFacts facts, Outcome o, int depth)
        {
            DateTime now = Clock.UtcNow;
            RemoveActive(c, a);

            if (!c.Done.TryGetValue(q.Id, out DoneRecord d))
            {
                d = new DoneRecord { FirstUtc = now };
                c.Done[q.Id] = d;
            }
            d.Count++;
            d.LastUtc = now;
            d.NextUtc = Repeats.NextAvailable(q, now);

            ResolvedRewards rewards = RewardResolver.Resolve(q.Rewards, Random, choice);
            foreach (string flag in rewards.Flags) c.Flags.Add(flag);
            var lines = new List<GrantLine>(rewards.Lines);
            o.Say(NoticeKind.Completed, q.Id, q.Text.Complete ?? "");
            o.JournalChanged = true;
            o.RefreshDialog = true;

            RunActions(c, q.OnComplete, o, lines, facts, depth);
            MakeGrant(c, q.Id, lines, o);
            HandOver(c, q, facts, o, depth);
        }

        // The next quest: the quest that follows is offered at once by the NPC who just took this one in (or given outright, or not at all).
        private void HandOver(CharacterRecord c, QuestDef q, IFacts facts, Outcome o, int depth)
        {
            if (q.NextId == null || q.Handoff == Handoff.None) return;
            QuestDef next = Catalog.Find(q.NextId);
            if (next == null || !next.Enabled || c.IsActive(next.Id)) return;
            if (Eligibility.Check(Catalog, next, c, facts, Clock.UtcNow).State != OfferState.Offer) return;

            if (q.Handoff == Handoff.Auto)
            {
                if (c.Active.Count >= Options.MaxActive) return;
                StartQuest(c, next, "", facts, o, depth + 1);
                return;
            }
            if (c.FindOffer(next.Id) != null) return;
            IReadOnlyList<string> takers = q.EffectiveTurnIn();
            c.ChainOffers.Add(new ChainOffer { QuestId = next.Id, AtGiver = takers.Count > 0 ? takers[0] : null });
        }

        private void RemoveActive(CharacterRecord c, ActiveQuest a)
        {
            c.Active.Remove(a.Id);
            if (c.Tracked == a.Id)
            {
                c.Tracked = null;
                foreach (ActiveQuest other in OrderedActive(c))
                {
                    c.Tracked = other.Id;
                    break;
                }
            }
        }

        private void MakeGrant(CharacterRecord c, string questId, List<GrantLine> lines, Outcome o)
        {
            if (lines.Count == 0) return;
            GrantLedger.Create(c, questId, lines, Clock.UtcNow);
            o.GrantsChanged = true;
        }

        private void ReportProgress(CharacterRecord c, List<ProgressEvent> events, Outcome o, IFacts facts)
        {
            foreach (ProgressEvent e in events)
            {
                o.JournalChanged = true;
                o.Notices.Add(new Notice { Kind = NoticeKind.Progress, QuestId = e.QuestId, ObjectiveId = e.ObjectiveId, Have = e.Have, Need = e.Need });
                if (!e.NowReady) continue;
                o.Say(NoticeKind.Ready, e.QuestId, "");
                o.RefreshDialog = true;
                QuestDef q = Catalog.Find(e.QuestId);
                if (q != null && q.AutoComplete && !q.HasCollectObjective() && c.Active.TryGetValue(q.Id, out ActiveQuest a))
                    CompleteQuest(c, q, a, 0, facts, o, 0);
            }
        }

        // ---- actions --------------------------------------------------------------------------------------------------------------------

        // State changes happen here and now; anything that must touch the player's own game (a message, a key, an item) becomes a line of the grant.
        private void RunActions(CharacterRecord c, List<ActionDef> actions, Outcome o, List<GrantLine> lines, IFacts facts, int depth)
        {
            if (depth > MaxActionDepth)
            {
                o.Log.Add("quest actions nested too deep: stopped");
                return;
            }
            foreach (ActionDef a in actions)
            {
                if (!a.IsActive) continue;
                switch (a.Kind)
                {
                    case ActionKind.Message:
                        lines.Add(new GrantLine { Kind = GrantKind.Message, Name = a.Text });
                        break;
                    case ActionKind.Notice:
                        o.Say(NoticeKind.Info, null, a.Text);
                        break;
                    case ActionKind.SetFlag:
                        c.Flags.Add(a.Text);
                        break;
                    case ActionKind.ClearFlag:
                        c.Flags.Remove(a.Text);
                        break;
                    case ActionKind.PlayerKeyAdd:
                        lines.Add(new GrantLine { Kind = GrantKind.KeyAdd, Name = a.Text });
                        break;
                    case ActionKind.PlayerKeyRemove:
                        lines.Add(new GrantLine { Kind = GrantKind.KeyRemove, Name = a.Text });
                        break;
                    case ActionKind.GiveItem:
                        lines.Add(new GrantLine { Kind = GrantKind.Item, Name = a.Prefab, Count = Math.Max(1, a.Count) });
                        break;
                    case ActionKind.GiveQuest:
                        GiveQuest(c, a, facts, o, depth);
                        break;
                    case ActionKind.CompleteQuest:
                        if (c.Active.TryGetValue(a.Text, out ActiveQuest target))
                        {
                            QuestDef tq = Catalog.Find(a.Text);
                            if (tq != null && tq.Enabled) CompleteQuest(c, tq, target, 0, facts, o, depth + 1);
                        }
                        break;
                    case ActionKind.AbandonQuest:
                        if (c.Active.TryGetValue(a.Text, out ActiveQuest gone))
                        {
                            RemoveActive(c, gone);
                            o.JournalChanged = true;
                            o.Say(NoticeKind.Abandoned, gone.Id, "");
                        }
                        break;
                }
            }
        }

        // `give_quest` respects the target's own gates; `force: true` skips them (content only an admin writes).
        private void GiveQuest(CharacterRecord c, ActionDef a, IFacts facts, Outcome o, int depth)
        {
            QuestDef q = Catalog.Find(a.Text);
            if (q == null || !q.Enabled || c.IsActive(q.Id)) return;
            if (!a.Force && Eligibility.Check(Catalog, q, c, facts, Clock.UtcNow).State != OfferState.Offer) return;
            if (c.Active.Count >= Options.MaxActive) return;
            StartQuest(c, q, "", facts, o, depth + 1);
        }

        // ---- the hand-in's items --------------------------------------------------------------------------------------------------------

        // Every item the reward might include, for the client's room check: the chosen option for a choose_one, every option for a random_one.
        private static List<GrantLine> PossibleItems(QuestDef q, int choice)
        {
            var list = new List<GrantLine>();
            foreach (RewardDef r in q.Rewards) AddPossible(r, choice, list);
            return list;
        }

        private static void AddPossible(RewardDef r, int choice, List<GrantLine> into)
        {
            switch (r.Kind)
            {
                case RewardKind.Item:
                    into.Add(new GrantLine { Kind = GrantKind.Item, Name = r.Prefab, Count = Math.Max(1, r.Count), Quality = Math.Max(1, r.Quality) });
                    break;
                case RewardKind.RandomOne:
                    foreach (RewardDef o in r.Options) AddPossible(o, choice, into);
                    break;
                case RewardKind.ChooseOne:
                    if (choice >= 0 && choice < r.Options.Count) AddPossible(r.Options[choice], choice, into);
                    break;
            }
        }

        private string NewToken()
        {
            // CHANGED from VALtimaOnline's (2026-12-13): 16 bytes from the system's cryptographic generator, not 8 hex digits from the
            // engine's dice (System.Random, seeded from the clock and predictable to anyone who has seen a few tokens). What a token
            // guards was already small: only its own player's connection, once, within the grace window, for a quest the server judged
            // ready. Belt and braces, not a hole closed.
            var bytes = new byte[16];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var sb = new StringBuilder("t-", 34);
            foreach (byte b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static List<ActiveQuest> OrderedActive(CharacterRecord c)
        {
            var list = new List<ActiveQuest>(c.Active.Values);
            list.Sort((x, y) =>
            {
                int d = x.AcceptedUtc.CompareTo(y.AcceptedUtc);
                return d != 0 ? d : string.CompareOrdinal(x.Id, y.Id);
            });
            return list;
        }

        // ---- the journal ----------------------------------------------------------------------------------------------------------------

        // WHO TO SAY GAVE A QUEST, in words (2026-12-14: the journal showed "meadowstead.huntmaster" where the dialog showed "Brann the Huntmaster"). In order: the NPC's name from the
        // directory now (what the dialog shows); the name kept when the quest was taken (the person may be gone from the directory since); the quest files' giver for it (its name, else
        // its role); nothing. NEVER the id: a name that is just the id is no name. The empty answer is drawn by the client as a neutral word.
        private string JournalGiverName(ActiveQuest a, QuestDef q, bool live, Func<string, string> npcName)
        {
            if (string.IsNullOrEmpty(a.GiverNpc)) return live ? Catalog.GiverLabel(q.GiverIds) : "";
            string now = npcName != null ? npcName(a.GiverNpc) : "";
            if (IsName(now, a.GiverNpc)) return now;
            if (IsName(a.GiverName, a.GiverNpc)) return a.GiverName;
            return live ? Catalog.GiverLabel(q.GiverIds) : "";
        }

        // What the character's quest log holds, for the journal message. `npcName` turns an NPC id into the name to show (the server's NPC list).
        internal JournalState BuildJournal(CharacterRecord c, Func<string, string> npcName)
        {
            DateTime now = Clock.UtcNow;
            var j = new JournalState { CatalogRev = Catalog.Revision ?? "", Tracked = c.Tracked ?? "", MaxActive = Options.MaxActive };

            foreach (ActiveQuest a in OrderedActive(c))
            {
                QuestDef q = Catalog.Find(a.Id);
                bool live = q != null && q.Enabled;
                var jq = new JournalQuest
                {
                    Id = a.Id,
                    Version = a.Version,
                    State = !live ? JournalStates.Retired : a.Ready ? JournalStates.Ready : JournalStates.Active,
                    Title = live ? q.Title : a.Title ?? a.Id,
                    GiverNpc = a.GiverNpc ?? "",
                    GiverName = JournalGiverName(a, q, live, npcName),
                    TurnInName = live ? Catalog.GiverNames(q.EffectiveTurnIn()) : "",
                    TurnInHint = live ? q.TurnInHint ?? "" : "",
                    TimeLeftSeconds = a.ExpiresUtc == null ? -1 : Math.Max(0, (int)Math.Ceiling((a.ExpiresUtc.Value - now).TotalSeconds))
                };
                if (live)
                {
                    foreach (ObjectiveDef obj in q.Objectives)
                        jq.Objectives.Add(new KeyValuePair<string, int>(obj.Id, obj.IsSettledAtTurnIn ? 0 : a.Counter(obj.Id)));
                }
                else
                {
                    foreach (var kv in a.Objectives) jq.Objectives.Add(kv);
                }
                j.Active.Add(jq);
            }

            var ids = new List<string>(c.Done.Keys);
            ids.Sort(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                DoneRecord d = c.Done[id];
                if (d.Count <= 0) continue;
                var jd = new JournalDone { Id = id, Times = d.Count };
                QuestDef q = Catalog.Find(id);
                if (q != null && Repeats.StateOf(q, d, now, out int left) == RepeatState.Waiting) jd.CooldownSeconds = left;
                j.Done.Add(jd);
            }
            return j;
        }

        // ---- markers --------------------------------------------------------------------------------------------------------------------

        // What each NPC should show this character above its head: "ready" (a quest to hand in here), "offer" (something to take here), or "progress"
        // (a quest from here is under way). NPCs with nothing are left out.
        internal List<MarkerEntry> MarkersFor(CharacterRecord c, IEnumerable<NpcInfo> npcs, IFacts facts)
        {
            var list = new List<MarkerEntry>();
            DateTime now = Clock.UtcNow;
            foreach (NpcInfo npc in npcs)
            {
                if (npc == null || string.IsNullOrEmpty(npc.Id) || Catalog.GiversMatching(npc).Count == 0) continue;
                string marker = null;
                foreach (ActiveQuest a in c.Active.Values)
                {
                    QuestDef q = Catalog.Find(a.Id);
                    if (q == null || !q.Enabled) continue;
                    if (a.Ready && Catalog.TakesInAt(q, npc)) { marker = "ready"; break; }
                    if (marker == null && (Catalog.OffersFrom(q, npc) || Catalog.TakesInAt(q, npc))) marker = "progress";
                }
                if (marker != "ready")
                {
                    bool offer = false;
                    foreach (QuestDef q in Catalog.Quests)
                    {
                        if (!Catalog.OffersFrom(q, npc)) continue;
                        if (Eligibility.Check(Catalog, q, c, facts, now).State == OfferState.Offer) { offer = true; break; }
                    }
                    if (!offer)
                        foreach (ChainOffer co in c.ChainOffers)
                        {
                            QuestDef q = Catalog.Find(co.QuestId);
                            if (q == null || !q.Enabled) continue;
                            bool here = !string.IsNullOrEmpty(co.AtGiver) && Catalog.NpcMatchesAny(npc, new[] { co.AtGiver });
                            if (here && Eligibility.Check(Catalog, q, c, facts, now).State == OfferState.Offer) { offer = true; break; }
                        }
                    if (offer) marker = "offer";
                }
                if (marker != null) list.Add(new MarkerEntry { NpcId = npc.Id, Marker = marker });
            }
            return list;
        }

        // ---- admin ----------------------------------------------------------------------------------------------------------------------

        // `vq give`: start a quest whatever its gates say (not a quest already in progress).
        internal Outcome AdminGive(CharacterRecord c, string questId, IFacts facts)
        {
            QuestDef q = Catalog.Find(questId);
            if (q == null) return Outcome.Deny("No quest called '" + questId + "'.");
            if (!q.Enabled) return Outcome.Deny("'" + questId + "' is switched off: " + q.DisabledReason);
            if (c.IsActive(q.Id)) return Outcome.Deny("The player already has that quest.");
            var o = new Outcome { JournalChanged = true, RefreshDialog = true };
            StartQuest(c, q, "", facts, o, 0);
            return o;
        }

        // `vq complete`: complete a quest as if handed in (rewards and hand-off included), starting it first when the player is not on it.
        internal Outcome AdminComplete(CharacterRecord c, string questId, IFacts facts)
        {
            QuestDef q = Catalog.Find(questId);
            if (q == null) return Outcome.Deny("No quest called '" + questId + "'.");
            if (!q.Enabled) return Outcome.Deny("'" + questId + "' is switched off: " + q.DisabledReason);
            var o = new Outcome { JournalChanged = true, RefreshDialog = true };
            if (!c.Active.TryGetValue(q.Id, out ActiveQuest a))
            {
                StartQuest(c, q, "", facts, o, 0);
                if (!c.Active.TryGetValue(q.Id, out a)) return o;   // it completed by itself
            }
            if (c.TurnIn != null && c.TurnIn.QuestId == q.Id) c.TurnIn = null;
            CompleteQuest(c, q, a, 0, facts, o, 0);
            return o;
        }

        // `vq reset <quest>`: forget the quest entirely for this character: not active, not done, no waiting offer.
        internal Outcome AdminReset(CharacterRecord c, string questId)
        {
            bool had = false;
            if (c.Active.TryGetValue(questId, out ActiveQuest a))
            {
                RemoveActive(c, a);
                had = true;
            }
            had |= c.Done.Remove(questId);
            had |= c.ChainOffers.RemoveAll(x => x.QuestId == questId) > 0;
            if (c.TurnIn != null && c.TurnIn.QuestId == questId) c.TurnIn = null;
            if (!had) return Outcome.Deny("The player has no record of '" + questId + "'.");
            return new Outcome { JournalChanged = true, RefreshDialog = true };
        }

        internal Outcome AdminResetAll(CharacterRecord c)
        {
            c.Active.Clear();
            c.Done.Clear();
            c.ChainOffers.Clear();
            c.TurnIn = null;
            c.Tracked = null;
            return new Outcome { JournalChanged = true, RefreshDialog = true };
        }

        internal Outcome AdminFlag(CharacterRecord c, string flag, bool on)
        {
            if (on) c.Flags.Add(flag);
            else c.Flags.Remove(flag);
            return new Outcome { RefreshDialog = true };
        }

        // ---- `vq why` -------------------------------------------------------------------------------------------------------------------

        // Why a quest is or is not offered to a character: its state, the verdict on each requirement, who offers it.
        internal string Why(CharacterRecord c, string questId, IFacts facts)
        {
            var sb = new StringBuilder();
            QuestDef q = Catalog.Find(questId);
            if (q == null)
            {
                sb.AppendLine("No quest called '" + questId + "'.");
                if (c.Active.ContainsKey(questId)) sb.AppendLine("The player holds it, retired (it is no longer in the files).");
                if (c.Done.ContainsKey(questId)) sb.AppendLine("The player finished it " + c.Done[questId].Count + " time(s).");
                return sb.ToString();
            }
            DateTime now = Clock.UtcNow;
            sb.AppendLine($"{q.Id}  \"{q.Title}\"  v{q.Version}  ({q.Pos})");
            if (q.Import.Count > 0)
            {
                var parts = new List<string>();
                foreach (var kv in q.Import) parts.Add(kv.Key + "=" + kv.Value);
                sb.AppendLine("imported: " + string.Join(", ", parts));
            }
            sb.AppendLine(q.Enabled ? "enabled" : "SWITCHED OFF: " + q.DisabledReason);
            foreach (Diagnostic d in Catalog.Diagnostics.For(q.Id)) sb.AppendLine("  " + d);
            sb.AppendLine("givers: " + (q.GiverIds.Count == 0 ? "(none)" : string.Join(", ", q.GiverIds)) + "; turn in at: " + (q.EffectiveTurnIn().Count == 0 ? "(none)" : string.Join(", ", q.EffectiveTurnIn())));
            foreach (string gid in q.GiverIds)
            {
                GiverDef g = Catalog.FindGiver(gid);
                if (g == null) sb.AppendLine($"  giver '{gid}' is not defined");
                else if (!g.IsBound) sb.AppendLine($"  giver '{gid}' is not bound to an NPC");
            }

            if (c.Active.TryGetValue(q.Id, out ActiveQuest a))
            {
                sb.AppendLine("state: ACTIVE" + (a.Ready ? " (ready to turn in)" : ""));
                foreach (ObjectiveDef o in q.Objectives)
                    sb.AppendLine($"  {o.Id}: {o.Describe()}  {(o.IsSettledAtTurnIn ? "(items are taken at the turn-in)" : a.Counter(o.Id) + "/" + o.Need)}");
                if (a.ExpiresUtc != null) sb.AppendLine("  expires " + StoreJson.Iso(a.ExpiresUtc.Value));
                return sb.ToString();
            }

            DoneRecord done = c.DoneOf(q.Id);
            RepeatState rs = Repeats.StateOf(q, done, now, out int left);
            sb.AppendLine("repeat: " + (q.Repeat.Never ? "never" : "after " + q.Repeat.AfterSeconds + " s")
                          + (done != null ? $"; finished {done.Count}x, last {StoreJson.Iso(done.LastUtc)}" : "; never finished") + $"; {rs}" + (rs == RepeatState.Waiting ? $" ({left} s left)" : ""));
            if (q.Requires != null) Eligibility.Explain(Catalog, q.Requires, c, facts, now, 1, sb);
            OfferView view = Eligibility.Check(Catalog, q, c, facts, now);
            sb.AppendLine("offer state: " + view.State + (string.IsNullOrEmpty(view.Reason) ? "" : " - " + EngineText.English(view.Reason)));
            if (c.Active.Count >= Options.MaxActive) sb.AppendLine($"the player already holds {c.Active.Count} quests (the most is {Options.MaxActive})");
            ChainOffer offer = c.FindOffer(q.Id);
            if (offer != null) sb.AppendLine("a hand-off offer waits at " + (offer.AtGiver ?? "its giver"));
            return sb.ToString();
        }

        // ---- a changed catalog ----------------------------------------------------------------------------------------------------------

        // After a reload: ids that were renamed move their records; a quest whose `version` the author raised is carried over by its `on_change`
        // rule; offers for quests that are gone are dropped. Returns what each affected character should be told, keyed by character key.
        internal Dictionary<string, Outcome> ApplyCatalogChange(IFacts facts)
        {
            var results = new Dictionary<string, Outcome>(StringComparer.Ordinal);
            foreach (CharacterRecord c in Store.Characters.Values)
            {
                var o = new Outcome();
                bool changed = ApplyRenames(c) | ApplyVersions(c, facts, o);
                int dropped = c.ChainOffers.RemoveAll(x => Catalog.Find(x.QuestId) == null);
                if (dropped > 0) changed = true;
                if (changed || o.Notices.Count > 0)
                {
                    o.JournalChanged = true;
                    o.RefreshDialog = true;
                    results[c.Key] = o;
                }
            }
            return results;
        }

        private bool ApplyRenames(CharacterRecord c)
        {
            bool changed = false;
            foreach (QuestDef q in Catalog.Quests)
            {
                foreach (string old in q.RenamedFrom)
                {
                    if (old == q.Id) continue;
                    if (c.Active.TryGetValue(old, out ActiveQuest a))
                    {
                        c.Active.Remove(old);
                        if (!c.Active.ContainsKey(q.Id))
                        {
                            a.Id = q.Id;
                            c.Active[q.Id] = a;
                        }
                        if (c.Tracked == old) c.Tracked = q.Id;
                        changed = true;
                    }
                    if (c.Done.TryGetValue(old, out DoneRecord od))
                    {
                        c.Done.Remove(old);
                        if (c.Done.TryGetValue(q.Id, out DoneRecord nd))
                        {
                            nd.Count += od.Count;
                            if (od.FirstUtc < nd.FirstUtc) nd.FirstUtc = od.FirstUtc;
                            if (od.LastUtc > nd.LastUtc) nd.LastUtc = od.LastUtc;
                        }
                        else c.Done[q.Id] = od;
                        changed = true;
                    }
                    foreach (ChainOffer offer in c.ChainOffers)
                        if (offer.QuestId == old)
                        {
                            offer.QuestId = q.Id;
                            changed = true;
                        }
                }
            }
            return changed;
        }

        private bool ApplyVersions(CharacterRecord c, IFacts facts, Outcome o)
        {
            bool changed = false;
            var list = new List<ActiveQuest>(c.Active.Values);
            foreach (ActiveQuest a in list)
            {
                QuestDef q = Catalog.Find(a.Id);
                if (q == null || !q.Enabled || a.Version == q.Version) continue;
                changed = true;
                a.Version = q.Version;
                a.Title = q.Title;
                switch (q.OnChange)
                {
                    case OnChange.Keep:
                        KeepProgress(q, a);
                        break;
                    case OnChange.Restart:
                        foreach (ObjectiveDef obj in q.Objectives)
                            if (!obj.IsSettledAtTurnIn) a.Objectives[obj.Id] = 0;
                        foreach (string stale in new List<string>(a.Objectives.Keys))
                            if (q.FindObjective(stale) == null) a.Objectives.Remove(stale);
                        a.Ready = Progress.ComputeReady(q, a);
                        o.Say(NoticeKind.Info, q.Id, EngineText.Make("qst_eng_changed_restart", q.Title));
                        break;
                    case OnChange.Complete:
                        o.Say(NoticeKind.Info, q.Id, EngineText.Make("qst_eng_changed_complete", q.Title));
                        CompleteQuest(c, q, a, 0, facts, o, 0);
                        break;
                    case OnChange.Abandon:
                        RemoveActive(c, a);
                        o.Say(NoticeKind.Info, q.Id, EngineText.Make("qst_eng_changed_removed", q.Title));
                        break;
                }
            }
            return changed;
        }

        // `on_change: keep`: the counters of objectives that still exist stay (cut down to the new need); new ones start at 0; gone ones are dropped.
        private static void KeepProgress(QuestDef q, ActiveQuest a)
        {
            var kept = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ObjectiveDef obj in q.Objectives)
            {
                if (obj.IsSettledAtTurnIn) continue;
                kept[obj.Id] = Math.Min(a.Counter(obj.Id), obj.Need);
            }
            a.Objectives = kept;
            a.Ready = Progress.ComputeReady(q, a);
        }
    }
}
