using System;
using System.Reflection;
using Harmony;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace WinterTogether
{
    // All three actions may run in PlayMaker's first update, before Setup.OnLoad.
    // Keep the hooks specific to the game and save library inspected on 27330002.
    internal static class GameCompatibility
    {
        private static bool installed;
        private static Action<string> report;
        private static Func<bool> inSession;

        internal static void Install(Action<string> log)
        {
            if (installed || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MWCOOP_DATA"))) return;
            try
            {
                if (typeof(LoadColor).Module.ModuleVersionId.ToString() != "67eb7a2e-d281-48fd-9151-86c55ab2e261" ||
                    typeof(ES2Auto).Module.ModuleVersionId.ToString() != "42cca45c-3f56-4da1-926b-64d4fbccc2b7") return;
                var harmony = HarmonyInstance.Create("WinterTogether.GameCompatibility");
                installed = true;
                report = log;
                Prefix(harmony, typeof(ES2Auto), "SaveMesh", "MeshHasDestination");
                Prefix(harmony, typeof(LoadColor), "OnEnter", "ColorAvailable");
                Prefix(harmony, typeof(GameObjectIsChildOf), "DoIsChildOf", "ParentReady");
            }
            catch (Exception e) { log("Game startup guards unavailable (" + e.Message + ")"); }
        }

        private static void Prefix(HarmonyInstance harmony, Type type, string name, string guard)
        {
            try
            {
                var original = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var check = typeof(GameCompatibility).GetMethod(guard, BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(original, new HarmonyMethod(check));
                report("Startup guard ready for " + type.Name + "." + name);
            }
            catch (Exception e) { report("Startup guard unavailable for " + name + " (" + e.Message + ")"); }
        }

        private static bool Active()
        {
            if (inSession == null)
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var api = assembly.GetType("MWCoop.CoopApi", false);
                    if (api == null) continue;
                    var getter = api.GetMethod("get_InSession", BindingFlags.Public | BindingFlags.Static);
                    if (getter == null) return false;
                    inSession = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter, false);
                    break;
                }
            }
            return inSession != null && inSession();
        }

        private static bool MeshHasDestination(ES2Auto __instance)
        {
            // During teardown of a temporary mesh loader PlayMaker clears its
            // file before disabling it. A bare tag cannot identify a save.
            if (!string.IsNullOrEmpty(__instance.saveFile) || !__instance.saveOnDisable || !__instance.saveMesh || !Active()) return true;
            report("Ignored a mesh write with no destination on " + __instance.name);
            return false;
        }

        private static bool ColorAvailable(LoadColor __instance)
        {
            if (__instance.loadFromResources || __instance.saveFile == null || __instance.uniqueTag == null) return true;
            string file = __instance.saveFile.Value;
            string tag = __instance.uniqueTag.Value;
            if (file != "carparts.txt" || tag != "RACEGRILLEa0RGB" || !Active()) return true;
            if (ES2.Exists(file + "?tag=" + tag)) return true;
            // The grille checks an empty UTColorCode instead of UTColor, so an
            // unrelated record in carparts.txt sends it to Load. Finishing Load
            // keeps the default color and leads to Set mat as on a clean start.
            report("Kept original color for absent " + file + " tag " + tag);
            __instance.Finish();
            return false;
        }

        private static bool ParentReady(GameObjectIsChildOf __instance, GameObject go)
        {
            var parent = __instance.isChildOf;
            if (go == null || parent == null || parent.Value != null || parent.Name != "ItemPivot" ||
                go.name != "cable plug(itemx)" || __instance.Fsm.Name != "Data" ||
                __instance.State.Name != "Check parent" || !Active()) return true;
            // The global hand pivot may be assigned later in the same load.
            // Check the actual hierarchy without rebinding the global variable.
            GameObject pivot = GameObject.Find("/PLAYER/Pivot/AnimPivot/Camera/FPSCamera/1Hand_Assemble/ItemPivot");
            bool held = pivot != null && go.transform.IsChildOf(pivot.transform);
            if (__instance.storeResult != null) __instance.storeResult.Value = held;
            var transition = held ? __instance.trueEvent : __instance.falseEvent;
            if (transition != null) __instance.Fsm.Event(transition);
            report("Resolved early hand check on " + go.name + " as " + held);
            return false;
        }
    }
}
