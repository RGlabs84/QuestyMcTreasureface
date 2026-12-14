// Came from VALtimaOnline, tools/VALtima.Quests.Tests/StateTests.cs.
// Changed: namespaces; each method is a [Case] (EngineTests.cs), so the scratch folder is made at first use and cleaned by the runner.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using QuestMod.Quests.Engine;

namespace QuestMod.Offline.Engine
{
    // The store and the reward ledger: a golden file, atomic writes, backups, the quarantine of a corrupt file, the read-only mode after a bad read
    // (no write may follow it), a file from another world, the ledger's promise that no reward is lost or paid twice, and the client's note of a
    // hand-in that has not been answered.
    internal static class StateTests
    {
        private static string Root => T.ScratchFolder();

        private static string Dir(string name)
        {
            string d = Path.Combine(Root, name);
            if (Directory.Exists(d)) Directory.Delete(d, true);
            Directory.CreateDirectory(d);
            return d;
        }

        private static readonly DateTime T0 = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);

        private static QuestStore SampleStore()
        {
            var store = new QuestStore { World = "Era01", WorldUid = 4242, CatalogRev = "abc123", SavedUtc = T0 };
            CharacterRecord c = store.GetOrCreate("Steam_7656119:1234567890123", "Wubarrk Dev", T0);
            c.Tracked = "meadowstead_huntmaster_boars";
            c.Active["meadowstead_huntmaster_boars"] = new ActiveQuest
            {
                Id = "meadowstead_huntmaster_boars",
                Version = 2,
                Title = "Boars in the Barley",
                AcceptedUtc = T0.AddMinutes(-5),
                GiverNpc = "meadowstead.huntmaster",
                Ready = false,
                ExpiresUtc = T0.AddHours(1)
            };
            c.Active["meadowstead_huntmaster_boars"].Objectives["boars"] = 3;
            c.Done["meadowstead_herald_news"] = new DoneRecord { Count = 1, FirstUtc = T0.AddHours(-2), LastUtc = T0.AddHours(-2), NextUtc = null };
            c.Done["meadowstead_tanner_hides"] = new DoneRecord { Count = 4, FirstUtc = T0.AddDays(-3), LastUtc = T0.AddMinutes(-20), NextUtc = T0.AddMinutes(40) };
            c.Flags.Add("meadowstead.citizen");
            c.Flags.Add("aaa.first");
            c.GrantSeq = 412;
            c.Grants["g-000412"] = new Grant
            {
                Id = "g-000412",
                QuestId = "meadowstead_herald_news",
                CreatedUtc = T0.AddHours(-2),
                Lines = new List<GrantLine>
                {
                    new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 10 },
                    new GrantLine { Kind = GrantKind.SkillXp, Name = "Swords", Amount = 2.5 },
                    new GrantLine { Kind = GrantKind.Message, Name = "Well done" }
                }
            };
            c.ChainOffers.Add(new ChainOffer { QuestId = "meadowstead_huntmaster_boars", AtGiver = "meadowstead_huntmaster" });
            c.TurnIn = new TurnInToken { Token = "t-9f2c0a11", QuestId = "meadowstead_tanner_hides", NpcId = "meadowstead.tanner", IssuedUtc = T0.AddSeconds(-4), Choice = 1 };
            c.TurnIn.Takes.Add(new GrantLine { Kind = GrantKind.Item, Name = "DeerHide", Count = 5, Quality = 2, Keep = false, Exact = true });

