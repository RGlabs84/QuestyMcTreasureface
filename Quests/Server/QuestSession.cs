using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using QuestMod.Quests.Engine;

namespace QuestMod.Quests.Server
{
    // WHAT A READ OF THE QUEST FOLDER DID.
    internal sealed class ReloadResult
    {
        public bool Applied;          // the book now holds the catalog this read produced
        public bool KeptOld;          // a file was not valid JSON: the catalog the book already held stays (the engine's rule, design 4.4)
        public string Summary = "";   // one line, for the log
        public LoadResult Load;       // the read itself, for its diagnostics
        public List<string> Messages = new List<string>();   // what the quest sets mapping and the givers have to say now (said once each: GiverDirectory.NewMessages)
    }

    // THE REAL BOOK'S LIFE ON DISK, WITH NO GAME IN IT (milestone 2, slice 3): the quest folder, the save file, the engine book over
    // them, and the three things that happen over time: a change in the quest folder, a save, and the end. QuestServer brings the game's
    // facts (the config folder, the world's name and uid, the game index) and calls the clock; tools/quest-offline/ServeTests.cs
    // drives this class as it is, with temp folders and a fake clock, including a "restart".
    //
    // HARD RULE 3 still holds here by construction: the folder and the save file are the SERVER's files, this class exists only on
    // a program that is the server, and nothing in it reads a packet.
    internal sealed class QuestSession
    {
        /// <summary>How long a save waits after the last one when only a decision changed something (a world save always writes at once).</summary>
        internal const double AutosaveSeconds = 60.0;

        private readonly IClock _clock;
        private readonly IGameIndex _index;
        private string _fingerprint;
        private bool _haveCatalog;
        private long _savedRevision;
        private DateTime _nextAutosave;

        internal readonly string QuestFolder;
        internal readonly string SavePath;
        internal readonly StoreFile Disk;
        internal readonly EngineQuestBook Book;

        /// <summary>The people other mods registered and the sets they are in (milestone 4). Its list is the engine's NpcDirectory's `Compiled`.</summary>
        internal readonly GiverDirectory Givers;

        /// <summary>The quests other mods registered; null when the session was opened without a hub.</summary>
        internal readonly OutsideQuestRegistry Outside;

        /// <summary>The server-owned quest sets file, in the folder ABOVE the quest folder (the loader reads every *.json inside it), and its example beside it.</summary>
        internal readonly string SetsPath, SetsExamplePath;

        private readonly Func<OutsideLimits> _limits;
        private string _setsStamp = "";
        private int _outsideSeen;
        private int _givers;

        /// <summary>What happened while opening, one line each, for the log: the folder, the starter set, the save file's messages and the first read.</summary>
        internal readonly List<string> Messages = new List<string>();

        /// <summary>The last read of the folder (null before the first).</summary>
        internal LoadResult Last { get; private set; }

        /// <summary>Why the last write failed, or null. The caller says it in the log, not every time.</summary>
        internal string LastError { get; private set; }

        internal bool Closed { get; private set; }

        private QuestSession(string questFolder, string savePath, StoreFile disk, IGameIndex index, IClock clock, EngineQuestBook book, LoadResult first,
            GiverDirectory givers, OutsideQuestRegistry outside, Func<OutsideLimits> limits)
        {
            QuestFolder = questFolder;
            SavePath = savePath;
            Disk = disk;
            _index = index;
            _clock = clock;
            Book = book;
            Last = first;
            Givers = givers;
            Outside = outside;
            _limits = limits;
            SetsPath = ServeRules.SetsPathOf(questFolder);
            SetsExamplePath = ServeRules.SetsExamplePathOf(questFolder);
            givers.ExampleHint = () => File.Exists(SetsExamplePath) ? SetsExamplePath : null;
            _setsStamp = ServeRules.StampOf(SetsPath);
            _outsideSeen = outside != null ? outside.Version : 0;
            _haveCatalog = true;
            _savedRevision = book.Revision;
            _nextAutosave = clock.UtcNow.AddSeconds(AutosaveSeconds);
            _fingerprint = ServeRules.Fingerprint(questFolder);
        }

