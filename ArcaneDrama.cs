using System;
using System.Collections.Generic;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Public drama API. Judgment and other Arcane mods use only this surface —
    /// backend (Native vs ModLib) is selected by ArcaneCompat after dependency settle.
    /// </summary>
    public static class ArcaneDrama
    {
        static IDramaBackend _backend;
        static readonly object Gate = new object();

        public static string BackendName
        {
            get
            {
                EnsureBackend();
                return _backend?.Name ?? "Unresolved";
            }
        }

        public static bool SessionActive
        {
            get
            {
                EnsureBackend();
                return _backend != null && _backend.SessionActive;
            }
        }

        public static bool IsBusy()
        {
            EnsureBackend();
            return _backend != null && _backend.IsBusy();
        }

        public static void AsContinuation(Action action)
        {
            EnsureBackend();
            if (_backend == null) { action?.Invoke(); return; }
            _backend.AsContinuation(action);
        }

        public static void OpenIllustrated(
            string text,
            IList<string> options,
            Action<ConfDramaOptionsItem> onPick,
            string backgroundKey,
            string ownerMod = "Arcane")
        {
            EnsureBackend();
            if (_backend == null)
                throw new InvalidOperationException("ArcaneRuntime drama backend not ready.");
            var session = new DramaSession(ownerMod, ArcaneGame.CurrentSaveId());
            ArcaneBattleEndHold.CaptureBattleContext(session);
            _backend.OpenIllustrated(
                text,
                options,
                onPick,
                ArcaneAssets.ResolveBackground(backgroundKey),
                session);
        }

        public static void Pump()
        {
            ArcaneCompat.TickResolve();
            ArcaneBattleEndHold.Tick();
            if (_backend == null && ArcaneCompat.Resolved)
                EnsureBackend();
            _backend?.Pump();
        }

        public static int OptionIndex(ConfDramaOptionsItem opt)
        {
            EnsureBackend();
            return _backend?.OptionIndex(opt) ?? -1;
        }

        public static void AbandonAll(string reason)
        {
            _backend?.AbandonSessions(reason);
            ArcaneBattleEndHold.ForceReleaseAll(reason);
        }

        static void EnsureBackend()
        {
            if (_backend != null) return;
            lock (Gate)
            {
                if (_backend != null) return;
                if (!ArcaneCompat.Resolved)
                    ArcaneCompat.TickResolve();
                if (!ArcaneCompat.Resolved)
                    return; // wait for settle; callers should tolerate brief unavailability

                if (ArcaneCompat.PreferredBackend == DramaBackendKind.ModLib &&
                    ModLibDramaBackend.TryCreate(out var modlib))
                {
                    _backend = modlib;
                }
                else
                {
                    _backend = new NativeDramaBackend();
                    MelonLogger.Msg("[ArcaneRuntime] Using Native drama backend.");
                }
            }
        }

        /// <summary>Test/helper: force backend now.</summary>
        public static void ForceInitForTests()
        {
            ArcaneCompat.ForceResolve();
            lock (Gate)
            {
                _backend = null;
                EnsureBackend();
            }
        }
    }
}
