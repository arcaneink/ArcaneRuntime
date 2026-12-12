using System;
using System.Diagnostics;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace ArcaneRuntime
{
    /// <summary>
    /// Login title credit — always via native <see cref="ArcaneTitleButtons"/> row (no ModLib dependency).
    /// </summary>
    internal static class ArcaneTitleCredit
    {
        public const string WebsiteUrl = "https://github.com/arcaneink/ArcaneRuntime";
        const string ObjectName = "ArcaneRuntimeTitleCredit";

        public static void BindHarmony(HarmonyLib.Harmony harmony)
        {
            var init = AccessTools.Method(typeof(UILogin), "Init");
            if (init == null)
            {
                MelonLogger.Warning("[ArcaneRuntime] UILogin.Init not found — title credit skipped.");
                return;
            }
            harmony.Patch(init, postfix: new HarmonyMethod(typeof(ArcaneTitleCredit), nameof(AfterLoginInit)));
            TryAttachToOpenLogin();
        }

        /// <summary>
        /// GGBH ModMain starts after the first UILogin.Init — attach immediately if login is open.
        /// </summary>
        public static void TryAttachToOpenLogin()
        {
            try { Ensure(); }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Title credit late-attach failed: " + ex.Message);
            }
        }

        static void AfterLoginInit(UILogin __instance)
        {
            try { Ensure(); }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Title credit Init failed: " + ex.Message);
            }
        }

        public static void Tick()
        {
            ArcaneTitleButtons.Tick();
        }

        static void Ensure()
        {
            var label = string.Format("Arcane Runtime {0}", RuntimeMod.Version);
            ArcaneTitleButtons.TryAdd(ObjectName, label, OpenWebsite, 18, 220f);
        }

        static void OpenWebsite()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = WebsiteUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                try { Application.OpenURL(WebsiteUrl); }
                catch
                {
                    MelonLogger.Warning("[ArcaneRuntime] Could not open " + WebsiteUrl + ": " + ex.Message);
                }
            }
        }
    }
}
