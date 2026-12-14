using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // WHAT AN ADMIN CAN SAY ABOUT QUESTS OTHER MODS BRING (docs\QUESTINGQUEST-API.md section 10: "an admin can switch off all registered quests, or one
    // owner's, with a server-owned setting"; "a reward above the ceiling switches that quest off"). Read from the server-owned settings each time the quests load.
    internal sealed class OutsideLimits
    {
        /// <summary>The most coins one registered quest may pay in all (the sum of every coin line in its rewards).</summary>
        internal const int DefaultCoinCeiling = 1000;

        internal bool Enabled = true;
        internal int CoinCeiling = DefaultCoinCeiling;
        internal HashSet<string> OffOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>"Bank, Guild Hall" -> the set of names (commas, trimmed, case does not matter).</summary>
        internal static HashSet<string> ParseOwners(string text)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(text)) return set;
            foreach (string part in text.Split(','))
            {
                string s = part.Trim();
                if (s.Length > 0) set.Add(s);
            }
            return set;
        }
    }

    // THE SERVER'S TABLE OF QUESTS OTHER MODS BRING (QuestingQuestAPI.RegisterQuests, UnregisterQuests, QuestsChanged), with no game in it.
    //
    // WHERE IT RUNS, WHO DECIDES. Only the server reads it. A registration is server code in the same process: the quest channel has no request that
    // registers anything, so a client cannot bring a quest (tested). What a registering mod hands over is a document in this mod's own quest-file format and
    // it is treated as a file an admin did not write: it goes through the SAME reader and validator, under the same caps, plus the rules in OutsideRules
    // (its ids carry its prefix; it pays coins only, up to the admin's ceiling; its actions are messages and notices; it cannot take a prefix another mod holds).
    // A delegate that throws, or answers a document that is not JSON, is logged with its owner's name and costs only that owner: after MaxFaults the owner's
    // quests are left out for the session. The other owners and the files go on.
    internal sealed class OutsideQuestRegistry
    {
        internal const int MaxFaults = 5;
        internal const int MaxDocumentChars = 1000000;
        internal const int MinPrefix = 3, MaxPrefix = 32;

        internal static readonly OutsideQuestRegistry Instance = new OutsideQuestRegistry();

        private sealed class Owner
        {
            internal string Name, Prefix;
            internal Func<string> Quests;
            internal int Faults;
        }

        private readonly List<Owner> _owners = new List<Owner>();
        private readonly HashSet<string> _said = new HashSet<string>(StringComparer.Ordinal);

        internal Action<string> Log;

        /// <summary>Goes up when a registration or a "my quests changed" arrives; the session reads the quests again when it moved.</summary>
        internal int Version { get; private set; }

        /// <summary>RegisterQuests. False for no owner, a prefix that is not a prefix, no source, or a prefix another owner holds (or one that begins with the
        /// other's, which would let one owner's ids pass as the other's).</summary>
        internal bool Register(string owner, string idPrefix, Func<string> questsJson)
        {
            if (string.IsNullOrWhiteSpace(owner) || owner.Length > GiverRegistry.MaxOwnerChars || questsJson == null) return false;
            if (idPrefix == null || idPrefix.Length < MinPrefix || idPrefix.Length > MaxPrefix || !JsonText.IsValidId(idPrefix)) return false;
            foreach (Owner other in _owners)
            {
                if (string.Equals(other.Name, owner, StringComparison.Ordinal)) continue;
                if (idPrefix.StartsWith(other.Prefix, StringComparison.Ordinal) || other.Prefix.StartsWith(idPrefix, StringComparison.Ordinal)) return false;
            }
            Owner o = Find(owner);
            if (o == null) _owners.Add(o = new Owner { Name = owner });
            o.Prefix = idPrefix;
            o.Quests = questsJson;
            o.Faults = 0;
            Version++;
            return true;
        }

        internal bool Unregister(string owner)
        {
            Owner o = Find(owner);
            if (o == null) return false;
            _owners.Remove(o);
            Version++;
            return true;
        }

        internal void Changed(string owner)
        {
            if (Find(owner) != null) Version++;
        }

        private Owner Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Owner o in _owners)
                if (string.Equals(o.Name, name, StringComparison.Ordinal)) return o;
            return null;
        }

        internal int OwnerCount => _owners.Count;

        /// <summary>owner name -> its prefix, for every registered owner (an owner switched off still holds its prefix: no file quest may take it).</summary>
        internal Dictionary<string, string> Prefixes()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Owner o in _owners) map[o.Name] = o.Prefix;
            return map;
        }

        /// <summary>The owner of an id's prefix, or null.</summary>
        internal string OwnerOfPrefix(string questId)
        {
            foreach (Owner o in _owners)
                if (questId != null && questId.StartsWith(o.Prefix, StringComparison.Ordinal)) return o.Name;
            return null;
        }

        /// <summary>Whether `owner` registered quests (the report's gate: ReportProgress is only for owners who did).</summary>
        internal bool Has(string owner) => Find(owner) != null;

        /// <summary>One quest document per owner that is on, as the loader takes it (its name is "outside:" and the owner's). Each owner is asked now, on the main
        /// thread. An answer that is not JSON, is empty or is too long costs that owner a fault and is left out; nothing else is affected.</summary>
        internal List<QuestSource> Sources(OutsideLimits limits)
        {
            var list = new List<QuestSource>();
            if (limits != null && !limits.Enabled) return list;
            foreach (Owner o in new List<Owner>(_owners))
            {
                if (limits != null && limits.OffOwners.Contains(o.Name)) continue;
                if (o.Faults >= MaxFaults) continue;
                string text;
                try
                {
                    text = o.Quests();
                }
                catch (Exception ex)
                {
                    Fault(o, $"its quests could not be asked ({ex.GetType().Name}: {ex.Message})");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(text)) continue;   // nothing to offer right now: not a fault
                if (text.Length > MaxDocumentChars) { Fault(o, $"its quest document is {text.Length} characters, over the cap of {MaxDocumentChars}"); continue; }
                try
                {
                    JToken.Parse(text);
                }
                catch (Exception ex)
                {
                    Fault(o, "its quest document is not valid JSON: " + FirstLine(ex.Message));
                    continue;
                }
                list.Add(new QuestSource(SourcePrefix + o.Name, text, 1));
            }
            return list;
        }

        internal const string SourcePrefix = "outside:";

        private void Fault(Owner o, string what)
        {
            o.Faults++;
            if (_said.Add("fault:" + o.Name + ":" + what)) Log?.Invoke($"outside quests: {o.Name}: {what}; its quests are left out this time (logged once).");
            if (o.Faults == MaxFaults && _said.Add("out:" + o.Name)) Log?.Invoke($"outside quests: {o.Name} failed {MaxFaults} times; its quests are left out for the rest of the session.");
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int cut = s.IndexOf('\n');
            return (cut < 0 ? s : s.Substring(0, cut)).Trim();
        }
    }

    // THE RULES FOR A QUEST THAT ANOTHER MOD BROUGHT, applied between the reader and the validator: an error added here switches that quest off, and the reason is
    // logged with its owner's name like any other error.
    //
    //  1. its id starts with its owner's prefix; a file quest's id never starts with ANY registered prefix;
    //  2. it pays coins only (no items, skill points, flags or keys), and every coin line together stays within the admin's ceiling: any other reward its
    //     mod gives itself, after the QuestCompleted event the API raises;
    //  3. its actions (on_accept, on_complete, ...) are messages and notices only;
    //  4. a giver its document defines carries the prefix too (so it cannot take over a file's giver);
    //  5. only such a quest may hold an "outside" objective: in a file it could never be finished.
    internal static class OutsideRules
    {
        internal static void Apply(Catalog catalog, IDictionary<string, string> prefixes, OutsideLimits limits)
        {
            DiagnosticList diags = catalog.Diagnostics;
            int ceiling = limits != null ? limits.CoinCeiling : OutsideLimits.DefaultCoinCeiling;

            // which owner's document each giver comes from: a giver outside its owner's prefix spoils every quest of that document
            var badDocs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (GiverDef g in catalog.Givers)
            {
                string owner = OwnerOf(g.Pos.File);
                if (owner != null && prefixes.TryGetValue(owner, out string prefix) && !g.Id.StartsWith(prefix, StringComparison.Ordinal) && !badDocs.ContainsKey(owner))
                    badDocs[owner] = $"the document defines the giver '{g.Id}', whose id must start with the owner's prefix '{prefix}'";
            }

            foreach (QuestDef q in catalog.Quests)
            {
                string owner = OwnerOf(q.Pos.File);
                if (owner == null)
                {
                    foreach (var kv in prefixes)
                        if (q.Id.StartsWith(kv.Value, StringComparison.Ordinal))
                            diags.Error(q.Pos, q.Id, $"the id starts with '{kv.Value}', which belongs to {kv.Key}'s quests: a quest from a file cannot take it");
                    foreach (ObjectiveDef o in q.Objectives)
                        if (o.Kind == ObjectiveKind.Outside)
                            diags.Error(o.Pos, q.Id, $"the objective '{o.Id}' is an outside objective, which only a quest another mod registers can hold: nothing in a file can count it");
                    continue;
                }

                q.OutsideOwner = owner;
                if (string.IsNullOrEmpty(q.Credit)) q.Credit = owner;
                string who = $"({owner}) ";
                if (!prefixes.TryGetValue(owner, out string mine)) mine = "";
                if (mine.Length > 0 && !q.Id.StartsWith(mine, StringComparison.Ordinal))
                    diags.Error(q.Pos, q.Id, $"{who}the quest id must start with the owner's prefix '{mine}'");
                if (badDocs.TryGetValue(owner, out string badDoc)) diags.Error(q.Pos, q.Id, who + badDoc);

                int coins = 0;
                foreach (RewardDef r in q.Rewards) CheckReward(q, r, who, diags, ref coins);
                if (coins > ceiling) diags.Error(q.Pos, q.Id, $"{who}the quest pays {coins} coins in all, above the ceiling of {ceiling} that this server allows a registered quest");
                CheckActions(q, q.OnAccept, "on_accept", who, diags);
                CheckActions(q, q.OnComplete, "on_complete", who, diags);
                CheckActions(q, q.OnAbandon, "on_abandon", who, diags);
                CheckActions(q, q.OnFail, "on_fail", who, diags);
                CheckActions(q, q.OnDeath, "on_death", who, diags);
            }
        }

        internal static string OwnerOf(string sourceName) =>
            sourceName != null && sourceName.StartsWith(OutsideQuestRegistry.SourcePrefix, StringComparison.Ordinal) ? sourceName.Substring(OutsideQuestRegistry.SourcePrefix.Length) : null;

        private static void CheckReward(QuestDef q, RewardDef r, string who, DiagnosticList diags, ref int coins)
        {
            switch (r.Kind)
            {
                case RewardKind.Item:
                    if (r.Prefab == RewardDef.CoinsPrefab) coins = (int)Math.Min(int.MaxValue, (long)coins + Math.Max(0, r.Count));
                    else diags.Error(r.Pos.IsKnown ? r.Pos : q.Pos, q.Id, $"{who}a registered quest may pay coins only, not '{r.Prefab}': its mod gives anything else itself when the quest is completed");
                    break;
                case RewardKind.RandomOne:
                case RewardKind.ChooseOne:
                    foreach (RewardDef o in r.Options) CheckReward(q, o, who, diags, ref coins);
                    break;
                default:
                    diags.Error(r.Pos.IsKnown ? r.Pos : q.Pos, q.Id, $"{who}a registered quest may pay coins only, not a {r.Kind} reward: its mod gives anything else itself when the quest is completed");
                    break;
            }
        }

        private static void CheckActions(QuestDef q, List<ActionDef> actions, string name, string who, DiagnosticList diags)
        {
            foreach (ActionDef a in actions)
                if (a.Kind != ActionKind.Message && a.Kind != ActionKind.Notice)
                    diags.Error(a.Pos.IsKnown ? a.Pos : q.Pos, q.Id, $"{who}'{name}' may hold messages and notices only in a registered quest, not '{a.Kind}'");
        }
    }
}
