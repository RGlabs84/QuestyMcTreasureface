// Came from VALtimaOnline, Quests/Core/State/StoreFile.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuestMod.Quests.Engine
{
    // THE STORE ON DISK (design section 6.4). Written atomically (a temp file is written, flushed and swapped in), with the last version kept as
    // `.bak` and five older copies rotated beside it. A file that cannot be read is moved aside as `.corrupt-<time>`, and the newest copy that does
    // read takes its place. When no copy reads, the store runs READ-ONLY: it holds what happens in memory but never writes, because a bad read
    // followed by a write would truncate the only file there is (PLAYER-IDENTITY-FACTS.md, checklist item 4). A file written for another world with
    // the same name (the world was deleted and made again) is moved aside as well, so a new world never inherits the old one's quests.
    internal sealed class StoreFile
    {
        private const int Rotations = 5;
        private static readonly TimeSpan RotateEvery = TimeSpan.FromMinutes(30);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        internal readonly string Path;
        internal QuestStore Store;

        /// <summary>True when nothing is written: no valid copy of an unreadable file exists, or the file is from a newer version.</summary>
        internal bool ReadOnly { get; private set; }
        internal string ReadOnlyReason { get; private set; }

        /// <summary>What happened while opening, one line each, for the log and the admins.</summary>
        internal readonly List<string> Messages = new List<string>();

        internal DateTime LastSavedUtc;
        internal int Saves;
        private DateTime _rotated;

        private StoreFile(string path)
        {
            Path = path;
        }

        // Opens the store for a world: reads the file, or starts an empty one. Never throws.
        internal static StoreFile Open(string path, string world, long worldUid, DateTime now)
        {
            var file = new StoreFile(path);
            try
            {
                file.Load(world, worldUid, now);
            }
            catch (Exception e)
            {
                file.Store = NewStore(world, worldUid, now);
                file.GoReadOnly("the store could not be opened: " + e.Message);
            }
            return file;
        }

        private static QuestStore NewStore(string world, long worldUid, DateTime now) => new QuestStore { World = world ?? "", WorldUid = worldUid, SavedUtc = now };

        private void GoReadOnly(string reason)
        {
            ReadOnly = true;
            ReadOnlyReason = reason;
            Messages.Add("READ-ONLY: " + reason + ". Progress is kept in memory and is not saved until an admin acts (vq store accept-empty).");
        }

        // Clears read-only: the empty store in memory becomes the store, and the next save writes it. The unreadable file stays quarantined.
        internal void AcceptEmpty()
        {
            ReadOnly = false;
            ReadOnlyReason = null;
            Messages.Add("the empty store was accepted; the next save writes it");
        }

        private List<string> Candidates()
        {
            var list = new List<string> { Path, Path + ".bak" };
            for (int i = 1; i <= Rotations; i++) list.Add(Path + ".rot" + i.ToString(CultureInfo.InvariantCulture));
            return list;
        }

        private void Load(string world, long worldUid, DateTime now)
        {
            string dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            bool anyCopy = false;
            foreach (string c in Candidates())
                if (File.Exists(c)) anyCopy = true;
            if (!anyCopy)
            {
                Store = NewStore(world, worldUid, now);
                Messages.Add("no store yet: starting an empty one at " + Path);
                return;
            }

            string firstProblem = null;
            bool quarantinedMain = false;
            foreach (string candidate in Candidates())
            {
                if (!File.Exists(candidate)) continue;
                bool isMain = candidate == Path;
                QuestStore loaded;
                try
                {
                    loaded = StoreJson.Read(File.ReadAllText(candidate, Encoding.UTF8));
                }
                catch (StoreTooNewException e)
                {
                    // a newer version's file: never touched, never replaced
                    Store = NewStore(world, worldUid, now);
                    GoReadOnly(e.Message + " (" + System.IO.Path.GetFileName(candidate) + ")");
                    return;
                }
                catch (Exception e)
                {
                    if (firstProblem == null) firstProblem = System.IO.Path.GetFileName(candidate) + ": " + e.Message;
                    if (isMain) quarantinedMain = Quarantine(candidate, now);
                    continue;
                }

                // the same world name but another world: set the file aside and start empty (no read-only: this is not damage)
                if (loaded.WorldUid != 0 && worldUid != 0 && loaded.WorldUid != worldUid)
                {
                    string aside = Path + ".world-" + loaded.WorldUid.ToString(CultureInfo.InvariantCulture);
                    try
                    {
                        if (File.Exists(aside)) File.Delete(aside);
                        File.Move(candidate, aside);
                    }
                    catch (Exception e)
                    {
                        Store = NewStore(world, worldUid, now);
                        GoReadOnly("the store belongs to another world (uid " + loaded.WorldUid + ") and could not be moved aside: " + e.Message);
                        return;
                    }
                    Store = NewStore(world, worldUid, now);
                    Messages.Add($"the store was written for another world called '{loaded.World}' (uid {loaded.WorldUid}); it was moved to {System.IO.Path.GetFileName(aside)} and an empty store starts");
                    return;
                }

                Store = loaded;
                if (string.IsNullOrEmpty(Store.World)) Store.World = world ?? "";
                if (Store.WorldUid == 0) Store.WorldUid = worldUid;
                if (!isMain || firstProblem != null)
                    Messages.Add($"the store file could not be read ({firstProblem}); it was restored from {System.IO.Path.GetFileName(candidate)} ({Store.Characters.Count} characters). Progress since that copy was written is lost.");
                else
                    Messages.Add($"loaded the store: {Store.Characters.Count} characters, {Store.BoundGivers.Count} bound givers");
                return;
            }

            // no copy reads: nothing may be written over what is there
            Store = NewStore(world, worldUid, now);
            GoReadOnly("no copy of the store can be read (" + firstProblem + ")" + (quarantinedMain ? "; the unreadable file was moved aside" : ""));
        }

        private bool Quarantine(string file, DateTime now)
        {
            string target = file + ".corrupt-" + now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            try
            {
                File.Move(file, target);
                Messages.Add("the unreadable store was moved to " + System.IO.Path.GetFileName(target));
                return true;
            }
            catch (Exception e)
            {
                Messages.Add("the unreadable store could not be moved aside: " + e.Message);
                return false;
            }
        }

        // Writes the store. False when it is read-only or the write failed (the message says why). The old file is never touched until the new
        // one is complete on disk.
        internal bool Save(DateTime now, out string error)
        {
            error = null;
            if (ReadOnly)
            {
                error = "the store is read-only: " + ReadOnlyReason;
                return false;
            }
            string tmp = Path + ".tmp";
            try
            {
                Store.SavedUtc = now;
                string json = StoreJson.Write(Store);
                string dir = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Utf8.GetBytes(json);
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(Path))
                {
                    RotateIfDue(now);
                    SwapIn(tmp);
                }
                else File.Move(tmp, Path);

                LastSavedUtc = now;
                Saves++;
                return true;
            }
            catch (Exception e)
            {
                error = "the store could not be saved: " + e.Message;
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch (Exception)
                {
                }
                return false;
            }
        }

        private void SwapIn(string tmp)
        {
            string bak = Path + ".bak";
            try
            {
                File.Replace(tmp, Path, bak);
            }
            catch (Exception)
            {
                // a file system without Replace: copy the old one to .bak, then put the new one in place
                File.Copy(Path, bak, true);
                File.Delete(Path);
                File.Move(tmp, Path);
            }
        }

        // The five older copies: one is taken at most every half hour (by the clock the caller passes in, and once at the first save after
        // the server starts), from the file about to be replaced.
        private void RotateIfDue(DateTime now)
        {
            string first = Path + ".rot1";
            if (_rotated != default && now - _rotated < RotateEvery && File.Exists(first)) return;
            _rotated = now;
            for (int i = Rotations; i >= 2; i--)
            {
                string from = Path + ".rot" + (i - 1).ToString(CultureInfo.InvariantCulture);
                string to = Path + ".rot" + i.ToString(CultureInfo.InvariantCulture);
                if (!File.Exists(from)) continue;
                File.Copy(from, to, true);
            }
            File.Copy(Path, first, true);
        }
    }
}
