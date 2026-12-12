using System;
using System.Collections.Generic;
using MelonLoader;
using UnhollowerRuntimeLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ArcaneRuntime
{
    /// <summary>
    /// Native login title button row (bottom-centered). Replaces ModLib TitleModHelper.AddModButton
    /// for Arcane mods so chrome still appears when Fouru ModLib is disabled / absent.
    /// Layout mirrors ModLib: clone btnPaperChange, parent under btnSet, BOTTOM_SHARE of screen height.
    /// </summary>
    public static class ArcaneTitleButtons
    {
        public const float Gap = 16f;
        public const float Height = 40f;
        public const float BottomShareNative = 0.1f;
        /// <summary>When ModLib also draws a row at 0.1, sit Arcane buttons just above it.</summary>
        public const float BottomShareAboveModLib = 0.18f;

        static readonly List<Slot> Slots = new List<Slot>();
        static bool _pending;
        static float _pendingUntil;

        sealed class Slot
        {
            public string Id;
            public string Label;
            public Action OnClick;
            public int FontSize;
            public float MinWidth;
            public GameObject Go;
            public bool Logged;
        }

        /// <summary>Register or refresh a title button. Safe to call repeatedly; idempotent by <paramref name="id"/>.</summary>
        public static bool TryAdd(string id, string label, Action onClick, int fontSize = 18, float minWidth = 200f)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(label) || onClick == null)
                return false;

            var slot = FindSlot(id);
            if (slot == null)
            {
                slot = new Slot { Id = id };
                Slots.Add(slot);
            }
            slot.Label = label;
            slot.OnClick = onClick;
            slot.FontSize = fontSize;
            slot.MinWidth = minWidth;

            _pending = true;
            _pendingUntil = Time.realtimeSinceStartup + 4f;
            return EnsureAll();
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
                if (EnsureAll())
                    _pending = false;
            }
            catch { }
        }

        static Slot FindSlot(string id)
        {
            for (var i = 0; i < Slots.Count; i++)
                if (string.Equals(Slots[i].Id, id, StringComparison.Ordinal))
                    return Slots[i];
            return null;
        }

        static bool EnsureAll()
        {
            UILogin login = null;
            try { login = g.ui != null ? g.ui.GetUI<UILogin>(UIType.Login) : null; }
            catch { return false; }
            if (login == null) return false;

            PruneDead();
            var any = false;
            for (var i = 0; i < Slots.Count; i++)
            {
                if (EnsureSlot(login, Slots[i]))
                    any = true;
            }
            if (any)
                Layout(login);
            return any && Slots.Count > 0 && Slots.TrueForAll(s => s.Go != null);
        }

        static void PruneDead()
        {
            for (var i = 0; i < Slots.Count; i++)
            {
                var s = Slots[i];
                if (s.Go == null) continue;
                try
                {
                    // Unity/Il2Cpp fake-null: destroyed objects compare equal to null.
                    if (s.Go == null || !s.Go)
                        s.Go = null;
                }
                catch { s.Go = null; }
            }
        }

        static bool EnsureSlot(UILogin login, Slot slot)
        {
            try
            {
                if (slot.Go != null)
                {
                    try
                    {
                        if (slot.Go)
                        {
                            ApplyLabelAndClick(slot);
                            return true;
                        }
                    }
                    catch { }
                    slot.Go = null;
                }

                var existing = GameObject.Find(slot.Id);
                if (existing != null)
                {
                    slot.Go = existing;
                    ApplyLabelAndClick(slot);
                    return true;
                }

                var src = PickFrameSource(login);
                if (src == null) return false;

                var parent = login.btnSet != null ? login.btnSet.transform.parent : login.transform;
                if (parent == null) return false;

                var go = UnityEngine.Object.Instantiate(src.gameObject, parent, false);
                go.name = slot.Id;
                go.SetActive(true);
                ScrubChrome(go);

                var width = Math.Max(slot.MinWidth, slot.Label.Length * slot.FontSize * 0.55f + 40f);
                var rt = go.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.localScale = Vector3.one;
                    rt.sizeDelta = new Vector2(width, Height);
                }

                slot.Go = go;
                ApplyLabelAndClick(slot);

                if (!slot.Logged)
                {
                    slot.Logged = true;
                    MelonLogger.Msg("[ArcaneRuntime] Title button (native row) → " + slot.Label);
                }
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Title button '" + slot.Id + "' failed: " + ex.Message);
                return false;
            }
        }

        // Paper-frame clones are light parchment — white was invisible. Ink matches left-column labels.
        static readonly Color LabelInk = new Color(0.10f, 0.07f, 0.04f, 1f);

        static void ApplyLabelAndClick(Slot slot)
        {
            if (slot.Go == null) return;

            var text = EnsureLabel(slot.Go);
            if (text != null)
            {
                text.gameObject.SetActive(true);
                text.enabled = true;
                text.text = slot.Label ?? "";
                text.color = LabelInk;
                text.fontSize = slot.FontSize;
                text.fontStyle = FontStyle.Bold;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                text.supportRichText = false;
                // Cloned paper-button captions keep a left-biased RectTransform — stretch full-bleed so MiddleCenter is visible.
                FitLabelRect(text);
            }

            var btn = slot.Go.GetComponentInChildren<Button>(true);
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            var click = slot.OnClick;
            var ua = DelegateSupport.ConvertDelegate<UnityAction>((Action)(() =>
            {
                try { click?.Invoke(); }
                catch (Exception ex) { MelonLogger.Warning("[ArcaneRuntime] Title click '" + slot.Id + "': " + ex.Message); }
            }));
            if (ua != null)
                btn.onClick.AddListener(ua);
        }

        /// <summary>
        /// btnPaperChange's caption often lives as a sibling Text on the login UI, not under the Button.
        /// Cloning the button alone leaves an empty frame — create a full-bleed label when missing.
        /// </summary>
        static Text EnsureLabel(GameObject root)
        {
            if (root == null) return null;

            Text best = null;
            var texts = root.GetComponentsInChildren<Text>(true);
            if (texts != null)
            {
                for (var i = 0; i < texts.Length; i++)
                {
                    var t = texts[i];
                    if (t == null) continue;
                    if (best == null) best = t;
                    // Prefer an existing visible/larger label over tiny chrome scraps.
                    try
                    {
                        if (t.fontSize > best.fontSize) best = t;
                    }
                    catch { }
                }
            }
            if (best != null) return best;

            var child = new GameObject("ArcaneTitleLabel");
            var rt = child.AddComponent<RectTransform>();
            rt.SetParent(root.transform, false);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            var label = child.AddComponent<Text>();
            label.font = ResolveLoginFont();
            FitLabelRect(label);
            return label;
        }

        static void FitLabelRect(Text text)
        {
            if (text == null) return;
            var rt = text.rectTransform;
            if (rt == null) return;
            try
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = Vector2.zero;
                rt.offsetMin = new Vector2(10f, 4f);
                rt.offsetMax = new Vector2(-10f, -4f);
                rt.localScale = Vector3.one;
                rt.localRotation = Quaternion.identity;
            }
            catch { }
        }

        static Font ResolveLoginFont()
        {
            try
            {
                var login = g.ui != null ? g.ui.GetUI<UILogin>(UIType.Login) : null;
                if (login != null)
                {
                    if (login.textSet != null && login.textSet.font != null) return login.textSet.font;
                    if (login.textMod != null && login.textMod.font != null) return login.textMod.font;
                    if (login.textExit != null && login.textExit.font != null) return login.textExit.font;
                    var fromBtn = login.btnSet != null ? login.btnSet.GetComponentInChildren<Text>(true) : null;
                    if (fromBtn != null && fromBtn.font != null) return fromBtn.font;
                }
            }
            catch { }

            try
            {
                var builtin = Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (builtin != null) return builtin;
            }
            catch { }
            return null;
        }

        static void Layout(UILogin login)
        {
            var rts = new List<RectTransform>();
            for (var i = 0; i < Slots.Count; i++)
            {
                var go = Slots[i].Go;
                if (go == null) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt != null) rts.Add(rt);
            }
            if (rts.Count == 0) return;

            var parent = rts[0].parent == null ? null : rts[0].parent.GetComponent<RectTransform>();
            var canvas = rts[0].GetComponentInParent<Canvas>();
            var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

            var share = ModLibTitleHelperPresent() ? BottomShareAboveModLib : BottomShareNative;
            var screen = new Vector2(Screen.width * 0.5f, Screen.height * share);
            if (parent == null ||
                !RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screen, cam, out var centre))
            {
                // Last resort: under Quit on the left column.
                var exit = login.btnExit != null ? login.btnExit : login.btnSet;
                if (exit != null)
                {
                    var p = exit.transform.position;
                    var x = p.x;
                    for (var i = 0; i < rts.Count; i++)
                    {
                        rts[i].position = new Vector3(x, p.y - (i + 1) * 0.55f, p.z);
                    }
                }
                return;
            }

            var widths = new List<float>(rts.Count);
            for (var i = 0; i < rts.Count; i++)
                widths.Add(rts[i].rect.width * rts[i].lossyScale.x);
            var gap = Gap * rts[0].lossyScale.x;
            float total = 0f;
            for (var i = 0; i < widths.Count; i++)
                total += widths[i];
            total += gap * Math.Max(0, widths.Count - 1);

            var xPos = centre.x - total / 2f;
            for (var i = 0; i < rts.Count; i++)
            {
                rts[i].position = new Vector3(xPos + widths[i] / 2f, centre.y, rts[i].position.z);
                xPos += widths[i] + gap;
            }
        }

        static bool ModLibTitleHelperPresent()
        {
            try { return ArcaneCompat.FindType("ModLib.Helper.TitleModHelper") != null; }
            catch { return false; }
        }

        static Button PickFrameSource(UILogin login)
        {
            // Prefer paper/theme frame (what ModLib clones) — left menu buttons look wrong in a bottom row.
            Button[] candidates =
            {
                login.btnPaperChange, login.btnPaperChange_En,
                login.btnThanks, login.btnThanks_En,
                login.btnDLC, login.btnDLC_En,
                login.btnSet, login.btnMod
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

        static void ScrubChrome(GameObject root)
        {
            try
            {
                var rootRt = root.GetComponent<RectTransform>();
                var size = rootRt != null ? rootRt.rect.size : new Vector2(200f, Height);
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
    }
}
