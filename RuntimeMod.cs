using System;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(ArcaneRuntime.RuntimeMod), "Arcane Runtime", "0.1.10", "Arcane")]
[assembly: MelonGame(null, null)]
[assembly: MelonPriority(-100)]

namespace ArcaneRuntime
{
    /// <summary>
    /// Lightweight shared Melon framework for Arcane content mods.
    /// Dual drama backends (Native / ModLib); BattleEnd hold only when ModLib absent.
    /// Serves Arcane drama sprites from Mods\ArcaneDramaArt (no separate DramaArt Melon).
    /// </summary>
    public sealed class RuntimeMod : MelonMod
    {
        public const string Version = "0.1.10";
        static HarmonyLib.Harmony _harmony;
        static string _lastSaveId;

        public override void OnApplicationStart()
        {
            try
            {
                _harmony = new HarmonyLib.Harmony("arcane.runtime");
                ArcaneDramaSprites.BindHarmony(_harmony);
                ArcaneBattleEndHold.BindHarmony(_harmony);
                ArcaneTitleCredit.BindHarmony(_harmony);
                MelonLogger.Msg($"[ArcaneRuntime] v{Version} starting — backend settles after ModLib discovery window.");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[ArcaneRuntime] Startup failed: " + ex);
            }
        }

        public override void OnUpdate()
        {
            try
            {
                // Idle-cheap: TickResolve is cheap until Resolved; Pump no-ops without work.
                ArcaneDrama.Pump();
                ArcaneTitleCredit.Tick();
                WatchSaveIdentity();
            }
            catch { }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (string.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sceneName, "Login", StringComparison.OrdinalIgnoreCase))
            {
                ArcaneDrama.AbandonAll("title-or-login");
                _lastSaveId = null;
            }
        }

        static void WatchSaveIdentity()
        {
            try
            {
                string id = ArcaneGame.CurrentSaveId();
                if (string.IsNullOrEmpty(id)) return;
                if (_lastSaveId != null && _lastSaveId != id)
                    ArcaneDrama.AbandonAll("save-changed");
                _lastSaveId = id;
            }
            catch { }
        }
    }
}
