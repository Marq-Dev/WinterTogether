using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace WinterTogether
{
    internal static class ListBinding
    {
        internal static void Bind(Catalog catalog, Binding[] targets)
        {
            Resolve(catalog, targets, false);
        }

        internal static void Refresh(Catalog catalog, Binding[] targets)
        {
            Resolve(catalog, targets, true);
        }

        private static void Resolve(Catalog catalog, Binding[] targets, bool retry)
        {
            // AuctionDB starts inactive. Never call Awake or initialize its data.
            // Check each unresolved path once before scanning for unique references.
            var names = new HashSet<string>(StringComparer.Ordinal);
            var active = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.Count; i++)
            {
                Field field = catalog[i];
                if (field.ListIndex < 0 || (retry && targets[i] != null)) continue;
                if (retry)
                {
                    bool ready;
                    if (!active.TryGetValue(field.Path, out ready))
                        active[field.Path] = ready = GameObject.Find("/" + field.Path) != null;
                    if (!ready) continue;
                }
                names.Add(field.Machine);
            }
            if (names.Count == 0) return;

            var map = new Dictionary<string, PlayMakerArrayListProxy>(StringComparer.Ordinal);
            foreach (var proxy in Resources.FindObjectsOfTypeAll<PlayMakerArrayListProxy>())
            {
                if (proxy == null || !names.Contains(proxy.referenceName ?? "")) continue;
                string key = Path(proxy.transform) + "\n" + proxy.referenceName;
                map[key] = map.ContainsKey(key) ? null : proxy;
            }
            for (int i = 0; i < catalog.Count; i++)
            {
                Field field = catalog[i];
                if (field.ListIndex < 0 || (retry && targets[i] != null)) continue;
                PlayMakerArrayListProxy proxy;
                if (!map.TryGetValue(field.Path + "\n" + field.Machine, out proxy) || proxy == null)
                    continue;
                if (Valid(proxy._arrayList, field))
                    targets[i] = Create(field, proxy);
            }
        }

        private static string Path(Transform t)
        {
            string path = t.name;
            for (t = t.parent; t != null; t = t.parent) path = t.name + "/" + path;
            return path;
        }

        private static bool Matches(object value, Kind kind)
        {
            return (kind == Kind.Bool && value is bool) || (kind == Kind.Int && value is int)
                || (kind == Kind.Float && value is float) || (kind == Kind.String && value is string);
        }

        internal static bool Valid(ArrayList list, Field field)
        {
            if (list == null || list.Count != field.ListCount || list.IsReadOnly) return false;
            for (int i = 0; i < list.Count; i++)
                if (!Matches(list[i], field.Type)) return false;
            return true;
        }

        private static Binding Create(Field field, PlayMakerArrayListProxy proxy)
        {
            // Re-read the proxy because PlayMaker can replace the list on save load.
            return new Binding(proxy, () =>
            {
                ArrayList list = proxy._arrayList;
                return Valid(list, field) ? list[field.ListIndex] : null;
            }, value =>
            {
                ArrayList list = proxy._arrayList;
                if (!Valid(list, field) || !Matches(value, field.Type))
                    throw new InvalidOperationException("List layout changed");
                if (field.Path == December.Auction && field.Machine == "Purchased" && true.Equals(value))
                    ReleasePaidLot(proxy, field.ListIndex);
                list[field.ListIndex] = value;
            });
        }

        private static readonly string[] LotNames =
        {
            "floor jack(itemx)", "fridge0", "tool cart(itemx)",
            "car wreck(VINXX)", "car wreck(VINXX)", "car wreck(VINXX)",
            null, "tractor engine(VINXX)", "truck engine(VINXX)", "CARTRAILER", "HYDROCOPTER"
        };

        private static GameObject LotObject(PlayMakerArrayListProxy owner, string reference, int index)
        {
            PlayMakerArrayListProxy found = null;
            foreach (var candidate in owner.GetComponents<PlayMakerArrayListProxy>())
            {
                if (candidate.referenceName != reference) continue;
                if (found != null) return null;
                found = candidate;
            }
            ArrayList list = found == null ? null : found._arrayList;
            if (list == null || list.Count != December.Lots) return null;
            var item = list[index] as GameObject;
            if (item == null) return null;
            for (int i = 0; i < list.Count; i++)
                if (i != index && (list[i] as GameObject) == item) return null;
            return item;
        }

        // The game uses an inactive holding parent. A paid lot becomes available
        // by releasing its existing object, preserving its world position.
        // Use local references only. Never invoke Buy, deduct money or spawn items.
        private static void ReleasePaidLot(PlayMakerArrayListProxy owner, int index)
        {
            if (Path(owner.transform) != December.Auction || LotNames[index] == null) return; // audio spawner
            GameObject item = LotObject(owner, "Items", index);
            if (item == null || item.name != LotNames[index] || item.transform.parent == null
                || item.transform.parent.parent != owner.transform
                || item.transform.parent.name != "Disabled" || item.activeInHierarchy) return;

            GameObject preview = LotObject(owner, "Statics", index);
            if (index != 10 && (preview == null || preview.transform.parent == null
                || Path(preview.transform.parent) != December.Auction + "/Scenery/Preview")) return;
            if (index != 10) preview.SetActive(false);
            item.transform.parent = null;
        }
    }
}
