// Standalone test doubles for an inactive scene, list replacement and object ownership.
// Compile only with the production catalog, December registration and list bindings.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    internal sealed class Transform
    {
        internal string name;
        internal Transform parent;
    }

    internal sealed class GameObject
    {
        internal readonly string name;
        internal readonly Transform transform;
        internal bool activeInHierarchy;
        internal static GameObject ActiveDesk;
        internal static GameObject Find(string path)
        {
            return path == "/JOBS/AUCTION/AuctionDB" ? ActiveDesk : null;
        }
        internal void SetActive(bool value) { activeInHierarchy = value; }
        internal GameObject(string name, GameObject parent = null)
        {
            this.name = name;
            transform = new Transform { name = name, parent = parent == null ? null : parent.transform };
        }
    }

    internal static class Resources
    {
        internal static readonly List<PlayMakerArrayListProxy> Proxies = new List<PlayMakerArrayListProxy>();
        internal static int Scans;
        internal static T[] FindObjectsOfTypeAll<T>()
        {
            Scans++;
            return (T[])(object)Proxies.ToArray();
        }
    }
}

internal sealed class PlayMakerArrayListProxy
{
    internal readonly string referenceName;
    internal readonly Transform transform;
    internal ArrayList _arrayList;
    internal T[] GetComponents<T>()
    {
        return (T[])(object)Resources.Proxies.FindAll(q => q.transform == transform).ToArray();
    }
    internal PlayMakerArrayListProxy(GameObject obj, string name, int count, object initial = null)
    {
        transform = obj.transform;
        referenceName = name;
        _arrayList = ArrayList.Repeat(initial, count);
        Resources.Proxies.Add(this);
    }
}

namespace WinterTogether
{
    internal sealed class Binding
    {
        internal readonly Func<object> Read;
        internal readonly Action<object> Write;
        internal Binding(object owner, Func<object> read, Action<object> write)
        {
            Read = read; Write = write;
        }
    }

    internal static class ListBindingTests
    {
        private static void Check(bool passed, string test)
        {
            if (!passed) throw new Exception("Failed " + test);
            Console.WriteLine("PASS  " + test);
        }

        private static int First(Catalog c, string name)
        {
            for (int i = 0; i < c.Count; i++)
                if (c[i].ListIndex == 0 && c[i].Machine == name) return i;
            throw new Exception("Missing list " + name);
        }

        public static int Main()
        {
            try { Run(); return 0; }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }

        private static void Run()
        {
            var c = new Catalog();
            December.Register(c);
            c.List("JOBS/ADs", "", Kind.Bool, 28);
            int ad = First(c, ""), paid = First(c, "Purchased"), price = First(c, "FinalPrices"), win = First(c, "PlayerWins");
            var jobs = new GameObject("JOBS");
            var owner = new GameObject("AUCTION", jobs);
            var hidden = new GameObject("Disabled", owner);
            var desk = new GameObject("AuctionDB", owner);
            var shown = new GameObject("Preview", new GameObject("Scenery", owner));
            var ads = new GameObject("ADs", jobs);
            var letters = new PlayMakerArrayListProxy(ads, null, 28, false);
            var purchases = new PlayMakerArrayListProxy(owner, "Purchased", 11, false);
            var items = new PlayMakerArrayListProxy(owner, "Items", 11);
            var previews = new PlayMakerArrayListProxy(owner, "Statics", 11);
            var prices = new PlayMakerArrayListProxy(desk, "FinalPrices", 0);
            var wins = new PlayMakerArrayListProxy(desk, "PlayerWins", 0);
            var slots = new Binding[c.Count];
            ListBinding.Bind(c, slots);
            slots[ad + 14].Write(true);
            Check((bool)letters._arrayList[14], "unnamed list and exact slot");
            ListBinding.Refresh(c, slots);
            Check(Resources.Scans == 1 && slots[price] == null && prices._arrayList.Count == 0,
                "inactive desk stays untouched without rescanning");
            GameObject.ActiveDesk = desk;
            prices._arrayList = ArrayList.Repeat(0, 11);
            wins._arrayList = ArrayList.Repeat(false, 11);
            ListBinding.Refresh(c, slots);
            Check(slots[price] != null && slots[win] != null, "activation resolves deferred slots");

            var trailer = new GameObject("CARTRAILER", hidden);
            var preview = new GameObject("trailer", shown) { activeInHierarchy = true };
            items._arrayList[9] = trailer;
            previews._arrayList[9] = preview;
            slots[paid + 9].Write(true);
            Check(!preview.activeInHierarchy && trailer.transform.parent == null && (bool)purchases._arrayList[9],
                "paid trailer released and display hidden");
            trailer.transform.parent = jobs.transform;
            slots[paid + 9].Write(true);
            slots[paid + 9].Write(false);
            Check(trailer.transform.parent == jobs.transform, "resync never moves an owned item");
            var audio = new GameObject("CarAudioSpawnPoint", hidden);
            items._arrayList[6] = audio;
            slots[paid + 6].Write(true);
            Check(audio.transform.parent == hidden.transform, "audio spawner stays inactive");
            var wreck = new GameObject("car wreck(VINXX)", hidden);
            items._arrayList[3] = items._arrayList[4] = wreck;
            previews._arrayList[3] = new GameObject("wreck_satsuma", shown);
            slots[paid + 3].Write(true);
            Check(wreck.transform.parent == hidden.transform, "ambiguous lot references skipped");

            prices._arrayList = ArrayList.Repeat(0, 11);
            prices._arrayList[10] = true;
            Check(slots[price].Read() == null, "wrong type after replacement invalidates whole list");
            bool refused = false;
            try { slots[price].Write(3); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "malformed list rejects writes");
            wins._arrayList.RemoveAt(0);
            new PlayMakerArrayListProxy(ads, "", 28, false);
            slots = new Binding[c.Count];
            ListBinding.Bind(c, slots);
            Check(slots[ad] == null && slots[win] == null && slots[price] == null,
                "duplicate, resized and mistyped lists remain unbound");
        }
    }
}
