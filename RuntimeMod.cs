using System;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(ArcaneRuntime.RuntimeMod), "Arcane Runtime", "0.1.27", "Arcane")]
[assembly: MelonGame(null, null)]
[assembly: MelonPriority(-100)]

namespace ArcaneRuntime
{
    /// <summary>
    /// Lightweight shared Melon framework for Arcane content mods.
    /// Dual drama backends (Native / ModLib); BattleEnd hold only when ModLib absent.
    /// Title chrome is native (ArcaneTitleButtons) — does not require Fouru ModLib.
    /// Custom music beds via <see cref="ArcaneMusic"/> (ArcaneMusic + Dynasty content/music).
    /// Guards must only touch proven broken paths — never blanket-mutate working vanilla.
    /// MartialDel equip-slot scrub removed (0.1.21): owner — Dao/junk slots, not a vanilla Del hole to rewrite.
    /// </summary>
    public sealed class RuntimeMod : MelonMod
    {
        public const string Version = "0.1.27";
        static readonly object Gate = new object();
        static HarmonyLib.Harmony _harmony;
        static string _lastSaveId;
        static bool _started;

        public override void OnApplicationStart()
        {
            StartFromHost("Melon");
        }

        public override void OnUpdate()
        {
            if (!_started) return;
            try
            {
                ArcaneDrama.Pump();
                ArcaneTitleCredit.Tick();
                ArcaneMusic.Tick();
                ArcaneMusicOggCompatProbe.Tick();
                WatchSaveIdentity();
            }
            catch { }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (!_started) return;
            if (string.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sceneName, "Login", StringComparison.OrdinalIgnoreCase))
            {
                ArcaneDrama.AbandonAll("title-or-login");
                // Compat probe must survive Login/MainMenu scene churn to observe loop + restore.
                if (!ArcaneMusicOggCompatProbe.IsRunning)
                    ArcaneMusic.Abandon("title-or-login");
                else
                    MelonLogger.Msg("[ArcaneRuntime] Music abandon skipped (Ogg compat probe running).");
                _lastSaveId = null;
            }
        }

        public override void OnApplicationQuit()
        {
            StopFromHost("MelonQuit");
        }

        /// <summary>Idempotent start for Melon Mods\ path and Workshop ModMain.Init.</summary>
        public static void StartFromHost(string host)
        {
            lock (Gate)
            {
                if (_started) return;
                try
                {
                    _harmony = new HarmonyLib.Harmony("arcane.runtime");
                    ArcaneBattleEndHold.BindHarmony(_harmony);
                    ArcaneTitleCredit.BindHarmony(_harmony); // also late-attaches if Login is already open
                    try { ArcaneFeedbackEndCallGuard.Install(_harmony); }
                    catch (Exception ex) { MelonLogger.Warning("[ArcaneRuntime] Feedback guard: " + ex.Message); }
                    _started = true;
                    MelonLogger.Msg("[ArcaneRuntime] v" + Version + " [" + host + "] starting — backend settles after ModLib discovery window.");
                    // Second pass: UILogin may finish constructing a frame after ModMain.Init.
                    ArcaneTitleCredit.TryAttachToOpenLogin();
                    ArcaneMusicOggCompatProbe.TryArmOnStart();
                }
                catch (Exception ex)
                {
                    MelonLogger.Error("[ArcaneRuntime] Startup failed (" + host + "): " + ex);
                }
            }
        }

        public static void StopFromHost(string host)
        {
            lock (Gate)
            {
                if (!_started) return;
                try { ArcaneDrama.AbandonAll("stop:" + host); } catch { }
                try { ArcaneMusic.Abandon("stop:" + host); } catch { }
                try { _harmony?.UnpatchSelf(); } catch { }
                _harmony = null;
                _started = false;
                _lastSaveId = null;
                MelonLogger.Msg("[ArcaneRuntime] Stopped (" + host + ").");
            }
        }

        static void WatchSaveIdentity()
        {
            try
            {
                string id = ArcaneGame.CurrentSaveId();
                if (string.IsNullOrEmpty(id)) return;
                if (_lastSaveId != null && _lastSaveId != id)
                {
                    ArcaneDrama.AbandonAll("save-changed");
                    ArcaneMusic.Abandon("save-changed");
                }
                _lastSaveId = id;
            }
            catch { }
        }
    }
}
