// Came from VALtimaOnline, Quests/Core/Net/Protocol.cs.
// Changed: namespace only.
using System;
using System.Collections.Generic;

namespace QuestMod.Quests.Engine
{
    // THE BYTES. Every quest message is a routed RPC carrying one ZPackage (Quests/Game/QuestRpc.cs), and every package starts with the protocol
    // number: a package from another protocol is ignored and logged once, never half-read. The writer and reader below are the two halves of what
    // a ZPackage does, so this file has no Valheim types and a test can round-trip every message through a MemoryStream.
    internal interface IPackageWriter
    {
        void Write(int value);
        void Write(long value);
        void Write(bool value);
        void Write(float value);
        void Write(string value);
    }

    internal interface IPackageReader
    {
        int ReadInt();
        long ReadLong();
        bool ReadBool();
        float ReadFloat();
        string ReadString();
    }

    internal sealed class ProtocolException : Exception
    {
        internal ProtocolException(string message) : base(message)
        {
        }
    }

    // A creature died on the machine that owns it, and the vanilla attacker flags say who hit it (design section 8.2, `kill`).
    internal sealed class KillAttacker
    {
        internal string Name = "";
        internal long CharacterUser;
        internal uint CharacterId;
    }

    internal sealed class KillReport
    {
        internal string Prefab = "";

        /// <summary>The creature's level: 1 is no stars.</summary>
        internal int Level = 1;
        internal float X;
        internal float Y;
        internal float Z;
        internal long ZdoUser;
        internal uint ZdoId;
        internal readonly List<KillAttacker> Attackers = new List<KillAttacker>();

        internal int Stars => Math.Max(0, Level - 1);
    }

    // The bind request of `vq bind`: an admin names the object under the crosshair as a giver.
    internal sealed class BindRequest
    {
        internal string NpcId = "";
        internal string Role = "";
        internal string Town = "";
        internal string Name = "";
        internal string Prefab = "";
        internal long ZdoUser;
        internal uint ZdoId;
        internal float X;
        internal float Y;
        internal float Z;

        /// <summary>True: remove the binding of this NPC id (the other fields are ignored).</summary>
        internal bool Remove;
    }

    internal sealed class MarkerEntry
    {
        internal string NpcId = "";

        /// <summary>"offer", "ready" or "progress".</summary>
        internal string Marker = "";
    }

    internal static class Protocol
    {
        internal const int Version = 1;

        // Lists are read with a bound: a hostile or broken package must not ask for a million entries.
        private const int MaxList = 512;
        private const int MaxText = 4000;

        internal static void Begin(IPackageWriter w) => w.Write(Version);

        // Reads the protocol number. False when it is not ours: the caller drops the package.
        internal static bool Accept(IPackageReader r, out int found)
        {
            found = r.ReadInt();
            return found == Version;
        }

        private static int ReadCount(IPackageReader r, int max = MaxList)
        {
            int n = r.ReadInt();
            if (n < 0 || n > max) throw new ProtocolException("a list of " + n + " entries is not allowed");
            return n;
        }

        private static string ReadText(IPackageReader r)
        {
            string s = r.ReadString() ?? "";
            if (s.Length > MaxText) throw new ProtocolException("a text of " + s.Length + " characters is not allowed");
            return s;
        }

        // ---- requests (client to server) -------------------------------------------------------------------------------------------------

        internal static void WriteSync(IPackageWriter w) => Begin(w);

        internal static void WriteTalk(IPackageWriter w, string npcId)
        {
            Begin(w);
            w.Write(npcId ?? "");
        }

        internal static string ReadTalk(IPackageReader r) => ReadText(r);

        internal static void WriteQuestAtNpc(IPackageWriter w, string questId, string npcId)
        {
            Begin(w);
            w.Write(questId ?? "");
            w.Write(npcId ?? "");
        }

        internal static void ReadQuestAtNpc(IPackageReader r, out string questId, out string npcId)
        {
            questId = ReadText(r);
            npcId = ReadText(r);
        }

