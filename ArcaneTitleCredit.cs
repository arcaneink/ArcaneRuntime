using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnhollowerRuntimeLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ArcaneRuntime
{
    /// <summary>
    /// Login title credit.
    /// With ModLib: <c>TitleModHelper.AddModButton</c> (bottom row with Taoist / Dao) — proven visible.
    /// Without: DLC-tip clone fallback.
    /// </summary>
    internal static class ArcaneTitleCredit
    {
        public const string WebsiteUrl = "https://github.com/arcaneink/ArcaneRuntime";
        const string ObjectName = "ArcaneRuntimeTitleCredit";
        const float ScreenYShare = 0.155f;
        const float ScreenXShare = 0.98f;
        const float Width = 300f;
        const float Height = 56f;

        static bool _pending;
        static float _pendingUntil;
        static bool _modLibOk;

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
            try
            {
                var login = g.ui != null ? g.ui.GetUI<UILogin>(UIType.Login) : null;
                if (login == null) return;
                Ensure(login);
                _pending = true;
                _pendingUntil = Time.realtimeSinceStartup + 3f;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Title credit late-attach failed: " + ex.Message);
            }
        }

        static void AfterLoginInit(UILogin __instance)
        {
            try
            {
                _modLibOk = false;
                Ensure(__instance);
                _pending = true;
                _pendingUntil = Time.realtimeSinceStartup + 3f;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Title credit Init failed: " + ex.Message);
            }
        }

        public static void Tick()
        {
            if (!_pending) return;
            if (Time.realtimeSinceStartup > _pendingUntil)
            {
                _pending = false;
                return;
            }
            try
            {
                var login = g.ui != null ? g.ui.GetUI<UILogin>(UIType.Login) : null;
                if (login == null) return;
                // Keep retrying ModLib AddModButton until ModLib title row exists.
                if (_modLibOk || TryEnsureViaModLib())
                {
                    _pending = false;
                    return;
                }
                Ensure(login);
            }
            catch { }
        }

        static void Ensure(UILogin login)
        {
            if (login == null) return;

            // Fouru: AddModButton = bottom center row (Taoist/Dao). AddCornerButton = Support slot (easy to miss).
            if (TryEnsureViaModLib())
                return;

            var existing = GameObject.Find(ObjectName);
            if (existing != null)
            {
                Place(existing.GetComponent<RectTransform>(), login);
                return;
            }

            var src = PickFrameSource(login);
            if (src == null) return;

            var parent = login.btnSet != null
                ? login.btnSet.transform.parent
                : login.transform;
            if (parent == null) return;

            var go = UnityEngine.Object.Instantiate(src.gameObject, parent, false);
            go.name = ObjectName;
            go.SetActive(true);

            ScrubDlcChrome(go);

            var label = string.Format("Powered by Arcane Runtime {0}", RuntimeMod.Version);
            var text = go.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = label;
                text.color = Color.black;
                text.fontSize = 18;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }

            var btn = go.GetComponentInChildren<Button>(true);
            if (btn != null)
            {
                btn.onClick.RemoveAllListeners();
                var ua = DelegateSupport.ConvertDelegate<UnityAction>((Action)OpenWebsite);
                if (ua != null)
                    btn.onClick.AddListener(ua);
            }

            var rt = go.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(Width, Height);
                Place(rt, login);
            }

            MelonLogger.Msg("[ArcaneRuntime] Title credit (native tip fallback) → " + WebsiteUrl);
        }

        static bool TryEnsureViaModLib()
        {
            if (_modLibOk) return true;
            try
            {
                var t = ArcaneCompat.FindType("ModLib.Helper.TitleModHelper");
                if (t == null) return false;

                MethodInfo m = null;
                foreach (var cand in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (cand.Name != "AddModButton") continue;
                    var ps = cand.GetParameters();
                    if (ps.Length >= 2 && ps[0].ParameterType == typeof(string))
                    {
                        m = cand;
                        break;
                    }
                }
                if (m == null) return false;

                var label = string.Format("Arcane Runtime {0}", RuntimeMod.Version);
                object result;
                var ps2 = m.GetParameters();
                if (ps2.Length >= 4)
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite, 18, 220f });
                else if (ps2.Length == 3)
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite, 18 });
                else
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite });

                if (result == null) return false;
                _modLibOk = true;
                MelonLogger.Msg("[ArcaneRuntime] Title credit via ModLib TitleModHelper.AddModButton → " + WebsiteUrl);
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] TitleModHelper.AddModButton failed: " + ex.Message);
                return false;
            }
        }

        static Button PickFrameSource(UILogin login)
        {
            Button[] candidates =
            {
                login.btnDLC, login.btnDLC_En,
                login.btnFiveFlower, login.btnFiveFlower_En,
                login.btnPaperChange, login.btnPaperChange_En,
                login.btnThanks, login.btnThanks_En
            };
            foreach (var b in candidates)
            {
                if (b != null && b.gameObject != null && b.gameObject.activeInHierarchy)
                    return b;
            }
            foreach (var b in candidates)
            {
                if (b != null && b.gameObject != null)
                    return b;
            }
            return null;
        }

        static void ScrubDlcChrome(GameObject root)
        {
            try
            {
                var rootRt = root.GetComponent<RectTransform>();
                var size = rootRt != null ? rootRt.rect.size : new Vector2(Width, Height);
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    if (tr == null || tr.gameObject == root) continue;
                    var n = tr.name ?? "";
                    if (n.IndexOf("Claim", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (n.IndexOf("DLC", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("btn", StringComparison.OrdinalIgnoreCase) < 0) ||
                        n.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("mark", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        tr.gameObject.SetActive(false);
                        continue;
                    }
                    var img = tr.GetComponent<Image>();
                    var rt = tr.GetComponent<RectTransform>();
                    if (img != null && rt != null)
                    {
                        var r = rt.rect.size;
                        if (r.x > 0 && r.y > 0 && (r.x < size.x * 0.45f || r.y < size.y * 0.45f))
                            tr.gameObject.SetActive(false);
                    }
                }
            }
            catch { }
        }

        static void Place(RectTransform rt, UILogin login)
        {
            if (rt == null) return;
            var parent = rt.parent == null ? null : rt.parent.GetComponent<RectTransform>();
            var canvas = rt.GetComponentInParent<Canvas>();
            var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

            var screen = new Vector2(Screen.width * ScreenXShare, Screen.height * ScreenYShare);
            if (parent == null ||
                !RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screen, cam, out var point))
            {
                var col = login.btnPaperChange;
                if (col != null)
                {
                    var p = col.transform.position;
                    rt.position = new Vector3(p.x, p.y - 2.2f, p.z);
                }
                return;
            }

            var width = rt.rect.width * rt.lossyScale.x;
            var x = point.x - width / 2f;
            var column = login.btnPaperChange;
            if (column != null && column.gameObject.activeInHierarchy)
                x = Math.Min(x, column.transform.position.x);
            rt.position = new Vector3(x, point.y, rt.position.z);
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
