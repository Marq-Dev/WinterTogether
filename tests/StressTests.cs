using System;
using System.Collections.Generic;
using WinterTogether;

// Exercise the production protocol with deterministic traffic and simulated clocks.
// These peers are in memory. The separate Session.ps1 suite drives real game clients.
internal sealed class StressTests
{
    private const int Players = 15;
    private const int ChaosTicks = 1000;
    private readonly Random random = new Random(261209);
    private readonly List<Message> queue = new List<Message>();
    private int tick, dropped, duplicated, delayed;
    private sealed class Message { internal int From, To, Due; internal byte[] Data; }
    private sealed class State : IWorld
    {
        internal readonly object[] Values;
        internal State(int count) { Values = new object[count]; }
        public object Read(int i) { return Values[i]; }
        public bool Apply(int i, object v) { Values[i] = v; return true; }
    }

    private void Send(int from, int to, byte[] data)
    {
        bool chaos = tick < ChaosTicks;
        if (chaos && random.Next(10) == 0) { dropped++; return; }
        int wait = chaos && random.Next(5) == 0 ? random.Next(2, 9) : 1;
        if (wait > 1) delayed++;
        queue.Add(new Message { From = from, To = to, Data = data, Due = tick + wait });
        if (chaos && random.Next(10) == 0)
        {
            duplicated++;
            queue.Add(new Message { From = from, To = to, Data = data, Due = tick + wait + 1 });
        }
    }

    private object Value(Kind kind)
    {
        switch (kind)
        {
            case Kind.Bool: return random.Next(2) == 0;
            case Kind.Int: return random.Next();
            case Kind.Float: return (float)(random.NextDouble() * 100 - 50);
            default: return "Jää " + random.Next();
        }
    }

    internal static void Run(Catalog catalog) { new StressTests().Execute(catalog); }
    private void Execute(Catalog catalog)
    {
        var worlds = new State[Players + 1];
        var peers = new Session[Players + 1];
        for (int n = 0; n <= Players; n++)
        {
            int id = n;
            worlds[id] = new State(catalog.Count);
            peers[id] = new Session(id == 0, catalog, worlds[id], (to, bytes) => Send(id, to, bytes), line => {});
        }
        for (int i = 0; i < catalog.Count; i++) worlds[0].Values[i] = Value(catalog[i].Type);
        // Stop introducing faults for the final 45 seconds so normal retry and refresh can converge.
        bool converged = false;
        for (tick = 0; tick <= ChaosTicks + 90; tick++)
        {
            if (tick < ChaosTicks)
            {
                int i = tick % catalog.Count;
                worlds[0].Values[i] = Value(catalog[i].Type);
                if (tick % 37 == 0) worlds[random.Next(1, Players + 1)].Values[i] = null;
                if (tick % 71 == 0)
                {
                    int id = random.Next(1, Players + 1);
                    peers[0].Leave(id);
                    peers[id].Leave(0);
                }
            }
            float now = tick * 0.5f;
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                var m = queue[i];
                if (m.Due > tick) continue;
                queue.RemoveAt(i);
                peers[m.To].Receive(m.From, m.Data, now);
            }
            for (int n = 0; n <= Players; n++) if (tick >= n * 3) peers[n].Tick(now);
            if (tick > ChaosTicks + 60 && peers[0].Confirmed == Players) converged = true;
        }
        if (!converged) throw new Exception("All simulated peers must acknowledge after connectivity returns.");
        for (int n = 1; n <= Players; n++)
        {
            if (!peers[n].Ready) throw new Exception("Peer not ready: " + n);
            for (int i = 0; i < catalog.Count; i++)
                if (!object.Equals(worlds[0].Values[i], worlds[n].Values[i]))
                    throw new Exception("Mismatch for peer " + n + " field " + i);
        }
        Console.WriteLine("Simulation passed: {0} guests x {1} fields, {2} drops, {3} duplicates, {4} delays.",
            Players, catalog.Count, dropped, duplicated, delayed);
    }
}
