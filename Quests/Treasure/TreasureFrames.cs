using System;
using QuestMod.Quests.Engine;
using QuestMod.Quests.Server;

namespace QuestMod.Quests.Treasure
{
    // THE TREASURE MAPS' PART OF THE QUEST CHANNEL: two kinds of frame on the mod's one method each way (QuestChannel.cs), no new RPC.
    //
    //   client -> server, QuestRequest.Treasure (20): a byte for what the player did, then its fields.
    //       Read  (1): "I used a treasure map of this level"        { level }
    //       Blow  (2): "I struck the ground here with a digging tool"  { x, z }
    //       Open  (3): "I used this chest"                           { the chest's id, as the chest's own object says it }
    //     Every field is a POINTER the server checks against its own records (TreasureBook): there is no sender, no player, no item, no spot in a request.
    //   server -> client, ServerFrame.Treasure (21): what to show. It decides nothing on the client: a pin, a line of text (always a 9L TOKEN and up to
    //     two words for it, never a sentence), and, when a map is used up, "take one map of this level out of your pack" (housekeeping: the server has
    //     already marked the map dead).
    //
    // PROTOCOL STAYS 2, on purpose, exactly as kind 13 (kills) did in milestone 3. The numbers 20 are new, and a version of this mod that does not know them
    // meets them in one of three harmless ways: a SERVER reads an unknown request kind as an old-style request (a string and an int) and ends in one of
    // QuestChannel's three quiet endings (unreadable, too large, or refused by QuestRules.Apply, which answers false for an unknown kind); a CLIENT reads an unknown
    // server frame kind as a ProtocolException and drops the frame as Unreadable. Nothing is credited, granted or thrown into ZNet. And a client and a server of
    // different versions cannot connect at all: ServerSync refuses it at the door (ModInfo.Version both ways, MinimumRequiredVersion = Version). A bump to 3 would
    // gain nothing and would cost every client that is one build behind its quest windows for no reason a player could see.
    internal enum TreasureOp : byte
    {
        Read = 1,
        Blow = 2,
        Open = 3
    }

    internal enum TreasureShow : byte
    {
        Spot = 1,     // a map was read: pin its spot ({level, x, z}; text: the "marked on your map" line)
        Notice = 2,   // a line at the top left
        Center = 3,   // a line in the middle of the screen
        Spent = 4     // this map is used up: take one map of this level out of the pack and its pin off the map; the line says why
    }

    internal sealed class TreasureRequest
    {
        internal TreasureOp Op;
        internal int Level;
        internal float X, Z;
        internal string ChestId = "";
    }

    internal sealed class TreasureNote
    {
        internal TreasureShow Show;
        internal int Level;
        internal float X, Z;
        internal string Key = "";
        internal string A1 = "";
        internal string A2 = "";
    }

    internal static class TreasureFrames
    {
        /// <summary>The longest an honest treasure request can be (a few numbers and an id of at most 64 characters).</summary>
        internal const int MaxRequestBytes = 256;

        private const int MaxText = 200;

        internal static void WriteRequest(IFrameWriter w, TreasureRequest r)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)QuestRequest.Treasure);
            w.WriteByte((byte)r.Op);
            switch (r.Op)
            {
                case TreasureOp.Read:
                    w.Write(r.Level);
                    break;
                case TreasureOp.Blow:
                    w.Write(r.X);
                    w.Write(r.Z);
                    break;
                case TreasureOp.Open:
                    w.Write(r.ChestId ?? "");
                    break;
            }
        }

        /// <summary>Reads the body of a treasure request (the protocol byte and the kind are already read). Throws for anything that is not one: the channel drops the frame.</summary>
        internal static TreasureRequest ReadRequest(IFrameReader r)
        {
            var op = (TreasureOp)r.ReadByte();
            var request = new TreasureRequest { Op = op };
            switch (op)
            {
                case TreasureOp.Read:
                    request.Level = r.ReadInt();
                    if (request.Level < 0 || request.Level > TreasureRules.MaxLevel) throw new ArgumentException("a map level outside 0 to 6");
                    break;
                case TreasureOp.Blow:
                    request.X = r.ReadFloat();
                    request.Z = r.ReadFloat();
                    if (float.IsNaN(request.X) || float.IsNaN(request.Z) || float.IsInfinity(request.X) || float.IsInfinity(request.Z)) throw new ArgumentException("a blow at no place");
                    break;
                case TreasureOp.Open:
                    request.ChestId = r.ReadString();
                    if (request.ChestId.Length > TreasureBook.MaxIdLength) throw new ArgumentException("a chest id that is too long");
                    break;
                default:
                    throw new ArgumentException("an unknown treasure request " + (byte)op);
            }
            return request;
        }

        internal static void WriteNote(IFrameWriter w, TreasureNote n)
        {
            w.WriteByte(QuestRules.Protocol);
            w.WriteByte((byte)ServerFrame.Treasure);
            w.WriteByte((byte)n.Show);
            w.Write(n.Level);
            w.Write(n.X);
            w.Write(n.Z);
            w.Write(Cut(n.Key));
            w.Write(Cut(n.A1));
            w.Write(Cut(n.A2));
        }

        /// <summary>Reads the body of a treasure frame (the protocol byte and the kind are already read).</summary>
        internal static TreasureNote ReadNote(IFrameReader r)
        {
            var show = (TreasureShow)r.ReadByte();
            if (show < TreasureShow.Spot || show > TreasureShow.Spent) throw new ProtocolException("an unknown treasure frame " + (byte)show);
            return new TreasureNote { Show = show, Level = r.ReadInt(), X = r.ReadFloat(), Z = r.ReadFloat(), Key = r.ReadString(), A1 = r.ReadString(), A2 = r.ReadString() };
        }

        private static string Cut(string s) => string.IsNullOrEmpty(s) ? "" : s.Length <= MaxText ? s : s.Substring(0, MaxText);
    }
}
