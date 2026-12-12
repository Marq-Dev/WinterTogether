using System;
using System.Reflection;
using HutongGames.PlayMaker;
using UnityEngine;

namespace WinterTogether
{
    // The December game has two Trailer/Hook objects. The original co-op
    // 1.15.95 flatbed lookup may pair Sorbet's hook with Kekmet's detach FSM.
    // Correct only that cached pair, after discovery. Never dispatch a trailer
    // event or modify vehicle transforms, joints, or the on-disk dependency.
    internal sealed class FlatbedCompatibility
    {
        private const string TestedCoop = "bccd1a42-58d0-4596-b93c-1079f8c12b37";
        private const string TestedGame = "67eb7a2e-d281-48fd-9151-86c55ab2e261";
        private const string Tractor = "KEKMET(350-400psi)";
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Static;
        private readonly Action<string> log;
        private readonly Type jobs;
        private int attempts;

        internal FlatbedCompatibility(Assembly coop, Action<string> report)
        {
            log = report;
            try
            {
                if (coop.ManifestModule.ModuleVersionId.ToString() == TestedCoop &&
                    typeof(PlayMakerArrayListProxy).Assembly.ManifestModule.ModuleVersionId.ToString() == TestedGame)
                    jobs = coop.GetType("MWCoop.Jobs");
                if (jobs == null) log("Flatbed compatibility skipped for a different game or base mod build");
            }
            catch (Exception e) { log("Flatbed compatibility unavailable: " + e.Message); }
        }

        internal void Check()
        {
            if (jobs == null || attempts >= 60) return;
            attempts++;
            try
            {
                var hook = jobs.GetField("hitchHook", Flags);
                var current = hook.GetValue(null) as PlayMakerFSM;
                if (current == null) return;
                attempts = 60;
                Transform root = current.transform.root;
                if (root.name == Tractor) { log("Flatbed already uses Kekmet"); return; }
                var remove = jobs.GetField("hitchRemove", Flags).GetValue(null) as PlayMakerFSM;
                var bed = jobs.GetField("hitchDetach", Flags).GetValue(null) as PlayMakerFSM;
                var body = jobs.GetField("hitchTractor", Flags);
                var feel = jobs.GetField("hitchFeel", Flags);
                if (root.name != "SORBET(190-200psi)" || current.transform != root.Find("Trailer/Hook") ||
                    current.FsmName != "Distance" || remove == null || remove.transform.root.name != Tractor ||
                    remove.transform.root.Find("Trailer/Remove") != remove.transform ||
                    bed == null || bed.name != "FLATBED" || bed.FsmName != "Detach" ||
                    (body.GetValue(null) as Rigidbody) != root.GetComponent<Rigidbody>()) return;

                Transform tractor = remove.transform.root;
                Transform correct = tractor.Find("Trailer/Hook");
                Rigidbody rigid = tractor.GetComponent<Rigidbody>();
                if (correct == null || rigid == null) return;
                PlayMakerFSM replacement = null;
                foreach (var machine in correct.GetComponents<PlayMakerFSM>())
                {
                    if (machine.FsmName != "Distance") continue;
                    if (replacement != null) return;
                    replacement = machine;
                }
                if (replacement == null || replacement.FsmVariables.FindFsmBool("TrailerAttached") == null) return;
                FsmStateAction compare = null;
                foreach (var state in replacement.Fsm.States)
                {
                    if (state.Name != "Feel trailer") continue;
                    foreach (var action in state.Actions)
                    {
                        if (action == null || action.GetType().Name != "FloatCompare") continue;
                        if (compare != null) return;
                        compare = action;
                    }
                }
                if (compare == null) return;
                var original = feel.GetValue(null) as FsmStateAction;
                body.SetValue(null, rigid);
                feel.SetValue(null, compare);
                hook.SetValue(null, replacement);
                if (original != null) original.Enabled = true;
                jobs.GetField("hitchSentState", Flags).SetValue(null, -1);
                if ((hook.GetValue(null) as PlayMakerFSM) == replacement && (body.GetValue(null) as Rigidbody) == rigid)
                    log("Corrected flatbed lookup from Sorbet to Kekmet");
            }
            catch (Exception e) { attempts = 60; log("Flatbed compatibility unavailable: " + e.Message); }
        }
    }
}
