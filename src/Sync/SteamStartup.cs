using System;
using System.Reflection;
using Harmony;

namespace WinterTogether
{
    // Steam's callback dispatcher can deliver another local game's statistics
    // before PlayMaker initializes this process's achievements. The game only
    // requests its own stats in Update after both tables have been initialized.
    internal static class SteamStartup
    {
        private static FieldInfo achievements;
        private static bool installed, deferred;
        private static Action<string> report;

        internal static void Install(Action<string> log)
        {
            if (installed) return;
            try
            {
                var type = typeof(SteamStatsAndAchievements);
                if (type.Assembly.ManifestModule.ModuleVersionId.ToString() != "67eb7a2e-d281-48fd-9151-86c55ab2e261") return;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                achievements = type.GetField("m_Achievements", flags);
                var receive = type.GetMethod("OnUserStatsReceived", flags);
                if (achievements == null || receive == null) return;
                report = log;
                var method = typeof(SteamStartup).GetMethod("Ready", BindingFlags.Static | BindingFlags.NonPublic);
                HarmonyInstance.Create("WinterTogether.SteamStartup").Patch(receive, new HarmonyMethod(method));
                installed = true;
                log("Steam startup guard ready");
            }
            catch (Exception e) { log("Steam startup guard unavailable: " + e.Message); }
        }

        private static bool Ready(object __instance)
        {
            if (achievements.GetValue(__instance) != null)
            {
                if (deferred) report("Steam callback resumed after game initialization");
                deferred = false;
                return true;
            }
            if (!deferred) report("Deferred an early Steam callback until game initialization");
            deferred = true;
            return false;
        }
    }
}