        // Opens the world's quest state: writes the starter set when the quest folder is new, opens the save file (the engine's safe reading:
        // a damaged file is set aside and the last good copy used, or the store runs read-only and says so), reads the folder and builds
        // the book. `indexFor` makes the game index over the directory of givers (the loader asks it which npcs and prefabs exist).
        // Never throws for what is in a file; throws only for a programming error.
        internal static QuestSession Open(string questFolder, string savePath, string worldName, long worldUid, Func<NpcDirectory, IGameIndex> indexFor,
            IClock clock, IRandom random, EngineOptions options, GiverHub hub = null, Func<OutsideLimits> limits = null)
        {
            clock = clock ?? SystemClock.Instance;
            var messages = new List<string>();

            bool wroteStarter = ServeRules.EnsureStarter(questFolder, ServeRules.StarterText(), out string problem);
            if (wroteStarter)
            {
                messages.Add("the quest folder did not exist: wrote the starter quests to " + questFolder);
                // the example of quest-sets.json, once, beside the quest folder (never inside it: every .json in there is read as a quest file)
                if (ServeRules.EnsureSetsExample(questFolder, ServeRules.SetsExampleText(), out string sproblem)) messages.Add("wrote an example of quest-sets.json to " + ServeRules.SetsExamplePathOf(questFolder));
                else if (sproblem != null) messages.Add("WARNING: " + sproblem);
            }
            else if (problem != null) messages.Add("WARNING: " + problem);

            StoreFile disk = StoreFile.Open(savePath, worldName, worldUid, clock.UtcNow);
            foreach (string m in disk.Messages) messages.Add((m.StartsWith("READ-ONLY", StringComparison.Ordinal) ? "ERROR: " : "") + m);

            // ONE directory of givers, made here: the loader's index asks it who exists, the book looks givers up in it, and the registered people are its list.
            var npcs = new NpcDirectory(disk.Store);
            var givers = new GiverDirectory(hub != null ? hub.Givers : new GiverRegistry(), hub?.Areas);
            npcs.Compiled = () => givers.Resolved();
            npcs.OpenSets = () => givers.OpenSets;
            npcs.SetAt = givers.SetAt;
            npcs.LivePosition = id => givers.Live(id);
            hub?.Givers.AskAgain();

            IGameIndex index = indexFor(npcs);
            LoadResult first = Read(questFolder, index, hub?.Outside, limits);
            givers.SetCatalog(first.Catalog);
            givers.SetSets(ReadSets(ServeRules.SetsPathOf(questFolder)));
            var book = new EngineQuestBook(first.Catalog, disk.Store, clock, random, options, npcs) { DirectoryVersion = () => givers.Version };
            disk.Store.CatalogRev = first.Catalog.Revision;

            var session = new QuestSession(questFolder, savePath, disk, index, clock, book, first, givers, hub?.Outside, limits);
            session.Messages.AddRange(messages);
            session.Messages.Add(Summarize(first, "the quest folder " + questFolder));
            session.Messages.AddRange(session.GiverNews());
            return session;
        }

        // The quest folder's files, and (when a hub is given) the quests other mods registered, each as its own source; then the server's own rules for the
        // second kind (Server/OutsideQuests.cs) between the reader and the validator.
        private static LoadResult Read(string folder, IGameIndex index, OutsideQuestRegistry outside, Func<OutsideLimits> limits)
        {
            List<QuestSource> sources = QuestLoader.ReadFolder(folder, 1, "quests");
            OutsideLimits lim = limits != null ? limits() : new OutsideLimits();
            Dictionary<string, string> prefixes = outside != null ? outside.Prefixes() : new Dictionary<string, string>();
            if (outside != null) sources.AddRange(outside.Sources(lim));
            return QuestLoader.Load(sources, index, catalog => OutsideRules.Apply(catalog, prefixes, lim));
        }