            CharacterRecord d = store.GetOrCreate("Steam_7656119:99", "Second", T0);
            d.FirstSeenUtc = T0.AddDays(-1);
            store.BoundGivers["meadowstead.herald"] = new BoundGiver { NpcId = "meadowstead.herald", Role = "Herald", Town = "meadowstead", Name = "Sigrid", Prefab = "sign_notice", ZdoUser = 123456789, ZdoId = 77, X = 10.5f, Y = 30, Z = -4.25f };
            return store;
        }

        private const string GoldenText = @"{
  ""format"": 1,
  ""world"": ""Era01"",
  ""worldUid"": 4242,
  ""savedUtc"": ""2026-10-06T12:00:00Z"",
  ""catalogRev"": ""abc123"",
  ""boundGivers"": {
    ""meadowstead.herald"": {
      ""role"": ""Herald"",
      ""town"": ""meadowstead"",
      ""name"": ""Sigrid"",
      ""prefab"": ""sign_notice"",
      ""zdo"": ""123456789:77"",
      ""x"": 10.5,
      ""y"": 30.0,
      ""z"": -4.25
    }
  },
  ""characters"": {
    ""Steam_7656119:1234567890123"": {
      ""name"": ""Wubarrk Dev"",
      ""firstSeenUtc"": ""2026-10-06T12:00:00Z"",
      ""lastSeenUtc"": ""2026-10-06T12:00:00Z"",
      ""tracked"": ""meadowstead_huntmaster_boars"",
      ""grantSeq"": 412,
      ""active"": {
        ""meadowstead_huntmaster_boars"": {
          ""v"": 2,
          ""title"": ""Boars in the Barley"",
          ""acceptedUtc"": ""2026-10-06T11:55:00Z"",
          ""giver"": ""meadowstead.huntmaster"",
          ""objectives"": {
            ""boars"": 3
          },
          ""ready"": false,
          ""expiresUtc"": ""2026-10-06T13:00:00Z""
        }
      },
      ""done"": {
        ""meadowstead_herald_news"": {
          ""count"": 1,
          ""firstUtc"": ""2026-10-06T10:00:00Z"",
          ""lastUtc"": ""2026-10-06T10:00:00Z"",
          ""nextUtc"": null
        },
        ""meadowstead_tanner_hides"": {
          ""count"": 4,
          ""firstUtc"": ""2026-10-03T12:00:00Z"",
          ""lastUtc"": ""2026-10-06T11:40:00Z"",
          ""nextUtc"": ""2026-10-06T12:40:00Z""
        }
      },
      ""flags"": [
        ""aaa.first"",
        ""meadowstead.citizen""
      ],
      ""grants"": {
        ""g-000412"": {
          ""quest"": ""meadowstead_herald_news"",
          ""createdUtc"": ""2026-10-06T10:00:00Z"",
          ""lines"": [
            {
              ""kind"": ""item"",
              ""name"": ""Coins"",
              ""count"": 10,
              ""quality"": 1,
              ""amount"": 0.0,
              ""keep"": false,
              ""exact"": false
            },
            {
              ""kind"": ""skill_xp"",
              ""name"": ""Swords"",
              ""count"": 1,
              ""quality"": 1,
              ""amount"": 2.5,
              ""keep"": false,
              ""exact"": false
            },
            {
              ""kind"": ""message"",
              ""name"": ""Well done"",
              ""count"": 1,
              ""quality"": 1,
              ""amount"": 0.0,
              ""keep"": false,
              ""exact"": false
            }
          ]
        }
      },
      ""chainOffers"": [
        {
          ""quest"": ""meadowstead_huntmaster_boars"",
          ""at"": ""meadowstead_huntmaster""
        }
      ],
      ""turnIn"": {
        ""token"": ""t-9f2c0a11"",
        ""quest"": ""meadowstead_tanner_hides"",
        ""npc"": ""meadowstead.tanner"",
        ""issuedUtc"": ""2026-10-06T11:59:56Z"",
        ""choice"": 1,
        ""takes"": [
          {
            ""kind"": ""item"",
            ""name"": ""DeerHide"",
            ""count"": 5,
            ""quality"": 2,
            ""amount"": 0.0,
            ""keep"": false,
            ""exact"": true
          }
        ]
      }
    },
    ""Steam_7656119:99"": {
      ""name"": ""Second"",
      ""firstSeenUtc"": ""2026-10-05T12:00:00Z"",
      ""lastSeenUtc"": ""2026-10-06T12:00:00Z"",
      ""tracked"": null,
      ""grantSeq"": 0,
      ""active"": {},
      ""done"": {},
      ""flags"": [],
      ""grants"": {},
      ""chainOffers"": [],
      ""turnIn"": null
    }
  }
}
";

        [Case]
        private static void Golden()
        {
            T.Section("the store's file format (golden text)");
            string text = StoreJson.Write(SampleStore());
            string normalised = text.Replace("\r\n", "\n");
            bool same = normalised == GoldenText.Replace("\r\n", "\n");
            T.Check(same, "the written store matches the golden file" + (same ? "" : "\n--- got ---\n" + normalised));

            QuestStore back = StoreJson.Read(text);
            T.Eq(StoreJson.Write(back), text, "reading it back and writing it again gives the same text");
            CharacterRecord c = back.Find("Steam_7656119:1234567890123");
            T.Check(c != null && c.Name == "Wubarrk Dev", "the character comes back");
            T.Eq(c.Active["meadowstead_huntmaster_boars"].Counter("boars"), 3, "its progress");
            T.Eq(c.Active["meadowstead_huntmaster_boars"].ExpiresUtc, (DateTime?)T0.AddHours(1), "its deadline");
            T.Eq(c.Done["meadowstead_tanner_hides"].Count, 4, "its done records");
            T.Eq(c.Done["meadowstead_tanner_hides"].NextUtc, (DateTime?)T0.AddMinutes(40), "and their next time");
            T.Check(c.Done["meadowstead_herald_news"].NextUtc == null, "a one-time quest has no next time");
            T.Check(c.Flags.Contains("meadowstead.citizen"), "its flags");
            T.Eq(c.Grants["g-000412"].Lines.Count, 3, "its ledger");
            T.Eq(c.Grants["g-000412"].Lines[1].Amount, 2.5, "a grant line's amount");
            T.Eq(c.TurnIn.Token, "t-9f2c0a11", "its hand-in token");
            T.Check(c.TurnIn.Takes[0].Exact && c.TurnIn.Takes[0].Quality == 2, "and what it asked for");
            T.Eq(c.GrantSeq, 412, "the grant counter");
            T.Eq(back.BoundGivers["meadowstead.herald"].ZdoId, 77u, "a bound giver's object");
            T.Eq(back.BoundGivers["meadowstead.herald"].X, 10.5f, "and where it stood");
            T.Eq(back.WorldUid, 4242L, "the world's uid");

            // the order things were added in does not change the text
            var shuffled = new QuestStore { World = "Era01", WorldUid = 4242, CatalogRev = "abc123", SavedUtc = T0 };
            foreach (var kv in SampleStore().Characters.Reverse()) shuffled.Characters[kv.Key] = kv.Value;
            foreach (var kv in SampleStore().BoundGivers) shuffled.BoundGivers[kv.Key] = kv.Value;
            T.Eq(StoreJson.Write(shuffled), text, "insertion order does not change the text");

            T.Eq(StoreJson.Iso(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)), "2026-01-02T03:04:05Z", "dates are ISO, UTC, to the second");
            T.Eq(StoreJson.ParseIso("2026-01-02T03:04:05Z").Kind, DateTimeKind.Utc, "and read back as UTC");
            T.Check(StoreJson.Iso(default).StartsWith("0001-01-01"), "an unset date is written without being shifted by the machine's zone");
        }

        [Case]
        private static void Files()
        {
            T.Section("writing the store safely");
            string dir = Dir("files");
            string path = Path.Combine(dir, "Era01.valtima-quests.json");
            StoreFile f = StoreFile.Open(path, "Era01", 4242, T0);
            T.Check(!f.ReadOnly && f.Store.Characters.Count == 0, "no file yet: an empty store, not read-only");
            T.Check(f.Messages.Any(m => m.Contains("no store yet")), "and it says so");
            f.Store.GetOrCreate("Steam_1:1", "One", T0);
            T.Check(f.Save(T0, out string err) && err == null, "save");
            T.Check(File.Exists(path) && !File.Exists(path + ".tmp"), "the file exists and no temp file is left");
            T.Check(!File.Exists(path + ".bak"), "no .bak after the first save");

            f.Store.GetOrCreate("Steam_2:2", "Two", T0);
            f.Save(T0.AddMinutes(1), out err);
            T.Check(File.Exists(path + ".bak"), "the second save keeps the first as .bak");
            T.Eq(StoreJson.Read(File.ReadAllText(path + ".bak")).Characters.Count, 1, "the .bak is the previous version");
            T.Eq(StoreJson.Read(File.ReadAllText(path)).Characters.Count, 2, "the file is the new one");
            T.Check(File.Exists(path + ".rot1"), "and a rotated copy is taken");

            StoreFile again = StoreFile.Open(path, "Era01", 4242, T0.AddMinutes(2));
            T.Eq(again.Store.Characters.Count, 2, "reopening reads it back");
            T.Check(again.Messages.Any(m => m.Contains("loaded the store: 2 characters")), "and says so");
            T.Eq(again.Store.World, "Era01", "the world name");

            // rotation: one copy at most every half hour, five at most
            for (int i = 1; i <= 8; i++)
            {
                f.Store.GetOrCreate("Steam_" + (10 + i) + ":1", "P" + i, T0);
                f.Save(T0.AddHours(i), out err);
            }
            int rotated = Directory.GetFiles(dir, "*.rot*").Length;
            T.Eq(rotated, 5, "five rotated copies, no more");
            f.Save(T0.AddHours(8).AddMinutes(5), out err);
            T.Eq(Directory.GetFiles(dir, "*.rot*").Length, 5, "a save a few minutes later does not rotate again");

            // a temp file left by a crash is ignored, and the next save replaces it
            File.WriteAllText(path + ".tmp", "{ half a file");
            StoreFile afterCrash = StoreFile.Open(path, "Era01", 4242, T0.AddHours(9));
            T.Check(!afterCrash.ReadOnly && afterCrash.Store.Characters.Count >= 10, "a leftover .tmp does not stop the real file from loading");
            T.Check(afterCrash.Save(T0.AddHours(9), out err) && !File.Exists(path + ".tmp"), "and the next save replaces it");
        }

        [Case]
        private static void Corruption()
        {
            T.Section("a store that cannot be read");
            string dir = Dir("corrupt");
            string path = Path.Combine(dir, "w.valtima-quests.json");

            // a damaged main file, a good backup: the backup is restored and the damage is kept for the admin
            StoreFile f = StoreFile.Open(path, "w", 1, T0);
            f.Store.GetOrCreate("Steam_1:1", "One", T0);
            f.Save(T0, out _);
            f.Store.GetOrCreate("Steam_2:2", "Two", T0);
            f.Save(T0.AddMinutes(1), out _);
            File.WriteAllText(path, "{ \"format\": 1, \"characters\": { \"x\": ");   // cut off in the middle
            StoreFile r = StoreFile.Open(path, "w", 1, T0.AddMinutes(2));
            T.Check(!r.ReadOnly, "a good backup exists: not read-only");
            T.Eq(r.Store.Characters.Count, 1, "the newest valid copy is loaded (the .bak: one character)");
            T.Check(r.Messages.Any(m => m.Contains("restored from") && m.Contains(".bak")), "and the admin is told which copy");
            T.Check(Directory.GetFiles(dir, "*.corrupt-*").Length == 1, "the unreadable file is kept as .corrupt-<time>");
            T.Check(!File.Exists(path), "and is no longer in the way");
            T.Check(r.Save(T0.AddMinutes(3), out _) && File.Exists(path), "the restored store can be saved");

            // damage everywhere: read-only, and nothing is written
            string dir2 = Dir("corrupt2");
            string path2 = Path.Combine(dir2, "w.valtima-quests.json");
            File.WriteAllText(path2, "not json at all");
            StoreFile ro = StoreFile.Open(path2, "w", 1, T0);
            T.Check(ro.ReadOnly, "no readable copy: the store is read-only");
            T.Check(ro.ReadOnlyReason != null && ro.ReadOnlyReason.Contains("no copy"), "with a reason");
            T.Check(ro.Messages.Any(m => m.StartsWith("READ-ONLY")), "that the log carries");
            ro.Store.GetOrCreate("Steam_1:1", "One", T0);
            bool saved = ro.Save(T0, out string error);
            T.Check(!saved && error != null && error.Contains("read-only"), "a save is refused");
            T.Check(!File.Exists(path2) && !File.Exists(path2 + ".tmp") && !File.Exists(path2 + ".bak"), "and nothing at all is written: no file, no temp file, no backup");
            T.Check(Directory.GetFiles(dir2, "*.corrupt-*").Length == 1, "the unreadable file was moved aside, not overwritten");
            ro.AcceptEmpty();
            T.Check(!ro.ReadOnly && ro.Save(T0, out _) && File.Exists(path2), "an admin can accept the empty store, and then it is written");

            // a store that is valid JSON but the wrong shape
            string dir3 = Dir("corrupt3");
            string path3 = Path.Combine(dir3, "w.json");
            File.WriteAllText(path3, "{ \"format\": 1, \"characters\": { \"a\": { \"done\": { \"q\": { \"count\": \"many\" } } } } }");
            T.Check(StoreFile.Open(path3, "w", 1, T0).ReadOnly, "valid JSON of the wrong shape is unreadable too");
            File.WriteAllText(path3, "{ \"characters\": {} }");
            T.Check(StoreFile.Open(path3, "w", 1, T0).ReadOnly, "a file with no format number is unreadable");

            // a store written by a newer version is never touched
            string dir4 = Dir("newer");
            string path4 = Path.Combine(dir4, "w.json");
            File.WriteAllText(path4, "{ \"format\": 2, \"world\": \"w\", \"characters\": {} }");
            StoreFile newer = StoreFile.Open(path4, "w", 1, T0);
            T.Check(newer.ReadOnly && newer.ReadOnlyReason.Contains("format 2"), "a newer format is read-only");
            newer.Save(T0, out _);
            T.Eq(File.Exists(path4) ? File.ReadAllText(path4) : "(the file is gone)", "{ \"format\": 2, \"world\": \"w\", \"characters\": {} }", "and its file is left exactly as it was");
            T.Check(Directory.GetFiles(dir4).Length == 1, "with nothing added beside it");
        }

        [Case]
        private static void OtherWorlds()
        {
            T.Section("a store from another world with the same name");
            string dir = Dir("worlds");
            string path = Path.Combine(dir, "Era01.valtima-quests.json");
            StoreFile old = StoreFile.Open(path, "Era01", 111, T0);
            old.Store.GetOrCreate("Steam_1:1", "OldWorldPlayer", T0);
            old.Save(T0, out _);

            StoreFile fresh = StoreFile.Open(path, "Era01", 222, T0.AddDays(30));
            T.Check(!fresh.ReadOnly && fresh.Store.Characters.Count == 0, "a new world of the same name starts empty (not read-only)");
            T.Check(File.Exists(path + ".world-111"), "the old world's file is kept beside it");
            T.Check(fresh.Messages.Any(m => m.Contains("another world") && m.Contains("111")), "and the log says whose it was");
            T.Eq(fresh.Store.WorldUid, 222L, "the new store carries the new uid");
            T.Check(fresh.Save(T0.AddDays(30), out _), "and saves");

            StoreFile sameWorld = StoreFile.Open(path, "Era01", 222, T0.AddDays(31));
            T.Check(!sameWorld.ReadOnly, "the same world later: opens normally");

            // no uid known (a world that has none yet) never counts as a mismatch
            StoreFile unknown = StoreFile.Open(path, "Era01", 0, T0.AddDays(32));
            T.Check(!unknown.ReadOnly && File.Exists(path), "a world with no uid is not mistaken for another one");
        }

        [Case]
        private static void Ledger()
        {
            T.Section("the reward ledger (server)");
            var c = new CharacterRecord("Steam_1:1");
            var lines = new List<GrantLine> { new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 5 } };
            Grant a = GrantLedger.Create(c, "q", lines, T0);
            Grant b = GrantLedger.Create(c, "q", lines, T0.AddSeconds(1));
            T.Eq(a.Id, "g-000001", "ids count up from 1");
            T.Eq(b.Id, "g-000002", "one per grant");
            lines.Add(new GrantLine { Kind = GrantKind.Message, Name = "later" });
            T.Eq(a.Lines.Count, 1, "a grant owns its lines: changing the caller's list later does not change it");
            T.Eq(GrantLedger.Unacked(c).Count, 2, "both wait");
            T.Eq(string.Join(",", GrantLedger.Unacked(c).Select(g => g.Id)), "g-000001,g-000002", "oldest first");
            List<string> removed = GrantLedger.Ack(c, new[] { "g-000001", "g-000099", null });
            T.Eq(string.Join(",", removed), "g-000001", "an acknowledgement removes the grant; an unknown id is not an error");
            T.Eq(GrantLedger.Unacked(c).Count, 1, "one left");
            T.Eq(GrantLedger.Ack(c, new[] { "g-000001" }).Count, 0, "an acknowledgement that arrives twice does nothing the second time");
            T.Eq(GrantLedger.Create(c, "q", lines, T0).Id, "g-000003", "ids are never reused");

            var many = new CharacterRecord("Steam_2:2");
            for (int i = 0; i < GrantLedger.MaxUnacked + 25; i++) GrantLedger.Create(many, "q", lines, T0.AddSeconds(i));
            T.Eq(many.Grants.Count, GrantLedger.MaxUnacked, "a client that never acknowledges cannot grow the file for ever");
            T.Check(!many.Grants.ContainsKey("g-000001") && many.Grants.ContainsKey("g-" + (GrantLedger.MaxUnacked + 25).ToString("D6")), "the oldest are the ones dropped");
        }

        [Case]
        private static void ClientLedgerChecks()
        {
            T.Section("the reward ledger (client)");
            var ledger = new ClientLedger();
            ledger.MarkApplied("g-000001");
            ledger.MarkApplied("g-000002");
            ledger.MarkApplied("g-000001");
            T.Eq(ledger.Count, 2, "an id is kept once");
            T.Eq(ledger.Serialize(), "g-000001,g-000002", "saved as a comma list");
            ClientLedger back = ClientLedger.Parse(ledger.Serialize());
            T.Check(back.Has("g-000001") && back.Has("g-000002") && !back.Has("g-000003"), "and read back");
            T.Eq(ClientLedger.Parse(null).Count, 0, "nothing saved is an empty ledger");
            T.Eq(ClientLedger.Parse(" , ,g-1,, g-2 ").Count, 2, "stray commas and blanks are ignored");
            back.Prune(new[] { "g-000001", "nope" });
            T.Check(!back.Has("g-000001") && back.Has("g-000002"), "pruning removes the confirmed ids only");
            var big = new ClientLedger();
            for (int i = 0; i < ClientLedger.MaxIds + 10; i++) big.MarkApplied("g-" + i);
            T.Eq(big.Count, ClientLedger.MaxIds, "a ledger that is never confirmed stays bounded");
            T.Check(!big.Has("g-0") && big.Has("g-" + (ClientLedger.MaxIds + 9)), "oldest first");
        }

        private sealed class CountingApplier : IGrantApplier
        {
            internal readonly List<string> Applied = new List<string>();
            internal bool Ready = true;
            internal bool Throw;

            public bool Apply(Grant g)
            {
                if (Throw) throw new InvalidOperationException("boom");
                if (!Ready) return false;
                Applied.Add(g.Id);
                return true;
            }
        }

        [Case]
        private static void PendingNotes()
        {
            T.Section("the client's note of an unanswered hand-in");
            string note = PendingHandIn.Format("t-1a2b3c4d", "meadowstead_tanner_hides");
            T.Eq(note, "t-1a2b3c4d|meadowstead_tanner_hides", "the note is the token, a bar and the quest id");
            T.Check(PendingHandIn.TryParse(note, out string token, out string quest) && token == "t-1a2b3c4d" && quest == "meadowstead_tanner_hides", "it reads back");
            T.Check(!PendingHandIn.TryParse("", out _, out _) && !PendingHandIn.TryParse(null, out _, out _) && !PendingHandIn.TryParse("|q", out _, out _), "no note, or a note with no token, is unreadable");
            T.Check(PendingHandIn.TryParse("t-1", out string only, out string noQuest) && only == "t-1" && noQuest == "", "a note with no quest id still has its token");

            string[] on = { "meadowstead_tanner_hides", "other" };
            string[] gone = { "other" };
            T.Eq(PendingHandIn.Decide(null, on, ""), PendingAction.None, "no note: nothing to do");
            T.Eq(PendingHandIn.Decide("", on, ""), PendingAction.None, "an empty note: nothing to do");

            // an ordinary hand-in: the items are taken, the note is written, the token is sent, the server completes the quest and its journal arrives
            T.Eq(PendingHandIn.Decide(note, on, "t-1a2b3c4d"), PendingAction.None, "sent in this session and the quest is still open: the answer is on its way");
            T.Eq(PendingHandIn.Decide(note, gone, "t-1a2b3c4d"), PendingAction.Clear, "a finished hand-in clears the note, and does not send the token a second time");

            // a hand-in cut short by a disconnect: the next join finds the note
            T.Eq(PendingHandIn.Decide(note, on, ""), PendingAction.Resend, "a note from an earlier session, the quest still open: send the token again");
            T.Eq(PendingHandIn.Decide(note, gone, ""), PendingAction.Clear, "the server had finished it before the connection died: the note is simply deleted");
            T.Eq(PendingHandIn.Decide(note, null, ""), PendingAction.Clear, "with no list at all the quest cannot be open");
            T.Eq(PendingHandIn.Decide(note, on, "t-1a2b3c4d"), PendingAction.None, "and once sent in the new session it is not sent again at every journal");
            T.Eq(PendingHandIn.Decide(note, on, "t-ffffffff"), PendingAction.Resend, "a different token sent this session is not this note's token");

            // damaged notes
            T.Eq(PendingHandIn.Decide("|meadowstead_tanner_hides", on, ""), PendingAction.Clear, "a note with no token is deleted");
            T.Eq(PendingHandIn.Decide("t-1", on, ""), PendingAction.Resend, "a note without a quest id cannot be matched to the list, so the token is sent");
            T.Eq(PendingHandIn.Decide("t-1", on, "t-1"), PendingAction.None, "and only once");
        }

        [Case]
        private static void GrantApplications()
        {
            T.Section("no reward lost, none paid twice");
            var grant = new Grant { Id = "g-000001", QuestId = "q", Lines = new List<GrantLine> { new GrantLine { Kind = GrantKind.Item, Name = "Coins", Count = 5 } } };
            var ledger = new ClientLedger();
            var applier = new CountingApplier();

            List<string> acks = GrantApplication.Process(new[] { grant }, ledger, applier);
            T.Eq(string.Join(",", applier.Applied), "g-000001", "a new grant is applied");
            T.Eq(string.Join(",", acks), "g-000001", "and acknowledged");

            acks = GrantApplication.Process(new[] { grant }, ledger, applier);
            T.Eq(applier.Applied.Count, 1, "the same grant delivered again (the server re-sends until it is acknowledged) is not applied twice");
            T.Eq(string.Join(",", acks), "g-000001", "but it is acknowledged again, in case the first acknowledgement was lost");

            // the acknowledgement was lost: the server still holds the grant and sends it again
            var server = new CharacterRecord("Steam_1:1");
            Grant g2 = GrantLedger.Create(server, "q", grant.Lines, T0);
            var client = new ClientLedger();
            var pay = new CountingApplier();
            GrantApplication.Process(GrantLedger.Unacked(server), client, pay);   // applied; the ack never reaches the server
            GrantApplication.Process(GrantLedger.Unacked(server), client, pay);   // sent again
            T.Eq(pay.Applied.Count, 1, "a lost acknowledgement does not pay twice");
            List<string> ack = GrantApplication.Process(GrantLedger.Unacked(server), client, pay);
            GrantLedger.Ack(server, ack);
            T.Eq(server.Grants.Count, 0, "and when one gets through the server forgets the grant");

            // the client crashes after applying, before its save: the items and the ledger are lost together, so the re-send pays again
            Grant g3 = GrantLedger.Create(server, "q", grant.Lines, T0);
            var savedLedger = ClientLedger.Parse(client.Serialize());   // the character's last save, before the apply
            var pay2 = new CountingApplier();
            GrantApplication.Process(GrantLedger.Unacked(server), client, pay2);
            T.Eq(pay2.Applied.Count, 1, "applied in the session that crashed");
            client = savedLedger;                                       // the crash: back to the save
            GrantApplication.Process(GrantLedger.Unacked(server), client, pay2);
            T.Eq(pay2.Applied.Count, 2, "a crash before the save lost the items too, so the re-send pays them again: correct");

            // the client crashes after the save: the ledger remembers
            var client2 = new ClientLedger();
            var pay3 = new CountingApplier();
            GrantApplication.Process(GrantLedger.Unacked(server), client2, pay3);
            ClientLedger reloaded = ClientLedger.Parse(client2.Serialize());
            GrantApplication.Process(GrantLedger.Unacked(server), reloaded, pay3);
            T.Eq(pay3.Applied.Count, 1, "a crash after the save does not pay twice");

            // no player yet, or the applier fails: nothing is recorded and nothing is acknowledged
            var wait = new CountingApplier { Ready = false };
            var l4 = new ClientLedger();
            T.Eq(GrantApplication.Process(new[] { grant }, l4, wait).Count, 0, "not ready: not acknowledged");
            T.Check(!l4.Has("g-000001"), "and not recorded");
            wait.Ready = true;
            T.Eq(GrantApplication.Process(new[] { grant }, l4, wait).Count, 1, "applied on the next send");
            var boom = new CountingApplier { Throw = true };
            var l5 = new ClientLedger();
            T.Eq(GrantApplication.Process(new[] { grant }, l5, boom).Count, 0, "an applier that throws leaves the grant for the next send");
            T.Check(!l5.Has("g-000001"), "unrecorded");

            // the order grants arrive in is kept
            var ordered = new CountingApplier();
            GrantApplication.Process(new[] { new Grant { Id = "b" }, new Grant { Id = "a" } }, new ClientLedger(), ordered);
            T.Eq(string.Join(",", ordered.Applied), "b,a", "grants are applied in the order sent");
        }
    }
}
