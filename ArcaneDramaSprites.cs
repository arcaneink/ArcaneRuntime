using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace ArcaneRuntime
{
    /// <summary>
    /// Loads Arcane illustrated sprites from disk when vanilla GetSpriteBigTex misses.
    /// Files stay under Mods\ArcaneDramaArt\&lt;key&gt;.(png|jpg|…) — content mods own the art;
    /// Runtime only serves them. No F7 probe. No M-map / UIMinMap swaps.
    /// </summary>
    public static class ArcaneDramaSprites
    {
        static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".webp", ".PNG", ".JPG", ".JPEG", ".WEBP" };
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> MissLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Why patch: vanilla SpriteTool only resolves stock atlas keys. Custom aj_* / painted
        // panels cannot be registered via conf. Smallest shared infra for all Arcane dramas.
        public static void BindHarmony(HarmonyLib.Harmony harmony)
        {
            if (harmony == null) return;
            try
            {
                harmony.CreateClassProcessor(typeof(Patch_GetSpriteBigTex)).Patch();
                Directory.CreateDirectory(ArcaneAssets.DramaArtRoot);
                MelonLogger.Msg("[ArcaneRuntime] Drama sprites: Mods/ArcaneDramaArt/<key>.png|jpg (GetSpriteBigTex).");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] GetSpriteBigTex patch failed: " + ex.GetBaseException().Message);
            }
        }

        static string FindFile(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "0" || key == "-1")
                return null;

            string root = ArcaneAssets.DramaArtRoot;
            string flat = key.Replace('\\', '/').Replace('/', '_');
            foreach (var name in new[] { key, flat, Path.GetFileName(key) })
            {
                if (string.IsNullOrEmpty(name))
                    continue;
                foreach (var ext in Exts)
                {
                    string path = Path.Combine(root, name + ext);
                    if (File.Exists(path))
                        return path;
                }
            }
            return null;
        }

        static Sprite Load(string key)
        {
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
                return cached;

            string path = FindFile(key);
            if (path == null)
            {
                if (MissLogged.Add(key))
                    MelonLogger.Msg("[ArcaneRuntime] Drama sprite miss: " + key);
                return null;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes))
                {
                    MelonLogger.Warning("[ArcaneRuntime] Drama sprite decode failed: " + path);
                    return null;
                }
                tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                sprite.name = key;
                Cache[key] = sprite;
                MelonLogger.Msg("[ArcaneRuntime] Drama sprite loaded: " + key + " <- " + Path.GetFileName(path));
                return sprite;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Drama sprite load " + key + ": " + ex.Message);
                return null;
            }
        }

        [HarmonyPatch(typeof(SpriteTool), nameof(SpriteTool.GetSpriteBigTex), typeof(string))]
        static class Patch_GetSpriteBigTex
        {
            static void Postfix(string path, ref Sprite __result)
            {
                if (string.IsNullOrEmpty(path))
                    return;
                Sprite custom = Load(path);
                if (custom != null)
                    __result = custom;
            }
        }
    }
}
