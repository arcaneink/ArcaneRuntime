using System.IO;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>Minimal art key resolution — no scanning beyond exact key files.</summary>
    public static class ArcaneAssets
    {
        public static string DramaArtRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneDramaArt");

        public static bool KeyExists(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "0") return false;
            try
            {
                foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".PNG", ".JPG" })
                {
                    if (File.Exists(Path.Combine(DramaArtRoot, key + ext)))
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static string ResolveBackground(string key)
        {
            if (string.IsNullOrEmpty(key)) return "0";
            if (key == "0") return "0";
            return KeyExists(key) ? key : "0";
        }

        /// <summary>Legacy: _f / _m follow NPC sex only (older single-axis arts).</summary>
        public static string ResolveGendered(string baseKey, int sex)
        {
            if (string.IsNullOrEmpty(baseKey)) return "0";
            string gendered = sex == 2 ? baseKey + "_f" : baseKey + "_m";
            if (KeyExists(gendered)) return gendered;
            if (KeyExists(baseKey)) return baseKey;
            return "0";
        }

        /// <summary>
        /// Pair keys: {base}_{player}{npc} with m/f (e.g. aj_demand_submission_ff).
        /// Legacy _f = male victor + female NPC; _m = male victor + male NPC.
        /// Female players must not fall back to those male-victor panels.
        /// </summary>
        public static string ResolveGenderedPair(string baseKey, int playerSex, int npcSex)
        {
            if (string.IsNullOrEmpty(baseKey)) return "0";
            char p = playerSex == 2 ? 'f' : 'm';
            char n = npcSex == 2 ? 'f' : 'm';
            string pair = baseKey + "_" + p + n;
            if (KeyExists(pair)) return pair;

            // Male player: legacy NPC-axis files match male victor compositions.
            if (p == 'm')
            {
                string legacy = baseKey + (n == 'f' ? "_f" : "_m");
                if (KeyExists(legacy)) return legacy;
            }

            if (KeyExists(baseKey)) return baseKey;
            return "0";
        }
    }
}
