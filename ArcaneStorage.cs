using System;
using System.IO;
using MelonLoader;

namespace ArcaneRuntime
{
    /// <summary>
    /// Minimal versioned path helper for per-save JSON. Judgment keeps its own serializer for now.
    /// </summary>
    public static class ArcaneStorage
    {
        public static string RootFor(string modFolder) =>
            Path.Combine(MelonUtils.UserDataDirectory, modFolder ?? "Arcane", "saves");

        public static string PathFor(string modFolder, string saveId, int version) =>
            Path.Combine(RootFor(modFolder), (saveId ?? "unknown") + ".v" + version + ".json");

        public static string ResolveExisting(string modFolder, string saveId, params int[] versionsNewestFirst)
        {
            foreach (var v in versionsNewestFirst)
            {
                var p = PathFor(modFolder, saveId, v);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static void EnsureDir(string modFolder)
        {
            Directory.CreateDirectory(RootFor(modFolder));
        }
    }
}
