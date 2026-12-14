using System;

namespace QuestMod.Quests.Server
{
    // THE GAME'S ZPackage AS THE ENGINE'S WIRE. The quest engine writes and reads its messages through two small interfaces
    // (IPackageWriter, IPackageReader, Quests/Engine/Net/Protocol.cs) so it needs no game type; this is the one class that
    // joins them to a ZPackage, and the channel adds its one-byte header through IFrameWriter/IFrameReader.
    //
    // Every call is the ZPackage method of the same type (decompile 1.0.32, assembly_valheim/ZPackage.cs): Write(byte), Write(int),
    // Write(long), Write(bool), Write(float), Write(string) at lines 97 to 157, ReadByte, ReadBool, ReadInt, ReadLong, ReadSingle
    // (the float's reader is named ReadSingle there) and ReadString at lines 229 to 299. Nothing is added to the bytes: a string is
    // the ZPackage's own (a 7-bit length, then UTF-8), so a frame written here reads back with the same calls on the other side.
    internal sealed class ZPackageWire : IFrameWriter, IFrameReader
    {
        private readonly ZPackage _pkg;

        public ZPackageWire(ZPackage pkg)
        {
            _pkg = pkg ?? throw new ArgumentNullException(nameof(pkg));
        }

        public void WriteByte(byte value) => _pkg.Write(value);
        public void Write(int value) => _pkg.Write(value);
        public void Write(long value) => _pkg.Write(value);
        public void Write(bool value) => _pkg.Write(value);
        public void Write(float value) => _pkg.Write(value);
        public void Write(string value) => _pkg.Write(value);

        public byte ReadByte() => _pkg.ReadByte();
        public int ReadInt() => _pkg.ReadInt();
        public long ReadLong() => _pkg.ReadLong();
        public bool ReadBool() => _pkg.ReadBool();
        public float ReadFloat() => _pkg.ReadSingle();
        public string ReadString() => _pkg.ReadString();
    }
}
