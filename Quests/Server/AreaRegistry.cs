using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Server
{
    // ONE CIRCLE ON THE GROUND THAT ANOTHER MOD SAYS BELONGS TO A QUEST SET (QuestingQuestAPI.RegisterAreas): the same thing as an `area` entry of
    // quest-sets.json (x and z in metres, a radius), plus the name it shows an admin and the mod that registered it.
    internal sealed class RegisteredArea
    {
        internal string Owner = "";
        internal string Set = "";
        internal string Name = "";
        internal float X, Z, Radius;
    }

    // THE SERVER'S TABLE OF OTHER MODS' AREAS (QuestingQuestAPI.RegisterAreas), with no game in it. Read the way a person's set is worked out
    // (QuestSets.cs, SetFile.Build): a registered area maps its set exactly as an `area` entry of quest-sets.json does, and where the FILE maps the same
    // set the file's entries win and the registered ones are left out (said by quest_sets).
    //
    // WHERE IT RUNS, WHO DECIDES. Only on a server: the call is answered false and changes nothing anywhere else (the caller passes the process's own answer;
    // nothing here reads a packet, and the quest channel has no request that registers an area, tested). A registering mod is server code in the same
    // process and is trusted exactly as far as it is, no further: the document is checked as strictly as a file (a number that is not a number, a radius of
    // nothing, a set name with an @ sign) and one mistake refuses the WHOLE document, so a caller learns of it and the owner's old areas stand.
    //
    // ONE OWNER, ONE DOCUMENT. A call replaces everything that owner registered before; an empty list clears it. Nothing is kept across processes.
    internal sealed class AreaRegistry
    {
        internal const int MaxOwners = 32;
        internal const int MaxAreasPerOwner = 2000;
        internal const int MaxJsonChars = 1000000;
        internal const int MaxOwnerChars = 64;
        internal const int MaxNameChars = 60;

        /// <summary>The process's own table: what QuestingQuestAPI calls land in. Tests make their own.</summary>
        internal static readonly AreaRegistry Instance = new AreaRegistry();

        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, List<RegisteredArea>> _by = new Dictionary<string, List<RegisteredArea>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _signature = new Dictionary<string, string>(StringComparer.Ordinal);
        private List<RegisteredArea> _all = new List<RegisteredArea>();
        private readonly HashSet<string> _said = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>For the log; the server sets it. Said once per owner and reason.</summary>
        internal Action<string> Log;

        /// <summary>Goes up every time the areas this table holds changed (a directory built from it rebuilds when this moved).</summary>
        internal int Version { get; private set; }

        internal int OwnerCount => _order.Count;

        /// <summary>Every registered area, the owners in the order they first registered, each owner's in the order it listed them.</summary>
        internal IReadOnlyList<RegisteredArea> All() => _all;

        /// <summary>RegisterAreas. `isServer` is the caller's own answer for this process (false on a client: nothing is read or changed). True when the document was
        /// read and is now this owner's whole list (an empty list clears it); false, and the owner's old areas untouched, for a client, no owner, an owner name over
        /// MaxOwnerChars, one owner too many, or a document that cannot be used.</summary>
        internal bool Register(string owner, string areasJson, bool isServer)
        {
            if (!isServer) return false;
            owner = (owner ?? "").Trim();
            if (owner.Length == 0 || owner.Length > MaxOwnerChars) return false;
            foreach (char c in owner)
                if (char.IsControl(c)) return false;

            if (!TryParse(areasJson, owner, out List<RegisteredArea> list, out string problem))
            {
                Say("bad:" + owner + ":" + problem, $"areas: {owner}'s areas could not be used ({problem}); what it registered before stands (logged once).");
                return false;
            }

            bool had = _by.ContainsKey(owner);
            if (list.Count == 0)
            {
                if (!had) return true;   // nothing to clear
                _by.Remove(owner);
                _signature.Remove(owner);
                _order.Remove(owner);
                Rebuild();
                return true;
            }

            if (!had && _order.Count >= MaxOwners)
            {
                Say("owners", $"areas: {MaxOwners} mods have registered areas already, so {owner}'s were refused (logged once).");
                return false;
            }
            string sig = SignatureOf(list);
            if (had && _signature.TryGetValue(owner, out string old) && old == sig) return true;   // the same list again: nothing moved
            if (!had) _order.Add(owner);
            _by[owner] = list;
            _signature[owner] = sig;
            Rebuild();
            return true;
        }

        private void Rebuild()
        {
            var all = new List<RegisteredArea>();
            foreach (string o in _order)
                all.AddRange(_by[o]);
            _all = all;
            Version++;
        }

        private void Say(string once, string line)
        {
            if (_said.Add(once)) Log?.Invoke(line);
        }

        private static string SignatureOf(List<RegisteredArea> list)
        {
            var sb = new StringBuilder(list.Count * 40);
            foreach (RegisteredArea a in list)
                sb.Append(a.Set).Append('|').Append(a.Name).Append('|').Append(a.X.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(a.Z.ToString("R", CultureInfo.InvariantCulture))
                  .Append('|').Append(a.Radius.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }

        // ---- the document ------------------------------------------------------------------------------------------------------------------

        /// <summary>Reads { "format": 1, "areas": [ { "set", "name", "x", "z", "radius" } ] } (a bare list of the entries is read as well). False, with the reason in plain words,
        /// when the document as a whole cannot be used OR any entry cannot: nothing is half taken. Unknown fields are ignored, so a source may add some later.
        /// An empty list is a good answer and clears.</summary>
        internal static bool TryParse(string json, string owner, out List<RegisteredArea> areas, out string problem)
        {
            areas = new List<RegisteredArea>();
            problem = null;
            if (string.IsNullOrWhiteSpace(json)) { problem = "it gave no document"; return false; }
            if (json.Length > MaxJsonChars) { problem = "the document is " + json.Length + " characters, over the cap of " + MaxJsonChars; return false; }

            JToken root;
            try
            {
                root = JToken.Parse(json);
            }
            catch (Exception ex)
            {
                problem = "not valid JSON: " + FirstLine(ex.Message);
                return false;
            }

            JArray list;
            if (root is JArray bare) list = bare;
            else if (root is JObject top)
            {
                JToken format = top["format"];
                if (format != null && !(format.Type == JTokenType.Integer && (long)format == 1)) { problem = "\"format\" must be 1"; return false; }
                list = top["areas"] as JArray;
                if (list == null) { problem = "there is no \"areas\" list"; return false; }
            }
            else
            {
                problem = "the document must be an object with an \"areas\" list";
                return false;
            }

            if (list.Count > MaxAreasPerOwner) { problem = $"{list.Count} areas, over the cap of {MaxAreasPerOwner}"; return false; }

            int index = 0;
            foreach (JToken t in list)
            {
                index++;
                var o = t as JObject;
                if (o == null) { problem = $"area {index} is not an object"; return false; }

                string set = o["set"] != null && o["set"].Type == JTokenType.String ? ((string)o["set"]).Trim() : null;
                if (string.IsNullOrEmpty(set) || !SetFile.GoodName(set)) { problem = $"area {index} has no usable \"set\" (the name of a quest set, as text, with no @ sign and no spaces)"; return false; }

                string name = set;
                JToken nameTok = o["name"];
                if (nameTok != null && nameTok.Type != JTokenType.Null)
                {
                    string n = nameTok.Type == JTokenType.String ? ((string)nameTok).Trim() : null;
                    if (n == null || n.Length > MaxNameChars || HasControl(n)) { problem = $"area {index} (set '{set}') has a \"name\" that is not plain text of at most {MaxNameChars} characters"; return false; }
                    if (n.Length > 0) name = n;
                }

                if (!Num(o["x"], out float x) || !Num(o["z"], out float z)) { problem = $"area {index} (set '{set}') needs a number for \"x\" and for \"z\" (metres on the ground)"; return false; }
                if (!Num(o["radius"], out float r) || r <= 0f) { problem = $"area {index} (set '{set}') has no size: \"radius\" must be a number above 0 (metres)"; return false; }
                if (r > SetFile.MaxRadius) { problem = $"area {index} (set '{set}') has a radius over {SetFile.MaxRadius.ToString("0", CultureInfo.InvariantCulture)}, more than the world could hold"; return false; }

                areas.Add(new RegisteredArea { Owner = owner ?? "", Set = set, Name = name, X = x, Z = z, Radius = r });
            }
            return true;
        }

        private static bool HasControl(string s)
        {
            foreach (char c in s)
                if (char.IsControl(c)) return true;
            return false;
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

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int cut = s.IndexOf('\n');
            return (cut < 0 ? s : s.Substring(0, cut)).Trim().TrimEnd('.');
        }
    }
}