        internal static void WriteTurnIn(IPackageWriter w, string questId, string npcId, int choice)
        {
            Begin(w);
            w.Write(questId ?? "");
            w.Write(npcId ?? "");
            w.Write(choice);
        }

        internal static void ReadTurnIn(IPackageReader r, out string questId, out string npcId, out int choice)
        {
            questId = ReadText(r);
            npcId = ReadText(r);
            choice = r.ReadInt();
        }

        internal static void WriteQuest(IPackageWriter w, string questId)
        {
            Begin(w);
            w.Write(questId ?? "");
        }

        internal static string ReadQuest(IPackageReader r) => ReadText(r);

        internal static void WriteTrack(IPackageWriter w, string questId, bool on)
        {
            Begin(w);
            w.Write(questId ?? "");
            w.Write(on);
        }

        internal static void ReadTrack(IPackageReader r, out string questId, out bool on)
        {
            questId = ReadText(r);
            on = r.ReadBool();
        }

        internal static void WriteTaken(IPackageWriter w, string token, bool ok, string reason)
        {
            Begin(w);
            w.Write(token ?? "");
            w.Write(ok);
            w.Write(reason ?? "");
        }

        internal static void ReadTaken(IPackageReader r, out string token, out bool ok, out string reason)
        {
            token = ReadText(r);
            ok = r.ReadBool();
            reason = ReadText(r);
        }

        internal static void WriteAck(IPackageWriter w, IList<string> ids)
        {
            Begin(w);
            w.Write(ids.Count);
            foreach (string id in ids) w.Write(id ?? "");
        }

        internal static List<string> ReadIds(IPackageReader r)
        {
            int n = ReadCount(r);
            var list = new List<string>(n);
            for (int i = 0; i < n; i++) list.Add(ReadText(r));
            return list;
        }

        internal static void WriteKill(IPackageWriter w, KillReport k)
        {
            Begin(w);
            w.Write(k.Prefab ?? "");
            w.Write(k.Level);
            w.Write(k.X);
            w.Write(k.Y);
            w.Write(k.Z);
            w.Write(k.ZdoUser);
            w.Write((long)k.ZdoId);
            w.Write(k.Attackers.Count);
            foreach (KillAttacker a in k.Attackers)
            {
                w.Write(a.Name ?? "");
                w.Write(a.CharacterUser);
                w.Write((long)a.CharacterId);
            }
        }

        internal static KillReport ReadKill(IPackageReader r)
        {
            var k = new KillReport
            {
                Prefab = ReadText(r),
                Level = r.ReadInt(),
                X = r.ReadFloat(),
                Y = r.ReadFloat(),
                Z = r.ReadFloat(),
                ZdoUser = r.ReadLong(),
                ZdoId = (uint)r.ReadLong()
            };
            int n = ReadCount(r, 64);
            for (int i = 0; i < n; i++)
                k.Attackers.Add(new KillAttacker { Name = ReadText(r), CharacterUser = r.ReadLong(), CharacterId = (uint)r.ReadLong() });
            return k;
        }

        internal static void WriteBind(IPackageWriter w, BindRequest b)
        {
            Begin(w);
            w.Write(b.Remove);
            w.Write(b.NpcId ?? "");
            w.Write(b.Role ?? "");
            w.Write(b.Town ?? "");
            w.Write(b.Name ?? "");
            w.Write(b.Prefab ?? "");
            w.Write(b.ZdoUser);
            w.Write((long)b.ZdoId);
            w.Write(b.X);
            w.Write(b.Y);
            w.Write(b.Z);
        }

        internal static BindRequest ReadBind(IPackageReader r) => new BindRequest
        {
            Remove = r.ReadBool(),
            NpcId = ReadText(r),
            Role = ReadText(r),
            Town = ReadText(r),
            Name = ReadText(r),
            Prefab = ReadText(r),
            ZdoUser = r.ReadLong(),
            ZdoId = (uint)r.ReadLong(),
            X = r.ReadFloat(),
            Y = r.ReadFloat(),
            Z = r.ReadFloat()
        };

