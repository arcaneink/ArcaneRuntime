using System;
using MelonLoader;

namespace ArcaneRuntime
{
    public static class ArcaneBattle
    {
        public const int HonorDungeonId = 11;

        /// <summary>
        /// Honor duel: dungeon 11, real battle, NPC win does not kill or insult player.
        /// Native IntoBattle — no ModLib required.
        /// </summary>
        public static void StartHonorDuel(WorldUnitBase npc)
        {
            if (npc == null) throw new ArgumentNullException(nameof(npc));
            try
            {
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
