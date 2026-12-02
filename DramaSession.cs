using System;

namespace ArcaneRuntime
{
    /// <summary>Scoped ownership for an illustrated drama / battle-hold window.</summary>
    public sealed class DramaSession
    {
        public string OwnerMod { get; }
        public string SaveId { get; }
        public IntPtr BattleEndPtr { get; set; }
        public IntPtr SceneBattlePtr { get; set; }
        public bool HoldsBattle { get; set; }
        public bool? PendingBattleEndWin { get; set; }
        public bool OriginalLockEndBattle { get; set; }
        public bool Active { get; set; } = true;
        public DateTime StartedUtc { get; } = DateTime.UtcNow;

        public DramaSession(string ownerMod, string saveId)
        {
            OwnerMod = ownerMod ?? "Arcane";
            SaveId = saveId ?? "";
        }
    }
}
