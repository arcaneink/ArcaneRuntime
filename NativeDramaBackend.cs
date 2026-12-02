using System;
using System.Collections.Generic;
using System.Globalization;
using MelonLoader;
using UnhollowerRuntimeLib;

namespace ArcaneRuntime
{
    /// <summary>
    /// Dominion-style runtime-cloned type-2 dramas. ID band 884212xxx.
    /// Reserved elsewhere: Dominion 8841xxxxx, WorldBuilder preview, Judgment Pass Judgment option — this band is free.
    /// </summary>
    internal sealed class NativeDramaBackend : IDramaBackend
    {
        public const int DialogueBand = 884212000;
        public const int OptionBand = 884212100;
        public const int MaxOptions = 9;
        const int VanillaDialogueTemplate = 610325;
        const int VanillaOptionTemplate = 6103251;
        const int QuietMs = 250;

        readonly object _gate = new object();
        readonly Queue<Action> _queue = new Queue<Action>();
        readonly Dictionary<int, IntPtr> _pages = new Dictionary<int, IntPtr>();
        readonly Dictionary<int, IntPtr> _options = new Dictionary<int, IntPtr>();
        int _continuation;
        int _insertAt;
        DateTime _lastOpen = DateTime.MinValue;
        DateTime _lastBusy = DateTime.MinValue;
        DramaSession _active;

        public string Name => "Native";
        public bool SessionActive => _active != null && _active.Active;

        public bool IsBusy()
        {
            var now = DateTime.Now;
            if ((now - _lastOpen).TotalMilliseconds < 300) return true;
            if (DramaOpenNow())
            {
                _lastBusy = now;
                return true;
            }
            if ((now - _lastBusy).TotalMilliseconds < QuietMs) return true;
            return false;
        }

        public void AsContinuation(Action action)
        {
            if (action == null) return;
            if (_continuation == 0)
            {
                lock (_gate) { _insertAt = 0; }
            }
            _continuation++;
            try { action(); }
            finally { _continuation--; }
        }

        public void OpenIllustrated(string text, IList<string> options, Action<ConfDramaOptionsItem> onPick, string backgroundKey, DramaSession session)
        {
            if (options == null || options.Count < 1 || options.Count > MaxOptions)
                throw new ArgumentException("options must be 1.." + MaxOptions);
            Enqueue(() => OpenNow(text, options, onPick, backgroundKey ?? "0", session));
        }

