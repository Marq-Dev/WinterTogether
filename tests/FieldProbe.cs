using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HutongGames.PlayMaker;
using MSCLoader;
using UnityEngine;

// Only instantiated inside a verified disposable profile by ProgressProbe.
// The real plugin receives each packet first. Compare the decoded payload
// against native PlayMaker variables, without calling GameWorld.Read/Apply.
internal sealed class FieldProbe : IDisposable
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly string logs;
    private readonly bool host;
    private readonly Dictionary<int, object> original = new Dictionary<int, object>();
    private object session, catalog;
    private IList fields;
    private MethodInfo decode;
    private Action<string, Action<int, byte[]>> stop;
    private bool failed, attempted;
    private int peers = -1;

    private sealed class Slot
    {
        public Func<object> Read;
        public Action<object> Write;
        public GameObject Owner;
    }
    private Slot[] slots;

    internal FieldProbe(string directory, bool isHost) { logs = directory; host = isHost; }

    private static object Get(object target, string name)
    {
        return target.GetType().GetField(name, Instance).GetValue(target);
    }

    private void Report(string line)
    {
        File.AppendAllText(Path.Combine(logs, "FieldProbe.log"),
            DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine);
    }

    private static string FullPath(Transform node)
    {
        string path = node.name;
        for (node = node.parent; node != null; node = node.parent)
            path = node.name + "/" + path;
        return path;
    }

    private void Bind()
    {
        var machines = new Dictionary<string, PlayMakerFSM>();
        var lists = new Dictionary<string, PlayMakerArrayListProxy>();
        var needed = new HashSet<string>();
        foreach (var f in fields) needed.Add((string)Get(f, "Machine") ?? "");
        foreach (var fsm in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
        {
            if (fsm == null || !needed.Contains(fsm.FsmName)) continue;
            string key = FullPath(fsm.transform) + "\n" + fsm.FsmName;
            machines[key] = machines.ContainsKey(key) ? null : fsm;
        }
        foreach (var list in Resources.FindObjectsOfTypeAll<PlayMakerArrayListProxy>())
        {
            if (list == null || !needed.Contains(list.referenceName ?? "")) continue;
            string key = FullPath(list.transform) + "\n" + list.referenceName;
            lists[key] = lists.ContainsKey(key) ? null : list;
        }
        slots = new Slot[fields.Count];
        for (int i = 0; i < slots.Length; ++i)
        {
            var f = fields[i];
            string path = (string)Get(f, "Path"), name = (string)Get(f, "Name");
            string key = path + "\n" + (string)Get(f, "Machine");
            int index = (int)Get(f, "ListIndex");
            Slot slot = slots[i] = new Slot();
            if (index >= 0)
            {
                PlayMakerArrayListProxy list = lists[key];
                slot.Owner = list.gameObject;
                slot.Read = () => list._arrayList == null ? null : list._arrayList[index];
                slot.Write = value => list._arrayList[index] = value;
                continue;
            }
            FsmVariables vars = FsmVariables.GlobalVariables;
            if (path != null)
            {
                PlayMakerFSM machine = machines[key];
                slot.Owner = machine.gameObject;
                vars = machine.FsmVariables;
            }
            switch (Get(f, "Type").ToString())
            {
                case "Bool":
                    var b = vars.FindFsmBool(name);
                    slot.Read = () => b.Value; slot.Write = value => b.Value = (bool)value;
                    break;
                case "Int":
                    var n = vars.FindFsmInt(name);
                    slot.Read = () => n.Value; slot.Write = value => n.Value = (int)value;
                    break;
                case "Float":
                    var x = vars.FindFsmFloat(name);
                    slot.Read = () => x.Value; slot.Write = value => x.Value = (float)value;
                    break;
                case "String":
                    var s = vars.FindFsmString(name);
                    slot.Read = () => s.Value;
                    break;
                default: throw new InvalidOperationException("Unknown field " + f);
            }
        }
    }

    private void Attach()
    {
        foreach (Mod plugin in ModLoader.LoadedMods)
        {
            if (plugin.ID != "WinterTogether") continue;
            session = Get(plugin, "session");
            if (session == null || host) return;
            catalog = Get(plugin, "fields");
            fields = (IList)Get(catalog, "fields");
            Bind();
            decode = plugin.GetType().Assembly.GetType("WinterTogether.Wire")
                .GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic);
            object api = Get(plugin, "api");
            stop = (Action<string, Action<int, byte[]>>)Get(api, "Stop");
            var listen = (Action<string, Action<int, byte[]>>)Get(api, "Listen");
            listen(plugin.ID, Observe);
            Report("Attached after application, catalog " + fields.Count);
            return;
        }
    }

    private void Observe(int sender, byte[] bytes)
    {
        if (failed || sender != 0) return;
        try
        {
            object frame = decode.Invoke(null, new object[] { catalog, bytes, false });
            if (frame == null || !Get(frame, "Nonce").Equals(Get(session, "nonce")) ||
                !Get(frame, "Sequence").Equals(Get(session, "sequence"))) return;
            var values = (Dictionary<int, object>)Get(frame, "Values");
            bool snapshot = Get(frame, "Op").ToString() == "Snapshot";
            int matched = 0, pending = 0;
            var report = new StringBuilder();
            foreach (var pair in values)
            {
                object local = slots[pair.Key].Read();
                if (local == null && (int)Get(fields[pair.Key], "ListIndex") >= 0 &&
                    (string)Get(fields[pair.Key], "Path") == "JOBS/AUCTION/AuctionDB" &&
                    !File.Exists(Path.Combine(logs, "probe.close")))
                {
                    // On reconnect the host can already have initialized its
                    // auction lists, while the guest has not activated its desk.
                    ++pending;
                    continue;
                }
                bool ok = object.Equals(local, pair.Value);
                if (ok) ++matched;
                if (snapshot && values.Count == fields.Count || !ok)
                    report.AppendLine((ok ? "OK " : "DIFF ") + pair.Key + " " + fields[pair.Key]);
            }
            Report(Get(frame, "Op") + " verified " + matched + "/" + values.Count + " native fields" +
                (report.Length > 0 ? Environment.NewLine + report.ToString() : ""));
            if (pending > 0) Report("Waiting for " + pending + " dormant list entries");
            if (matched + pending != values.Count)
                throw new InvalidOperationException("Native readback mismatch");
            if (!snapshot || original.Count == 0) return;
            foreach (var pair in original)
                if (!object.Equals(slots[pair.Key].Read(), pair.Value))
                    throw new InvalidOperationException("Drift persisted for " + fields[pair.Key]);
            Report("Resync restored " + original.Count + " local fields");
            original.Clear();
        }
        catch (Exception e) { failed = true; Report("FAILED " + e); }
    }

    // Restrict reversible drift to the inactive bidder NPCs, two dormant lists
    // and Uncle's inactive dialogue. Never modify payments or ownership.
    private void Drift()
    {
        attempted = true;
        const string desk = "JOBS/AUCTION/AuctionDB";
        for (int i = 0; i < fields.Count; ++i)
        {
            var f = fields[i];
            string path = (string)Get(f, "Path") ?? "";
            string machine = (string)Get(f, "Machine");
            string name = (string)Get(f, "Name");
            if (!(path.StartsWith(desk + "/People/Bidder", StringComparison.Ordinal) && machine == "Bidding" &&
                  (name == "Budget" || name == "ItemWanted" || name == "ChanceRisk")) &&
                !(path == desk && (machine == "PlayerWins" || machine == "FinalPrices")) &&
                !(path == "JOBS/UNCLE/Uncle/UncleWalker/Char/Speak" && machine == "Speak" && name == "Mother")) continue;
            Slot slot = slots[i];
            if (slot.Owner == null || slot.Owner.activeInHierarchy) throw new InvalidOperationException("Active " + f);
            object value = original[i] = slot.Read();
            if (value is int) slot.Write((int)value == 0 ? 1 : 0);
            else if (value is bool) slot.Write(!(bool)value);
            else if (value is float) slot.Write((float)value == 0 ? 0.25f : 0f);
            if (object.Equals(value, slot.Read())) throw new InvalidOperationException("No drift on " + f);
        }
        Report("Introduced local drift on " + original.Count + " inactive fields");
        session.GetType().GetMethod("Resync", Instance).Invoke(session, null);
    }

    internal void Tick()
    {
        if (failed) return;
        try
        {
            if (session == null) Attach();
            if (session == null) return;
            if (host)
            {
                int count = ((IDictionary)Get(session, "peers")).Count;
                if (count != peers) Report("Subscribed guests " + count);
                peers = count;
            }
            else if (!attempted && File.Exists(Path.Combine(logs, "probe.resync"))) Drift();
        }
        catch (Exception e) { failed = true; Report("FAILED " + e); }
    }

    public void Dispose()
    {
        if (stop != null) stop("WinterTogether", Observe);
        foreach (var pair in original)
            if (slots[pair.Key].Owner != null && !slots[pair.Key].Owner.activeInHierarchy)
                slots[pair.Key].Write(pair.Value);
        original.Clear();
    }
}
