using System;
using System.Reflection;
using MelonLoader;

namespace ArcaneRuntime
{
    public enum DramaBackendKind
    {
        Unresolved = 0,
        Native = 1,
        ModLib = 2
    }

    public static class ArcaneCompat
    {
        public static bool HasModLib { get; private set; }
        public static bool HasTaoist { get; private set; }
        public static bool Resolved { get; private set; }
        public static DramaBackendKind PreferredBackend { get; private set; } = DramaBackendKind.Unresolved;

        static int _settleFrames;
        const int SettleFrames = 90; // ~1.5s at 60fps after start — ModLib/Taoist load late

        public static void TickResolve()
        {
            if (Resolved) return;
            _settleFrames++;
            ScanAssemblies();
            // Prefer ModLib only once ModLib.dll is loaded *and* drama APIs exist (2.3.10+).
            if (HasModLib && ModLibDramaApisPresent())
            {
                PreferredBackend = DramaBackendKind.ModLib;
                Resolved = true;
                MelonLogger.Msg("[ArcaneRuntime] Backend resolved: ModLib (compatible APIs found).");
                return;
            }
            // After settle: Native if ModLib absent OR loaded but too old / missing drama APIs
            // (otherwise ScanAssemblies would run forever — thanks Fouru).
            if (_settleFrames >= SettleFrames)
            {
                PreferredBackend = DramaBackendKind.Native;
                Resolved = true;
                if (HasModLib)
                    MelonLogger.Msg("[ArcaneRuntime] Backend resolved: Native (ModLib present but drama APIs missing — need ModLib ≥ 2.3.10).");
                else
                    MelonLogger.Msg("[ArcaneRuntime] Backend resolved: Native (ModLib absent after settle).");
            }
        }

        /// <summary>Force resolve now (tests / explicit). Prefers ModLib if APIs exist.</summary>
        public static void ForceResolve()
        {
            ScanAssemblies();
            if (HasModLib && ModLibDramaApisPresent())
                PreferredBackend = DramaBackendKind.ModLib;
            else
                PreferredBackend = DramaBackendKind.Native;
            Resolved = true;
            MelonLogger.Msg("[ArcaneRuntime] Backend force-resolved: " + PreferredBackend);
        }

        static void ScanAssemblies()
        {
            HasModLib = false;
            HasTaoist = false;
            try
            {
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name;
                    try { name = a.GetName().Name ?? ""; }
                    catch { continue; }
                    if (string.Equals(name, "ModLib", StringComparison.OrdinalIgnoreCase))
                        HasModLib = true;
                    if (string.Equals(name, "MOD_nE7UL2", StringComparison.OrdinalIgnoreCase) ||
                        name.IndexOf("nE7UL2", StringComparison.OrdinalIgnoreCase) >= 0)
                        HasTaoist = true;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Compat scan: " + ex.Message);
            }
        }

        static bool ModLibDramaApisPresent()
        {
            try
            {
                var t = FindType("ModLib.Helper.DramaHelper");
                if (t == null) return false;
                return t.GetMethod("OpenDrama2", BindingFlags.Public | BindingFlags.Static) != null
                       && t.GetMethod("AsContinuation", BindingFlags.Public | BindingFlags.Static) != null
                       && t.GetMethod("IsDramaBusy", BindingFlags.Public | BindingFlags.Static) != null;
            }
            catch { return false; }
        }

        public static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var t = a.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        public static bool IsTaoistTimeSkipping()
        {
            try
            {
                var t = FindType("MOD_nE7UL2.Mod.TimeSkipEvent");
                if (t == null) return false;
                var inst = t.GetProperty("Instance")?.GetValue(null);
                if (inst == null) return false;
                var proc = t.GetProperty("IsProcessing")?.GetValue(inst);
                return proc is bool b && b;
            }
            catch { return false; }
        }

        /// <summary>
        /// Native BattleEnd hold when we chose the Native drama backend (ModLib absent *or*
        /// old ModLib without compatible drama/hold APIs).
        /// </summary>
        public static bool MayInstallNativeBattleHold =>
            Resolved && PreferredBackend == DramaBackendKind.Native;
    }
}
