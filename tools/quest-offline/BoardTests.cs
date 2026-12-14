// NB: the notice board (ASSET-001, milestone 8a), what can be shown with no game: the server's rules for placing, removing and judging a board
// (Quests\Server\NoticeBoardRules.cs), the build menu's admin-only rule, the hover a bound board draws from the giver table (Client\GiverObjects.Compose),
// the prefab table, and the art bundle EMBEDDED in the built QuestMod.dll, read here byte by byte (its UnityFS header, its LZ4 blocks, the names it holds,
// the icon's size): no Unity player is needed to say what the file holds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using QuestMod.Quests;
using QuestMod.Quests.Client;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;

namespace QuestMod.Offline
{
    internal static class BoardTests
    {
        internal static void Run(Action<bool, string, string, string> check)
        {
            // offline there is no Unity player: say what a client says (as GiverTests and MarkRefineTests do), or every API read answers "nothing"
            System.Reflection.FieldInfo headless = typeof(QuestMod.Plugin).GetField("_headless", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            object before = headless.GetValue(null);
            headless.SetValue(null, (bool?)false);
            try { RunAll(check); }
            finally { headless.SetValue(null, before); }
        }

        private static void RunAll(Action<bool, string, string, string> check)
        {
            const string Board = NoticeBoardRules.PrefabName;

            // ---- NB1: the place command refuses a non-admin, and leaves nothing in the world
            {
                var store = new QuestStore();
                int authored = 0;
                Func<long[]> author = () => { authored++; return new long[] { 77, 4001 }; };
                BoardAnswer peer = NoticeBoardRules.Place(store, BoardCaller.Peer, false, "meadowstead.tanner", "Tanner", "meadowstead", "Tilda", author, 1, 2, 3);
                BoardAnswer unknown = NoticeBoardRules.Place(store, BoardCaller.Unknown, true, "meadowstead.tanner", "Tanner", "meadowstead", "Tilda", author, 1, 2, 3);
                bool refused = !peer.Ok && peer.Key == "qst_board_not_admin" && !unknown.Ok && unknown.Key == "qst_board_not_admin" && authored == 0 && store.BoundGivers.Count == 0;
                check(refused, "NB1", "quest_board_place from a player who is not on the server's admin list (or from a connection the server cannot name) is refused before anything is made: no object, no binding",
                    $"not listed: ok {peer.Ok} '{peer.Key}'; unknown connection: ok {unknown.Ok} '{unknown.Key}'; objects authored {authored}; bindings {store.BoundGivers.Count}");
            }

            // ---- NB2: an admin's place binds the giver, on the object the server made
            {
                var store = new QuestStore();
                int authored = 0;
                Func<long[]> author = () => { authored++; return new long[] { 77, 4001 }; };
                BoardAnswer bad = NoticeBoardRules.Place(store, BoardCaller.Host, true, "Not An Id!", "-", "-", "", author, 1, 2, 3);
                int afterBad = authored;
                BoardAnswer host = NoticeBoardRules.Place(store, BoardCaller.Host, true, "meadowstead.tanner", "Tanner", "meadowstead", "Tilda the Tanner", author, 10f, 31f, -5f);
                BoardAnswer listed = NoticeBoardRules.Place(store, BoardCaller.Peer, true, "meadowstead.herald", "Herald", "meadowstead", "", () => new long[] { 88, 9 }, 0, 0, 0);
                store.BoundGivers.TryGetValue("meadowstead.tanner", out BoundGiver b);
                bool ok = !bad.Ok && bad.Key == "qst_board_bad_id" && afterBad == 0 && host.Ok && host.Key == "qst_board_placed" && host.Words[0] == "meadowstead.tanner"
                          && b != null && b.Prefab == Board && b.ZdoUser == 77 && b.ZdoId == 4001 && b.Role == "Tanner" && b.Town == "meadowstead" && b.Name == "Tilda the Tanner" && b.X == 10f && b.Z == -5f
                          && listed.Ok && store.BoundGivers.ContainsKey("meadowstead.herald");
                check(ok, "NB2", "an admin's quest_board_place binds the giver on the object the server made (its ZDO id, the prefab QuestMod_NoticeBoard, role, town, name, place); a bad giver id is refused before any object is made",
                    $"bad id: ok {bad.Ok} '{bad.Key}', objects made {afterBad}; host: ok {host.Ok} '{host.Key}' {string.Join(",", host.Words)}; binding {(b == null ? "missing" : $"{b.Prefab} {b.ZdoUser}:{b.ZdoId} {b.Role}@{b.Town} '{b.Name}' at {b.X},{b.Z}")}; a listed peer: ok {listed.Ok}");
            }

            // ---- NB3: remove: only an admin, only a board, and every binding on it goes
            {
                var store = new QuestStore();
                BoundGiverRules.Bind(store, "meadowstead.tanner", "Tanner", "meadowstead", "", Board, 5, 6, 0, 0, 0, out _);
                BoundGiverRules.Bind(store, "some.sign", "", "", "", "sign", 5, 7, 0, 0, 0, out _);
                BoardAnswer notAdmin = NoticeBoardRules.Remove(store, BoardCaller.Peer, false, Board, 5, 6, out List<string> d0);
                BoardAnswer notBoard = NoticeBoardRules.Remove(store, BoardCaller.Host, true, "sign", 5, 7, out List<string> d1);
                BoardAnswer gone = NoticeBoardRules.Remove(store, BoardCaller.Host, true, Board, 5, 6, out List<string> d2);
                bool ok = !notAdmin.Ok && notAdmin.Key == "qst_board_not_admin" && d0.Count == 0 && !notBoard.Ok && notBoard.Key == "qst_board_not_board" && d1.Count == 0
                          && gone.Ok && d2.SequenceEqual(new[] { "meadowstead.tanner" }) && !store.BoundGivers.ContainsKey("meadowstead.tanner") && store.BoundGivers.ContainsKey("some.sign");
                check(ok, "NB3", "quest_board_remove is refused for a player who is not an admin and for an object that is not a notice board; an admin's removes the board's binding and leaves every other",
                    $"not admin '{notAdmin.Key}'; a sign '{notBoard.Key}'; the board: ok {gone.Ok}, dropped {string.Join(",", d2)}; the sign's binding kept {store.BoundGivers.ContainsKey("some.sign")}");
            }

            // ---- NB4: the build menu holds the board only for an admin
            {
                var table = new List<object> { "wood_wall", "sign" };
                object piece = new object();
                bool unknownYet = !NoticeBoardRules.MenuFor(table, piece, null) && !table.Contains(piece);
                bool addedForAdmin = NoticeBoardRules.MenuFor(table, piece, true) && table.Count(x => ReferenceEquals(x, piece)) == 1;
                bool notTwice = !NoticeBoardRules.MenuFor(table, piece, true) && table.Count(x => ReferenceEquals(x, piece)) == 1;
                bool goneForPlayer = NoticeBoardRules.MenuFor(table, piece, false) && !table.Contains(piece) && table.Count == 2;
                table.Add(piece); table.Add(piece);
                bool dupCleaned = NoticeBoardRules.MenuFor(table, piece, true) && table.Count(x => ReferenceEquals(x, piece)) == 1;
                check(unknownYet && addedForAdmin && notTwice && goneForPlayer && dupCleaned, "NB4", "the board is in the hammer's build table only while the server says the player is an admin: not before the server has spoken, once for an admin, gone for a player who is not one",
                    $"before the server's word: absent {unknownYet}; admin: added once {addedForAdmin}, not twice {notTwice}; not an admin: removed {goneForPlayer} (the vanilla pieces stay: {table.Count}); a doubled entry cleaned {dupCleaned}");
            }

            // ---- NB5: the server's watch: a non-admin's forged placement is removed and never bound; an admin's menu board registers as a giver
            {
                var store = new QuestStore();
                BoardVerdict forged = NoticeBoardRules.Judge(NoticeBoardRules.IsBound(store, 31, 500), BoardCaller.Peer, false);
                BoardVerdict gonePeer = NoticeBoardRules.Judge(false, BoardCaller.Unknown, true);
                BoardVerdict admin = NoticeBoardRules.Judge(false, BoardCaller.Peer, true);
                BoardVerdict host = NoticeBoardRules.Judge(false, BoardCaller.Host, false);
                int before = store.BoundGivers.Count;
                // the watch acts on its verdict: Remove binds nothing; Admit binds the default giver
                if (forged == BoardVerdict.Admit) NoticeBoardRules.Admit(store, 31, 500, 0, 0, 0);
                bool forgedUnbound = store.BoundGivers.Count == before && !NoticeBoardRules.IsBound(store, 31, 500);
                string giver = admin == BoardVerdict.Admit ? NoticeBoardRules.Admit(store, 42, 600, 3f, 30f, 4f) : null;
                store.BoundGivers.TryGetValue(giver ?? "", out BoundGiver b);
                BoardVerdict again = NoticeBoardRules.Judge(NoticeBoardRules.IsBound(store, 42, 600), BoardCaller.Peer, false);
                // an admin changes it with the existing command: quest_bind on the same object moves the binding (one object, one id)
                BoundGiverRules.Bind(store, "meadowstead.tanner", "Tanner", "meadowstead", "", Board, 42, 600, 3f, 30f, 4f, out _);
                bool moved = store.BoundGivers.ContainsKey("meadowstead.tanner") && !store.BoundGivers.ContainsKey(giver ?? "-");
                check(forged == BoardVerdict.Remove && gonePeer == BoardVerdict.Remove && forgedUnbound, "NB5", "a board a non-admin's game made (a forged placement) is judged Remove by the server, and nothing binds it; one whose maker the server cannot name is removed too",
                    $"a peer not on the list: {forged}; a maker no longer connected: {gonePeer}; bindings {before} -> {store.BoundGivers.Count - (giver != null ? 1 : 0)} for the forged one, bound {NoticeBoardRules.IsBound(store, 31, 500)}");
                check(admin == BoardVerdict.Admit && host == BoardVerdict.Admit && giver == "noticeboard.600" && b != null && b.Prefab == Board && b.Role == NoticeBoardRules.DefaultRole && b.ZdoUser == 42 && again == BoardVerdict.Keep && moved,
                    "NB6", "a board an admin builds from the menu registers as a giver: bound to its own default giver noticeboard.<zdo id> (role Board), kept from then on, and an admin's quest_bind on it moves the binding to another giver",
                    $"an admin's: {admin}, the host's: {host}; bound as '{giver}' ({(b == null ? "missing" : $"{b.Prefab}, role {b.Role}, {b.ZdoUser}:{b.ZdoId}")}); judged again: {again}; after quest_bind meadowstead.tanner on it: moved {moved}");
            }

            // ---- NB12: whose game made a board is the connection that sent it, never the session id written inside the object's id
            {
                const long server = 1000, admin = 2000, player = 3000;
                Func<long, bool> connected = uid => uid == admin || uid == player;
                BoardCaller copied = NoticeBoardRules.MakerOf(admin, server, player, connected, out long u1);        // the id claims the admin's session, a player's connection sent it
                BoardCaller honest = NoticeBoardRules.MakerOf(admin, server, admin, connected, out long u2);
                BoardCaller hostOwn = NoticeBoardRules.MakerOf(server, server, null, connected, out long u3);       // the host's own game: no connection sent it
                BoardCaller noSender = NoticeBoardRules.MakerOf(admin, server, null, connected, out long u4);       // an id with the admin's session that no connection sent
                BoardCaller left = NoticeBoardRules.MakerOf(player, server, 4000, connected, out long u5);           // sent by a connection that has gone
                bool ok = copied == BoardCaller.Peer && u1 == player && NoticeBoardRules.Judge(false, copied, false) == BoardVerdict.Remove
                          && honest == BoardCaller.Peer && u2 == admin && hostOwn == BoardCaller.Host && noSender == BoardCaller.Unknown && left == BoardCaller.Unknown && u5 == 0;
                check(ok, "NB12", "the server judges a board by the connection that sent it: a player's game that writes an admin's session id into the board's id is still that player (and its board is removed); a board no connection sent is the host's only when its id is the server's own session",
                    $"the admin's id sent by a player: {copied} (judged as {u1}, verdict {NoticeBoardRules.Judge(false, copied, false)}); sent by the admin: {honest} ({u2}); the host's own: {hostOwn}; the admin's id, no sender: {noSender}; a sender that left: {left}");
            }

            // ---- NB7: the board's hover and verb come from the giver table (the bound-object path)
            {
                GiverClient.Clear();
                GiverClient.Apply(new List<MarkEntry> { new MarkEntry { Id = "meadowstead.tanner", Kind = GiverKind.Offer, HasZdo = true, ZdoUser = 77, ZdoId = 4001 } });
                string name = QText.L(NoticeBoardRules.NameKey);
                string offer = GiverObjects.Compose(name, GiverClient.IdOfZdo(77, 4001), null);
                string none = GiverObjects.Compose(name, GiverClient.IdOfZdo(77, 9999), null);
                GiverClient.Apply(new List<MarkEntry> { new MarkEntry { Id = "meadowstead.tanner", Kind = GiverKind.Ready, HasZdo = true, ZdoUser = 77, ZdoId = 4001 } });
                string ready = GiverObjects.Compose(name, GiverClient.IdOfZdo(77, 4001), null);
                GiverClient.Clear();
                string vQuests = QText.L("qst_giver_verb_quests"), vHand = QText.L("qst_giver_verb_handin"), lOffer = QText.L("qst_giver_hover_offer"), lReady = QText.L("qst_giver_hover_ready");
                bool ok = name == "Notice board" && offer != null && offer.StartsWith(name + "\n", StringComparison.Ordinal) && offer.Contains("$KEY_Use") && offer.Contains(vQuests) && offer.Contains(lOffer)
                          && ready != null && ready.Contains(vHand) && ready.Contains(lReady) && none == null;
                check(ok, "NB7", "the board's crosshair line is its own name, then the use key, the verb and the work line the giver table holds for its ZDO (offer: Quests / Has work for you; ready: Hand in), and nothing more for a board the table does not name",
                    $"offer: '{offer?.Replace("\n", " | ")}'; ready: '{ready?.Replace("\n", " | ")}'; a board not in the table: {(none == null ? "its name alone" : none)}");
            }

            // ---- NB8: the prefab is registered once, and never over another object's hash
            {
                var named = new Dictionary<int, object>();
                var list = new List<object>();
                object prefab = new object(), other = new object();
                int hash = 123456;
                PrefabAdd first = NoticeBoardRules.AddOnce(named, list, hash, prefab);
                PrefabAdd second = NoticeBoardRules.AddOnce(named, list, hash, prefab);
                var named2 = new Dictionary<int, object> { { hash, other } };
                var list2 = new List<object> { other };
                PrefabAdd clash = NoticeBoardRules.AddOnce(named2, list2, hash, prefab);
                check(first == PrefabAdd.Added && second == PrefabAdd.AlreadyOurs && list.Count == 1 && named.Count == 1 && clash == PrefabAdd.Collision && ReferenceEquals(named2[hash], other) && list2.Count == 1,
                    "NB8", "the board's prefab goes into the world's two prefab tables once (a second registration is 'already ours'), and never over another object that holds its hash",
                    $"first {first}, second {second}: {list.Count} in the list, {named.Count} by hash; another object's hash: {clash}, the other kept {ReferenceEquals(named2[hash], other)}");
            }

            // ---- NB9, NB10: the bundle embedded in the BUILT QuestMod.dll
            {
                var asm = typeof(NoticeBoardRules).Assembly;
                bool listedRes = asm.GetManifestResourceNames().Contains(NoticeBoardRules.BundleResource);
                byte[] bytes = NoticeBoardRules.ReadBundle(() => asm.GetManifestResourceStream(NoticeBoardRules.BundleResource), out string warn);
                string seen = $"resource {NoticeBoardRules.BundleResource} in the DLL {listedRes}" + (bytes == null ? $"; not read: {warn}" : $", {bytes.Length} bytes");
                bool holds = false, iconOk = false;
                string iconSeen = "not looked at";
                if (bytes != null)
                {
                    try
                    {
                        UnityFs fs = UnityFs.Read(bytes);
                        string text = Encoding.UTF8.GetString(fs.Data);
                        bool prefabPath = text.Contains("assets/noticeboard/prefabs/questmod_noticeboard.prefab");
                        bool iconPath = text.Contains("assets/noticeboard/icons/icon_questmod_noticeboard.png");
                        bool goName = text.Contains(Board);
                        holds = fs.Signature == "UnityFS" && fs.Lz4Blocks > 0 && prefabPath && goName && iconPath;
                        seen += $"; header '{fs.Signature}' format {fs.Format}, Unity {fs.UnityRevision}, {fs.Blocks} block(s) ({fs.Lz4Blocks} LZ4, block-info compression {fs.InfoCompression}), {fs.Nodes} node(s), {fs.Data.Length} bytes decoded; "
                                + $"holds the prefab's path {prefabPath}, the GameObject {Board} {goName}, the icon's path {iconPath}";
                        var sizes = IconSizes(fs.Data, NoticeBoardRules.IconName);
                        iconOk = sizes.Count >= 2 && sizes.All(s => s.StartsWith(NoticeBoardRules.IconPx + "x" + NoticeBoardRules.IconPx + " ", StringComparison.Ordinal));
                        iconSeen = sizes.Count == 0 ? $"no object named {NoticeBoardRules.IconName} found" : $"the objects named {NoticeBoardRules.IconName} (the texture and the sprite) read {string.Join(", ", sizes)}";
                    }
                    catch (Exception e) { seen += "; could not be read: " + e.Message; }
                }
                check(listedRes && bytes != null && holds, "NB9", "QuestMod.dll carries the board's art as an embedded resource: a UnityFS bundle of LZ4 blocks holding the prefab QuestMod_NoticeBoard and its icon (read from the built DLL)", seen);
                check(iconOk, "NB10", "the build-menu icon in the embedded bundle is 64 x 64 px, like the game's own piece icons", iconSeen);
            }

            // ---- NB11: a missing or unreadable resource is a warning, never a throw
            {
                bool threw = false;
                byte[] a = null, b = null, c = null;
                string wa = "", wb = "", wc = "";
                try
                {
                    a = NoticeBoardRules.ReadBundle(() => null, out wa);
                    b = NoticeBoardRules.ReadBundle(() => { throw new IOException("the disk is gone"); }, out wb);
                    c = NoticeBoardRules.ReadBundle(() => new MemoryStream(Encoding.ASCII.GetBytes(new string('x', 500))), out wc);
                }
                catch { threw = true; }
                check(!threw && a == null && b == null && c == null && wa.Contains("not inside QuestMod.dll") && wb.Contains("could not be read") && wc.Contains("not a Unity bundle") && wa.Contains("plain boxes"),
                    "NB11", "with the art missing, unreadable or not a bundle the plugin goes on with a warning that says what happened and what the board becomes (plain boxes, still a giver), and nothing throws",
                    $"threw {threw}; missing: '{wa}'; unreadable: '{wb}'; not a bundle: '{wc}'");
            }
        }

        // The width and height stored after each serialized object named <name>: a Texture2D (m_Name, m_ForcedFallbackFormat, two bools, then m_Width and m_Height as
        // ints) and a Sprite (m_Name, then m_Rect x, y, width, height as floats) both put them 8 and 12 bytes after the name's 4-byte-aligned end.
        private static List<string> IconSizes(byte[] data, string name)
        {
            var found = new List<string>();
            byte[] n = Encoding.UTF8.GetBytes(name);
            for (int i = 4; i + n.Length + 20 < data.Length; i++)
            {
                if (data[i] != n[0] || BitConverter.ToInt32(data, i - 4) != n.Length) continue;
                bool same = true;
                for (int j = 1; j < n.Length && same; j++) same = data[i + j] == n[j];
                if (!same) continue;
                // the first width-and-height pair within 48 bytes after the name: two ints (a Texture2D's m_Width, m_Height) or two whole floats (a Sprite's m_Rect width,
                // height, after its x and y), each 1 to 8192
                int end = (i + n.Length + 3) & ~3;
                string pair = "no size found";
                for (int o = 0; o + 8 <= 48 && end + o + 8 <= data.Length; o += 4)
                {
                    int a = BitConverter.ToInt32(data, end + o), b = BitConverter.ToInt32(data, end + o + 4);
                    float fa = BitConverter.ToSingle(data, end + o), fb = BitConverter.ToSingle(data, end + o + 4);
                    if (a >= 16 && a <= 8192 && b >= 16 && b <= 8192) { pair = $"{a}x{b} (ints at +{o})"; break; }
                    if (fa >= 16f && fa <= 8192f && fb >= 16f && fb <= 8192f && fa == Math.Floor(fa) && fb == Math.Floor(fb)) { pair = $"{fa:0}x{fb:0} (floats at +{o})"; break; }
                }
                found.Add(pair);
            }
            return found;
        }

        // A reader of a UnityFS bundle, as much as these checks need: the header, the block list, and every block decoded (none or LZ4).
        private sealed class UnityFs
        {
            internal string Signature = "", UnityRevision = "";
            internal uint Format;
            internal int Blocks, Lz4Blocks, Nodes, InfoCompression;
            internal byte[] Data = new byte[0];

            private static uint U32(byte[] b, ref int p) { uint v = (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]); p += 4; return v; }
            private static long I64(byte[] b, ref int p) { long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[p + i]; p += 8; return v; }
            private static ushort U16(byte[] b, ref int p) { ushort v = (ushort)(b[p] << 8 | b[p + 1]); p += 2; return v; }
            private static string Str(byte[] b, ref int p) { int s = p; while (b[p] != 0) p++; string r = Encoding.ASCII.GetString(b, s, p - s); p++; return r; }

            internal static UnityFs Read(byte[] f)
            {
                var r = new UnityFs();
                int p = 0;
                r.Signature = Str(f, ref p);
                r.Format = U32(f, ref p);
                Str(f, ref p);
                r.UnityRevision = Str(f, ref p);
                I64(f, ref p);
                int infoPacked = (int)U32(f, ref p), infoSize = (int)U32(f, ref p);
                uint flags = U32(f, ref p);
                if (r.Format >= 7) p = (p + 15) & ~15;
                int infoAt = (flags & 0x80) != 0 ? f.Length - infoPacked : p;
                r.InfoCompression = (int)(flags & 0x3F);
                byte[] info = Unpack(f, infoAt, infoPacked, infoSize, r.InfoCompression);
                int dataAt = (flags & 0x80) != 0 ? p : infoAt + infoPacked;
                if ((flags & 0x200) != 0) dataAt = (dataAt + 15) & ~15;
                int q = 16;
                int blocks = (int)U32(info, ref q);
                var outData = new MemoryStream();
                for (int i = 0; i < blocks; i++)
                {
                    int size = (int)U32(info, ref q), packed = (int)U32(info, ref q);
                    int kind = U16(info, ref q) & 0x3F;
                    byte[] block = Unpack(f, dataAt, packed, size, kind);
                    outData.Write(block, 0, block.Length);
                    dataAt += packed;
                    if (kind == 2 || kind == 3) r.Lz4Blocks++;
                }
                r.Blocks = blocks;
                r.Nodes = (int)U32(info, ref q);
                r.Data = outData.ToArray();
                return r;
            }

            private static byte[] Unpack(byte[] src, int at, int packed, int size, int kind)
            {
                if (kind == 0) { var o = new byte[packed]; Buffer.BlockCopy(src, at, o, 0, packed); return o; }
                if (kind != 2 && kind != 3) throw new NotSupportedException("compression " + kind + " (only none and LZ4 are read here)");
                var dst = new byte[size];
                int s = at, end = at + packed, d = 0;
                while (s < end)
                {
                    int token = src[s++];
                    int lit = token >> 4;
                    if (lit == 15) { int x; do { x = src[s++]; lit += x; } while (x == 255); }
                    Buffer.BlockCopy(src, s, dst, d, lit);
                    s += lit; d += lit;
                    if (s >= end) break;
                    int off = src[s] | src[s + 1] << 8;
                    s += 2;
                    int len = token & 15;
                    if (len == 15) { int x; do { x = src[s++]; len += x; } while (x == 255); }
                    len += 4;
                    for (int k = 0; k < len; k++, d++) dst[d] = dst[d - off];
                }
                if (d != size) throw new InvalidDataException($"an LZ4 block decoded to {d} bytes, not {size}");
                return dst;
            }
        }
    }
}
