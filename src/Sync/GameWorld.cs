using System;
using System.Collections.Generic;
using System.Reflection;
using HutongGames.PlayMaker;
using UnityEngine;

namespace WinterTogether
{
    internal sealed class Binding
    {
        private readonly UnityEngine.Object owner;
        private readonly bool global;
        internal readonly Func<object> Read;
        internal readonly Action<object> Write;
        internal PlayMakerFSM Machine { get { return owner as PlayMakerFSM; } }
        internal bool Alive { get { return global || owner != null; } }

        internal Binding(UnityEngine.Object owner, Func<object> read, Action<object> write)
        {
            this.owner = owner;
            global = ReferenceEquals(owner, null);
            Read = read; Write = write;
        }
    }

    internal sealed class GameWorld : IWorld
    {
        private readonly Catalog catalog;
        private readonly Action<string> log;
        private readonly HashSet<string> machines = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> leaves = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<int> warned = new HashSet<int>();
        private Binding[] targets;
        internal int Bound { get; private set; }

        internal readonly ProgressCompatibility Progress;

        internal GameWorld(Catalog fields, Assembly engine, Action<string> report)
        {
            Progress = new ProgressCompatibility(engine, report);
            catalog = fields; log = report;
            for (int i = 0; i < fields.Count; i++)
            {
                var f = fields[i];
                if (f.Path == null || f.ListIndex >= 0) continue;
                machines.Add(f.Machine);
                leaves.Add(f.Path.Substring(f.Path.LastIndexOf('/') + 1));
            }
            Refresh();
        }

        private static string Key(string path, string machine) { return path + "\n" + machine; }

        internal bool RefreshLists()
        {
            ListBinding.Refresh(catalog, targets);
            int count = 0;
            foreach (var target in targets) if (target != null) count++;
            if (count == Bound) return false;
            Bound = count;
            log("Bound " + count + "/" + targets.Length + " fields after list activation");
            return true;
        }

        internal void Refresh()
        {
            var map = new Dictionary<string, PlayMakerFSM>(StringComparer.Ordinal);
            // Include inactive story objects. Resolve only exact unique scene paths.
            foreach (var fsm in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
            {
                if (fsm == null || !leaves.Contains(fsm.name) || !machines.Contains(fsm.FsmName)) continue;
                string path = fsm.name;
                for (Transform parent = fsm.transform.parent; parent != null; parent = parent.parent)
                    path = parent.name + "/" + path;
                string key = Key(path, fsm.FsmName);
                map[key] = map.ContainsKey(key) ? null : fsm;
            }

            var next = new Binding[catalog.Count];
            for (int i = 0; i < next.Length; i++)
            {
                Field field = catalog[i];
                if (field.ListIndex >= 0) continue;
                PlayMakerFSM fsm = null;
                if (field.Path != null && (!map.TryGetValue(Key(field.Path, field.Machine), out fsm) || fsm == null))
                    continue;
                try
                {
                    FsmVariables vars = fsm == null ? FsmVariables.GlobalVariables : fsm.FsmVariables;
                    next[i] = Resolve(vars, fsm, field);
                }
                catch (Exception e) { Warn(i, e.Message); }
            }
            ListBinding.Bind(catalog, next);
            int count = 0;
            for (int i = 0; i < next.Length; i++)
            {
                if (next[i] != null) count++;
                else if (catalog[i].ListIndex <= 0) Warn(i, "unresolved or ambiguous");
            }
            if (targets == null || count != Bound) log("Bound " + count + "/" + next.Length + " fields");
            targets = next; Bound = count;
        }

        private static Binding Resolve(FsmVariables vars, PlayMakerFSM fsm, Field field)
        {
            if (vars == null) return null;
            switch (field.Type)
            {
                case Kind.Bool:
                    var b = vars.FindFsmBool(field.Name);
                    if (b != null) return new Binding(fsm, () => b.Value, v => b.Value = (bool)v);
                    break;
                case Kind.Int:
                    var i = vars.FindFsmInt(field.Name);
                    if (i != null) return new Binding(fsm, () => i.Value, v => i.Value = (int)v);
                    break;
                case Kind.Float:
                    var f = vars.FindFsmFloat(field.Name);
                    if (f != null) return new Binding(fsm, () => f.Value, v => f.Value = (float)v);
                    break;
                case Kind.String:
                    var s = vars.FindFsmString(field.Name);
                    if (s != null) return new Binding(fsm, () => s.Value, v => s.Value = (string)v);
                    break;
            }
            return null;
        }

        private void Warn(int index, string reason)
        {
            if (warned.Add(index)) log("Skipped " + catalog[index] + " - " + reason);
        }

        private Binding Get(int index)
        {
            var target = targets[index];
            if (target != null && !target.Alive)
            {
                targets[index] = null; Bound--;
                return null;
            }
            return target;
        }

        public object Read(int index)
        {
            var target = Get(index);
            if (target != null)
            {
                try { return target.Read(); }
                catch (Exception e) { Warn(index, e.Message); }
            }
            return null;
        }

        public bool Apply(int index, object value)
        {
            var target = Get(index);
            if (target == null) return false;
            try
            {
                object before = target.Read();
                if (!object.Equals(before, value))
                {
                    target.Write(value);
                    if (value is int && before is int)
                        Progress.Changed(catalog[index], target, (int)before, (int)value);
                }
                return true;
            }
            catch (Exception e) { Warn(index, e.Message); return false; }
        }
    }
}
