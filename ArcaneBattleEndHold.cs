using System;
using HarmonyLib;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Native-only scoped BattleEnd hold (ModLib path never installs this).
    /// Enabled only after ArcaneCompat confirms ModLib is absent.
    /// Preserves lockEndBattle, stores pending win once, releases exactly once.
    /// </summary>
    public static class ArcaneBattleEndHold
    {
        public static bool Installed { get; private set; }
        static bool _declinedForever;
        static HarmonyLib.Harmony _harmony;
        static DramaSession _held;
        static BattleEndMgr _heldMgr;
        static bool _endRequestedSet;
        static bool _endRequestedWin;

        public static void BindHarmony(HarmonyLib.Harmony harmony) => _harmony = harmony;

        public static void Tick()
        {
            if (Installed || _declinedForever || _harmony == null) return;
            ArcaneCompat.TickResolve();
            if (!ArcaneCompat.Resolved) return;

            if (!ArcaneCompat.MayInstallNativeBattleHold)
            {
                _declinedForever = true;
                MelonLogger.Msg("[ArcaneRuntime] Native BattleEnd hold disabled (ModLib backend / ModLib present).");
                return;
            }

            try
            {
                var t = AccessTools.TypeByName("BattleEndMgr") ?? typeof(BattleEndMgr);
                var m = AccessTools.Method(t, "BattleEnd", new[] { typeof(bool) });
                if (m == null) return;
                var prefix = AccessTools.Method(typeof(ArcaneBattleEndHold), nameof(Prefix));
                _harmony.Patch(m, prefix: new HarmonyMethod(prefix));
                Installed = true;
                MelonLogger.Msg("[ArcaneRuntime] Native scoped BattleEnd Prefix installed (ModLib absent).");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] BattleEnd install: " + ex.Message);
            }
        }

        public static void CaptureBattleContext(DramaSession session)
        {
            if (session == null) return;
            try
            {
                var scene = SceneType.battle;
                if (scene?.battleEnd != null)
                {
                    session.SceneBattlePtr = scene.Pointer;
                    session.BattleEndPtr = scene.battleEnd.Pointer;
                }
            }
            catch { }
        }

        public static void TryBeginHold(DramaSession session)
        {
            if (session == null || !Installed) return;
            if (ArcaneCompat.PreferredBackend != DramaBackendKind.Native) return;
            try
            {
                var scene = SceneType.battle;
                var mgr = scene?.battleEnd;
                if (mgr == null || mgr.isEnd) return;

                session.OriginalLockEndBattle = mgr.lockEndBattle;
                session.BattleEndPtr = mgr.Pointer;
                session.SceneBattlePtr = scene.Pointer;
                session.HoldsBattle = true;
                mgr.lockEndBattle = true;
                _held = session;
                _heldMgr = mgr;
                _endRequestedSet = false;
                MelonLogger.Msg("[ArcaneRuntime] Battle hold begin (lock was " + session.OriginalLockEndBattle + ").");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] BeginHold: " + ex.Message);
            }
        }

        public static void ReleaseSession(DramaSession session, string reason)
        {
            if (session == null || !session.HoldsBattle) return;
            session.HoldsBattle = false;
            try
            {
                var mgr = _heldMgr;
                if (mgr != null && session.BattleEndPtr != IntPtr.Zero && mgr.Pointer == session.BattleEndPtr)
                {
                    mgr.lockEndBattle = session.OriginalLockEndBattle;
                    if (_endRequestedSet && !mgr.isEnd)
                    {
                        bool win = _endRequestedWin;
                        _endRequestedSet = false;
                        _held = null;
                        _heldMgr = null;
                        MelonLogger.Msg("[ArcaneRuntime] Releasing pending BattleEnd win=" + win + " (" + reason + ")");
                        mgr.BattleEnd(win);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] ReleaseSession: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_held, session))
                {
                    _held = null;
                    _heldMgr = null;
                    _endRequestedSet = false;
                }
            }
            MelonLogger.Msg("[ArcaneRuntime] Battle hold released (" + reason + ").");
        }

        public static void ForceReleaseAll(string reason)
        {
            if (_held != null) ReleaseSession(_held, reason);
        }

        static bool Prefix(BattleEndMgr __instance, bool __0)
        {
            try
            {
                if (_held == null || !_held.HoldsBattle || _heldMgr == null || __instance == null)
                    return true;
                if (__instance.Pointer != _held.BattleEndPtr) return true;
                if (__instance.isEnd) return true;

                // Exactly-once pending completion.
                if (!_endRequestedSet)
                {
                    _endRequestedSet = true;
                    _endRequestedWin = __0;
                    MelonLogger.Msg("[ArcaneRuntime] Defer BattleEnd win=" + __0 + " until Arcane drama ends.");
                }
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
