using System;

namespace ArcaneRuntime
{
    /// <summary>Minimal game/NPC/calendar helpers used by Judgment.</summary>
    public enum ArcaneUnitTrait
    {
        Selfless = 1,
        Upstanding = 2,
        Kind = 3,
        Middle_Way = 4,
        Wicked = 5,
        Selfish = 6,
        Evil = 7,
        Caring = 8,
        Loyal_to_friends = 9,
        Protective = 10,
        Self_centered = 11,
        Family_Oriented = 12,
        Glory_Hound = 13,
        Power_hungry = 14,
        Vengeful = 15,
        Carefree = 16,
        Romantic = 17,
        Traditional = 18,
        Faithful = 19
    }

    public static class ArcaneGame
    {
        public static string CurrentSaveId()
        {
            try { return GetUnitId(g.world?.playerUnit) ?? ""; }
            catch { return ""; }
        }

        public static string GetUnitId(WorldUnitBase unit)
        {
            try { return unit?.data?.unitData?.unitID; }
            catch { return null; }
        }

        public static bool IsInBattle()
        {
            try
            {
                var b = g.world?.battle;
                return b != null && b.isBattle;
            }
            catch { return false; }
        }

        public static int GetTotalMonth()
        {
            try { return g.world?.run != null ? g.world.run.roundMonth : 0; }
            catch { return 0; }
        }

        public static int DynInt(DynInt d)
        {
            try { return d != null ? d.value : 0; }
            catch { return 0; }
        }

        public static WorldUnitDynData Dyn(WorldUnitBase unit)
        {
            try { return unit?.data?.dynUnitData; }
            catch { return null; }
        }

        public static int GetSex(WorldUnitBase unit) => DynInt(Dyn(unit)?.sex);
        public static int GetInTrait(WorldUnitBase unit) => DynInt(Dyn(unit)?.inTrait);
        public static int GetOutTrait1(WorldUnitBase unit) => DynInt(Dyn(unit)?.outTrait1);
        public static int GetOutTrait2(WorldUnitBase unit) => DynInt(Dyn(unit)?.outTrait2);
        public static int GetHp(WorldUnitBase unit) => DynInt(Dyn(unit)?.hp);
        public static int GetHpMax(WorldUnitBase unit) => DynInt(Dyn(unit)?.hpMax);

        public static ConfRoleGradeItem GetGradeConf(WorldUnitBase unit)
        {
            try
            {
                int gradeId = DynInt(Dyn(unit)?.gradeID);
                return g.conf.roleGrade.GetItem(gradeId);
            }
            catch { return null; }
        }

        public static int GetGradeLvl(WorldUnitBase unit)
        {
            try
            {
                var conf = GetGradeConf(unit);
                return conf != null ? conf.grade : 1;
            }
            catch { return 1; }
        }

        public static int GetPhaseLvl(WorldUnitBase unit)
        {
            try
            {
                var conf = GetGradeConf(unit);
                return conf != null ? conf.phase : 1;
            }
            catch { return 1; }
        }

        public static string GetName(WorldUnitBase unit)
        {
            try { return unit?.data?.unitData?.propertyData?.GetName() ?? "unknown"; }
            catch { return "unknown"; }
        }
    }

    /// <summary>Compat alias — prefer ArcaneGame.</summary>
    public static class ArcaneUnit
    {
        public static string GetUnitId(WorldUnitBase u) => ArcaneGame.GetUnitId(u);
        public static bool IsInBattle() => ArcaneGame.IsInBattle();
        public static int GetTotalMonth() => ArcaneGame.GetTotalMonth();
        public static int GetSex(WorldUnitBase u) => ArcaneGame.GetSex(u);
        public static int GetInTrait(WorldUnitBase u) => ArcaneGame.GetInTrait(u);
        public static int GetOutTrait1(WorldUnitBase u) => ArcaneGame.GetOutTrait1(u);
        public static int GetOutTrait2(WorldUnitBase u) => ArcaneGame.GetOutTrait2(u);
        public static int GetHp(WorldUnitBase u) => ArcaneGame.GetHp(u);
        public static int GetHpMax(WorldUnitBase u) => ArcaneGame.GetHpMax(u);
        public static ConfRoleGradeItem GetGradeConf(WorldUnitBase u) => ArcaneGame.GetGradeConf(u);
        public static int GetGradeLvl(WorldUnitBase u) => ArcaneGame.GetGradeLvl(u);
        public static int GetPhaseLvl(WorldUnitBase u) => ArcaneGame.GetPhaseLvl(u);
        public static string GetName(WorldUnitBase u) => ArcaneGame.GetName(u);
    }
}
