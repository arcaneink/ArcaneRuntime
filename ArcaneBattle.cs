using System;
using System.Reflection;
using MelonLoader;

namespace ArcaneRuntime
{
    public static class ArcaneBattle
    {
        public const int HonorDungeonId = 11;

        /// <summary>
        /// Soft-reflect Taoist 6.5+ <c>BattleEvent.TownLawExempt</c> so mod-started fights
        /// do not pull town/sect guards. No-op when Taoist is absent.
        /// </summary>
        public static void ExemptTaoistTownLaw()
        {
            try
            {
                var t = ArcaneCompat.FindType("MOD_nE7UL2.Mod.BattleEvent");
                if (t == null) return;
                var prop = t.GetProperty("TownLawExempt", BindingFlags.Public | BindingFlags.Static);
                if (prop == null || !prop.CanWrite) return;
                prop.SetValue(null, true);
                MelonLogger.Msg("[ArcaneRuntime] Taoist TownLawExempt=true (mod-started fight).");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] TownLawExempt reflect: " + ex.Message);
            }
        }

        /// <summary>
        /// Honor duel: dungeon 11, real battle, NPC win does not kill or insult player.
        /// Native IntoBattle — no ModLib required.
        /// </summary>
        public static void StartHonorDuel(WorldUnitBase npc)
        {
            if (npc == null) throw new ArgumentNullException(nameof(npc));
            try
            {
                ExemptTaoistTownLaw();
                var data = new WorldBattleData
                {
                    npcUnit = npc,
                    isRealBattle = true,
                    npcWinNotKillPlayerUnit = true,
                    npcWinInsultPlayerUnit = false
                };
                MelonLogger.Msg("[ArcaneRuntime] StartHonorDuel dungeon=" + HonorDungeonId);
                g.world.battle.IntoBattle(npc, HonorDungeonId, null, data);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[ArcaneRuntime] StartHonorDuel failed: " + ex);
                throw;
            }
        }
    }
}
