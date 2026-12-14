// Came from VALtimaOnline, Quests/Core/State/StoreJson.cs.
// Changed: namespace; the "newer format" message no longer names the old mod.
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // The store's file format (format 1): plain JSON, written key-sorted so the same store always gives the same text (a golden file can pin it,
    // and a diff of two saves shows what changed). Dates are UTC, ISO 8601, to the second. Newtonsoft.Json is the shared ValheimModding-JsonDotNET
    // package in the game and the NuGet package in the offline harness.
    internal sealed class StoreFormatException : Exception
    {
        internal StoreFormatException(string message) : base(message)
        {
        }

        internal StoreFormatException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    // The file was written by a newer version: reading it and saving would drop what this version does not know.
    internal sealed class StoreTooNewException : Exception
    {
        internal int Format;

        internal StoreTooNewException(int format) : base($"the store is format {format}; this version of the mod reads format {QuestStore.FormatVersion}")
        {
            Format = format;
        }
    }

    internal static class StoreJson
    {
        // Every date in the quest system is UTC. An unspecified date (the default one) is taken as UTC too, never shifted by the machine's zone.
        internal static string Iso(DateTime utc) =>
            (utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        internal static DateTime ParseIso(string text)
        {
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime dt))
                throw new StoreFormatException($"'{text}' is not a date");
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        }

        // ---- write ----------------------------------------------------------------------------------------------------------------------

        internal static string Write(QuestStore store)
        {
            var root = new JObject
            {
                ["format"] = QuestStore.FormatVersion,
                ["world"] = store.World ?? "",
                ["worldUid"] = store.WorldUid,
                ["savedUtc"] = Iso(store.SavedUtc == default ? DateTime.UtcNow : store.SavedUtc),
                ["catalogRev"] = store.CatalogRev ?? ""
            };

            var bound = new JObject();
            foreach (string id in SortedKeys(store.BoundGivers.Keys))
            {
                BoundGiver g = store.BoundGivers[id];
                bound[id] = new JObject
                {
                    ["role"] = g.Role ?? "",
                    ["town"] = g.Town ?? "",
                    ["name"] = g.Name ?? "",
                    ["prefab"] = g.Prefab ?? "",
                    ["zdo"] = g.ZdoUser.ToString(CultureInfo.InvariantCulture) + ":" + g.ZdoId.ToString(CultureInfo.InvariantCulture),
                    ["x"] = g.X,
                    ["y"] = g.Y,
                    ["z"] = g.Z
                };
            }
            root["boundGivers"] = bound;

            var chars = new JObject();
            foreach (string key in SortedKeys(store.Characters.Keys)) chars[key] = WriteCharacter(store.Characters[key]);
            root["characters"] = chars;

            return root.ToString(Formatting.Indented) + "\n";
        }

        // One character's record as indented JSON: `vq dump <player>`.
        internal static string DumpCharacter(CharacterRecord c) => WriteCharacter(c).ToString(Formatting.Indented);

        private static JObject WriteCharacter(CharacterRecord c)
        {
            var o = new JObject
            {
                ["name"] = c.Name ?? "",
                ["firstSeenUtc"] = Iso(c.FirstSeenUtc),
                ["lastSeenUtc"] = Iso(c.LastSeenUtc),
                ["tracked"] = c.Tracked,
                ["grantSeq"] = c.GrantSeq
            };

            var active = new JObject();
            foreach (string id in SortedKeys(c.Active.Keys))
            {
                ActiveQuest a = c.Active[id];
                var objectives = new JObject();
                foreach (string oid in SortedKeys(a.Objectives.Keys)) objectives[oid] = a.Objectives[oid];
                active[id] = new JObject
                {
                    ["v"] = a.Version,
                    ["title"] = a.Title ?? "",
                    ["acceptedUtc"] = Iso(a.AcceptedUtc),
                    ["giver"] = a.GiverNpc ?? "",
                    ["objectives"] = objectives,
                    ["ready"] = a.Ready,
                    ["expiresUtc"] = a.ExpiresUtc == null ? null : Iso(a.ExpiresUtc.Value)
                };
                // added 2026-12-14, only when there is one (so a save with none is byte for byte what it was): the name the giver had when the quest was taken
                if (!string.IsNullOrEmpty(a.GiverName)) ((JObject)active[id])["giverName"] = a.GiverName;
            }
            o["active"] = active;

            var done = new JObject();
            foreach (string id in SortedKeys(c.Done.Keys))
            {
                DoneRecord d = c.Done[id];
                done[id] = new JObject
                {
                    ["count"] = d.Count,
                    ["firstUtc"] = Iso(d.FirstUtc),
                    ["lastUtc"] = Iso(d.LastUtc),
                    ["nextUtc"] = d.NextUtc == null ? null : Iso(d.NextUtc.Value)
                };
            }
            o["done"] = done;

            var flags = new JArray();
            foreach (string f in SortedKeys(c.Flags)) flags.Add(f);
            o["flags"] = flags;

            var grants = new JObject();
            foreach (string id in SortedKeys(c.Grants.Keys))
            {
                Grant g = c.Grants[id];
                grants[id] = new JObject { ["quest"] = g.QuestId ?? "", ["createdUtc"] = Iso(g.CreatedUtc), ["lines"] = WriteLines(g.Lines) };
            }
            o["grants"] = grants;

            var offers = new JArray();
            foreach (ChainOffer co in c.ChainOffers) offers.Add(new JObject { ["quest"] = co.QuestId, ["at"] = co.AtGiver ?? "" });
            o["chainOffers"] = offers;

            if (c.TurnIn != null)
            {
                o["turnIn"] = new JObject
                {
                    ["token"] = c.TurnIn.Token,
                    ["quest"] = c.TurnIn.QuestId,
                    ["npc"] = c.TurnIn.NpcId ?? "",
                    ["issuedUtc"] = Iso(c.TurnIn.IssuedUtc),
                    ["choice"] = c.TurnIn.Choice,
                    ["takes"] = WriteLines(c.TurnIn.Takes)
                };
            }
            else o["turnIn"] = null;
            return o;
        }

        private static JArray WriteLines(List<GrantLine> lines)
        {
            var arr = new JArray();
            foreach (GrantLine l in lines)
                arr.Add(new JObject { ["kind"] = KindName(l.Kind), ["name"] = l.Name ?? "", ["count"] = l.Count, ["quality"] = l.Quality, ["amount"] = l.Amount, ["keep"] = l.Keep, ["exact"] = l.Exact });
            return arr;
        }

        private static string KindName(GrantKind k)
        {
            switch (k)
            {
                case GrantKind.Item: return "item";
                case GrantKind.SkillXp: return "skill_xp";
                case GrantKind.KeyAdd: return "key_add";
                case GrantKind.KeyRemove: return "key_remove";
                default: return "message";
            }
        }

        private static GrantKind ParseKind(string s)
        {
            switch (s)
            {
                case "item": return GrantKind.Item;
                case "skill_xp": return GrantKind.SkillXp;
                case "key_add": return GrantKind.KeyAdd;
                case "key_remove": return GrantKind.KeyRemove;
                case "message": return GrantKind.Message;
                default: throw new StoreFormatException($"a grant line has the unknown kind '{s}'");
            }
        }

        private static List<string> SortedKeys(IEnumerable<string> keys)
        {
            var list = new List<string>(keys);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // ---- read -----------------------------------------------------------------------------------------------------------------------

        internal static QuestStore Read(string json)
        {
            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (JsonException e)
            {
                throw new StoreFormatException("the store is not valid JSON: " + e.Message, e);
            }

            int format = Int(root, "format", 0);
            if (format > QuestStore.FormatVersion) throw new StoreTooNewException(format);
            if (format < 1) throw new StoreFormatException("the store has no 'format'");

            try
            {
                var store = new QuestStore
                {
                    World = Str(root, "world"),
                    WorldUid = Long(root, "worldUid", 0),
                    CatalogRev = Str(root, "catalogRev"),
                    SavedUtc = root["savedUtc"] != null && root["savedUtc"].Type != JTokenType.Null ? ParseIso((string)root["savedUtc"]) : default
                };

                if (root["boundGivers"] is JObject bound)
                {
                    foreach (var p in bound.Properties())
                    {
                        var o = (JObject)p.Value;
                        var g = new BoundGiver
                        {
                            NpcId = p.Name,
                            Role = Str(o, "role"),
                            Town = Str(o, "town"),
                            Name = Str(o, "name"),
                            Prefab = Str(o, "prefab"),
                            X = (float)Dbl(o, "x"),
                            Y = (float)Dbl(o, "y"),
                            Z = (float)Dbl(o, "z")
                        };
                        string zdo = Str(o, "zdo");
                        int colon = zdo.IndexOf(':');
                        if (colon > 0 && long.TryParse(zdo.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out long user)
                            && uint.TryParse(zdo.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint zid))
                        {
                            g.ZdoUser = user;
                            g.ZdoId = zid;
                        }
                        store.BoundGivers[p.Name] = g;
                    }
                }

                if (root["characters"] is JObject chars)
                    foreach (var p in chars.Properties()) store.Characters[p.Name] = ReadCharacter(p.Name, (JObject)p.Value);
                return store;
            }
            catch (StoreFormatException)
            {
                throw;
            }
            catch (Exception e) when (e is InvalidCastException || e is ArgumentException || e is FormatException || e is NullReferenceException || e is JsonException)
            {
                throw new StoreFormatException("the store is not shaped as expected: " + e.Message, e);
            }
        }

        private static CharacterRecord ReadCharacter(string key, JObject o)
        {
            var c = new CharacterRecord(key)
            {
                Name = Str(o, "name"),
                FirstSeenUtc = Date(o, "firstSeenUtc"),
                LastSeenUtc = Date(o, "lastSeenUtc"),
                Tracked = NullableStr(o, "tracked"),
                GrantSeq = Int(o, "grantSeq", 0)
            };

            if (o["active"] is JObject active)
            {
                foreach (var p in active.Properties())
                {
                    var a = (JObject)p.Value;
                    var q = new ActiveQuest
                    {
                        Id = p.Name,
                        Version = Int(a, "v", 1),
                        Title = Str(a, "title"),
                        AcceptedUtc = Date(a, "acceptedUtc"),
                        GiverNpc = Str(a, "giver"),
                        GiverName = Str(a, "giverName"),
                        Ready = Bool(a, "ready"),
                        ExpiresUtc = NullableDate(a, "expiresUtc")
                    };
                    if (a["objectives"] is JObject objs)
                        foreach (var op in objs.Properties()) q.Objectives[op.Name] = (int)op.Value;
                    c.Active[p.Name] = q;
                }
            }

            if (o["done"] is JObject done)
            {
                foreach (var p in done.Properties())
                {
                    var d = (JObject)p.Value;
                    c.Done[p.Name] = new DoneRecord { Count = Int(d, "count", 1), FirstUtc = Date(d, "firstUtc"), LastUtc = Date(d, "lastUtc"), NextUtc = NullableDate(d, "nextUtc") };
                }
            }

            if (o["flags"] is JArray flags)
                foreach (JToken f in flags) c.Flags.Add((string)f);

            if (o["grants"] is JObject grants)
            {
                foreach (var p in grants.Properties())
                {
                    var g = (JObject)p.Value;
                    c.Grants[p.Name] = new Grant { Id = p.Name, QuestId = Str(g, "quest"), CreatedUtc = Date(g, "createdUtc"), Lines = ReadLines(g["lines"] as JArray) };
                }
            }

            if (o["chainOffers"] is JArray offers)
                foreach (JToken t in offers) c.ChainOffers.Add(new ChainOffer { QuestId = Str((JObject)t, "quest"), AtGiver = NullableStr((JObject)t, "at") });

            if (o["turnIn"] is JObject ti && ti.Type != JTokenType.Null)
            {
                c.TurnIn = new TurnInToken
                {
                    Token = Str(ti, "token"),
                    QuestId = Str(ti, "quest"),
                    NpcId = Str(ti, "npc"),
                    IssuedUtc = Date(ti, "issuedUtc"),
                    Choice = Int(ti, "choice", 0),
                    Takes = ReadLines(ti["takes"] as JArray)
                };
            }
            return c;
        }

        private static List<GrantLine> ReadLines(JArray arr)
        {
            var list = new List<GrantLine>();
            if (arr == null) return list;
            foreach (JToken t in arr)
            {
                var o = (JObject)t;
                list.Add(new GrantLine { Kind = ParseKind(Str(o, "kind")), Name = Str(o, "name"), Count = Int(o, "count", 1), Quality = Int(o, "quality", 1), Amount = Dbl(o, "amount"), Keep = Bool(o, "keep"), Exact = Bool(o, "exact") });
            }
            return list;
        }

        private static string Str(JObject o, string key)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? "" : (string)t;
        }

        private static string NullableStr(JObject o, string key)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null) return null;
            string s = (string)t;
            return s.Length == 0 ? null : s;
        }

        private static int Int(JObject o, string key, int fallback)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? fallback : (int)t;
        }

        private static long Long(JObject o, string key, long fallback)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? fallback : (long)t;
        }

        private static double Dbl(JObject o, string key)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? 0 : (double)t;
        }

        private static bool Bool(JObject o, string key)
        {
            JToken t = o[key];
            return t != null && t.Type != JTokenType.Null && (bool)t;
        }

        private static DateTime Date(JObject o, string key)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? default : ParseIso((string)t);
        }

        private static DateTime? NullableDate(JObject o, string key)
        {
            JToken t = o[key];
            return t == null || t.Type == JTokenType.Null ? (DateTime?)null : ParseIso((string)t);
        }
    }
}
