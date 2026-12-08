using System;
using HarmonyLib;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Shared mid-WORLD_RUN isolation: native <see cref="UnitActionFeedbackBase.OnEndCall"/> NREs when
    /// feedback UI flags are on and <c>subLogs</c> is null, which can abort action completion and stick
    /// <c>mIsRunning</c>. Fill an empty list before native (and CMP Social) run.
    /// Installed once from Arcane Runtime (MelonPriority -100) so Dynasty / Courier / Judgment all benefit.
    /// Does not swallow exceptions or force WORLD_RUN end.
    /// </summary>
    public static class ArcaneFeedbackEndCallGuard
    {
        static bool _installed;

        public static bool Installed => _installed;

        public static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed || harmony == null) return;
            try
            {
                var target = AccessTools.DeclaredMethod(typeof(UnitActionFeedbackBase), "OnEndCall");
                if (target == null)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Feedback OnEndCall guard: method missing.");
                    return;
                }
                // Higher than Harmony Priority.First so we run ahead of CMP Social FeedbackOnEndCall.
                var prefix = new HarmonyMethod(typeof(ArcaneFeedbackEndCallGuard), nameof(PrepareLog))
                {
                    priority = Priority.First + 100
                };
                harmony.Patch(target, prefix: prefix);
                _installed = true;
                MelonLogger.Msg("[ArcaneRuntime] Feedback OnEndCall sub-log guard installed (priority First+100).");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Feedback OnEndCall guard unavailable: " + ex.Message);
            }
        }

        static void PrepareLog(UnitActionFeedbackBase __instance)
        {
            try
            {
                if (__instance == null) return;
                // Always fill null subLogs when a feedback log exists — do not require UI flags.
                // Flags can mis-read on Il2Cpp; native still NREs on null subLogs when flags are on.
                var log = __instance.feedbackLog;
                if (log == null || log.subLogs != null) return;
                log.subLogs = new Il2CppSystem.Collections.Generic.List<DataUnitLog.LogData.Data>();
                MelonLogger.Msg("[ArcaneRuntime] Restored missing feedback sub-log list before native OnEndCall.");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Feedback PrepareLog: " + ex.Message);
            }
        }
    }
}
