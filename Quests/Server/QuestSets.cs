using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // QUEST SETS (docs\GIVERS-DESIGN.md sections 2 to 4; the owner's page-2 answer f03: "by job AND quest set, mapped by an admin in a small file").
    //
    // A quest's giver is a job in a set, in the old files' own form: `Baker@set01`. The engine already matches `Role@town` against each person's role
    // and town, so a set's name goes where the town's name was, and the only new code is the seam that tells each registered person which set it is in.
    // That is what this file does, from the server-owned file quest-sets.json:
    //
    //   { "format": 1,
    //     "sets": [ { "set": "set01", "town": "harbourtown" },
    //               { "set": "set02", "towns": ["northwatch", "saltmarsh"] },
    //               { "set": "set03", "area": { "x": 1200, "z": -340, "radius": 250 } } ],
    //     "elsewhere": "set01" }
    //
    // A town is a Peons & Peasants town id (a person's own town). An area is a circle on the ground in metres (x and z, radius): for a world with no
    // towns, or for a person placed by hand outside one. A set may have several entries, and an entry several towns or areas (`areas` is a list of
    // circles). `elsewhere` is the set of every person no entry claims.
    //
    // WHICH SET A PERSON IS IN, the first that fits: (1) the entry that names the person's town; (2) the smallest area the person's post lies in; (3) `elsewhere`;
    // (4) none (the person gives no set quest). The post is where the server's own table says the person stands, never a position a client reports.
    //
    // A MISTAKE SWITCHES OFF ONE ENTRY, NOT THE FILE. Every message below says the line and what is wrong in plain words; nothing is guessed. The file is
    // the SERVER'S: it is read on the server only, from the folder above the quest folder (the loader reads every *.json inside the quest folder, so this
    // file must not be there). Admin and log lines are English, as every console and log line of the mod is.

    internal struct SetArea
    {
        internal float X, Z, Radius;
        internal string Owner;   // the mod that registered this circle (QuestingQuestAPI.RegisterAreas); null for a circle of the file
        internal string Label;   // its name, for quest_sets (registered circles only)
    }

    internal sealed class SetEntry
    {
        internal int Index;        // 1-based, as an admin counts entries in the file
        internal int Line;
        internal string Set = "";
        internal readonly List<string> Towns = new List<string>();
        internal readonly List<SetArea> Areas = new List<SetArea>();
    }

    // THE FILE AS IT READ, before anything is known about the quests or the towns: its shape. Build() then checks it against both.
    internal sealed class SetFile
    {
        internal const int MaxFileChars = 1000000;
        internal const int MaxEntries = 500;
        internal const float MaxRadius = 40000f;

        internal bool Missing;
        internal bool Broken;                       // the file as a whole cannot be used: every set is unmapped until it is mended
        internal readonly List<string> Messages = new List<string>();
        internal readonly List<SetEntry> Entries = new List<SetEntry>();
        internal string Elsewhere;                  // null: not given
        internal int ElsewhereLine;
        internal string Name = "quest-sets.json";

        internal static SetFile NotThere(string name) => new SetFile { Missing = true, Name = name ?? "quest-sets.json" };

        internal static SetFile Parse(string text, string name)
        {
            var f = new SetFile { Name = name ?? "quest-sets.json" };
            if (text == null) { f.Missing = true; return f; }
            if (text.Length > MaxFileChars)
            {
                f.Broken = true;
                f.Messages.Add($"{f.Name} is {text.Length} characters long, over the cap of {MaxFileChars}: no set is mapped until it is made smaller, so every set is offered by every giver of its jobs, wherever they stand.");
                return f;
            }

            JToken root;
            try
            {
                // the same reading as a quest file: comments are allowed (the shipped example has some), line numbers are kept, one value per file
                using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                {
                    var settings = new JsonLoadSettings { CommentHandling = CommentHandling.Ignore, LineInfoHandling = LineInfoHandling.Load };
                    bool any;
                    do any = reader.Read();
                    while (any && reader.TokenType == JsonToken.Comment);
                    if (!any)
                    {
                        f.Broken = true;
                        f.Messages.Add($"{f.Name} is empty. No set is mapped until it holds one JSON object with a \"sets\" list, so every set is offered by every giver of its jobs, wherever they stand.");
                        return f;
                    }
                    root = JToken.Load(reader, settings);
                    while (reader.Read())
                        if (reader.TokenType != JsonToken.Comment)
                            throw new JsonReaderException("there is more after the end of the first value: a file holds one", "", reader.LineNumber, reader.LinePosition, null);
                }
            }
            catch (JsonReaderException ex)
            {
                f.Broken = true;
                f.Messages.Add($"{f.Name} is not valid JSON (line {ex.LineNumber}, column {ex.LinePosition}): {FirstLine(ex.Message)}. No set is mapped until it is mended, so every set is offered by every giver of its jobs, wherever they stand.");
                return f;
            }
            catch (Exception ex)
            {
                f.Broken = true;
                f.Messages.Add($"{f.Name} could not be read: {FirstLine(ex.Message)}. No set is mapped until it is mended, so every set is offered by every giver of its jobs, wherever they stand.");
                return f;
            }

            var top = root as JObject;
            if (top == null)
            {
                f.Broken = true;
                f.Messages.Add($"{f.Name}: the file must be one JSON object with a \"sets\" list, but it holds {Describe(root)}. No set is mapped until it is mended, so every set is offered by every giver of its jobs, wherever they stand.");
                return f;
            }

            JToken format = top["format"];
            if (format != null && !(format.Type == JTokenType.Integer && (long)format == 1))
            {
                f.Broken = true;
                f.Messages.Add($"{f.Name}{At(format)}: \"format\" is {format.ToString(Formatting.None)}, and this version reads format 1 only. No set is mapped until it is changed, so every set is offered by every giver of its jobs, wherever they stand.");
                return f;
            }

            foreach (JProperty p in top.Properties())
                if (p.Name != "format" && p.Name != "sets" && p.Name != "elsewhere")
                    f.Messages.Add($"{f.Name}{At(p)}: the field \"{p.Name}\" is not one this version knows and is ignored.");

            if (!(top["sets"] is JArray sets))
            {
                f.Messages.Add($"{f.Name}: there is no \"sets\" list (a list of entries like {{ \"set\": \"set01\", \"town\": \"harbourtown\" }}), so no set is mapped to a town or an area.");
            }
            else
            {
                int index = 0;
                foreach (JToken item in sets)
                {
                    index++;
                    if (index > MaxEntries)
                    {
                        f.Messages.Add($"{f.Name}: only the first {MaxEntries} entries are read; the {sets.Count - MaxEntries} after them are ignored.");
                        break;
                    }
                    ReadEntry(f, item, index);
                }
            }

            JToken els = top["elsewhere"];
            if (els != null)
            {
                string e = els.Type == JTokenType.String ? ((string)els).Trim() : null;
                if (string.IsNullOrEmpty(e) || !GoodName(e)) f.Messages.Add($"{f.Name}{At(els)}: \"elsewhere\" must be the name of one set, as text; it is ignored.");
                else
                {
                    f.Elsewhere = e;
                    f.ElsewhereLine = Line(els);
                }
            }
            return f;
        }

        private static void ReadEntry(SetFile f, JToken item, int index)
        {
            string where = $"{f.Name}{At(item)}: entry {index}";
            var obj = item as JObject;
            if (obj == null)
            {
                f.Messages.Add($"{where} is {Describe(item)}, not an object like {{ \"set\": \"set01\", \"town\": \"harbourtown\" }}; it is switched off.");
                return;
            }

            JToken setTok = obj["set"];
            string set = setTok != null && setTok.Type == JTokenType.String ? ((string)setTok).Trim() : null;
            if (string.IsNullOrEmpty(set) || !GoodName(set))
            {
                f.Messages.Add($"{where} has no usable \"set\" (the name of a quest set, as text, with no @ sign); it is switched off.");
                return;
            }
            where += $" (set '{set}')";

            foreach (JProperty p in obj.Properties())
                if (p.Name != "set" && p.Name != "town" && p.Name != "towns" && p.Name != "area" && p.Name != "areas")
                    f.Messages.Add($"{where}: the field \"{p.Name}\" is not one this version knows and is ignored.");

            var entry = new SetEntry { Index = index, Line = Line(item), Set = set };
            bool bad = false;

            if (obj["town"] != null) bad |= !AddTown(f, entry, obj["town"], where);
            if (obj["towns"] != null)
            {
                if (obj["towns"] is JArray towns)
                {
                    foreach (JToken t in towns) bad |= !AddTown(f, entry, t, where);
                }
                else
                {
                    f.Messages.Add($"{where}: \"towns\" must be a list of town names, but it is {Describe(obj["towns"])}; the entry is switched off.");
                    bad = true;
                }
            }
            if (obj["area"] != null) bad |= !AddArea(f, entry, obj["area"], where);
            if (obj["areas"] != null)
            {
                if (obj["areas"] is JArray areas)
                {
                    foreach (JToken a in areas) bad |= !AddArea(f, entry, a, where);
                }
                else
                {
                    f.Messages.Add($"{where}: \"areas\" must be a list of circles, but it is {Describe(obj["areas"])}; the entry is switched off.");
                    bad = true;
                }
            }

            if (bad) return;   // the reason is already said
            if (entry.Towns.Count == 0 && entry.Areas.Count == 0)
            {
                f.Messages.Add($"{where} names no town and no area (give it a \"town\", a list of \"towns\" or an \"area\"); it is switched off.");
                return;
            }
            f.Entries.Add(entry);
        }

        private static bool AddTown(SetFile f, SetEntry entry, JToken t, string where)
        {
            string town = t != null && t.Type == JTokenType.String ? ((string)t).Trim().ToLowerInvariant() : null;
            if (string.IsNullOrEmpty(town) || town.Length > GiverRegistry.MaxTextChars)
            {
                f.Messages.Add($"{where}{At(t)}: a town must be the name of a town, as text; the entry is switched off.");
                return false;
            }
            if (!entry.Towns.Contains(town)) entry.Towns.Add(town);
            return true;
        }

        private static bool AddArea(SetFile f, SetEntry entry, JToken t, string where)
        {
            var o = t as JObject;
            if (o == null)
            {
                f.Messages.Add($"{where}{At(t)}: an area must be an object like {{ \"x\": 1200, \"z\": -340, \"radius\": 250 }}, but it is {Describe(t)}; the entry is switched off.");
                return false;
            }
            bool x = Num(o["x"], out float ax), z = Num(o["z"], out float az), r = Num(o["radius"], out float ar);
            if (!x || !z)
            {
                f.Messages.Add($"{where}{At(o)}: an area needs a number for \"x\" and for \"z\" (metres on the ground); the entry is switched off.");
                return false;
            }
            if (!r || ar <= 0f)
            {
                f.Messages.Add($"{where}{At(o)}: the area has no size: \"radius\" must be a number above 0 (metres); the entry is switched off.");
                return false;
            }
            if (ar > MaxRadius)
            {
                f.Messages.Add($"{where}{At(o)}: the area's radius {ar.ToString(CultureInfo.InvariantCulture)} is more than the world could hold (the most is {MaxRadius.ToString("0", CultureInfo.InvariantCulture)}); the entry is switched off.");
                return false;
            }
            entry.Areas.Add(new SetArea { X = ax, Z = az, Radius = ar });
            return true;
        }

        private static bool Num(JToken t, out float v)
        {
            v = 0f;
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
            double d = Convert.ToDouble(((JValue)t).Value, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 1e7) return false;
            v = (float)d;
            return true;
        }

        internal static bool GoodName(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length > GiverRegistry.MaxTextChars || s.IndexOf('@') >= 0) return false;
            foreach (char c in s)
                if (char.IsControl(c) || char.IsWhiteSpace(c)) return false;
            return true;
        }

        private static string At(JToken t)
        {
            int line = Line(t);
            return line > 0 ? $" (line {line})" : "";
        }

        private static int Line(JToken t) => t is IJsonLineInfo info && info.HasLineInfo() ? info.LineNumber : 0;

        private static string Describe(JToken t)
        {
            switch (t == null ? JTokenType.Null : t.Type)
            {
                case JTokenType.Array: return "a list";
                case JTokenType.Object: return "an object";
                case JTokenType.String: return "text";
                case JTokenType.Integer:
                case JTokenType.Float: return "a number";
                case JTokenType.Boolean: return "true or false";
                default: return "nothing";
            }
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int cut = s.IndexOf('\n');
            return (cut < 0 ? s : s.Substring(0, cut)).Trim().TrimEnd('.');
        }

        // ---- checking the file against the world ---------------------------------------------------------------------------------------

        /// <summary>Checks each entry against the sets the quests use and the towns the registered people stand in, and keeps the entries that pass.
        /// `knownTowns` null or empty means nobody has registered anybody yet: a town is then not refused (an empty first answer means "not yet"),
        /// and is refused only once there are towns to compare it with.
        /// `registered` is the areas other mods registered (QuestingQuestAPI.RegisterAreas): each works as an `area` entry of the file, except that where the file
        /// maps the same set (an entry that passed, or `elsewhere`) the FILE's mapping wins and the registered circles of that set are left out. A circle of a set no quest uses
        /// is left out without a word (a mod may register every set it has). With the file missing or broken the registered areas still map their sets.</summary>
        internal SetMap Build(ICollection<string> usedSets, ICollection<string> knownTowns, IEnumerable<RegisteredArea> registered = null)
        {
            var map = new SetMap { FileMissing = Missing, FileBroken = Broken, EntriesInFile = Entries.Count };
            map.Messages.AddRange(Messages);

            var used = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // lower case name -> the quests' own spelling
            if (usedSets != null) foreach (string s in usedSets) used[s] = s;
            if (!Missing && !Broken) BuildFile(map, used, knownTowns);
            AddRegistered(map, used, registered);
            return map;
        }

        private static void AddRegistered(SetMap map, Dictionary<string, string> used, IEnumerable<RegisteredArea> registered)
        {
            if (registered == null) return;
            HashSet<string> byFile = map.MappedSets();   // before any registered circle is added: the file's own
            var made = new Dictionary<string, SetEntry>(StringComparer.OrdinalIgnoreCase);
            var overridden = new List<string>();
            foreach (RegisteredArea a in registered)
            {
                if (a == null) continue;
                if (!used.TryGetValue(a.Set, out string spelling)) { map.RegisteredUnused++; continue; }
                if (byFile.Contains(spelling))
                {
                    string line = $"{a.Owner}'s area for set '{spelling}'";
                    if (!overridden.Contains(line)) overridden.Add(line);
                    map.RegisteredOverridden++;
                    continue;
                }
                if (!made.TryGetValue(spelling, out SetEntry e))
                {
                    made[spelling] = e = new SetEntry { Index = 0, Line = 0, Set = spelling };
                    map.Active.Add(e);
                }
                e.Areas.Add(new SetArea { X = a.X, Z = a.Z, Radius = a.Radius, Owner = a.Owner, Label = a.Name });
                map.RegisteredKept++;
            }
            map.RegisteredOverriddenNote = overridden;
        }

        private void BuildFile(SetMap map, Dictionary<string, string> used, ICollection<string> knownTowns)
        {
            bool townsKnown = knownTowns != null && knownTowns.Count > 0;
            var townSet = new HashSet<string>(knownTowns ?? new string[0], StringComparer.OrdinalIgnoreCase);

            var claimed = new Dictionary<string, SetEntry>(StringComparer.OrdinalIgnoreCase);   // town -> the entry that has it
            foreach (SetEntry e in Entries)
            {
                string where = $"{Name}{(e.Line > 0 ? $" (line {e.Line})" : "")}: entry {e.Index} (set '{e.Set}')";
                if (!used.TryGetValue(e.Set, out string spelling))
                {
                    map.Messages.Add($"{where}: no quest uses the set '{e.Set}', so this entry is switched off. {Nearest(e.Set, used.Values)}");
                    continue;
                }

                string badTown = null;
                if (townsKnown)
                    foreach (string t in e.Towns)
                        if (!townSet.Contains(t)) { badTown = t; break; }
                if (badTown != null)
                {
                    map.Messages.Add($"{where}: the town '{badTown}' is not one the registered people stand in, so this entry is switched off. The towns they stand in: {List(townSet, 12)}.");
                    continue;
                }

                string twice = null;
                SetEntry other = null;
                foreach (string t in e.Towns)
                    if (claimed.TryGetValue(t, out other)) { twice = t; break; }
                if (twice != null)
                {
                    map.Messages.Add($"{where}: the town '{twice}' is already claimed by entry {other.Index} (set '{other.Set}'), so this entry is switched off. A town belongs to one set.");
                    continue;
                }

                foreach (string t in e.Towns) claimed[t] = e;
                var on = new SetEntry { Index = e.Index, Line = e.Line, Set = spelling };
                on.Towns.AddRange(e.Towns);
                on.Areas.AddRange(e.Areas);
                map.Active.Add(on);
            }

            if (Elsewhere != null)
            {
                if (used.TryGetValue(Elsewhere, out string spelling)) map.Elsewhere = spelling;
                else map.Messages.Add($"{Name}{(ElsewhereLine > 0 ? $" (line {ElsewhereLine})" : "")}: \"elsewhere\" names the set '{Elsewhere}', which no quest uses, so it is ignored. {Nearest(Elsewhere, used.Values)}");
            }
        }

        private static string Nearest(string name, ICollection<string> names)
        {
            if (names.Count == 0) return "No quest uses any set yet (a quest names a set in its giver: Baker@set01).";
            var scored = new List<KeyValuePair<int, string>>();
            foreach (string n in names) scored.Add(new KeyValuePair<int, string>(Distance(name.ToLowerInvariant(), n.ToLowerInvariant()), n));
            scored.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : string.CompareOrdinal(a.Value, b.Value));
            var close = new List<string>();
            foreach (var kv in scored)
                if (kv.Key <= Math.Max(2, name.Length / 3) && close.Count < 3) close.Add(kv.Value);
            if (close.Count > 0) return "The nearest set names that quests use: " + string.Join(", ", close) + ".";
            var all = new List<string>(names);
            all.Sort(StringComparer.Ordinal);
            return "The sets quests use: " + List(all, 8) + ".";
        }

        internal static string List(IEnumerable<string> items, int max)
        {
            var list = new List<string>(items);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            if (list.Count == 0) return "none";
            return list.Count <= max ? string.Join(", ", list) : string.Join(", ", list.GetRange(0, max)) + $" and {list.Count - max} more";
        }

        private static int Distance(string a, string b)
        {
            int[] prev = new int[b.Length + 1], cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                int[] t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }
    }

    // THE MAPPING IN FORCE: the entries that passed, and what was said about the rest.
    internal sealed class SetMap
    {
        internal bool FileMissing, FileBroken;
        internal int EntriesInFile;
        internal readonly List<SetEntry> Active = new List<SetEntry>();
        internal string Elsewhere;
        internal readonly List<string> Messages = new List<string>();

        /// <summary>What the registered areas (QuestingQuestAPI.RegisterAreas) came to: circles kept, circles left out because the file maps their set, circles of sets no quest uses.</summary>
        internal int RegisteredKept, RegisteredOverridden, RegisteredUnused;
        internal List<string> RegisteredOverriddenNote = new List<string>();

        internal static readonly SetMap None = new SetMap { FileMissing = true };

        /// <summary>The set a person is in (design section 3), or null for none. `town` is the person's own town id.</summary>
        internal string SetOf(string town, bool hasPosition, float x, float z)
        {
            if (!string.IsNullOrEmpty(town))
                foreach (SetEntry e in Active)
                    foreach (string t in e.Towns)
                        if (string.Equals(t, town, StringComparison.OrdinalIgnoreCase)) return e.Set;

            if (hasPosition)
            {
                string best = null;
                float bestRadius = float.MaxValue;
                foreach (SetEntry e in Active)
                    foreach (SetArea a in e.Areas)
                    {
                        float dx = x - a.X, dz = z - a.Z;
                        if (dx * dx + dz * dz <= a.Radius * a.Radius && a.Radius < bestRadius)
                        {
                            best = e.Set;
                            bestRadius = a.Radius;
                        }
                    }
                if (best != null) return best;
            }
            return Elsewhere;
        }

        /// <summary>The sets some entry (or `elsewhere`) maps.</summary>
        internal HashSet<string> MappedSets()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SetEntry e in Active) set.Add(e.Set);
            if (Elsewhere != null) set.Add(Elsewhere);
            return set;
        }

        /// <summary>The sets quests use that nothing maps (no entry of the file, no `elsewhere`, no registered area): OPEN, offered by every giver of the jobs they name, wherever
        /// it stands ("unmapped means everywhere", the owner, 2026-12-14). Once a set is mapped its mapping applies as before.</summary>
        internal HashSet<string> OpenSets(IEnumerable<string> usedSets)
        {
            HashSet<string> mapped = MappedSets();
            var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (usedSets != null)
                foreach (string s in usedSets)
                    if (!mapped.Contains(s)) open.Add(s);
            return open;
        }

        internal string Describe(string set)
        {
            var parts = new List<string>();
            var towns = new List<string>();
            var areas = new List<string>();
            foreach (SetEntry e in Active)
            {
                if (!string.Equals(e.Set, set, StringComparison.OrdinalIgnoreCase)) continue;
                towns.AddRange(e.Towns);
                foreach (SetArea a in e.Areas)
                    areas.Add($"({a.X.ToString("0.#", CultureInfo.InvariantCulture)}, {a.Z.ToString("0.#", CultureInfo.InvariantCulture)}) r {a.Radius.ToString("0.#", CultureInfo.InvariantCulture)}"
                              + (a.Owner != null ? $" (registered by {a.Owner}: {a.Label})" : ""));
            }
            if (towns.Count > 0) parts.Add("towns " + string.Join(", ", towns));
            if (areas.Count > 0) parts.Add("areas " + string.Join(", ", areas));
            if (Elsewhere != null && string.Equals(Elsewhere, set, StringComparison.OrdinalIgnoreCase)) parts.Add("everybody else (elsewhere)");
            return parts.Count == 0 ? "" : string.Join("; ", parts);
        }
    }

    // WHAT THE QUESTS ASK FOR: the sets they use and, for each, the jobs they need somebody to hold.
    internal static class SetUse
    {
        /// <summary>Every set a quest names: the town part of a giver's role (`Baker@set01`) or of a talk objective's role.</summary>
        internal static Dictionary<string, HashSet<string>> JobsBySet(Catalog catalog)
        {
            var sets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            if (catalog == null) return sets;
            Action<RoleRef> add = r =>
            {
                if (string.IsNullOrEmpty(r.Town) || string.IsNullOrEmpty(r.Role)) return;
                if (!sets.TryGetValue(r.Town, out HashSet<string> jobs)) sets[r.Town] = jobs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                jobs.Add(r.Role);
            };
            foreach (GiverDef g in catalog.Givers)
                foreach (RoleRef r in g.Roles) add(r);
            foreach (QuestDef q in catalog.Quests)
                foreach (ObjectiveDef o in q.Objectives)
                    if (o.Target != null && o.Target.Role != null) add(o.Target.Role.Value);
            return sets;
        }
    }
}