        // The mapping file, or "not there". Never throws: a file that cannot be read says so and counts as broken.
        private static SetFile ReadSets(string path)
        {
            try
            {
                if (!File.Exists(path)) return SetFile.NotThere(Path.GetFileName(path));
                return SetFile.Parse(File.ReadAllText(path, Encoding.UTF8), Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                var broken = new SetFile { Broken = true, Name = Path.GetFileName(path) };
                broken.Messages.Add($"{broken.Name} could not be read: {ex.Message}. No set is mapped until it can be, so every set is offered by every giver of its jobs, wherever they stand.");
                return broken;
            }
        }

        /// <summary>The lines about the givers and the sets that were not said yet (the mapping's mistakes, the sets nobody is mapped to): for the log, once each.
        /// Called when the session opens, after a reload and by the server when the registered people changed.</summary>
        internal List<string> GiverNews()
        {
            var lines = new List<string>(Givers.NewMessages());
            string load = Givers.LoadLine(Disk.Store);
            if (load != null) lines.Add(load);
            _givers = Givers.Version;
            return lines;
        }

        /// <summary>True when the registered people or the mapping moved since GiverNews was last called (the server then says what is new).</summary>
        internal bool GiversMoved() => Givers.Version != _givers;

        internal static string Summarize(LoadResult r, string what)
        {
            string credits = r.Catalog.CreditSummary();
            return $"{what}: {r.Summary.Quests} quests ({r.Summary.Enabled} on), {r.Summary.Givers} givers, {r.Summary.Errors} errors, {r.Summary.Warnings} warnings (rev {r.Catalog.Revision})"
                   + (credits.Length > 0 ? $"; quests by {credits}" : "");
        }

        // ---- the quest folder, read again -----------------------------------------------------------------------------------------------

        /// <summary>True when a quest file was added, removed or saved since the last read (cheap: names, sizes and times only).</summary>
        internal bool FolderChanged() => !string.Equals(_fingerprint, ServeRules.Fingerprint(QuestFolder), StringComparison.Ordinal);

        /// <summary>True when quest-sets.json appeared, went or was saved since it was last read (it is not a quest file, so FolderChanged says nothing of it).</summary>
        internal bool SetsChanged() => !string.Equals(_setsStamp, ServeRules.StampOf(SetsPath), StringComparison.Ordinal);

        /// <summary>True when a mod registered, dropped or changed its quests since the last read.</summary>
        internal bool OutsideChanged() => Outside != null && Outside.Version != _outsideSeen;

        /// <summary>Reads the folder and, when every file is valid JSON, swaps the new catalog into the book in one step. A file that is NOT
        /// valid JSON leaves the catalog the book holds as it was and says so: a broken edit can never blank the quest list.</summary>
        internal ReloadResult Reload()
        {
            _fingerprint = ServeRules.Fingerprint(QuestFolder);   // before the read: a file saved meanwhile is seen as a change next time
            _setsStamp = ServeRules.StampOf(SetsPath);
            _outsideSeen = Outside != null ? Outside.Version : 0;
            Givers.Registry.AskAgain();
            LoadResult r = Read(QuestFolder, _index, Outside, _limits);
            var result = new ReloadResult { Load = r, Summary = Summarize(r, "catalog") };
            if (r.ParseFailed && _haveCatalog)
            {
                result.KeptOld = true;
                result.Summary = "a quest file is not valid JSON, so the previous catalog stays. " + result.Summary;
                return result;
            }
            Givers.SetCatalog(r.Catalog);
            Givers.SetSets(ReadSets(SetsPath));
            Book.ReplaceCatalog(r.Catalog);
            Disk.Store.CatalogRev = r.Catalog.Revision;
            Last = r;
            result.Applied = true;
            result.Messages = GiverNews();
            return result;
        }

        /// <summary>The poll the server makes every few seconds: a read only when the quest folder, quest-sets.json or a registered mod's quests changed. Null when none did.</summary>
        internal ReloadResult PollFolder() => FolderChanged() || SetsChanged() || OutsideChanged() ? Reload() : null;

        // ---- saving ---------------------------------------------------------------------------------------------------------------------

        /// <summary>The server's own bookkeeping changed (a giver was bound, a name noted): the next save writes.</summary>
        internal void MarkChanged() => Book.Touch();

        /// <summary>Writes the save file. `force` is a world save or the end: it writes even when nothing moved (the file and the world are
        /// never far apart). Without it, only when something moved. False only when a write was due and failed (the store is read-only, or the
        /// disk said no): see LastError.</summary>
        internal bool Flush(bool force)
        {
            if (Closed) return true;
            if (!force && Book.Revision == _savedRevision) return true;
            long revision = Book.Revision;
            DateTime now = _clock.UtcNow;
            _nextAutosave = now.AddSeconds(AutosaveSeconds);
            if (Disk.Save(now, out string error))
            {
                _savedRevision = revision;
                LastError = null;
                return true;
            }
            LastError = error;
            return false;
        }

        /// <summary>The periodic save: writes only when something moved since the last write and AutosaveSeconds have passed.</summary>
        internal bool Autosave()
        {
            if (Closed || Book.Revision == _savedRevision || _clock.UtcNow < _nextAutosave) return true;
            return Flush(false);
        }

        /// <summary>The end of the world: one last write, then nothing more is written.</summary>
        internal bool Close()
        {
            if (Closed) return true;
            bool ok = Flush(true);
            Closed = true;
            return ok;
        }
    }
}
