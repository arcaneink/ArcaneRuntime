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

        public static string ResolveGendered(string baseKey, int sex)
        {
            if (string.IsNullOrEmpty(baseKey)) return "0";
            string gendered = sex == 2 ? baseKey + "_f" : baseKey + "_m";
            if (KeyExists(gendered)) return gendered;
            if (KeyExists(baseKey)) return baseKey;
            return "0";
        }

        /// <summary>
        /// Pair key <c>{base}_{playerSexChar}{npcSexChar}</c> with f/m (sex 2 = female).
        /// Falls back to legacy male-victor <c>_f</c>/<c>_m</c> on NPC axis, then bare base.
        /// </summary>
        public static string ResolveGenderedPair(string baseKey, int playerSex, int npcSex)
        {
            if (string.IsNullOrEmpty(baseKey)) return "0";
            char p = playerSex == 2 ? 'f' : 'm';
            char n = npcSex == 2 ? 'f' : 'm';
            string pair = baseKey + "_" + p + n;
            if (KeyExists(pair)) return pair;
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
