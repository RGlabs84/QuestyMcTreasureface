// The safe writing is the quest store's (Quests/Engine/State/StoreFile.cs, itself the old mod's), for a file of this mod's own: a temp file written and flushed, swapped in
// with the old one kept as .bak, three older copies rotated beside it every half hour, a file that cannot be read moved aside and the newest copy that reads
// put back, and READ-ONLY (nothing ever written) when no copy reads.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Treasure
{
    internal sealed class TreasureFormatException : Exception
    {
        internal TreasureFormatException(string message) : base(message)
        {
        }
    }

    internal sealed class TreasureTooNewException : Exception
    {
        internal TreasureTooNewException(string message) : base(message)
        {
        }
    }

    // THE TREASURE FILE'S TEXT. Version 1. WHY A FILE OF ITS OWN and not a part of <world>.questmod.json: the quest store is strict about its own schema (an
    // unknown key is an error, and 920 engine checks pin it), it is per CHARACTER, and a damaged treasure file must never switch the quests read-only. Treasure
    // state is the WORLD's: who may open which chest, which spot a map names. It sits beside the quest file as <world>.questmod-treasure.json and is written
    // at the same moments (every world save, the autosave, the end), so the two never drift far apart.
    internal static class TreasureJson
    {
        internal const int Format = 1;

        internal static string Write(TreasureSnapshot s, string world, long worldUid, DateTime savedUtc)
        {
            var maps = new JArray();
            foreach (MapRecord m in s.Maps)
                maps.Add(new JObject
                {
                    ["id"] = m.Id,
                    ["level"] = m.Level,
                    ["x"] = m.X,
                    ["z"] = m.Z,
                    ["holder"] = m.Holder,
                    ["serial"] = m.Serial,
                    ["read"] = m.Read,
                    ["dug"] = m.Dug,
                    ["dugBy"] = m.DugBy,
                    ["issuedAt"] = m.IssuedAt
                });
            var chests = new JArray();
            foreach (ChestRecord c in s.Chests)
                chests.Add(new JObject
                {
                    ["id"] = c.Id,
                    ["level"] = c.Level,
                    ["x"] = c.X,
                    ["y"] = c.Y,
                    ["z"] = c.Z,
                    ["digger"] = c.Digger,
                    ["diggerName"] = c.DiggerName,
                    ["raisedAt"] = c.RaisedAt,
                    ["opened"] = c.Opened,
                    ["openedAt"] = c.OpenedAt,
                    ["seed"] = c.Seed.ToString("x16", CultureInfo.InvariantCulture)
                });
            var root = new JObject
            {
                ["format"] = Format,
                ["world"] = world ?? "",
                ["worldUid"] = worldUid,
                ["savedUtc"] = savedUtc.ToString("o", CultureInfo.InvariantCulture),
                ["serial"] = s.Serial,
                ["maps"] = maps,
                ["chests"] = chests
            };
            return root.ToString(Newtonsoft.Json.Formatting.Indented);
        }

        internal static TreasureSnapshot Read(string text, out string world, out long worldUid)
        {
            JObject root;
            try
            {
                root = JObject.Parse(text);
            }
            catch (Exception e)
            {
                throw new TreasureFormatException("not valid JSON: " + e.Message);
            }
            int format = Int(root, "format", 0);
            if (format > Format) throw new TreasureTooNewException("the treasure file is version " + format + " and this mod reads " + Format);
            if (format < 1) throw new TreasureFormatException("no format number");

            world = (string)root["world"] ?? "";
            worldUid = root["worldUid"] != null ? (long)root["worldUid"] : 0L;
            var s = new TreasureSnapshot { Serial = Int(root, "serial", 0) };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (root["maps"] is JArray maps)
            {
                foreach (JToken t in maps)
                {
                    if (!(t is JObject o)) throw new TreasureFormatException("a map entry is not an object");
                    string id = (string)o["id"] ?? "";
                    if (id.Length == 0 || id.Length > TreasureBook.MaxIdLength || !seen.Add("m:" + id)) throw new TreasureFormatException("a map has no usable id: '" + id + "'");
                    s.Maps.Add(new MapRecord
                    {
                        Id = id,
                        Level = TreasureRules.ClampLevel(Int(o, "level", 0)),
                        X = Float(o, "x"),
                        Z = Float(o, "z"),
                        Holder = (string)o["holder"] ?? "",
                        Serial = Int(o, "serial", 0),
                        Read = Bool(o, "read"),
                        Dug = Bool(o, "dug"),
                        DugBy = (string)o["dugBy"] ?? "",
                        IssuedAt = Double(o, "issuedAt")
                    });
                }
            }
            if (root["chests"] is JArray chests)
            {
                foreach (JToken t in chests)
                {
                    if (!(t is JObject o)) throw new TreasureFormatException("a chest entry is not an object");
                    string id = (string)o["id"] ?? "";
                    if (id.Length == 0 || id.Length > TreasureBook.MaxIdLength || !seen.Add("c:" + id)) throw new TreasureFormatException("a chest has no usable id: '" + id + "'");
                    string seed = (string)o["seed"] ?? "0";
                    if (!ulong.TryParse(seed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong seedValue)) throw new TreasureFormatException("a chest has a seed that is not hex: '" + seed + "'");
                    s.Chests.Add(new ChestRecord
                    {
                        Id = id,
                        Level = TreasureRules.ClampLevel(Int(o, "level", 0)),
                        X = Float(o, "x"),
                        Y = Float(o, "y"),
                        Z = Float(o, "z"),
                        Digger = (string)o["digger"] ?? "",
                        DiggerName = (string)o["diggerName"] ?? "",
                        RaisedAt = Double(o, "raisedAt"),
                        Opened = Bool(o, "opened"),
                        OpenedAt = Double(o, "openedAt"),
                        Seed = seedValue
                    });
                }
            }
            return s;
        }

        private static int Int(JObject o, string key, int fallback) => o[key] != null && o[key].Type == JTokenType.Integer ? (int)o[key] : fallback;
        private static float Float(JObject o, string key) => o[key] != null ? (float)o[key] : 0f;
        private static double Double(JObject o, string key) => o[key] != null ? (double)o[key] : 0.0;
        private static bool Bool(JObject o, string key) => o[key] != null && (bool)o[key];
    }

    internal sealed class TreasureFile
    {
        private const int Rotations = 3;
        private static readonly TimeSpan RotateEvery = TimeSpan.FromMinutes(30);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        internal readonly string Path;
        internal TreasureSnapshot Loaded = new TreasureSnapshot();

        /// <summary>True when nothing is written: no valid copy of an unreadable file exists, or the file is from a newer version.</summary>
        internal bool ReadOnly { get; private set; }
        internal string ReadOnlyReason { get; private set; }
        internal readonly List<string> Messages = new List<string>();
        internal int Saves;
        private DateTime _rotated;

        private TreasureFile(string path)
        {
            Path = path;
        }

        /// <summary>Opens the world's treasure file: reads it, or starts empty. Never throws.</summary>
        internal static TreasureFile Open(string path, string world, long worldUid)
        {
            var file = new TreasureFile(path);
            try
            {
                file.Load(world, worldUid);
            }
            catch (Exception e)
            {
                file.Loaded = new TreasureSnapshot();
                file.GoReadOnly("the treasure file could not be opened: " + e.Message);
            }
            return file;
        }

        private void GoReadOnly(string reason)
        {
            ReadOnly = true;
            ReadOnlyReason = reason;
            Messages.Add("READ-ONLY: " + reason + ". Treasure maps work in memory and nothing is saved until an admin acts (quest_treasure_unlock).");
        }

        /// <summary>Clears read-only: the empty state in memory becomes the state, and the next save writes it. The unreadable file stays set aside.</summary>
        internal void AcceptEmpty()
        {
            ReadOnly = false;
            ReadOnlyReason = null;
            Messages.Add("the empty treasure state was accepted; the next save writes it");
        }

        private List<string> Candidates()
        {
            var list = new List<string> { Path, Path + ".bak" };
            for (int i = 1; i <= Rotations; i++) list.Add(Path + ".rot" + i.ToString(CultureInfo.InvariantCulture));
            return list;
        }

        private void Load(string world, long worldUid)
        {
            string dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            bool anyCopy = false;
            foreach (string c in Candidates())
                if (File.Exists(c)) anyCopy = true;
            if (!anyCopy)
            {
                Messages.Add("no treasure file yet: starting an empty one at " + Path);
                return;
            }

            string firstProblem = null;
            bool quarantinedMain = false;
            foreach (string candidate in Candidates())
            {
                if (!File.Exists(candidate)) continue;
                bool isMain = candidate == Path;
                TreasureSnapshot loaded;
                string fileWorld;
                long fileUid;
                try
                {
                    loaded = TreasureJson.Read(File.ReadAllText(candidate, Encoding.UTF8), out fileWorld, out fileUid);
                }
                catch (TreasureTooNewException e)
                {
                    GoReadOnly(e.Message + " (" + System.IO.Path.GetFileName(candidate) + ")");
                    return;
                }
                catch (Exception e)
                {
                    if (firstProblem == null) firstProblem = System.IO.Path.GetFileName(candidate) + ": " + e.Message;
                    if (isMain) quarantinedMain = Quarantine(candidate);
                    continue;
                }

                // the same world name but another world: set the file aside and start empty (not damage)
                if (fileUid != 0 && worldUid != 0 && fileUid != worldUid)
                {
                    string aside = Path + ".world-" + fileUid.ToString(CultureInfo.InvariantCulture);
                    try
                    {
                        if (File.Exists(aside)) File.Delete(aside);
                        File.Move(candidate, aside);
                    }
                    catch (Exception e)
                    {
                        GoReadOnly("the treasure file belongs to another world (uid " + fileUid + ") and could not be moved aside: " + e.Message);
                        return;
                    }
                    Messages.Add($"the treasure file was written for another world called '{fileWorld}' (uid {fileUid}); it was moved to {System.IO.Path.GetFileName(aside)} and an empty one starts");
                    return;
                }

                Loaded = loaded;
                if (!isMain || firstProblem != null)
                    Messages.Add($"the treasure file could not be read ({firstProblem}); it was restored from {System.IO.Path.GetFileName(candidate)} ({loaded.Maps.Count} maps, {loaded.Chests.Count} chests). What happened since that copy was written is lost.");
                else
                    Messages.Add($"loaded the treasure file: {loaded.Maps.Count} maps, {loaded.Chests.Count} chests");
                return;
            }

            GoReadOnly("no copy of the treasure file can be read (" + firstProblem + ")" + (quarantinedMain ? "; the unreadable file was moved aside" : ""));
        }

        private bool Quarantine(string file)
        {
            string target = file + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            try
            {
                File.Move(file, target);
                Messages.Add("the unreadable treasure file was moved to " + System.IO.Path.GetFileName(target));
                return true;
            }
            catch (Exception e)
            {
                Messages.Add("the unreadable treasure file could not be moved aside: " + e.Message);
                return false;
            }
        }

        /// <summary>Writes the file. False when it is read-only or the write failed (error says why). The old file is never touched until the new one is complete on disk.</summary>
        internal bool Save(TreasureSnapshot snapshot, string world, long worldUid, DateTime now, out string error)
        {
            error = null;
            if (ReadOnly)
            {
                error = "the treasure file is read-only: " + ReadOnlyReason;
                return false;
            }
            string tmp = Path + ".tmp";
            try
            {
                string json = TreasureJson.Write(snapshot, world, worldUid, now);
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
                Saves++;
                return true;
            }
            catch (Exception e)
            {
                error = "the treasure file could not be saved: " + e.Message;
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
                File.Copy(Path, bak, true);
                File.Delete(Path);
                File.Move(tmp, Path);
            }
        }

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
