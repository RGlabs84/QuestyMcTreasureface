// Came from VALtimaOnline, Quests/Core/Model/ObjectiveDef.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuestMod.Quests.Engine
{
    // What a quest asks of the player. The kinds are the ones of docs/research/2026-10-06-npcs-quests/quest-system-base.md section 3.2. All of
    // them parse, so a file written for a later phase is understood; the validator says which ones this build can run (IGameIndex.IsKindActive).
    internal enum ObjectiveKind
    {
        Talk,
        Kill,
        Collect,
        Deliver,
        Loot,
        Craft,
        Harvest,
        Build,
        Reach,
        Skill,
        Escort,

        /// <summary>A count that only another mod can move (QuestingQuestAPI.ReportProgress). Only a quest that mod registered may hold one.</summary>
        Outside
    }

    // "Herald@meadowstead": a role in one town, or "Herald": that role in every town.
    internal struct RoleRef
    {
        internal string Role;
        internal string Town;   // null: any town

        internal static bool TryParse(string text, out RoleRef role)
        {
            role = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            int at = t.IndexOf('@');
            string r = at < 0 ? t : t.Substring(0, at).Trim();
            string town = at < 0 ? null : t.Substring(at + 1).Trim();
            if (r.Length == 0 || (town != null && town.Length == 0)) return false;
            role = new RoleRef { Role = r, Town = town };
            return true;
        }

        internal bool Matches(NpcInfo npc)
        {
            if (npc == null || !string.Equals(npc.Role ?? "", Role, StringComparison.OrdinalIgnoreCase)) return false;
            return Town == null || TownAlias.Same(Town, npc.Town ?? "") || (npc.OpenSets != null && npc.OpenSets.Contains(Town));
        }

        public override string ToString() => Town == null ? Role : Role + "@" + Town;
    }

    // Who a talk or deliver objective points at. Exactly one of the three is set: a giver id (any NPC that giver binds), one NPC id, or a role.
    internal sealed class TargetRef
    {
        internal string Giver;
        internal string Npc;
        internal RoleRef? Role;

        internal bool IsEmpty => Giver == null && Npc == null && Role == null;

        public override string ToString() => Giver != null ? "giver " + Giver : Npc != null ? "npc " + Npc : Role != null ? "role " + Role.Value : "(nobody)";
    }

    internal sealed class ObjectiveDef
    {
        internal string Id;
        internal ObjectiveKind Kind;
        internal SourcePos Pos;

        /// <summary>The author's own label; otherwise the label is made from the target.</summary>
        internal string Label;

        // talk, deliver
        internal TargetRef Target;
        internal string Parcel;

        // kill, loot (from), collect, craft, harvest, build, deliver (items)
        internal string Prefab;
        internal int Count = 1;
        internal int MinStars;
        internal string Area;

        // collect, craft
        internal int? Quality;
        internal int? MinQuality;
        internal bool Keep;

        // loot
        internal string Token;
        internal double Chance = 100;
        internal double ChancePerStar;

        // reach
        internal string Place;
        internal double? AtX;
        internal double? AtZ;
        internal double Radius;
        internal int StaySeconds;

        // skill
        internal string Skill;
        internal int Level;

        // escort
        internal string NpcTemplate;
        internal string ToArea;

        /// <summary>The counter value that finishes this objective.</summary>
        internal int Need
        {
            get
            {
                switch (Kind)
                {
                    case ObjectiveKind.Kill:
                    case ObjectiveKind.Collect:
                    case ObjectiveKind.Loot:
                    case ObjectiveKind.Craft:
                    case ObjectiveKind.Harvest:
                    case ObjectiveKind.Build:
                    case ObjectiveKind.Outside:
                        return Math.Max(1, Count);
                    case ObjectiveKind.Deliver:
                        return Prefab != null ? Math.Max(1, Count) : 1;
                    case ObjectiveKind.Skill:
                        return Math.Max(1, Level);
                    default:
                        return 1;
                }
            }
        }

        /// <summary>Collect objectives are settled at the turn-in (the items are taken then); every other kind counts as it happens.</summary>
        internal bool IsSettledAtTurnIn => Kind == ObjectiveKind.Collect;

        internal static string KindName(ObjectiveKind kind) => kind.ToString().ToLowerInvariant();

        internal static bool TryParseKind(string name, out ObjectiveKind kind)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "talk": kind = ObjectiveKind.Talk; return true;
                case "kill": kind = ObjectiveKind.Kill; return true;
                case "collect": kind = ObjectiveKind.Collect; return true;
                case "deliver": kind = ObjectiveKind.Deliver; return true;
                case "loot": kind = ObjectiveKind.Loot; return true;
                case "craft": kind = ObjectiveKind.Craft; return true;
                case "harvest": kind = ObjectiveKind.Harvest; return true;
                case "build": kind = ObjectiveKind.Build; return true;
                case "reach": kind = ObjectiveKind.Reach; return true;
                case "skill": kind = ObjectiveKind.Skill; return true;
                case "escort": kind = ObjectiveKind.Escort; return true;
                case "outside": kind = ObjectiveKind.Outside; return true;
                default: kind = ObjectiveKind.Talk; return false;
            }
        }

        // What this objective asks, in plain words: the fallback label and `vq why`.
        internal string Describe()
        {
            if (!string.IsNullOrEmpty(Label)) return Label;
            string n = Need.ToString(CultureInfo.InvariantCulture);
            switch (Kind)
            {
                case ObjectiveKind.Talk: return "Speak with " + (Target?.ToString() ?? "someone");
                case ObjectiveKind.Kill: return "Slay " + n + " " + Prefab;
                case ObjectiveKind.Collect: return "Bring " + n + " " + Prefab;
                case ObjectiveKind.Deliver: return Prefab != null ? "Deliver " + n + " " + Prefab : "Deliver " + (Parcel ?? "the parcel");
                case ObjectiveKind.Loot: return "Gather " + n + " " + (Token ?? "tokens");
                case ObjectiveKind.Craft: return "Craft " + n + " " + Prefab;
                case ObjectiveKind.Harvest: return "Pick " + n + " " + Prefab;
                case ObjectiveKind.Build: return "Build " + n + " " + Prefab;
                case ObjectiveKind.Reach: return "Reach " + (Place ?? Area ?? "the place");
                case ObjectiveKind.Skill: return "Raise " + Skill + " to " + n;
                case ObjectiveKind.Escort: return "Escort to " + (ToArea ?? "the destination");
                case ObjectiveKind.Outside: return n + " done";
                default: return Kind.ToString();
            }
        }
    }
}
