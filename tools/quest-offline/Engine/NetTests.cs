// Came from VALtimaOnline, tools/VALtima.Quests.Tests/NetTests.cs.
// Changed: namespaces; each method is a [Case] (EngineTests.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The wire protocol: every message survives a round trip through a byte stream (what a ZPackage is), a package from another protocol is dropped
    // instead of half-read, and a hostile or cut-off package fails loudly instead of allocating a million entries.
    internal static class NetTests
    {
        private static BinaryPackage Write(Action<IPackageWriter> write)
        {
            var p = new BinaryPackage();
            write(p);
            return p.Rewind();
        }

        private static BinaryPackage Open(BinaryPackage p)
        {
            T.Check(Protocol.Accept(p, out int version) && version == Protocol.Version, "the package starts with our protocol number");
            return p;
        }

        [Case]
        private static void RoundTrips()
        {
            T.Section("every message round-trips");

            BinaryPackage p = Open(Write(w => Protocol.WriteTalk(w, "meadowstead.herald")));
            T.Eq(Protocol.ReadTalk(p), "meadowstead.herald", "talk");

            p = Open(Write(w => Protocol.WriteQuestAtNpc(w, "q1", "npc.a")));
            Protocol.ReadQuestAtNpc(p, out string q, out string n);
            T.Check(q == "q1" && n == "npc.a", "accept / decline");

            p = Open(Write(w => Protocol.WriteTurnIn(w, "q2", "npc.b", 3)));
            Protocol.ReadTurnIn(p, out q, out n, out int choice);
            T.Check(q == "q2" && n == "npc.b" && choice == 3, "turn in, with a reward choice");

            p = Open(Write(w => Protocol.WriteQuest(w, "q3")));
            T.Eq(Protocol.ReadQuest(p), "q3", "abandon");

            p = Open(Write(w => Protocol.WriteTrack(w, "q4", true)));
            Protocol.ReadTrack(p, out q, out bool on);
            T.Check(q == "q4" && on, "track");

            p = Open(Write(w => Protocol.WriteTaken(w, "t-0123abcd", false, "Your pack is full")));
            Protocol.ReadTaken(p, out string token, out bool ok, out string reason);
            T.Check(token == "t-0123abcd" && !ok && reason == "Your pack is full", "taken");

            p = Open(Write(w => Protocol.WriteAck(w, new List<string> { "g-000001", "g-000002" })));
            T.Eq(string.Join(",", Protocol.ReadIds(p)), "g-000001,g-000002", "ack");

            var kill = new KillReport { Prefab = "Boar", Level = 3, X = 1.5f, Y = 2.5f, Z = -3.5f, ZdoUser = -123456789012345L, ZdoId = uint.MaxValue };
            kill.Attackers.Add(new KillAttacker { Name = "Wubarrk", CharacterUser = 99, CharacterId = 4000000000u });
            kill.Attackers.Add(new KillAttacker { Name = "Åsa", CharacterUser = -5, CharacterId = 7 });
            p = Open(Write(w => Protocol.WriteKill(w, kill)));
            KillReport k2 = Protocol.ReadKill(p);
            T.Check(k2.Prefab == "Boar" && k2.Level == 3 && k2.Stars == 2, "kill: prefab, level and stars");
            T.Check(k2.X == 1.5f && k2.Y == 2.5f && k2.Z == -3.5f, "kill: position");
            T.Check(k2.ZdoUser == -123456789012345L && k2.ZdoId == uint.MaxValue, "kill: the creature's id survives, even a negative user and the largest id");
            T.Check(k2.Attackers.Count == 2 && k2.Attackers[0].CharacterId == 4000000000u && k2.Attackers[1].Name == "Åsa", "kill: attackers, with their character ids and a name beyond ASCII");
            T.Eq(new KillReport { Level = 1 }.Stars, 0, "level 1 is no stars");
            T.Eq(new KillReport { Level = 0 }.Stars, 0, "a bad level is no stars either");

            var bind = new BindRequest { NpcId = "x.y", Role = "Smith", Town = "oakridge", Name = "Old Smith", Prefab = "piece_chair", ZdoUser = 5, ZdoId = 6, X = 7, Y = 8, Z = 9, Remove = true };
            p = Open(Write(w => Protocol.WriteBind(w, bind)));
            BindRequest b2 = Protocol.ReadBind(p);
            T.Check(b2.Remove && b2.NpcId == "x.y" && b2.Role == "Smith" && b2.Town == "oakridge" && b2.Name == "Old Smith" && b2.Prefab == "piece_chair", "bind: names");
            T.Check(b2.ZdoUser == 5 && b2.ZdoId == 6u && b2.X == 7 && b2.Y == 8 && b2.Z == 9, "bind: object and position");

            var journal = new JournalState { CatalogRev = "rev1", Tracked = "q1", MaxActive = 10 };
            var jq = new JournalQuest { Id = "q1", Version = 2, State = JournalStates.Ready, Title = "T", GiverNpc = "n", GiverName = "G", TurnInName = "TI", TurnInHint = "hint", TimeLeftSeconds = 321 };
            jq.Objectives.Add(new KeyValuePair<string, int>("a", 3));
            jq.Objectives.Add(new KeyValuePair<string, int>("b", 0));
            journal.Active.Add(jq);
            journal.Done.Add(new JournalDone { Id = "d1", Times = 4, CooldownSeconds = 99 });
            journal.Done.Add(new JournalDone { Id = "d2", Times = 1, CooldownSeconds = -1 });
            p = Open(Write(w => Protocol.WriteJournal(w, journal)));
            JournalState j2 = Protocol.ReadJournal(p);
            T.Check(j2.CatalogRev == "rev1" && j2.Tracked == "q1" && j2.MaxActive == 10, "journal: header");
            T.Check(j2.Active.Count == 1 && j2.Active[0].Id == "q1" && j2.Active[0].Version == 2 && j2.Active[0].State == JournalStates.Ready, "journal: a quest");
            T.Check(j2.Active[0].GiverName == "G" && j2.Active[0].TurnInName == "TI" && j2.Active[0].TurnInHint == "hint" && j2.Active[0].TimeLeftSeconds == 321, "journal: names and time left");
            T.Check(j2.Active[0].Objectives.Count == 2 && j2.Active[0].Objectives[0].Value == 3, "journal: counters");
            T.Check(j2.Done.Count == 2 && j2.Done[0].Times == 4 && j2.Done[0].CooldownSeconds == 99 && j2.Done[1].CooldownSeconds == -1, "journal: done list");

            var dialog = new DialogState { NpcId = "n1", NpcName = "Sigrid", NpcRole = "Herald", NpcTown = "meadowstead", NothingText = "Nothing" };
            dialog.Entries.Add(new DialogEntry { QuestId = "a", State = EntryState.Offer, Choices = 2, Title = "Secret", Text = "Offer text" });
            dialog.Entries.Add(new DialogEntry { QuestId = "b", State = EntryState.Locked, Reason = "Requires x" });
            dialog.Entries.Add(new DialogEntry { QuestId = "c", State = EntryState.Cooldown, SecondsLeft = 1740 });
            p = Open(Write(w => Protocol.WriteDialog(w, dialog)));
            DialogState d2 = Protocol.ReadDialog(p);
            T.Check(d2.NpcId == "n1" && d2.NpcName == "Sigrid" && d2.NpcRole == "Herald" && d2.NpcTown == "meadowstead" && d2.NothingText == "Nothing", "dialog: the NPC");
            T.Check(d2.Entries.Count == 3 && d2.Entries[0].Choices == 2 && d2.Entries[0].Title == "Secret" && d2.Entries[0].Text == "Offer text", "dialog: an offer");
            T.Check(d2.Entries[1].Reason == "Requires x" && d2.Entries[2].SecondsLeft == 1740, "dialog: locked and cooldown");

            var grants = new List<Grant>
            {
                new Grant
                {
                    Id = "g-000001",
                    QuestId = "q",
                    Lines = new List<GrantLine>
                    {
                        new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 50, Quality = 2 },
                        new GrantLine { Kind = GrantKind.SkillXp, Name = "Swords", Amount = 2.5 },
                        new GrantLine { Kind = GrantKind.KeyAdd, Name = "key" },
                        new GrantLine { Kind = GrantKind.Message, Name = "Well done" }
                    }
                }
            };
            p = Open(Write(w => Protocol.WriteGrants(w, grants)));
            List<Grant> g2 = Protocol.ReadGrants(p);
            T.Check(g2.Count == 1 && g2[0].Id == "g-000001" && g2[0].QuestId == "q" && g2[0].Lines.Count == 4, "grants");
            T.Check(g2[0].Lines[0].Kind == GrantKind.Item && g2[0].Lines[0].Count == 50 && g2[0].Lines[0].Quality == 2, "grants: an item");
            T.Check(g2[0].Lines[1].Kind == GrantKind.SkillXp && g2[0].Lines[1].Amount == 2.5, "grants: experience");
            T.Check(g2[0].Lines[2].Kind == GrantKind.KeyAdd && g2[0].Lines[3].Name == "Well done", "grants: a key and a message");

            var take = new TakeRequest { Token = "t-12345678", QuestId = "q", NpcId = "n" };
            take.Takes.Add(new GrantLine { Kind = GrantKind.Item, Name = "DeerHide", Count = 5, Quality = 2, Keep = true, Exact = true });
            take.MayGive.Add(new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 40 });
            p = Open(Write(w => Protocol.WriteTake(w, take)));
            TakeRequest t2 = Protocol.ReadTake(p);
            T.Check(t2.Token == "t-12345678" && t2.QuestId == "q" && t2.NpcId == "n", "take: header");
            T.Check(t2.Takes.Count == 1 && t2.Takes[0].Keep && t2.Takes[0].Exact && t2.Takes[0].Count == 5, "take: what to hand in");
            T.Check(t2.MayGive.Count == 1 && t2.MayGive[0].Name == "Coins", "take: what may be given");

            var notice = new Notice { Kind = NoticeKind.Progress, QuestId = "q", ObjectiveId = "boars", Have = 3, Need = 5, Text = "x" };
            p = Open(Write(w => Protocol.WriteNotice(w, notice)));
            Notice n2 = Protocol.ReadNotice(p);
            T.Check(n2.Kind == "progress" && n2.QuestId == "q" && n2.ObjectiveId == "boars" && n2.Have == 3 && n2.Need == 5 && n2.Text == "x", "notice");

            p = Open(Write(w => Protocol.WriteDenied(w, "accept", "Not now")));
            Protocol.ReadDenied(p, out string request, out reason);
            T.Check(request == "accept" && reason == "Not now", "denied");

            p = Open(Write(w => Protocol.WriteMarkers(w, new List<MarkerEntry> { new MarkerEntry { NpcId = "a", Marker = "offer" }, new MarkerEntry { NpcId = "b", Marker = "ready" } })));
            List<MarkerEntry> m = Protocol.ReadMarkers(p);
            T.Check(m.Count == 2 && m[1].NpcId == "b" && m[1].Marker == "ready", "markers");

            p = Open(Write(w => Protocol.WriteSync(w)));
            T.Check(p != null, "sync is the protocol number alone");

            // an empty journal and dialog
            p = Open(Write(w => Protocol.WriteJournal(w, new JournalState())));
            T.Check(Protocol.ReadJournal(p).Active.Count == 0, "an empty journal");
            p = Open(Write(w => Protocol.WriteDialog(w, new DialogState())));
            T.Check(Protocol.ReadDialog(p).Entries.Count == 0, "an empty dialog");
        }

        [Case]
        private static void Versions()
        {
            T.Section("another protocol is dropped, not half-read");
            var other = new BinaryPackage();
            other.Write(Protocol.Version + 1);
            other.Write("whatever follows");
            other.Rewind();
            T.Check(!Protocol.Accept(other, out int found), "a package from another protocol is refused");
            T.Eq(found, Protocol.Version + 1, "and the number it carried is reported");
        }

        [Case]
        private static void Hostile()
        {
            T.Section("hostile and broken packages");
            void Throws<TException>(Action<BinaryPackage> read, Action<BinaryPackage> write, string name) where TException : Exception
            {
                var p = new BinaryPackage();
                write(p);
                p.Rewind();
                try
                {
                    read(p);
                    T.Check(false, name + ": expected an exception");
                }
                catch (TException)
                {
                    T.Check(true, name);
                }
                catch (Exception e)
                {
                    T.Check(false, $"{name}: expected {typeof(TException).Name} but got {e.GetType().Name}");
                }
            }

            Throws<ProtocolException>(p => Protocol.ReadIds(p), p => p.Write(1000000), "a list of a million entries is refused");
            Throws<ProtocolException>(p => Protocol.ReadIds(p), p => p.Write(-1), "a negative count is refused");
            Throws<ProtocolException>(p => Protocol.ReadTalk(p), p => p.Write(new string('x', 5000)), "an oversized text is refused");
            Throws<ProtocolException>(p => Protocol.ReadKill(p), p =>
            {
                p.Write("Boar"); p.Write(1); p.Write(0f); p.Write(0f); p.Write(0f); p.Write(0L); p.Write(0L);
                p.Write(10000);   // attackers
            }, "ten thousand attackers are refused");
            Throws<ProtocolException>(p => Protocol.ReadGrants(p), p =>
            {
                p.Write(1);               // one grant
                p.Write("g"); p.Write("q");
                p.Write(1);               // one line
                p.Write(99);              // of a kind that does not exist
            }, "an unknown grant kind is refused");
            Throws<EndOfStreamException>(p => Protocol.ReadJournal(p), p => { p.Write("rev"); p.Write("tracked"); }, "a cut-off package ends the stream");
            Throws<ProtocolException>(p => Protocol.ReadJournal(p), p =>
            {
                p.Write("rev"); p.Write(""); p.Write(10);
                p.Write(500000);   // active quests
            }, "a journal with half a million quests is refused");
        }
    }
}
