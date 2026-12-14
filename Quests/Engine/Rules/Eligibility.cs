// Came from VALtimaOnline, Quests/Core/Rules/Eligibility.cs.
// Changed: namespace; and (2026-12-13, 9L) the player-visible English is engine tokens now (EngineText, Localization/English/English.Engine.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QuestMod.Quests.Engine
{
    // CAN THIS CHARACTER BE OFFERED THIS QUEST, AND WHAT DOES THE GIVER SHOW. The answer is one of five states (design section 11.3): offer, or
    // locked with the reason, or on cooldown with the time left, or hidden (not listed), or already active. Requirements are read from the
    // server's store, so a client cannot fake them; the ones that need the player's own game (skills, keys, items) come from IFacts and do not
    // pass while a fact is unknown.
    internal enum OfferState
    {
        Offer,
        Locked,
        Cooldown,
        Hidden,
        Active,
        Closed
    }

    internal sealed class OfferView
    {
        internal OfferState State;
        internal string Reason;
        internal int SecondsLeft;
    }

    internal sealed class RequirementResult
    {
        internal bool Pass;
        internal string Reason;

        internal static readonly RequirementResult Passed = new RequirementResult { Pass = true };

        internal static RequirementResult Fail(string reason) => new RequirementResult { Pass = false, Reason = reason };
    }

    internal static class Eligibility
    {
        internal static OfferView Check(Catalog catalog, QuestDef quest, CharacterRecord c, IFacts facts, DateTime now)
        {
            if (!quest.Enabled) return new OfferView { State = OfferState.Hidden, Reason = quest.DisabledReason };
            if (c.IsActive(quest.Id)) return new OfferView { State = OfferState.Active };

            RepeatState repeat = Repeats.StateOf(quest, c.DoneOf(quest.Id), now, out int secondsLeft);
            if (repeat == RepeatState.Closed) return new OfferView { State = OfferState.Closed };

            RequirementResult req = quest.Requires == null ? RequirementResult.Passed : Evaluate(catalog, quest.Requires, c, facts, now);
            if (!req.Pass)
            {
                if (quest.Visibility == Visibility.Hidden) return new OfferView { State = OfferState.Hidden, Reason = req.Reason };
                return new OfferView { State = OfferState.Locked, Reason = req.Reason };
            }

            if (repeat == RepeatState.Waiting) return new OfferView { State = OfferState.Cooldown, SecondsLeft = secondsLeft };
            return new OfferView { State = OfferState.Offer };
        }

        // ---- the requirement tree -------------------------------------------------------------------------------------------------------

        internal static RequirementResult Evaluate(Catalog catalog, RequirementDef r, CharacterRecord c, IFacts facts, DateTime now)
        {
            switch (r.Kind)
            {
                case RequirementKind.All:
                    foreach (RequirementDef child in r.Children)
                    {
                        RequirementResult cr = Evaluate(catalog, child, c, facts, now);
                        if (!cr.Pass) return cr;
                    }
                    return RequirementResult.Passed;

                case RequirementKind.Any:
                {
                    var reasons = new List<string>();
                    foreach (RequirementDef child in r.Children)
                    {
                        RequirementResult cr = Evaluate(catalog, child, c, facts, now);
                        if (cr.Pass) return RequirementResult.Passed;
                        if (!string.IsNullOrEmpty(cr.Reason)) reasons.Add(cr.Reason);
                    }
                    return RequirementResult.Fail(reasons.Count == 0 ? "qst_eng_req_any_none" : EngineText.Any(reasons));
                }

                case RequirementKind.Completed:
                    foreach (string id in r.Names)
                        if (!c.HasCompleted(id)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_finished", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.NotCompleted:
                    foreach (string id in r.Names)
                        if (c.HasCompleted(id)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_not_finished", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.Active:
                    foreach (string id in r.Names)
                        if (!c.IsActive(id)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_active", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.NotActive:
                    foreach (string id in r.Names)
                        if (c.IsActive(id)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_not_active", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.OnCooldown:
                    foreach (string id in r.Names)
                        if (!IsOnCooldown(catalog, id, c, now)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_cooldown", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.NotOnCooldown:
                    foreach (string id in r.Names)
                        if (IsOnCooldown(catalog, id, c, now)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_not_cooldown", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.ObjectivesDone:
                    foreach (string id in r.Names)
                        if (!(c.Active.TryGetValue(id, out ActiveQuest a) && a.Ready)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_objs_done", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.NotObjectivesDone:
                    foreach (string id in r.Names)
                        if (c.Active.TryGetValue(id, out ActiveQuest a) && a.Ready) return RequirementResult.Fail(EngineText.Make("qst_eng_req_not_objs_done", Title(catalog, id)));
                    return RequirementResult.Passed;

                case RequirementKind.Flag:
                    foreach (string f in r.Names)
                        if (!c.Flags.Contains(f)) return RequirementResult.Fail(EngineText.Make("qst_eng_req", f));
                    return RequirementResult.Passed;

                case RequirementKind.NoFlag:
                    foreach (string f in r.Names)
                        if (c.Flags.Contains(f)) return RequirementResult.Fail(EngineText.Make("qst_eng_req_no_flag", f));
                    return RequirementResult.Passed;

                case RequirementKind.WorldKey:
                    foreach (string k in r.Names)
                    {
                        bool? has = facts.WorldKey(k);
                        if (has != true) return RequirementResult.Fail(has == null ? NotYet : EngineText.Make("qst_eng_req", k));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.NoWorldKey:
                    foreach (string k in r.Names)
                    {
                        bool? has = facts.WorldKey(k);
                        if (has != false) return RequirementResult.Fail(has == null ? NotYet : EngineText.Make("qst_eng_req_no_world", k));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.PlayerKey:
                    foreach (string k in r.Names)
                    {
                        bool? has = facts.PlayerKey(k);
                        if (has != true) return RequirementResult.Fail(has == null ? NotYet : EngineText.Make("qst_eng_req", k));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.NoPlayerKey:
                    foreach (string k in r.Names)
                    {
                        bool? has = facts.PlayerKey(k);
                        if (has != false) return RequirementResult.Fail(has == null ? NotYet : EngineText.Make("qst_eng_req_no_player", k));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.Skill:
                case RequirementKind.Title:
                    foreach (var kv in r.Levels)
                    {
                        int? level = facts.SkillLevel(kv.Key);
                        if (level == null) return RequirementResult.Fail(NotYet);
                        if (level.Value < kv.Value) return RequirementResult.Fail(r.Kind == RequirementKind.Title ? EngineText.Make("qst_eng_req_tier", Arg.Token(TierToken(kv.Value)), kv.Key) : EngineText.Make("qst_eng_req_skill", kv.Key, kv.Value));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.SkillBelow:
                    foreach (var kv in r.Levels)
                    {
                        int? level = facts.SkillLevel(kv.Key);
                        if (level == null) return RequirementResult.Fail(NotYet);
                        if (level.Value >= kv.Value) return RequirementResult.Fail(EngineText.Make("qst_eng_skill_too_high", kv.Key));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.HasItem:
                    foreach (var kv in r.Levels)
                    {
                        int? n = facts.ItemCount(kv.Key);
                        if (n == null) return RequirementResult.Fail(NotYet);
                        if (n.Value < kv.Value) return RequirementResult.Fail(EngineText.Make("qst_eng_req_items", kv.Value, kv.Key));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.NoItem:
                    foreach (var kv in r.Levels)
                    {
                        int? n = facts.ItemCount(kv.Key);
                        if (n == null) return RequirementResult.Fail(NotYet);
                        if (n.Value >= kv.Value) return RequirementResult.Fail(EngineText.Make("qst_eng_no_item", kv.Key));
                    }
                    return RequirementResult.Passed;

                case RequirementKind.Season:
                    string season = facts.Season;
                    if (season == null) return RequirementResult.Fail(NotYet);
                    return season == r.Text ? RequirementResult.Passed : RequirementResult.Fail(EngineText.Make("qst_eng_req_season", r.Text));

                default:
                    return RequirementResult.Fail("qst_eng_req_unknown");
            }
        }

        private static bool IsOnCooldown(Catalog catalog, string questId, CharacterRecord c, DateTime now)
        {
            QuestDef q = catalog.Find(questId);
            DoneRecord d = c.DoneOf(questId);
            if (q == null || d == null) return false;
            return Repeats.StateOf(q, d, now, out _) == RepeatState.Waiting;
        }

        private static string Title(Catalog catalog, string id)
        {
            QuestDef q = catalog.Find(id);
            return q != null ? q.Title : id;   // the bare title: the words around it (and its quotation marks) are the token's
        }

        // The tier of a skill level, as the token of its name (qst_eng_tier_0 "Thrall" .. qst_eng_tier_9 "Einherjar"; ten levels apart from 30).
        internal static string TierToken(int level)
        {
            int i = (level - 30) / 10;
            if (i < 0) i = 0;
            if (i >= Tiers.Length) i = Tiers.Length - 1;
            return Tiers[i];
        }

        // Written out whole (not built from the number) so that the translation checker can see that every one of them is used.
        private static readonly string[] Tiers =
        {
            "qst_eng_tier_0", "qst_eng_tier_1", "qst_eng_tier_2", "qst_eng_tier_3", "qst_eng_tier_4",
            "qst_eng_tier_5", "qst_eng_tier_6", "qst_eng_tier_7", "qst_eng_tier_8", "qst_eng_tier_9"
        };

        private const string NotYet = "qst_eng_not_checkable";

        // `vq why`: every requirement of a quest with its verdict, one per line, so an author sees which one hides it.
        internal static void Explain(Catalog catalog, RequirementDef r, CharacterRecord c, IFacts facts, DateTime now, int depth, StringBuilder into)
        {
            RequirementResult result = Evaluate(catalog, r, c, facts, now);
            string pad = new string(' ', depth * 2);
            into.Append(pad).Append(result.Pass ? "[ok]   " : "[FAIL] ").Append(Describe(r));
            if (!result.Pass && !string.IsNullOrEmpty(result.Reason) && r.Kind != RequirementKind.All && r.Kind != RequirementKind.Any) into.Append("  - ").Append(EngineText.English(result.Reason));
            into.AppendLine();
            if (r.Kind == RequirementKind.All || r.Kind == RequirementKind.Any)
                foreach (RequirementDef child in r.Children) Explain(catalog, child, c, facts, now, depth + 1, into);
        }

        internal static string Describe(RequirementDef r)
        {
            switch (r.Kind)
            {
                case RequirementKind.All: return "all of";
                case RequirementKind.Any: return "any of";
                case RequirementKind.Skill:
                case RequirementKind.SkillBelow:
                case RequirementKind.Title:
                case RequirementKind.HasItem:
                case RequirementKind.NoItem:
                {
                    var parts = new List<string>();
                    foreach (var kv in r.Levels) parts.Add(kv.Key + " " + kv.Value.ToString(CultureInfo.InvariantCulture));
                    return KindWord(r.Kind) + ": " + string.Join(", ", parts);
                }
                case RequirementKind.Season: return "season: " + r.Text;
                default: return KindWord(r.Kind) + ": " + string.Join(", ", r.Names);
            }
        }

        private static string KindWord(RequirementKind kind)
        {
            var sb = new StringBuilder();
            foreach (char ch in kind.ToString())
            {
                if (char.IsUpper(ch) && sb.Length > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }
    }
}
