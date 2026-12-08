using System;
using HarmonyLib;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Vanilla hole: <see cref="UnitActionMartialDel"/> / <see cref="DataUnit.UnitInfoData.DelActionMartial"/>
    /// remove a learned martial from <c>allActionMartial</c> without clearing equip slots
    /// (<c>skillLeft</c>/<c>skillRight</c>/<c>ultimate</c>/<c>step</c>/<c>abilitys</c>).
    /// Slot still holds the sole ID → later NPC AI (e.g. goal 128) throws reading equipped martial.
    /// Fix: unequip first when Del runs as a unit action; always scrub leftover slot IDs after DelActionMartial.
    /// Does not invent skills, mutate other unit data, or force WORLD_RUN end.
    /// </summary>
    public static class ArcaneMartialDelSlotGuard
    {
        static bool _installed;

        public static bool Installed => _installed;

        public static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed || harmony == null) return;
            try
            {
                var delOnCreate = AccessTools.DeclaredMethod(typeof(UnitActionMartialDel), "OnCreate");
                if (delOnCreate != null)
                {
                    harmony.Patch(delOnCreate,
                        prefix: new HarmonyMethod(typeof(ArcaneMartialDelSlotGuard), nameof(BeforeMartialDel)));
                }
                else
                    MelonLogger.Warning("[ArcaneRuntime] MartialDel slot guard: OnCreate missing.");

                var delMartial = AccessTools.DeclaredMethod(typeof(DataUnit.UnitInfoData), "DelActionMartial",
                    new[] { typeof(string) });
                if (delMartial != null)
                {
                    harmony.Patch(delMartial,
                        postfix: new HarmonyMethod(typeof(ArcaneMartialDelSlotGuard), nameof(AfterDelActionMartial)));
                }
                else
                    MelonLogger.Warning("[ArcaneRuntime] MartialDel slot guard: DelActionMartial missing.");

                _installed = delOnCreate != null || delMartial != null;
                if (_installed)
                    MelonLogger.Msg("[ArcaneRuntime] MartialDel equip-slot clear guard installed.");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] MartialDel slot guard unavailable: " + ex.Message);
            }
        }

        static void BeforeMartialDel(UnitActionMartialDel __instance)
        {
            try
            {
                if (__instance == null) return;
                var unit = __instance.unit;
                var amd = __instance.actionMartialData;
                if (unit == null || amd == null) return;
                var sole = SoleId(amd);
                if (string.IsNullOrEmpty(sole)) return;
                var ud = unit.data?.unitData;
                if (ud == null || !IsSlotted(ud, sole)) return;

                // Native unequip clears slot + equip effects. Del body still removes the learned entry.
                unit.CreateAction(new UnitActionMartialUnequip(amd), false);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] MartialDel pre-unequip: " + ex.Message);
            }
        }

        static void AfterDelActionMartial(DataUnit.UnitInfoData __instance, string id)
        {
            try
            {
                if (__instance == null || string.IsNullOrEmpty(id)) return;
                ScrubSlots(__instance, id);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] MartialDel slot scrub: " + ex.Message);
            }
        }

        internal static bool IsSlotted(DataUnit.UnitInfoData ud, string sole)
        {
            if (ud == null || string.IsNullOrEmpty(sole)) return false;
            if (string.Equals(ud.skillLeft, sole, StringComparison.Ordinal)) return true;
            if (string.Equals(ud.skillRight, sole, StringComparison.Ordinal)) return true;
            if (string.Equals(ud.ultimate, sole, StringComparison.Ordinal)) return true;
            if (string.Equals(ud.step, sole, StringComparison.Ordinal)) return true;
            try
            {
                var abs = ud.abilitys;
                if (abs == null) return false;
                for (var i = 0; i < abs.Length; i++)
                {
                    if (string.Equals(abs[i], sole, StringComparison.Ordinal))
                        return true;
                }
            }
            catch { }
            return false;
        }

        internal static void ScrubSlots(DataUnit.UnitInfoData ud, string sole)
        {
            if (ud == null || string.IsNullOrEmpty(sole)) return;
            if (string.Equals(ud.skillLeft, sole, StringComparison.Ordinal))
                ud.skillLeft = "";
            if (string.Equals(ud.skillRight, sole, StringComparison.Ordinal))
                ud.skillRight = "";
            if (string.Equals(ud.ultimate, sole, StringComparison.Ordinal))
                ud.ultimate = "";
            if (string.Equals(ud.step, sole, StringComparison.Ordinal))
                ud.step = "";
            try
            {
                var abs = ud.abilitys;
                if (abs == null) return;
                for (var i = 0; i < abs.Length; i++)
                {
                    if (string.Equals(abs[i], sole, StringComparison.Ordinal))
                        abs[i] = "";
                }
            }
            catch { }
        }

        static string SoleId(DataUnit.ActionMartialData amd)
        {
            try
            {
                if (amd == null) return null;
                // ActionMartialData keys match sole IDs used in equip slots.
                var data = amd.data;
                if (data != null && !string.IsNullOrEmpty(data.soleID))
                    return data.soleID;
            }
            catch { }
            return null;
        }
    }
}
