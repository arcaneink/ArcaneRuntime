using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using MelonLoader;
using UnhollowerRuntimeLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ArcaneRuntime
{
    /// <summary>
    /// Login "Powered by Arcane Runtime" tip.
    /// With ModLib: TitleModHelper.AddCornerButton (shared bottom-right layout).
    /// Without: clone a DLC tip frame and place via UserData probe dump or fallback norms.
    /// </summary>
    internal static class ArcaneTitleCredit
    {
        public const string WebsiteUrl = "https://github.com/arcaneink/ArcaneRuntime";
        const string ObjectName = "ArcaneRuntimeTitleCredit";

        // Fallback = probe_20261202_003456 (bottom-right under Support).
        const float FallbackNormCX = 0.853198f;
        const float FallbackNormCY = 0.897222f; // IMGUI top-down
        const float FallbackNormW = 0.087209f;
        const float FallbackNormH = 0.038889f;

        public static bool Enabled = true;

        static bool _pending;
        static float _pendingUntil;
        static float _normCX = FallbackNormCX;
        static float _normCY = FallbackNormCY;
        static float _normW = FallbackNormW;
        static float _normH = FallbackNormH;
        static bool _modLibCornerTried;
        static bool _modLibCornerOk;

        public static void BindHarmony(HarmonyLib.Harmony harmony)
        {
            if (!Enabled)
            {
                MelonLogger.Msg("[ArcaneRuntime] Title credit disabled.");
                return;
            }
            TryLoadProbeDump();
            var init = AccessTools.Method(typeof(UILogin), "Init");
            if (init == null)
            {
                MelonLogger.Warning("[ArcaneRuntime] UILogin.Init not found — title credit skipped.");
                return;
            }
            harmony.Patch(init, postfix: new HarmonyMethod(typeof(ArcaneTitleCredit), nameof(AfterLoginInit)));
        }

        static void AfterLoginInit(UILogin __instance)
        {
            try
            {
                TryLoadProbeDump();
                _modLibCornerTried = false;
                _modLibCornerOk = false;
                Ensure(__instance);
                _pending = true;
                _pendingUntil = Time.realtimeSinceStartup + 2.0f;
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
                var login = g.ui.GetUI<UILogin>(UIType.Login);
                if (login == null) return;
                Ensure(login);
                _pending = false;
            }
            catch { }
        }

        static void Ensure(UILogin login)
        {
            if (login == null) return;

            // Prefer ModLib title layout when available (Fouru: AddCornerButton / AddModButton).
            if (TryEnsureViaModLib())
                return;

            var existing = GameObject.Find(ObjectName);
            if (existing != null)
            {
                ApplyLabel(existing);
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
            StripGameScripts(go);
            ApplyLabel(go);
            WireClick(go);

            var rt = go.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.localScale = Vector3.one;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                Place(rt, login);
            }

            MelonLogger.Msg($"[ArcaneRuntime] Title credit (native tip) at norm ({_normCX:0.####},{_normCY:0.####}) → {WebsiteUrl}");
        }

        /// <summary>
        /// Soft-reflect ModLib.Helper.TitleModHelper.AddCornerButton so we sit in ModLib's
        /// bottom-right chrome instead of overlapping the mod button row.
        /// </summary>
        static bool TryEnsureViaModLib()
        {
            if (_modLibCornerOk) return true;
            if (_modLibCornerTried) return false;
            _modLibCornerTried = true;
            try
            {
                var t = ArcaneCompat.FindType("ModLib.Helper.TitleModHelper");
                if (t == null) return false;
                var m = t.GetMethod(
                    "AddCornerButton",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(string), typeof(Action), typeof(int), typeof(float) },
                    null);
                if (m == null)
                {
                    // Overloads without optional params may need binder fallback.
                    foreach (var cand in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (cand.Name != "AddCornerButton") continue;
                        var ps = cand.GetParameters();
                        if (ps.Length >= 2 && ps[0].ParameterType == typeof(string))
                        {
                            m = cand;
                            break;
                        }
                    }
                }
                if (m == null) return false;

                var label = string.Format("Arcane Runtime {0}", RuntimeMod.Version);
                object result;
                var ps2 = m.GetParameters();
                if (ps2.Length >= 4)
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite, 17, 220f });
                else if (ps2.Length == 3)
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite, 17 });
                else
                    result = m.Invoke(null, new object[] { label, (Action)OpenWebsite });

                if (result == null) return false;
                _modLibCornerOk = true;
                MelonLogger.Msg("[ArcaneRuntime] Title credit via ModLib TitleModHelper.AddCornerButton → " + WebsiteUrl);
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] TitleModHelper path failed: " + ex.Message);
                return false;
            }
        }

        static void ApplyLabel(GameObject go)
        {
            if (go == null) return;
            var label = string.Format("Powered by Arcane Runtime {0}", RuntimeMod.Version);
            var texts = go.GetComponentsInChildren<Text>(true);
            if (texts == null || texts.Length == 0) return;
            foreach (var text in texts)
            {
                if (text == null) continue;
                text.gameObject.SetActive(true);
                text.enabled = true;
                text.text = label;
                text.color = Color.black;
                text.fontSize = 17;
                text.fontStyle = FontStyle.Bold;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                var tr = text.GetComponent<RectTransform>();
                if (tr != null)
                {
                    tr.anchorMin = new Vector2(0.5f, 0.5f);
                    tr.anchorMax = new Vector2(0.5f, 0.5f);
                    tr.pivot = new Vector2(0.5f, 0.5f);
                    tr.anchoredPosition = Vector2.zero;
                    tr.sizeDelta = new Vector2(280f, 48f);
                }
                text.transform.SetAsLastSibling();
            }
        }

        static void WireClick(GameObject go)
        {
            var btn = go.GetComponentInChildren<Button>(true);
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            var ua = DelegateSupport.ConvertDelegate<UnityAction>((Action)OpenWebsite);
            if (ua != null)
                btn.onClick.AddListener(ua);
        }

        static Button PickFrameSource(UILogin login)
        {
            Button[] candidates =
            {
                login.btnDLC, login.btnDLC_En,
                login.btnFiveFlower, login.btnFiveFlower_En,
                login.btnArtBook, login.btnArtBook_En,
                login.btnPaperChange, login.btnPaperChange_En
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

        static void StripGameScripts(GameObject root)
        {
            try
            {
                foreach (var comp in root.GetComponentsInChildren<Component>(true))
                {
                    if (comp == null) continue;
                    var n = comp.GetIl2CppType().Name;
                    if (n == "Transform" || n == "RectTransform" || n == "CanvasRenderer" ||
                        n == "Image" || n == "RawImage" || n == "Text" || n == "Button" ||
                        n == "Outline" || n == "Shadow" || n == "CanvasGroup" ||
                        n == "LayoutElement" || n == "ContentSizeFitter" ||
                        n == "HorizontalLayoutGroup" || n == "VerticalLayoutGroup" ||
                        n == "Mask" || n == "RectMask2D" ||
                        n.StartsWith("TextMeshPro", StringComparison.Ordinal))
                        continue;
                    UnityEngine.Object.Destroy(comp);
                }
            }
            catch { }
        }

        static void ScrubDlcChrome(GameObject root)
        {
            try
            {
                var rootRt = root.GetComponent<RectTransform>();
                var size = rootRt != null ? rootRt.rect.size : new Vector2(300f, 56f);
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || t.gameObject == root) continue;
                    if (t.GetComponent<Text>() != null) continue;

                    var n = t.name ?? "";
                    if (n.IndexOf("Claim", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("mark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("stamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("tag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(n, "DLC", StringComparison.OrdinalIgnoreCase) ||
                        n.StartsWith("DLC", StringComparison.OrdinalIgnoreCase) ||
                        n.IndexOf("goDLC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("imgDLC", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        t.gameObject.SetActive(false);
                        continue;
                    }

                    var img = t.GetComponent<Image>();
                    var rt = t.GetComponent<RectTransform>();
                    if (img == null || rt == null) continue;
                    var r = rt.rect.size;
                    if (r.x > 0 && r.y > 0 && r.x < 120f && r.y < 120f)
                        t.gameObject.SetActive(false);
                    else if (r.x > 0 && r.y > 0 && r.x < size.x * 0.4f && r.y < size.y * 0.85f)
                        t.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        static void Place(RectTransform rt, UILogin login)
        {
            if (rt == null) return;

            var canvas = rt.GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
            float sw = Screen.width;
            float sh = Screen.height;

            rt.sizeDelta = new Vector2(sw * _normW / scale, sh * _normH / scale);

            float screenX = sw * _normCX;
            float screenY = sh * (1f - _normCY);

            var parent = rt.parent == null ? null : rt.parent.GetComponent<RectTransform>();
            var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

            if (parent != null &&
                RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    parent, new Vector2(screenX, screenY), cam, out var point))
            {
                rt.position = new Vector3(point.x, point.y, rt.position.z);
                return;
            }

            if (login != null)
                rt.position = login.transform.position;
        }

        static void TryLoadProbeDump()
        {
            try
            {
                // Release paths only — relative to the launched game (no hardcoded drive letters).
                var path = Path.GetFullPath(Path.Combine(
                    Application.dataPath ?? "", "..", "UserData", "ArcaneUiProbe", "latest.json"));
                if (!File.Exists(path)) return;
                var json = File.ReadAllText(path);
                if (string.IsNullOrEmpty(json)) return;

                if (!TryParseGhost(json, out float cx, out float cy, out float w, out float h, out float fromRight))
                    return;

                if (fromRight > 0.25f * 3440f && cx < 0.7f)
                {
                    MelonLogger.Msg("[ArcaneRuntime] Probe latest.json looks mid-screen; using bottom-right fallback.");
                    return;
                }

                _normCX = cx;
                _normCY = cy;
                _normW = w;
                _normH = h;
                MelonLogger.Msg($"[ArcaneRuntime] Probe dump loaded norm=({cx:0.####},{cy:0.####}) size=({w:0.####},{h:0.####})");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Probe dump read failed: " + ex.Message);
            }
        }

        static bool TryParseGhost(string json, out float cx, out float cy, out float nw, out float nh, out float fromRight)
        {
            cx = cy = nw = nh = fromRight = 0f;
            var tagRx = new Regex(
                "\"tag\"\\s*:\\s*\"arcane_title_credit\"[\\s\\S]*?\"norm\"\\s*:\\s*\\{\\s*\"centerX\"\\s*:\\s*([0-9.]+)\\s*,\\s*\"centerY\"\\s*:\\s*([0-9.]+)\\s*,\\s*\"width\"\\s*:\\s*([0-9.]+)\\s*,\\s*\"height\"\\s*:\\s*([0-9.]+)",
                RegexOptions.IgnoreCase);
            var m = tagRx.Match(json);
            if (!m.Success) return false;
            cx = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            cy = float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            nw = float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            nh = float.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);

            var fr = Regex.Match(json, "\"fromRight\"\\s*:\\s*([0-9.]+)", RegexOptions.IgnoreCase);
            if (fr.Success)
                fromRight = float.Parse(fr.Groups[1].Value, CultureInfo.InvariantCulture);
            return true;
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