        // ---- state (server to client) ----------------------------------------------------------------------------------------------------

        internal static void WriteJournal(IPackageWriter w, JournalState j)
        {
            Begin(w);
            w.Write(j.CatalogRev ?? "");
            w.Write(j.Tracked ?? "");
            w.Write(j.MaxActive);
            w.Write(j.Active.Count);
            foreach (JournalQuest q in j.Active)
            {
                w.Write(q.Id ?? "");
                w.Write(q.Version);
                w.Write(q.State ?? JournalStates.Active);
                w.Write(q.Title ?? "");
                w.Write(q.GiverNpc ?? "");
                w.Write(q.GiverName ?? "");
                w.Write(q.TurnInName ?? "");
                w.Write(q.TurnInHint ?? "");
                w.Write(q.TimeLeftSeconds);
                w.Write(q.Objectives.Count);
                foreach (var kv in q.Objectives)
                {
                    w.Write(kv.Key ?? "");
                    w.Write(kv.Value);
                }
            }
            w.Write(j.Done.Count);
            foreach (JournalDone d in j.Done)
            {
                w.Write(d.Id ?? "");
                w.Write(d.Times);
                w.Write(d.CooldownSeconds);
            }
        }

        internal static JournalState ReadJournal(IPackageReader r)
        {
            var j = new JournalState { CatalogRev = ReadText(r), Tracked = ReadText(r), MaxActive = r.ReadInt() };
            int n = ReadCount(r);
            for (int i = 0; i < n; i++)
            {
                var q = new JournalQuest
                {
                    Id = ReadText(r),
                    Version = r.ReadInt(),
                    State = ReadText(r),
                    Title = ReadText(r),
                    GiverNpc = ReadText(r),
                    GiverName = ReadText(r),
                    TurnInName = ReadText(r),
                    TurnInHint = ReadText(r),
                    TimeLeftSeconds = r.ReadInt()
                };
                int m = ReadCount(r, 64);
                for (int k = 0; k < m; k++) q.Objectives.Add(new KeyValuePair<string, int>(ReadText(r), r.ReadInt()));
                j.Active.Add(q);
            }
            int dn = ReadCount(r);
            for (int i = 0; i < dn; i++) j.Done.Add(new JournalDone { Id = ReadText(r), Times = r.ReadInt(), CooldownSeconds = r.ReadInt() });
            return j;
        }

        internal static void WriteDialog(IPackageWriter w, DialogState d)
        {
            Begin(w);
            w.Write(d.NpcId ?? "");
            w.Write(d.NpcName ?? "");
            w.Write(d.NpcRole ?? "");
            w.Write(d.NpcTown ?? "");
            w.Write(d.NothingText ?? "");
            w.Write(d.Entries.Count);
            foreach (DialogEntry e in d.Entries)
            {
                w.Write(e.QuestId ?? "");
                w.Write(e.State ?? "");
                w.Write(e.Reason ?? "");
                w.Write(e.SecondsLeft);
                w.Write(e.Choices);
                w.Write(e.Title ?? "");
                w.Write(e.Text ?? "");
            }
        }

        internal static DialogState ReadDialog(IPackageReader r)
        {
            var d = new DialogState { NpcId = ReadText(r), NpcName = ReadText(r), NpcRole = ReadText(r), NpcTown = ReadText(r), NothingText = ReadText(r) };
            int n = ReadCount(r);
            for (int i = 0; i < n; i++)
            {
                d.Entries.Add(new DialogEntry
                {
                    QuestId = ReadText(r),
                    State = ReadText(r),
                    Reason = ReadText(r),
                    SecondsLeft = r.ReadInt(),
                    Choices = r.ReadInt(),
                    Title = ReadText(r),
                    Text = ReadText(r)
                });
            }
            return d;
        }

