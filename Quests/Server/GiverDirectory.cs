using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // THE SEAM THAT TURNS OTHER MODS' PEOPLE INTO THE ENGINE'S NPC LIST (docs\GIVERS-DESIGN.md section 1: "the only new code is at the seam that builds
    // the list of people"). It sits between three things and holds no game type:
    //   - the registry (Server/GiverRegistry.cs): who each registering mod says can give quests, and where they stand;
    //   - the quest sets file (Server/QuestSets.cs): which set each of them is in;
    //   - the catalog: which sets and jobs the quests ask for.
    // and it answers the two things the engine's NpcDirectory asks of it: the list of people (Compiled) and where somebody stands now (LivePosition).
    //
    // A person's set takes the place of the town the engine matches `Role@town` against. A person with no set has an empty town: it matches a quest that
    // names the job alone (`Baker`), and a quest that names a set only when that set is OPEN.
    //
    // UNMAPPED MEANS EVERYWHERE (the owner, 2026-12-14: "no, i want it to work out of the box"). A quest set that no quest-sets.json entry and no registered area
    // (QuestingQuestAPI.RegisterAreas) maps is OPEN: every giver whose job a quest of that set names offers it, wherever it stands and whatever town or set it is in
    // (NpcInfo.OpenSets, read by RoleRef.Matches), a registered person and a marked object alike. quest-sets.json is optional and only narrows: once a set IS
    // mapped, its mapping applies, as before. The server's own checks (the reach, the book's eligibility rules) are the same for an open set.
    //
    // ONE DIRECTORY PER SESSION (one world's quests). It reads the registry lazily, so a registration made before the world exists is simply there when
    // the quests load. Nothing here is read by a client.
    internal sealed class GiverDirectory
    {
        internal readonly GiverRegistry Registry;
        internal readonly AreaRegistry Areas;

        private SetFile _file = SetFile.NotThere(null);
        private Catalog _catalog = Catalog.Empty;
        private SetMap _map = SetMap.None;
        private List<NpcInfo> _resolved = new List<NpcInfo>();
        private int _builtRegistry = -1, _builtAreas = -1, _builtInputs = -1, _inputs;
        private HashSet<string> _open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Where the shipped example sits when it is still there (the session fills it in), for the line said when the file is missing; null when it is gone.</summary>
        internal Func<string> ExampleHint = () => null;

        private const string Inline = "{ \"format\": 1, \"sets\": [ { \"set\": \"set01\", \"town\": \"harbourtown\" } ] }";

        private string Hint()
        {
            string path = null;
            try
            {
                path = ExampleHint();
            }
            catch (Exception)
            {
            }
            return string.IsNullOrEmpty(path) ? " The smallest file that does something: " + Inline : " An example to copy is at " + path + ".";
        }

        /// <summary>Goes up every time the list of people or the mapping changed. The server's marks wait on it.</summary>
        internal int Version
        {
            get
            {
                Refresh();   // a registration since the last look is seen now, so a player's marks are worked out again at once
                return _version;
            }
        }

        private int _version;

        internal GiverDirectory(GiverRegistry registry, AreaRegistry areas = null)
        {
            Registry = registry ?? new GiverRegistry();
            Areas = areas ?? new AreaRegistry();
        }

        /// <summary>The quest sets nothing maps: no entry of quest-sets.json and no registered area. Every giver of a job a quest of such a set names offers it, wherever it stands.
        /// Case-insensitive; the same set object until the mapping is next rebuilt.</summary>
        internal HashSet<string> OpenSets
        {
            get
            {
                Refresh();
                return _open;
            }
        }

        /// <summary>NpcDirectory.SetAt: the set the mapping gives a place on the ground (a marked object bound with no town), null for none. Read through Map, so a registration made
        /// since the last look is seen at once and a marked object follows the areas as a registered person does (Areas.Version moves Version, the marks wait on it).</summary>
        internal string SetAt(float x, float z) => Map.SetOf("", true, x, z);

        /// <summary>The file as read (null text: not there). Cheap; the mapping is rebuilt the next time it is needed.</summary>
        internal void SetSets(SetFile file)
        {
            _file = file ?? SetFile.NotThere(null);
            _inputs++;
        }

        /// <summary>The catalog now in force: the sets quests use and the jobs they need come from it.</summary>
        internal void SetCatalog(Catalog catalog)
        {
            _catalog = catalog ?? Catalog.Empty;
            _inputs++;
        }

        internal SetMap Map
        {
            get
            {
                Refresh();
                return _map;
            }
        }

        // Rebuilds the mapping and the resolved list when the registry, the file or the catalog moved since the last build.
        private void Refresh()
        {
            Registry.People();   // asks any owner whose answer is out of date; may move Registry.Version
            if (Registry.Version == _builtRegistry && Areas.Version == _builtAreas && _inputs == _builtInputs) return;
            _builtRegistry = Registry.Version;
            _builtAreas = Areas.Version;
            _builtInputs = _inputs;

            Dictionary<string, HashSet<string>> used = SetUse.JobsBySet(_catalog);
            _map = _file.Build(used.Keys, Registry.Towns(), Areas.All());
            _open = _map.OpenSets(used.Keys);

            var list = new List<NpcInfo>();
            foreach (RegisteredPerson p in Registry.People())
            {
                string set = _map.SetOf(p.Town, p.HasPosition, p.X, p.Z);
                list.Add(new NpcInfo
                {
                    Id = p.Id,
                    Role = p.Role,
                    Town = set ?? "",
                    OpenSets = _open,
                    Name = p.Name.Length > 0 ? p.Name : p.Id,
                    X = p.X,
                    Y = p.Y,
                    Z = p.Z,
                    HasPosition = p.HasPosition
                });
            }
            _resolved = list;
            _version++;
        }

        /// <summary>NpcDirectory.Compiled: every registered person, each with the set it is in (and the open sets it counts as standing in too).</summary>
        internal IEnumerable<NpcInfo> Resolved()
        {
            Refresh();
            return _resolved;
        }

        /// <summary>NpcDirectory.LivePosition: where a registered person stands now, when its owner says so and the answer is believable (within 50 m of its post).</summary>
        internal Position? Live(string id) => Registry.Live(id);

        /// <summary>The lines about the mapping that were not said before, for the log: said once each, however often the mapping is rebuilt. A mistake in the file
        /// starts "WARNING: "; the note that the file is not there and the first line about unmapped sets are plain.</summary>
        internal List<string> NewMessages()
        {
            Refresh();
            var lines = new List<string>();
            foreach (string m in _map.Messages)
                if (_told.Add(m)) lines.Add("WARNING: " + m);   // a mistake in the file: the server logs it as a warning

            if (_map.FileMissing)
            {
                string m = "quest-sets.json is not there. That is fine: it is optional and only narrows. A quest set nothing maps is offered by every giver whose job a quest of that set names, wherever they stand (a mapping, in the file or registered by another mod, limits a set to its towns and areas)." + Hint();
                if (_told.Add(m)) lines.Add(m);
            }
            return lines;
        }

        /// <summary>The line said when the quests load: how many sets the quests use, how many are mapped (by quest-sets.json or by an area another mod registered), and which
        /// are not, and so are offered by every giver of their jobs. Said again only when it changes.</summary>
        internal string LoadLine(QuestStore store)
        {
            Refresh();
            Dictionary<string, HashSet<string>> used = SetUse.JobsBySet(_catalog);
            if (used.Count == 0) return null;
            int mappedCount = used.Count - _open.Count;
            string line = $"quest sets: the quests use {used.Count} set(s); {mappedCount} mapped" + (_open.Count == 0 ? "." : $"; not mapped, so every giver whose job they name offers them, wherever it stands: {SetFile.List(_open, 10)}. The admin command quest_sets lists them; a quest-sets.json (optional) narrows a set to towns and areas.");
            return _told.Add(line) ? line : null;
        }

        private static int BoundIn(QuestStore store, string set)
        {
            if (store == null) return 0;
            int n = 0;
            foreach (BoundGiver b in store.BoundGivers.Values)
                if (string.Equals(b.Town, set, StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }

        // ---- the admin command quest_sets ----------------------------------------------------------------------------------------------------

        /// <summary>What `quest_sets` prints: each set the quests use (and each the file maps), how it is mapped (or that it is open), how many of its jobs somebody holds, and which jobs
        /// it still lacks; then the areas other mods registered, with their owners; then everything the validator said. English: it is an admin's line.</summary>
        internal List<string> Report(QuestStore store)
        {
            Refresh();
            var lines = new List<string>();
            Dictionary<string, HashSet<string>> used = SetUse.JobsBySet(_catalog);
            IReadOnlyList<RegisteredPerson> people = Registry.People();
            var owners = new HashSet<string>(StringComparer.Ordinal);
            foreach (RegisteredPerson p in people) owners.Add(p.Owner);
            HashSet<string> mapped = _map.MappedSets();
            IReadOnlyList<RegisteredArea> areas = Areas.All();

            lines.Add($"quest sets: the quests use {used.Count} set(s); {mapped.Count} mapped ({_map.Active.Count(e => e.Index > 0) + (_map.Elsewhere != null ? 1 : 0)} by quest-sets.json, {_map.Active.Count(e => e.Index == 0)} by registered areas); {_open.Count} not mapped, so offered by every giver of their jobs wherever it stands; {people.Count} registered people" + (owners.Count > 0 ? " from " + SetFile.List(owners, 6) : "") + $"; {(store != null ? store.BoundGivers.Count : 0)} marked object(s).");

            var names = new SortedSet<string>(used.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string s in mapped) names.Add(s);
            foreach (string set in names)
            {
                used.TryGetValue(set, out HashSet<string> jobs);
                string how = _map.Describe(set);
                int bound = BoundIn(store, set);
                bool open = _open.Contains(set);
                string head = how.Length > 0 ? $"  {set}: mapped to {how}" : $"  {set}: NOT MAPPED, so open: every giver of its jobs offers it, wherever it stands";
                if (jobs == null) { lines.Add(head + "; no quest uses it."); continue; }

                var lacks = new List<string>();
                int staffed = 0;
                foreach (string job in jobs)
                {
                    if (Holds(store, set, job, open)) staffed++;
                    else lacks.Add(job);
                }
                string tail = $"; {staffed} of {jobs.Count} job(s) have somebody" + (bound > 0 ? $" ({bound} marked object(s) carry this set)" : "")
                              + (lacks.Count > 0 ? ". It still lacks: " + SetFile.List(lacks, 10) + (open ? ": nobody of those jobs is registered or marked anywhere." : how.Length > 0 ? ": nobody of those jobs stands in its towns or areas." : ".") : ".");
                lines.Add(head + tail);
            }

            lines.Add(areas.Count == 0 ? "registered areas: none." : $"registered areas: {areas.Count} from {Areas.OwnerCount} mod(s), {_map.RegisteredKept} in use, {_map.RegisteredOverridden} left out because quest-sets.json maps the same set, {_map.RegisteredUnused} for a set no quest uses.");
            foreach (RegisteredArea a in areas)
                lines.Add($"  {a.Owner}: set {a.Set}, '{a.Name}' at ({a.X.ToString("0.#", CultureInfo.InvariantCulture)}, {a.Z.ToString("0.#", CultureInfo.InvariantCulture)}) r {a.Radius.ToString("0.#", CultureInfo.InvariantCulture)}"
                          + (!used.ContainsKey(a.Set) ? "; no quest uses this set" : _map.Describe(a.Set).Contains("(registered by ") ? "" : "; left out: quest-sets.json maps this set"));
            foreach (string m in _map.Messages) lines.Add("  " + m);
            if (_map.FileMissing) lines.Add("  quest-sets.json is not there (optional)." + Hint());
            return lines;
        }

        // Somebody holds a job in a set: standing in it, or (an open set) anywhere at all.
        private bool Holds(QuestStore store, string set, string job, bool open)
        {
            foreach (NpcInfo n in _resolved)
                if ((open || string.Equals(n.Town, set, StringComparison.OrdinalIgnoreCase)) && string.Equals(n.Role, job, StringComparison.OrdinalIgnoreCase)) return true;
            if (store != null)
                foreach (BoundGiver b in store.BoundGivers.Values)
                    if ((open || string.Equals(b.Town, set, StringComparison.OrdinalIgnoreCase)) && string.Equals(b.Role, job, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
