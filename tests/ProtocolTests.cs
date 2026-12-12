using System;
using System.Collections.Generic;
using WinterTogether;

internal static class ProtocolTests
{
    private static int checks;
    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
        checks++;
    }
    private class World : IWorld
    {
        internal object[] State;
        internal World(params object[] data) { State = data; }
        public object Read(int index) { return State[index]; }
        internal int Missing = -1;
        public bool Apply(int index, object value) { if (index == Missing) return false; State[index] = value; return true; }
    }
    private static void Main()
    {
        var schema = new Catalog();
        schema.Global(Kind.Bool, "A");
        schema.Local("Test", "FSM", Kind.Int, "B");
        schema.Global(Kind.Float, "C");
        schema.Global(Kind.String, "D");
        var source = new World(true, 12, 2.5f, "Jää");
        var copy = new World(false, -1, 0f, "");
        var inbound = new Queue<byte[]>();
        var outbound = new Queue<byte[]>();
        var host = new Session(true, schema, source, (id, b) => outbound.Enqueue(b), x => {});
        var guest = new Session(false, schema, copy, (id, b) => inbound.Enqueue(b), x => {});
        host.Tick(0); guest.Tick(0);
        Assert(outbound.Count == 0 && inbound.Count == 1, "guest must request");
        var request = inbound.Dequeue();
        host.Receive(1, request, 0);
        host.Tick(0);
        var first = outbound.Dequeue();
        Assert(Wire.Decode(schema, first, true) == null, "forged state rejected by host");
        host.Receive(2, first, 0);
        Assert(source.State[1].Equals(12) && host.Confirmed == 0, "host world has no remote writer");
        guest.Receive(2, first, 0);
        Assert(!guest.Ready && copy.State[1].Equals(-1), "wrong sender");
        for (int i = 0; i < first.Length; i++)
        {
            var truncated = new byte[i]; Array.Copy(first, truncated, i);
            guest.Receive(0, truncated, 0);
        }
        Assert(!guest.Ready && copy.State[1].Equals(-1), "partial snapshots never applied");
        byte[] extra = new byte[first.Length + 1];
        Array.Copy(first, extra, first.Length);
        Assert(Wire.Decode(schema, extra, false) == null, "trailing data");
        var invalid = (byte[])first.Clone(); invalid[19] = 99;
        Assert(Wire.Decode(schema, invalid, false) == null, "unknown key");
        invalid = (byte[])first.Clone(); invalid[4] ^= 1;
        Assert(Wire.Decode(schema, invalid, false) == null, "changed schema");
        Assert(!Wire.Valid(float.NaN) && !Wire.Valid(float.PositiveInfinity) && !Wire.Valid(new string('a',257)), "invalid values");
        guest.Receive(0, first, 1);
        Assert(guest.Ready && guest.Applied == 4, "initial snapshot");
        for (int i = 0; i < 4; i++) Assert(copy.State[i].Equals(source.State[i]), "round trip " + i);
        host.Receive(1, inbound.Dequeue(), 1);
        Assert(host.Confirmed == 1, "snapshot ack");
        guest.Receive(0, first, 2);
        Assert(guest.Applied == 4, "duplicate packet");
        host.Tick(1); Assert(outbound.Count == 0, "skip unchanged");
        source.State[1] = 13; host.Tick(2);
        var delta = outbound.Dequeue();
        Assert(Wire.Decode(schema, delta, false).Values.Count == 1, "send only changes");
        guest.Receive(0, delta, 2);
        Assert(copy.State[1].Equals(13), "delta");
        source.State[1] = 14; host.Tick(3); outbound.Dequeue();
        source.State[1] = 15; host.Tick(4); guest.Receive(0, outbound.Dequeue(), 4);
        Assert(!guest.Ready && copy.State[1].Equals(13), "gap resets guest");
        guest.Tick(4); host.Receive(1, inbound.Dequeue(), 4); host.Tick(4);
        guest.Receive(0, first, 4); Assert(!guest.Ready, "old session rejected");
        guest.Receive(0, outbound.Dequeue(), 4);
        Assert(guest.Ready && copy.State[1].Equals(15), "recovered");
        copy.State[1] = 999;
        host.Tick(20); guest.Receive(0, outbound.Dequeue(), 20);
        Assert(copy.State[1].Equals(15), "periodic drift repair");
        inbound.Clear();
        copy.Missing = 1;
        host.Tick(35); guest.Receive(0, outbound.Dequeue(), 35);
        Assert(inbound.Count == 0 && host.Confirmed == 0, "incomplete snapshot not acknowledged");
        copy.Missing = -1;
        host.Tick(50); guest.Receive(0, outbound.Dequeue(), 50);
        host.Receive(1, inbound.Dequeue(), 50);
        Assert(host.Confirmed == 1, "acknowledgment resumes after controller loads");
        host.Leave(1); host.Tick(70); Assert(outbound.Count == 0, "unsubscribed");
        guest.Tick(76); Assert(!guest.Ready, "host timeout");

        var production = new Catalog();
        Story.Register(production); December.Register(production);
        var full = new Frame(Op.Snapshot, 7, 10);
        for (int i = 0; i < production.Count; i++)
        {
            object example;
            switch (production[i].Type)
            {
                case Kind.Bool: example = true; break;
                case Kind.Int: example = i; break;
                case Kind.Float: example = -8.1f; break;
                default: example = new string('x',256); break;
            }
            full.Values.Add(i, example);
        }
        var data = Wire.Encode(production, full);
        Assert(data.Length < 65536 && Wire.Decode(production, data, false).Values.Count == production.Count, "full production frame");
        Console.WriteLine("Protocol passed {0} checks. {1} fields in {2} bytes, schema {3:X8}.", checks, production.Count, data.Length, production.Schema);
        StressTests.Run(production);
    }
}