        internal static void WriteLines(IPackageWriter w, List<GrantLine> lines)
        {
            w.Write(lines.Count);
            foreach (GrantLine l in lines)
            {
                w.Write((int)l.Kind);
                w.Write(l.Name ?? "");
                w.Write(l.Count);
                w.Write(l.Quality);
                w.Write((float)l.Amount);
                w.Write(l.Keep);
                w.Write(l.Exact);
            }
        }

        internal static List<GrantLine> ReadLines(IPackageReader r)
        {
            int n = ReadCount(r, 64);
            var list = new List<GrantLine>(n);
            for (int i = 0; i < n; i++)
            {
                int kind = r.ReadInt();
                if (kind < 0 || kind > (int)GrantKind.Message) throw new ProtocolException("unknown grant kind " + kind);
                list.Add(new GrantLine { Kind = (GrantKind)kind, Name = ReadText(r), Count = r.ReadInt(), Quality = r.ReadInt(), Amount = r.ReadFloat(), Keep = r.ReadBool(), Exact = r.ReadBool() });
            }
            return list;
        }

        internal static void WriteGrants(IPackageWriter w, IList<Grant> grants)
        {
            Begin(w);
            w.Write(grants.Count);
            foreach (Grant g in grants)
            {
                w.Write(g.Id ?? "");
                w.Write(g.QuestId ?? "");
                WriteLines(w, g.Lines);
            }
        }

        internal static List<Grant> ReadGrants(IPackageReader r)
        {
            int n = ReadCount(r, 64);
            var list = new List<Grant>(n);
            for (int i = 0; i < n; i++) list.Add(new Grant { Id = ReadText(r), QuestId = ReadText(r), Lines = ReadLines(r) });
            return list;
        }

        internal static void WriteTake(IPackageWriter w, TakeRequest t)
        {
            Begin(w);
            w.Write(t.Token ?? "");
            w.Write(t.QuestId ?? "");
            w.Write(t.NpcId ?? "");
            WriteLines(w, t.Takes);
            WriteLines(w, t.MayGive);
        }

        internal static TakeRequest ReadTake(IPackageReader r)
        {
            var t = new TakeRequest { Token = ReadText(r), QuestId = ReadText(r), NpcId = ReadText(r) };
            t.Takes.AddRange(ReadLines(r));
            t.MayGive.AddRange(ReadLines(r));
            return t;
        }

        internal static void WriteNotice(IPackageWriter w, Notice n)
        {
            Begin(w);
            w.Write(n.Kind ?? "");
            w.Write(n.QuestId ?? "");
            w.Write(n.ObjectiveId ?? "");
            w.Write(n.Have);
            w.Write(n.Need);
            w.Write(n.Text ?? "");
        }

        internal static Notice ReadNotice(IPackageReader r) =>
            new Notice { Kind = ReadText(r), QuestId = ReadText(r), ObjectiveId = ReadText(r), Have = r.ReadInt(), Need = r.ReadInt(), Text = ReadText(r) };

        internal static void WriteDenied(IPackageWriter w, string request, string reason)
        {
            Begin(w);
            w.Write(request ?? "");
            w.Write(reason ?? "");
        }

        internal static void ReadDenied(IPackageReader r, out string request, out string reason)
        {
            request = ReadText(r);
            reason = ReadText(r);
        }

        internal static void WriteMarkers(IPackageWriter w, IList<MarkerEntry> markers)
        {
            Begin(w);
            w.Write(markers.Count);
            foreach (MarkerEntry m in markers)
            {
                w.Write(m.NpcId ?? "");
                w.Write(m.Marker ?? "");
            }
        }

        internal static List<MarkerEntry> ReadMarkers(IPackageReader r)
        {
            int n = ReadCount(r);
            var list = new List<MarkerEntry>(n);
            for (int i = 0; i < n; i++) list.Add(new MarkerEntry { NpcId = ReadText(r), Marker = ReadText(r) });
            return list;
        }
    }
}
