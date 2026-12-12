using System;
using System.Reflection;
using HutongGames.PlayMaker;

namespace WinterTogether
{
    // An early join can miss the engine's native JOB or RENT event. Reconcile
    // just these idle gates after the entire packet is applied. Never replay
    // the transaction, calculate another meeting date, or interrupt a seller.
    internal sealed class ProgressCompatibility
    {
        private readonly Action<string> log;
        private readonly MethodInfo change;
        private readonly FieldInfo depth;
        private PlayMakerFSM taxi, stall;
        private bool disabled;

        internal ProgressCompatibility(Assembly engine, Action<string> report)
        {
            log = report;
            if (typeof(PlayMakerArrayListProxy).Module.ModuleVersionId.ToString() != "67eb7a2e-d281-48fd-9151-86c55ab2e261" ||
                engine.ManifestModule.ModuleVersionId.ToString() != "bccd1a42-58d0-4596-b93c-1079f8c12b37") return;
            Type replay = engine.GetType("MWCoop.Replay", false);
            if (replay == null) return;
            depth = replay.GetField("Depth", BindingFlags.Static | BindingFlags.Public);
            if (depth == null || depth.FieldType != typeof(int)) return;
            change = typeof(Fsm).GetMethod("SwitchState", BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { typeof(FsmState) }, null);
        }

        internal void Changed(Field field, Binding binding, int before, int value)
        {
            if (disabled || change == null || field.Machine != "Logic") return;
            if (field.Path == "FleaMarket/SaleTable" && field.Name == "RentDays" && before <= 0 && value > 0)
                stall = binding.Machine;
            if (field.Path == "JOBS/TAXIJOB" && field.Name == "JobStage" &&
                ((before == 0 && value == 1) || (before == 1 && value == 0)))
                taxi = binding.Machine;
        }

        internal void Flush()
        {
            if (disabled || (taxi == null && stall == null)) return;
            try
            {
                if (stall != null && stall.enabled && stall.ActiveStateName == "State 1" &&
                    stall.FsmVariables.FindFsmInt("RentDays").Value > 0)
                    Enter(stall, "Wait trigger");
                if (taxi != null && taxi.enabled)
                {
                    int stage = taxi.FsmVariables.FindFsmInt("JobStage").Value;
                    int day = taxi.FsmVariables.FindFsmInt("MeetDay").Value;
                    if (taxi.ActiveStateName == "Off" && stage == 1 && day >= 1 && day <= 5)
                        Enter(taxi, "Delay 2");
                    else if (taxi.ActiveStateName == "Delay 2" && stage == 0)
                        Enter(taxi, "Off");
                }
            }
            catch (Exception e)
            {
                disabled = true;
                log("Stopped job compatibility checks (" + e.Message + ")");
            }
            finally { taxi = null; stall = null; }
        }

        private void Enter(PlayMakerFSM machine, string state)
        {
            var next = machine.Fsm.GetState(state);
            if (next == null) return;
            // A guest must not report the local catch-up as a new player action.
            int prior = (int)depth.GetValue(null);
            depth.SetValue(null, prior + 1);
            try { change.Invoke(machine.Fsm, new object[] { next }); }
            finally { depth.SetValue(null, prior); }
            log("Resumed " + machine.name + " in " + machine.ActiveStateName);
        }
    }
}