        public void Pump()
        {
            if (_queue.Count == 0 && !SessionActive) return;
            Action next = null;
            lock (_gate)
            {
                if (_queue.Count == 0) return;
                if (IsBusy()) return;
                next = _queue.Dequeue();
            }
            try { next?.Invoke(); }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime/Native] pump: " + ex.Message);
                EndSession();
            }
        }

        public int OptionIndex(ConfDramaOptionsItem opt)
        {
            if (opt == null) return -1;
            try
            {
                int id = opt.id;
                if (id >= OptionBand && id < OptionBand + MaxOptions) return id - OptionBand;
                return id;
            }
            catch { return -1; }
        }

        public void AbandonSessions(string reason)
        {
            lock (_gate) { _queue.Clear(); }
            if (_active != null)
            {
                MelonLogger.Msg("[ArcaneRuntime/Native] Abandon session: " + reason);
                ArcaneBattleEndHold.ReleaseSession(_active, "abandon:" + reason);
                _active.Active = false;
                _active = null;
            }
            EndSession();
        }

        void Enqueue(Action open)
        {
            lock (_gate)
            {
                if (_queue.Count == 0 && !IsBusy())
                {
                    NoteOpened();
                    open();
                    return;
                }
                if (_continuation > 0)
                {
                    var list = new List<Action>(_queue);
                    int at = Math.Min(_insertAt, list.Count);
                    list.Insert(at, open);
                    _insertAt = at + 1;
                    _queue.Clear();
                    foreach (var a in list) _queue.Enqueue(a);
                }
                else _queue.Enqueue(open);
            }
        }

        void OpenNow(string text, IList<string> options, Action<ConfDramaOptionsItem> onPick, string backgroundKey, DramaSession session)
        {
            EnsureSlots(options.Count);
            int pageId = DialogueBand + options.Count;
            var data = new DramaData();
            data.dialogueText[pageId] = text ?? "";
            data.backgroud[pageId] = string.IsNullOrEmpty(backgroundKey) ? "0" : backgroundKey;
            data.title[pageId] = "";
            for (int i = 0; i < options.Count; i++)
                data.dialogueOptionsText[OptionBand + i] = options[i] ?? "";

            bool once = false;
            Action<ConfDramaOptionsItem> wrapped = opt =>
            {
                if (once) return;
                once = true;
                try
                {
                    EndSession();
                    onPick?.Invoke(opt);
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning("[ArcaneRuntime/Native] onPick: " + ex.Message);
                }
            };

            data.onOptionsClickCall = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ConfDramaOptionsItem>>(wrapped);
            data.onDramaEndCall = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>((Action)(() =>
            {
                if (!once)
                {
                    once = true;
                    EndSession();
                }
            }));

            _active = session ?? new DramaSession("Arcane", ArcaneGame.CurrentSaveId());
            _active.Active = true;
            ArcaneBattleEndHold.TryBeginHold(_active);
            NoteOpened();
            if (!DramaTool.OpenDrama(pageId, data))
            {
                MelonLogger.Warning("[ArcaneRuntime/Native] OpenDrama declined page=" + pageId);
                EndSession();
            }
            else
                MelonLogger.Msg($"[ArcaneRuntime/Native] OpenIllustrated page={pageId} opts={options.Count}");
        }

        void EndSession()
        {
            _lastBusy = DateTime.Now;
            if (_active != null)
            {
                ArcaneBattleEndHold.ReleaseSession(_active, "drama-end");
                _active.Active = false;
                _active = null;
            }
        }

        void NoteOpened()
        {
            _lastOpen = DateTime.Now;
            _lastBusy = _lastOpen;
        }

        static bool DramaOpenNow()
        {
            try
            {
                if (DramaTool.isOpenDrama) return true;
                var ui = g.ui;
                if (ui == null) return false;
                if (Visible(ui.GetUI(UIType.DramaDialogue))) return true;
                if (Visible(ui.GetUI(UIType.DramaBigTexture))) return true;
                if (Visible(ui.GetUI(UIType.DramaFortuitous))) return true;
            }
            catch { }
            return false;
        }

        static bool Visible(UIBase panel)
        {
            try { return panel != null && panel.gameObject != null && panel.gameObject.activeInHierarchy; }
            catch { return panel != null; }
        }

        void EnsureSlots(int optionCount)
        {
            var dc = g.conf?.dramaDialogue;
            var oc = g.conf?.dramaOptions;
            if (dc == null || oc == null) throw new InvalidOperationException("Drama tables unavailable.");
            var dt = dc.GetItem(VanillaDialogueTemplate);
            var ot = oc.GetItem(VanillaOptionTemplate);
            if (dt == null || ot == null)
                throw new InvalidOperationException("Vanilla templates 610325/6103251 missing.");

            for (int i = 0; i < optionCount; i++)
            {
                int opt = OptionBand + i;
                var prior = oc.GetItem(opt);
                if (prior != null)
                {
                    if (_options.TryGetValue(opt, out var ptr) && prior.Pointer == ptr) continue;
                    throw new InvalidOperationException("Drama option ID collision: " + opt);
                }
                var row = ot.Clone();
                if (row == null || row.Pointer == ot.Pointer) throw new InvalidOperationException("Option clone failed.");
                row.id = opt; row.condition = "0"; row.hue = 0; row.optionsHide = 0; row.text = "0";
                row.cost = "0"; row.costHide = 0; row.function = "0"; row.clickTip = "0"; row.nextDialogue = "0";
                oc.AddItem(row);
                var verified = oc.GetItem(opt);
                if (verified == null || verified.id != opt) throw new InvalidOperationException("Option register failed: " + opt);
                _options[opt] = verified.Pointer;
            }

            int pageId = DialogueBand + optionCount;
            var ids = new List<string>(optionCount);
            for (int i = 0; i < optionCount; i++)
                ids.Add((OptionBand + i).ToString(CultureInfo.InvariantCulture));
            string opts = string.Join("|", ids);

            var existing = dc.GetItem(pageId);
            if (existing != null)
            {
                if (!(_pages.TryGetValue(pageId, out var ptr) && existing.Pointer == ptr))
                    throw new InvalidOperationException("Drama page ID collision: " + pageId);
                existing.uiType = 2;
                existing.options = opts;
                existing.condition = "0";
                existing.function = "0";
                existing.openFunction = "0";
                existing.nextDialogue = "0";
                return;
            }

            var item = dt.Clone();
            if (item == null || item.Pointer == dt.Pointer) throw new InvalidOperationException("Dialogue clone failed.");
            item.id = pageId; item.uiType = 2; item.condition = "0"; item.weight = 1;
            item.npcLeft = 0; item.npcRight = 0; item.speaker = 0; item.backgroud = "0";
            item.soundsBg = "0"; item.soundsEffect = "0"; item.title = "0"; item.dialogue = "0";
            item.openFunction = "0"; item.function = "0"; item.options = opts; item.nextDialogue = "0";
            dc.AddItem(item);
            var check = dc.GetItem(pageId);
            if (check == null || check.id != pageId) throw new InvalidOperationException("Dialogue register failed: " + pageId);
            _pages[pageId] = check.Pointer;
            MelonLogger.Msg($"[ArcaneRuntime/Native] Registered page {pageId} opts={optionCount}");
        }
    }
}
