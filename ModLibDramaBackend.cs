using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Soft ModLib adapter via reflection — no compile-time ModLib reference.
    /// Prefers ModLib OpenDrama2 / AsContinuation / IsDramaBusy / queue (and its BattleEnd hold).
    /// </summary>
    internal sealed class ModLibDramaBackend : IDramaBackend
    {
        const int ModLibOptBase = 999790000;
        static Type _dramaHelper;
        static MethodInfo _openDrama2;
        static MethodInfo _asContinuation;
        static MethodInfo _isDramaBusy;
        static MethodInfo _pump;
        static bool _bound;
        static bool _bindFailed;

        DramaSession _active;

        public string Name => "ModLib";
        public bool SessionActive => _active != null && _active.Active;

        public static bool TryCreate(out ModLibDramaBackend backend)
        {
            backend = null;
            if (!Bind()) return false;
            backend = new ModLibDramaBackend();
            return true;
        }

        static bool Bind()
        {
            if (_bound) return true;
            if (_bindFailed) return false;
            try
            {
                _dramaHelper = ArcaneCompat.FindType("ModLib.Helper.DramaHelper");
                if (_dramaHelper == null) { _bindFailed = true; return false; }
                _openDrama2 = _dramaHelper.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "OpenDrama2" && m.GetParameters().Length == 4);
                _asContinuation = _dramaHelper.GetMethod("AsContinuation", BindingFlags.Public | BindingFlags.Static);
                _isDramaBusy = _dramaHelper.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "IsDramaBusy" && m.GetParameters().Length == 0);
                _pump = _dramaHelper.GetMethod("PumpDramaQueue", BindingFlags.Public | BindingFlags.Static);
                if (_openDrama2 == null || _asContinuation == null || _isDramaBusy == null)
                {
                    _bindFailed = true;
                    MelonLogger.Warning("[ArcaneRuntime/ModLib] Required DramaHelper APIs missing.");
                    return false;
                }
                _bound = true;
                MelonLogger.Msg("[ArcaneRuntime/ModLib] Bound DramaHelper OpenDrama2/AsContinuation/IsDramaBusy.");
                return true;
            }
            catch (Exception ex)
            {
                _bindFailed = true;
                MelonLogger.Warning("[ArcaneRuntime/ModLib] Bind failed: " + ex.Message);
                return false;
            }
        }

        public bool IsBusy()
        {
            try { return _isDramaBusy != null && (bool)_isDramaBusy.Invoke(null, null); }
            catch { return false; }
        }

        public void AsContinuation(Action action)
        {
            if (action == null) return;
            try { _asContinuation.Invoke(null, new object[] { action }); }
            catch (Exception ex) { MelonLogger.Warning("[ArcaneRuntime/ModLib] AsContinuation: " + ex.Message); action(); }
        }

        public void OpenIllustrated(string text, IList<string> options, Action<ConfDramaOptionsItem> onPick, string backgroundKey, DramaSession session)
        {
            _active = session ?? new DramaSession("Arcane", ArcaneGame.CurrentSaveId());
            _active.Active = true;
            // ModLib owns BattleEnd hold — do not install Arcane hold.
            bool once = false;
            Action<ConfDramaOptionsItem> wrapped = opt =>
            {
                if (once) return;
                once = true;
                _active.Active = false;
                _active = null;
                onPick?.Invoke(opt);
            };

            try
            {
                var list = ToStringList(options);
                _openDrama2.Invoke(null, new object[] { text ?? "", list, wrapped, backgroundKey ?? "0" });
                MelonLogger.Msg("[ArcaneRuntime/ModLib] OpenDrama2 opts=" + options.Count);
            }
            catch (Exception ex)
            {
                _active = null;
                MelonLogger.Error("[ArcaneRuntime/ModLib] OpenDrama2 failed: " + ex);
                throw;
            }
        }

        public void Pump()
        {
            if (_pump == null) return;
            try { _pump.Invoke(null, null); }
            catch { }
        }

        public int OptionIndex(ConfDramaOptionsItem opt)
        {
            if (opt == null) return -1;
            try
            {
                int id = opt.id;
                if (id >= ModLibOptBase) return id - ModLibOptBase;
                return id;
            }
            catch { return -1; }
        }

        public void AbandonSessions(string reason)
        {
            if (_active != null)
            {
                MelonLogger.Msg("[ArcaneRuntime/ModLib] Abandon session: " + reason);
                _active.Active = false;
                _active = null;
            }
        }

        static object ToStringList(IList<string> options)
        {
            // ModLib OpenDrama2 expects System.Collections.Generic.List<string>
            var list = new List<string>(options.Count);
            foreach (var o in options) list.Add(o ?? "");
            return list;
        }
    }
}
