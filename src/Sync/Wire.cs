using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WinterTogether
{
    internal enum Op : byte { Request, Snapshot, Delta, Ack }
    internal sealed class Frame
    {
        internal Op Op;
        internal uint Nonce, Sequence;
        internal readonly Dictionary<int, object> Values = new Dictionary<int, object>();
        internal Frame(Op op, uint nonce, uint sequence)
        {
            Op = op; Nonce = nonce; Sequence = sequence;
        }
    }

    // Only allowlisted, typed field indices go over the network. No remote FSM names,
    // event dispatch, method calls, save files or arbitrary object deserialization.
    internal static class Wire
    {
        private const int Magic = 0x0154574D;
        private const int Header = 19;
        private const int MaxText = 256;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal static bool Valid(object value)
        {
            if (value is bool || value is int) return true;
            if (value is float) return !float.IsNaN((float)value) && !float.IsInfinity((float)value);
            if (value is string)
            {
                try { return Utf8.GetByteCount((string)value) <= MaxText; }
                catch (EncoderFallbackException) { return false; }
            }
            return false;
        }

        internal static byte[] Encode(Catalog catalog, Frame frame)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Magic);
                w.Write(catalog.Schema);
                w.Write((byte)frame.Op);
                w.Write(frame.Nonce);
                w.Write(frame.Sequence);
                w.Write(checked((ushort)frame.Values.Count));
                foreach (var entry in frame.Values)
                {
                    w.Write(checked((ushort)entry.Key));
                    object value = entry.Value;
                    if (!Valid(value)) throw new IOException("Invalid value");
                    switch (catalog[entry.Key].Type)
                    {
                        case Kind.Bool: w.Write((bool)value); break;
                        case Kind.Int: w.Write((int)value); break;
                        case Kind.Float: w.Write((float)value); break;
                        case Kind.String:
                            byte[] bytes = Utf8.GetBytes((string)value);
                            w.Write((ushort)bytes.Length);
                            w.Write(bytes);
                            break;
                    }
                }
                if (ms.Length > 65536) throw new IOException("Co-op packet limit exceeded");
                return ms.ToArray();
            }
        }

        internal static Frame Decode(Catalog catalog, byte[] packet, bool host)
        {
            if (packet == null || packet.Length < Header || packet.Length > 65536) return null;
            using (var ms = new MemoryStream(packet, false))
            using (var r = new BinaryReader(ms))
            try
            {
                if (r.ReadInt32() != Magic || r.ReadUInt32() != catalog.Schema) return null;
                var op = (Op)r.ReadByte();
                if (host ? op != Op.Request && op != Op.Ack : op != Op.Snapshot && op != Op.Delta) return null;
                var frame = new Frame(op, r.ReadUInt32(), r.ReadUInt32());
                int count = r.ReadUInt16();
                if (frame.Nonce == 0 || count > catalog.Count || (host && count != 0)) return null;
                if (op == Op.Request ? frame.Sequence != 0 : frame.Sequence == 0) return null;
                for (int i = 0; i < count; i++)
                {
                    int index = r.ReadUInt16();
                    if (index >= catalog.Count || frame.Values.ContainsKey(index)) return null;
                    object value;
                    switch (catalog[index].Type)
                    {
                        case Kind.Bool:
                            byte b = r.ReadByte();
                            if (b > 1) return null;
                            value = b == 1; break;
                        case Kind.Int: value = r.ReadInt32(); break;
                        case Kind.Float: value = r.ReadSingle(); break;
                        case Kind.String:
                            int len = r.ReadUInt16();
                            if (len > MaxText || len > ms.Length - ms.Position) return null;
                            value = Utf8.GetString(r.ReadBytes(len)); break;
                        default: return null;
                    }
                    if (!Valid(value)) return null;
                    frame.Values.Add(index, value);
                }
                return ms.Position == ms.Length ? frame : null;
            }
            catch (IOException) { return null; }
            catch (DecoderFallbackException) { return null; }
        }
    }
}
