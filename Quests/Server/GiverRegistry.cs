using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // ONE PERSON ANOTHER MOD SAYS CAN GIVE QUESTS: what QuestingQuestAPI.RegisterGivers' peopleJson answers, one entry each
    // ({ "id", "role", "town", "name", "x", "y", "z" }: the POST, where the person stands when nobody moves them).
    internal sealed class RegisteredPerson
    {
        internal string Id = "";
        internal string Role = "";
        internal string Town = "";
        internal string Name = "";
        internal float X, Y, Z;

        /// <summary>The entry had an x and a z. A person with no post cannot be reached by the range check and gives nothing.</summary>
        internal bool HasPosition;

        /// <summary>The name of the mod that registered it.</summary>
        internal string Owner = "";
    }

    // THE SERVER'S TABLE OF OTHER MODS' PEOPLE (QuestingQuestAPI.RegisterGivers and its two companions), with no game in it.
    //
    // WHERE IT RUNS, WHO DECIDES. Only on a program that is the server: a mod may register at any time, even before a world exists (a registration lasts
    // for the process), and a client process simply never asks this table anything. Nothing in it comes from a packet: the quest channel has no request
    // that registers a person, so a remote client cannot add, move or remove one (tested). A registering mod is server code in the same process and
    // is trusted exactly as far as it is, no further: a delegate that throws is logged once with its owner's name and, after MaxFaults throws, left out
    // for the session (the people of an owner whose list failed MaxFaults times are dropped; a position source that failed MaxFaults times is not asked
    // again and the person's post is used).
    //
    // WHAT IS ASKED WHEN (the Peons & Peasants worker's points A, B and D, docs\QUESTINGQUEST-API.md section 12): peopleJson when the quests load and
    // after GiversChanged, never per reach check; positionOf per reach check; both on the main thread only. An empty first answer means "not yet": the
    // owner's people are asked again on GiversChanged and nothing is kept across worlds by this class (it keeps only the last answer of each owner).
    // A person's LIVE position is used only when it lies within LiveDriftMetres of its post, whatever the source trusts: a client owns a walking
    // person's body and writes its position, so no client can carry a giver more than that.
    internal sealed class GiverRegistry
    {
        internal const int MaxFaults = 5;
        internal const int MaxPeople = 20000;
        internal const int MaxJsonChars = 4000000;
        internal const int MaxOwnerChars = 64;
        internal const int MaxIdChars = 120;
        internal const int MaxTextChars = 60;

        /// <summary>The farthest a live position may be from the post and still be believed (hard rule 3; the Peons &amp; Peasants worker's point B).</summary>
        internal const float LiveDriftMetres = 50f;

        /// <summary>The process's own table: what QuestingQuestAPI calls land in. Tests make their own.</summary>
        internal static readonly GiverRegistry Instance = new GiverRegistry();

        private sealed class Owner
        {
            internal string Name;
            internal Func<string> People;
            internal Func<string, float[]> PositionOf;
            internal int PeopleFaults, PositionFaults;
            internal bool Dirty = true;
            internal List<RegisteredPerson> Cache = new List<RegisteredPerson>();
        }

        private readonly List<Owner> _owners = new List<Owner>();
        private readonly Dictionary<string, KeyValuePair<Owner, RegisteredPerson>> _byId = new Dictionary<string, KeyValuePair<Owner, RegisteredPerson>>(StringComparer.OrdinalIgnoreCase);
        private List<RegisteredPerson> _all = new List<RegisteredPerson>();
        private bool _stale = true;

        /// <summary>For the log; the server sets it. Said once per fault or per answer that could not be read.</summary>
        internal Action<string> Log;

        private readonly HashSet<string> _said = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Goes up every time the people this table holds may have changed. A directory built from it rebuilds when this moved.</summary>
        internal int Version { get; private set; }

        internal int OwnerCount => _owners.Count;

        // ---- the three calls of the API ------------------------------------------------------------------------------------------------

        /// <summary>RegisterGivers. A second call from the same owner replaces its delegates. False for a missing owner name or people source.</summary>
        internal bool Register(string owner, Func<string> peopleJson, Func<string, float[]> positionOf)
        {
            if (string.IsNullOrWhiteSpace(owner) || owner.Length > MaxOwnerChars || peopleJson == null) return false;
            Owner o = Find(owner);
            if (o == null) _owners.Add(o = new Owner { Name = owner });
            o.People = peopleJson;
            o.PositionOf = positionOf;
            o.PeopleFaults = 0;
            o.PositionFaults = 0;
            o.Dirty = true;
            Touch();
            return true;
        }

        internal bool Unregister(string owner)
        {
            Owner o = Find(owner);
            if (o == null) return false;
            _owners.Remove(o);
            Touch();
            return true;
        }

        /// <summary>GiversChanged: the owner's people are asked again the next time the table is read.</summary>
        internal void Changed(string owner)
        {
            Owner o = Find(owner);
            if (o == null) return;
            o.Dirty = true;
            Touch();
        }

        /// <summary>A world's quests are loading: everybody is asked again (an owner's answer from a world ago is not kept).</summary>
        internal void AskAgain()
        {
            foreach (Owner o in _owners) o.Dirty = true;
            Touch();
        }

        private Owner Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Owner o in _owners)
                if (string.Equals(o.Name, name, StringComparison.Ordinal)) return o;
            return null;
        }

        private void Touch()
        {
            _stale = true;
            Version++;
        }

        // ---- reading -----------------------------------------------------------------------------------------------------------------------

        /// <summary>Everybody every owner has registered, the first owner winning an id two of them claim. Asks each owner whose answer is out of date; never throws.</summary>
        internal IReadOnlyList<RegisteredPerson> People()
        {
            bool dirty = false;
            for (int i = 0; i < _owners.Count; i++)
                if (_owners[i].Dirty) { dirty = true; break; }
            if (!dirty && !_stale) return _all;   // the common case, on every lookup: nothing to ask, nothing allocated

            bool asked = false;
            foreach (Owner o in new List<Owner>(_owners))
            {
                if (!o.Dirty) continue;
                o.Dirty = false;
                asked = true;
                Refresh(o);
            }
            if (asked || _stale) Rebuild();
            return _all;
        }

        private void Refresh(Owner o)
        {
            if (o.PeopleFaults >= MaxFaults)
            {
                o.Cache = new List<RegisteredPerson>();
                return;
            }
            string json;
            try
            {
                json = o.People();
            }
            catch (Exception ex)
            {
                o.PeopleFaults++;
                o.Cache = new List<RegisteredPerson>();
                Say("people-fault:" + o.Name, $"givers: {o.Name}'s list of people failed ({ex.GetType().Name}: {ex.Message}); its people are left out until it answers again (logged once).");
                if (o.PeopleFaults == MaxFaults) Say("people-out:" + o.Name, $"givers: {o.Name}'s list of people failed {MaxFaults} times; its people are left out for the rest of the session.");
                return;
            }

            if (!TryParsePeople(json, o.Name, out List<RegisteredPerson> people, out int skipped, out string problem))
            {
                o.PeopleFaults++;
                o.Cache = new List<RegisteredPerson>();
                Say("people-bad:" + o.Name, $"givers: {o.Name}'s list of people could not be read ({problem}); its people are left out until it answers again (logged once).");
                return;
            }
            o.Cache = people;
            if (skipped > 0) Say("people-skipped:" + o.Name, $"givers: {skipped} of {o.Name}'s people were left out (no usable id, a repeated id, or a number that is not a number) (logged once).");
        }

        private void Rebuild()
        {
            _stale = false;
            _byId.Clear();
            var all = new List<RegisteredPerson>();
            int dup = 0;
            foreach (Owner o in _owners)
            {
                foreach (RegisteredPerson p in o.Cache)
                {
                    if (_byId.ContainsKey(p.Id)) { dup++; continue; }
                    _byId[p.Id] = new KeyValuePair<Owner, RegisteredPerson>(o, p);
                    all.Add(p);
                }
            }
            if (dup > 0) Say("people-dup", $"givers: {dup} person(s) were left out because another owner already registered the same id (logged once).");
            _all = all;
        }

        /// <summary>The towns the registered people stand in (their own town ids, lower case). Empty when nobody has registered anybody yet.</summary>
        internal HashSet<string> Towns()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RegisteredPerson p in People())
                if (p.Town.Length > 0) set.Add(p.Town);
            return set;
        }

        /// <summary>Where this person stands now by its owner's own word, and only when that is within LiveDriftMetres of its post; otherwise null (the post stands).
        /// Called per reach check. Never throws.</summary>
        internal Position? Live(string id)
        {
            People();
            if (id == null || !_byId.TryGetValue(id, out KeyValuePair<Owner, RegisteredPerson> hit)) return null;
            Owner o = hit.Key;
            RegisteredPerson p = hit.Value;
            if (o.PositionOf == null || o.PositionFaults >= MaxFaults || !p.HasPosition) return null;
            float[] at;
            try
            {
                at = o.PositionOf(p.Id);
            }
            catch (Exception ex)
            {
                o.PositionFaults++;
                Say("position-fault:" + o.Name, $"givers: {o.Name}'s position source failed ({ex.GetType().Name}: {ex.Message}); the person's post is used (logged once).");
                if (o.PositionFaults == MaxFaults) Say("position-out:" + o.Name, $"givers: {o.Name}'s position source failed {MaxFaults} times; it is not asked again this session and every post stands.");
                return null;
            }
            if (at == null || at.Length < 3 || !Finite(at[0]) || !Finite(at[1]) || !Finite(at[2])) return null;
            float dx = at[0] - p.X, dz = at[2] - p.Z;
            if (dx * dx + dz * dz > LiveDriftMetres * LiveDriftMetres) return null;   // farther than a body can honestly be from its post: the post stands
            return new Position(at[0], at[1], at[2]);
        }

        private void Say(string once, string line)
        {
            if (_said.Add(once)) Log?.Invoke(line);
        }

        // ---- the people document -------------------------------------------------------------------------------------------------------------

        /// <summary>Reads the JSON array a source answers. False only when the whole answer is unusable (not JSON, not an array, too big); an entry that is not
        /// usable is skipped and counted. An empty array is a good answer ("nobody yet"). Unknown fields are ignored, so a source may add some later.</summary>
        internal static bool TryParsePeople(string json, string owner, out List<RegisteredPerson> people, out int skipped, out string problem)
        {
            people = new List<RegisteredPerson>();
            skipped = 0;
            problem = null;
            if (string.IsNullOrWhiteSpace(json)) { problem = "it answered nothing"; return false; }
            if (json.Length > MaxJsonChars) { problem = "the answer is " + json.Length + " characters, over the cap of " + MaxJsonChars; return false; }
            JArray list;
            try
            {
                list = JToken.Parse(json) as JArray;
            }
            catch (Exception ex)
            {
                problem = "not valid JSON: " + ex.Message;
                return false;
            }
            if (list == null) { problem = "the answer is not a JSON array"; return false; }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken t in list)
            {
                if (people.Count >= MaxPeople) { skipped++; continue; }
                var obj = t as JObject;
                string id = obj != null ? TextOf(obj["id"], MaxIdChars) : null;
                if (obj == null || string.IsNullOrEmpty(id) || !seen.Add(id)) { skipped++; continue; }

                var p = new RegisteredPerson
                {
                    Id = id,
                    Role = TextOf(obj["role"], MaxTextChars) ?? "",
                    Town = (TextOf(obj["town"], MaxTextChars) ?? "").ToLowerInvariant(),
                    Name = TextOf(obj["name"], MaxTextChars) ?? "",
                    Owner = owner ?? ""
                };
                if (TryNumber(obj["x"], out float x) && TryNumber(obj["z"], out float z))
                {
                    p.X = x;
                    p.Z = z;
                    p.HasPosition = true;
                    if (TryNumber(obj["y"], out float y)) p.Y = y;
                }
                else if (obj["x"] != null || obj["z"] != null) { skipped++; continue; }   // a place that is written but is not a number: the entry is wrong, not just unplaced
                people.Add(p);
            }
            return true;
        }

        private static string TextOf(JToken t, int max)
        {
            if (t == null || t.Type != JTokenType.String) return null;
            string s = ((string)t).Trim();
            if (s.Length == 0) return null;
            foreach (char c in s)
                if (char.IsControl(c)) return null;
            return s.Length <= max ? s : s.Substring(0, max);
        }

        private static bool TryNumber(JToken t, out float value)
        {
            value = 0f;
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return false;
            double d = Convert.ToDouble((object)((JValue)t).Value, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 1e7) return false;
            value = (float)d;
            return true;
        }

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f) <= 1e7f;
    }
}
