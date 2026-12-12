using System;
using System.Collections.Generic;

namespace WinterTogether
{
    internal interface IWorld
    {
        object Read(int index);
        bool Apply(int index, object value);
    }

    internal sealed class Session
    {
        private sealed class Subscriber
        {
            internal uint Nonce, Sequence, LastFull;
            internal float FullAt, AllowRequestAt;
            internal bool Confirmed;
        }

        private readonly Catalog catalog;
        private readonly IWorld world;
        private readonly Action<int, byte[]> send;
        private readonly Action<string> log;
        private readonly Dictionary<int, Subscriber> peers = new Dictionary<int, Subscriber>();
        private readonly object[] previous;
        private uint nonce, sequence;
        private float retryAt, lastReceived, nextWarning;
        internal readonly bool Host;
        internal int Packets { get; private set; }
        internal int Applied { get; private set; }
        internal int Confirmed
        {
            get
            {
                int n = 0;
                foreach (Subscriber peer in peers.Values) if (peer.Confirmed) n++;
                return n;
            }
        }
        internal bool Ready { get { return Host || sequence > 0; } }

        internal Session(bool host, Catalog fields, IWorld state, Action<int, byte[]> transmit, Action<string> report)
        {
            Host = host; catalog = fields; world = state; send = transmit; log = report;
            previous = new object[fields.Count];
            ResetGuest();
        }

        private void ResetGuest()
        {
            nonce = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0) | 1U;
            sequence = 0; retryAt = 0;
        }

        internal void Leave(int id)
        {
            peers.Remove(id);
            if (!Host && id == 0) ResetGuest();
        }

        internal void Resync()
        {
            if (Host) foreach (var peer in peers.Values) peer.FullAt = 0;
            else ResetGuest();
        }

        internal void Tick(float now)
        {
            if (!Host)
            {
                if (Ready && now - lastReceived > 25) ResetGuest();
                if (!Ready && now >= retryAt)
                {
                    retryAt = now + 3;
                    send(0, Wire.Encode(catalog, new Frame(Op.Request, nonce, 0)));
                }
                return;
            }
            if (peers.Count == 0) return;
            var changed = new List<int>();
            for (int i = 0; i < previous.Length; i++)
            {
                object value = world.Read(i);
                if (!Wire.Valid(value)) value = null;
                if (value != null && !object.Equals(previous[i], value)) changed.Add(i);
                previous[i] = value;
            }
            foreach (var entry in peers)
            {
                var peer = entry.Value;
                bool full = now >= peer.FullAt;
                if (!full && changed.Count == 0) continue;
                var frame = new Frame(full ? Op.Snapshot : Op.Delta, peer.Nonce, ++peer.Sequence);
                if (full)
                {
                    peer.FullAt = now + 15;
                    peer.LastFull = frame.Sequence;
                    peer.Confirmed = false;
                    for (int i = 0; i < previous.Length; i++)
                        if (previous[i] != null) frame.Values.Add(i, previous[i]);
                }
                else foreach (int index in changed) frame.Values.Add(index, previous[index]);
                send(entry.Key, Wire.Encode(catalog, frame));
                Packets++;
                if (full) log("Snapshot sent to #" + entry.Key + " with " + frame.Values.Count + " fields");
            }
        }

        internal void Receive(int sender, byte[] packet, float now)
        {
            if (Host ? sender <= 0 : sender != 0) return;
            Frame frame = Wire.Decode(catalog, packet, Host);
            if (frame == null)
            {
                if (now >= nextWarning)
                {
                    log("Ignored invalid packet or incompatible Winter Together version");
                    nextWarning = now + 15;
                }
                return;
            }
            if (Host)
            {
                Subscriber peer;
                peers.TryGetValue(sender, out peer);
                if (frame.Op == Op.Ack)
                {
                    if (peer != null && peer.Nonce == frame.Nonce && peer.LastFull == frame.Sequence && !peer.Confirmed)
                    {
                        peer.Confirmed = true;
                        log("Snapshot acknowledged by #" + sender);
                    }
                    return;
                }
                if (peer != null && now < peer.AllowRequestAt) return;
                if (peer == null || frame.Nonce != peer.Nonce)
                    peers[sender] = peer = new Subscriber { Nonce = frame.Nonce };
                peer.FullAt = 0;
                peer.AllowRequestAt = now + 1;
                return;
            }
            if (frame.Nonce != nonce || frame.Sequence <= sequence) return;
            if (frame.Op == Op.Delta && (!Ready || frame.Sequence != sequence + 1))
            {
                ResetGuest();
                return;
            }
            int applied = 0;
            foreach (var entry in frame.Values)
                if (world.Apply(entry.Key, entry.Value)) applied++;
            sequence = frame.Sequence;
            lastReceived = now;
            Applied += applied;
            Packets++;
            if (frame.Op == Op.Snapshot)
            {
                log("Snapshot received from host, matched " + applied + "/" + frame.Values.Count + " fields");
                // An unloaded controller may still be missing on this guest.
                // Retry at the next refresh without reporting a partial match as complete.
                if (applied == frame.Values.Count)
                    send(0, Wire.Encode(catalog, new Frame(Op.Ack, nonce, sequence)));
            }
        }
    }
}
