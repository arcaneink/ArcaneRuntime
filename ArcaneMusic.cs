using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using UnhollowerBaseLib;
using UnityEngine;
using UnityEngine.Networking;

namespace ArcaneRuntime
{
    /// <summary>
    /// Custom background music beds for Arcane content mods — no Fatury / FlexiX / Phoenix.
    /// <para><b>Ogg Vorbis is the primary format</b> for all future Arcane projects.
    /// WAV remains supported for legacy consumers only (no automatic Ogg→WAV fallback;
    /// do not ship duplicate Ogg+WAV for the same key).</para>
    /// Search order (first hit wins). For each key, <c>.ogg</c> is preferred when present, then <c>.wav</c>:
    /// <list type="number">
    /// <item><c>Mods\ArcaneMusic\&lt;key&gt;.(ogg|wav)</c> (shared)</item>
    /// <item><c>Mods\ArcaneRuntime\content\music\&lt;key&gt;.(ogg|wav)</c></item>
    /// <item><c>Mods\ArcaneDynasty\content\music\&lt;key&gt;.(ogg|wav)</c> (Dynasty Activate payload)</item>
    /// <item><c>Mods\ArcaneDynasty\music\&lt;key&gt;.(ogg|wav)</c></item>
    /// </list>
    /// Ogg loads via Unity <see cref="UnityWebRequestMultimedia.GetAudioClip"/> +
    /// <see cref="AudioType.OGGVORBIS"/> (async across frames — no third-party decoder).
    /// WAV loads synchronously via ModTool / ModMgr / managed PCM decode.
    /// Clip cache is keyed by <b>canonical absolute asset path</b> (format-safe).
    /// Callers own when to start/stop; Runtime fades out the active game BGM, plays the bed
    /// looping, then restores the previous game track on <see cref="StopBed"/> when one was captured.
    /// </summary>
    public static class ArcaneMusic
    {
        const string HostObjectName = "ArcaneRuntimeMusicBed";
        const string ClipKeyPrefix = "arcane_music_";
        static readonly string[] AudioExts = { ".ogg", ".OGG", ".wav", ".WAV" };

        /// <summary>Cache identity = canonical absolute path (not logical key).</summary>
        static readonly Dictionary<string, AudioClip> ClipCache =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        static readonly object Gate = new object();
        static GameObject _host;
        static AudioSource _source;
        static string _activeKey;
        static string _savedGameBg;
        static bool _restoreOnStop = true;
        static float _fadeTarget = 1f;
        static float _fadeSpeed; // volume units per second toward _fadeTarget (0 = snap)
        static float _desiredVolume = 1f;
        static Action _pendingAfterFadeOut;

        // Async Ogg (UnityWebRequest must pump on the main thread — never block LoadClip).
        static UnityWebRequest _oggReq;
        static UnityWebRequestAsyncOperation _oggOp;
        static string _oggPendingKey;
        static string _oggPendingPath;
        static float _oggPendingFade;
        static bool _oggPendingLoop;
        static bool _oggPendingRestore;
        static float _oggStartedAt;
        const float OggLoadTimeoutSeconds = 30f;

        static string _activePath;
        static string _lastFormat; // "ogg" | "wav"
        static bool _lastRestoreSucceeded;
        static bool _lastRestoreHadTarget;

        /// <summary>Shared Melon drop folder (optional overrides / shared beds).</summary>
        public static string MusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneMusic");

        /// <summary>Dynasty Activate content payload music folder.</summary>
        public static string DynastyContentMusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneDynasty", "content", "music");

        /// <summary>Dynasty sidecars next to the Melon DLL.</summary>
        public static string DynastyMusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneDynasty", "music");

        /// <summary>Runtime-owned content music (compat fixtures / shared Runtime beds).</summary>
        public static string RuntimeContentMusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneRuntime", "content", "music");

        public static bool IsPlaying
        {
            get
            {
                lock (Gate)
                    return !string.IsNullOrEmpty(_activeKey) && _source != null && _source.isPlaying;
            }
        }

        public static string CurrentKey
        {
            get { lock (Gate) return _activeKey; }
        }

        /// <summary>Filesystem path of the clip last started (ogg or wav).</summary>
        public static string ActivePath
        {
            get { lock (Gate) return _activePath; }
        }

        /// <summary><c>ogg</c> or <c>wav</c> for the clip last started; null if none.</summary>
        public static string LastFormat
        {
            get { lock (Gate) return _lastFormat; }
        }

        /// <summary>Key currently queued for async Ogg decode, if any.</summary>
        public static string PendingKey
        {
            get { lock (Gate) return _oggPendingKey; }
        }

        /// <summary>True while an Ogg bed is queued / decoding (not yet audible).</summary>
        public static bool IsLoadPending
        {
            get
            {
                lock (Gate)
                    return !string.IsNullOrEmpty(_oggPendingKey) && _oggReq != null &&
                           (_oggOp == null || !_oggOp.isDone);
            }
        }

        /// <summary>Native game BGM name captured for restore (may be null on title with no BG).</summary>
        public static string CapturedGameBg
        {
            get { lock (Gate) return _savedGameBg; }
        }

        public static bool LastRestoreSucceeded
        {
            get { lock (Gate) return _lastRestoreSucceeded; }
        }

        public static bool LastRestoreHadTarget
        {
            get { lock (Gate) return _lastRestoreHadTarget; }
        }

        public static float ActiveSourceTime
        {
            get
            {
                lock (Gate)
                {
                    try { return _source != null && _source.clip != null ? _source.time : -1f; }
                    catch { return -1f; }
                }
            }
        }

        public static float ActiveClipLength
        {
            get
            {
                lock (Gate)
                {
                    try { return _source != null && _source.clip != null ? _source.clip.length : -1f; }
                    catch { return -1f; }
                }
            }
        }

        public static bool ActiveIsLooping
        {
            get
            {
                lock (Gate)
                {
                    try { return _source != null && _source.loop; }
                    catch { return false; }
                }
            }
        }

        public static bool Exists(string key) => !string.IsNullOrEmpty(ResolvePath(key));

        /// <summary>Ordered roots Runtime searches for audio beds.</summary>
        public static IEnumerable<string> SearchRoots()
        {
            yield return MusicRoot;
            yield return RuntimeContentMusicRoot;
            yield return DynastyContentMusicRoot;
            yield return DynastyMusicRoot;
        }

        /// <summary>
        /// Resolve a bed path. Prefers <c>.ogg</c> over <c>.wav</c> when both exist for the same key.
        /// </summary>
        public static string ResolvePath(string key) => ResolvePath(key, wavOnly: false);

        /// <summary>Resolve a matching <c>.wav</c> only (legacy / diagnostics).</summary>
        public static string ResolveWavPath(string key) => ResolvePath(key, wavOnly: true);

        /// <summary>Canonical absolute path for cache identity and logging.</summary>
        public static string CanonicalAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return Path.GetFullPath(path); }
            catch { return path; }
        }

        static string ResolvePath(string key, bool wavOnly)
        {
            if (string.IsNullOrEmpty(key)) return null;
            try
            {
                string flat = key.Replace('\\', '/').Replace('/', '_');
                var names = new[] { key, flat, Path.GetFileName(key) };
                string[] exts = wavOnly
                    ? new[] { ".wav", ".WAV" }
                    : AudioExts;
                foreach (var root in SearchRoots())
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    foreach (var name in names)
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        foreach (var ext in exts)
                        {
                            string path = Path.Combine(root, name + ext);
                            if (File.Exists(path)) return path;
                        }
                        if (!wavOnly)
                        {
                            string direct = Path.Combine(root, name);
                            if (File.Exists(direct) && IsSupportedAudioPath(direct))
                                return direct;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool IsOggPath(string path) =>
            !string.IsNullOrEmpty(path) &&
            path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);

        public static bool IsWavPath(string path) =>
            !string.IsNullOrEmpty(path) &&
            path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);

        public static bool IsSupportedAudioPath(string path) => IsOggPath(path) || IsWavPath(path);

        /// <summary>
        /// Fade out the current game BGM and play <paramref name="key"/> on loop
        /// (see class remarks for search paths). Returns false if missing or load fails.
        /// Ogg beds return true when the decode is <b>accepted</b> (may become audible one+ frames later).
        /// Ogg decode failure does <b>not</b> fall back to WAV — ship one format per key.
        /// </summary>
        public static bool PlayBed(string key, float fadeOutSeconds = 1f, bool loop = true,
            bool restorePreviousOnStop = true)
        {
            if (string.IsNullOrEmpty(key)) return false;
            string path = ResolvePath(key);
            if (path == null)
            {
                MelonLogger.Warning(
                    "[ArcaneRuntime] Music miss: " + key +
                    " (.ogg preferred; .wav legacy — under ArcaneMusic/, ArcaneRuntime/content/music/, ArcaneDynasty/…)");
                return false;
            }

            path = CanonicalAssetPath(path) ?? path;

            if (IsOggPath(path))
                return BeginOggBed(key, path, fadeOutSeconds, loop, restorePreviousOnStop);

            CancelPendingOgg("superseded by wav PlayBed");
            return PlayWavBed(key, path, fadeOutSeconds, loop, restorePreviousOnStop);
        }

        static bool PlayWavBed(string key, string path, float fadeOutSeconds, bool loop,
            bool restorePreviousOnStop)
        {
            AudioClip clip = LoadWavClip(path);
            if (clip == null)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music load failed: " + path);
                return false;
            }

            return StartBedWithClip(key, clip, fadeOutSeconds, loop, restorePreviousOnStop, path, "wav");
        }

        /// <summary>
        /// Stop the custom bed (optional fade) and restore the game BGM captured at PlayBed.
        /// </summary>
        public static void StopBed(float fadeOutSeconds = 0.8f, bool? restorePrevious = null)
        {
            lock (Gate)
            {
                CancelPendingOgg("StopBed");
                if (string.IsNullOrEmpty(_activeKey) && (_source == null || !_source.isPlaying))
                {
                    if ((restorePrevious ?? _restoreOnStop) && !string.IsNullOrEmpty(_savedGameBg))
                        RestoreGameBg();
                    return;
                }

                bool restore = restorePrevious ?? _restoreOnStop;
                float fade = Math.Max(0f, fadeOutSeconds);

                if (_source != null && _source.isPlaying && fade > 0.01f && _source.volume > 0.001f)
                {
                    _fadeTarget = 0f;
                    _fadeSpeed = _source.volume / fade;
                    string key = _activeKey;
                    _pendingAfterFadeOut = () => FinishStop(key, restore);
                }
                else
                {
                    FinishStop(_activeKey, restore);
                }
            }
        }

        /// <summary>Per-frame fade + volume sync + Ogg decode pump. Called from <see cref="RuntimeMod"/>.</summary>
        public static void Tick()
        {
            PumpOggLoad();
            lock (Gate)
            {
                if (_source == null) return;

                try
                {
                    if (!string.IsNullOrEmpty(_activeKey) && _source.isPlaying)
                        _desiredVolume = ReadGameBgVolume();

                    if (_fadeSpeed > 0f)
                    {
                        float vol = _source.volume;
                        float target = _fadeTarget <= 0.001f ? 0f : _desiredVolume;
                        float step = _fadeSpeed * Time.unscaledDeltaTime;
                        if (vol < target)
                            vol = Math.Min(target, vol + step);
                        else if (vol > target)
                            vol = Math.Max(target, vol - step);
                        else
                            vol = target;
                        _source.volume = vol;

                        if (Math.Abs(vol - target) < 0.005f)
                        {
                            _source.volume = target;
                            _fadeSpeed = 0f;
                            var done = _pendingAfterFadeOut;
                            _pendingAfterFadeOut = null;
                            done?.Invoke();
                        }
                    }
                    else if (!string.IsNullOrEmpty(_activeKey) && _source.isPlaying && _fadeTarget > 0f)
                    {
                        _source.volume = _desiredVolume;
                    }
                }
                catch { }
            }
        }

        /// <summary>Hard abort used on title/login / Runtime stop — no restore.</summary>
        public static void Abandon(string reason)
        {
            lock (Gate)
            {
                try
                {
                    CancelPendingOgg(reason);
                    HardStopSource();
                    _activeKey = null;
                    _activePath = null;
                    _lastFormat = null;
                    _savedGameBg = null;
                    _pendingAfterFadeOut = null;
                    _fadeSpeed = 0f;
                    MelonLogger.Msg("[ArcaneRuntime] Music abandon (" + reason + ").");
                }
                catch { }
            }
        }

        static bool BeginOggBed(string key, string path, float fadeOutSeconds, bool loop, bool restore)
        {
            string cacheKey = CanonicalAssetPath(path) ?? path;
            AudioClip cached;
            if (ClipCache.TryGetValue(cacheKey, out cached) && cached != null)
            {
                CancelPendingOgg("superseded by cached ogg PlayBed");
                return StartBedWithClip(key, cached, fadeOutSeconds, loop, restore, cacheKey, "ogg");
            }

            UnityWebRequest req = null;
            try
            {
                CancelPendingOgg("new ogg bed");
                string uri = PathToFileUri(cacheKey);
                if (string.IsNullOrEmpty(uri))
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music Ogg URI failed: " + cacheKey);
                    return false;
                }

                req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
                if (req == null)
                {
                    MelonLogger.Warning("[ArcaneRuntime] GetAudioClip returned null for Ogg: " + cacheKey);
                    return false;
                }

                try
                {
                    var handler = req.downloadHandler as DownloadHandlerAudioClip;
                    if (handler != null)
                    {
                        handler.streamAudio = false;
                        handler.compressed = false;
                    }
                }
                catch { }

                var op = req.SendWebRequest();
                if (op == null)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music Ogg SendWebRequest returned null: " + cacheKey);
                    try { req.Dispose(); } catch { }
                    req = null;
                    return false;
                }

                lock (Gate)
                {
                    _oggReq = req;
                    _oggOp = op;
                    _oggPendingKey = key;
                    _oggPendingPath = cacheKey;
                    _oggPendingFade = fadeOutSeconds;
                    _oggPendingLoop = loop;
                    _oggPendingRestore = restore;
                    _oggStartedAt = Time.realtimeSinceStartup;
                }
                req = null; // ownership transferred to pending state

                MelonLogger.Msg("[ArcaneRuntime] Music Ogg decode queued: " + key + " (" + cacheKey + ")");
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music Ogg begin failed: " + ex.Message);
                if (req != null)
                {
                    try { req.Abort(); } catch { }
                    try { req.Dispose(); } catch { }
                }
                CancelPendingOgg("begin failed");
                return false;
            }
        }

        static void PumpOggLoad()
        {
            UnityWebRequest req;
            UnityWebRequestAsyncOperation op;
            string key;
            string path;
            float fade;
            bool loop;
            bool restore;
            float started;

            lock (Gate)
            {
                req = _oggReq;
                op = _oggOp;
                key = _oggPendingKey;
                path = _oggPendingPath;
                fade = _oggPendingFade;
                loop = _oggPendingLoop;
                restore = _oggPendingRestore;
                started = _oggStartedAt;
                if (req == null || op == null) return;

                if (!op.isDone)
                {
                    if (Time.realtimeSinceStartup - started > OggLoadTimeoutSeconds)
                    {
                        MelonLogger.Warning("[ArcaneRuntime] Music Ogg timeout: " + (path ?? key));
                        CancelPendingOgg_NoLock("timeout");
                    }
                    return;
                }
            }

            try
            {
                bool bad = false;
                string err = null;
                try
                {
                    bad = req.isNetworkError || req.isHttpError;
                    err = req.error;
                }
                catch
                {
                    try { err = req.error; bad = !string.IsNullOrEmpty(err); } catch { }
                }

                AudioClip clip = null;
                if (!bad)
                {
                    try { clip = DownloadHandlerAudioClip.GetContent(req); }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning("[ArcaneRuntime] GetContent Ogg failed: " + ex.Message);
                    }
                }

                if (clip == null || bad || clip.length <= 0.01f)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music Ogg load failed: " + (path ?? key) +
                                        (string.IsNullOrEmpty(err) ? "" : (" — " + err)));
                    CancelPendingOgg("load failed");
                    return;
                }

                string cacheKey = CanonicalAssetPath(path) ?? path;
                lock (Gate)
                {
                    if (!string.IsNullOrEmpty(cacheKey))
                        ClipCache[cacheKey] = clip;
                    CancelPendingOgg_NoLock("completed");
                }

                MelonLogger.Msg("[ArcaneRuntime] Music Ogg decoded: " + key +
                                " len=" + clip.length.ToString("0.###") + "s ch=" + clip.channels +
                                " freq=" + clip.frequency + " path=" + cacheKey);
                StartBedWithClip(key, clip, fade, loop, restore, cacheKey, "ogg");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music Ogg pump: " + ex.Message);
                CancelPendingOgg("pump exception");
            }
        }

        static void CancelPendingOgg(string reason)
        {
            lock (Gate) CancelPendingOgg_NoLock(reason);
        }

        static void CancelPendingOgg_NoLock(string reason)
        {
            try
            {
                if (_oggReq != null)
                {
                    bool done = false;
                    try { done = _oggOp != null && _oggOp.isDone; } catch { }
                    // Abort only in-flight requests; completed ones are disposed cleanly.
                    if (!done && reason != "completed")
                    {
                        try { _oggReq.Abort(); } catch { }
                    }
                    try { _oggReq.Dispose(); } catch { }
                }
            }
            catch { }
            _oggReq = null;
            _oggOp = null;
            _oggPendingKey = null;
            _oggPendingPath = null;
            _oggPendingFade = 0f;
            _oggPendingLoop = false;
            _oggPendingRestore = false;
            _oggStartedAt = 0f;
        }

        /// <summary>
        /// Build a <c>file:///</c> URI without binding <c>System.Uri</c> / <c>Il2CppSystem.Uri</c>
        /// (Il2Cpp GetAudioClip takes a string path/URI).
        /// </summary>
        static string PathToFileUri(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                string p = full.Replace('\\', '/');
                // Escape spaces and a few reserved chars; leave drive colon and slashes.
                p = p.Replace(" ", "%20").Replace("#", "%23").Replace("?", "%3F");
                if (p.Length >= 2 && p[1] == ':')
                    return "file:///" + p;
                if (p.StartsWith("/"))
                    return "file://" + p;
                return "file:///" + p;
            }
            catch
            {
                return null;
            }
        }

        static bool StartBedWithClip(string key, AudioClip clip, float fadeOutSeconds, bool loop,
            bool restorePreviousOnStop, string path = null, string format = null)
        {
            if (clip == null) return false;
            lock (Gate)
            {
                try
                {
                    EnsureHost();
                    if (_source == null) return false;

                    if (!string.IsNullOrEmpty(_activeKey) &&
                        !string.Equals(_activeKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        HardStopSource();
                    }

                    if (string.IsNullOrEmpty(_savedGameBg))
                        _savedGameBg = CaptureTopGameBg();

                    _restoreOnStop = restorePreviousOnStop;
                    _activeKey = key;
                    _activePath = CanonicalAssetPath(path) ?? path;
                    _lastFormat = format ?? (IsOggPath(path) ? "ogg" : IsWavPath(path) ? "wav" : null);
                    _lastRestoreSucceeded = false;
                    _lastRestoreHadTarget = false;
                    _pendingAfterFadeOut = null;

                    // Fade out native BGs; if capture missed, adopt the last track we actually stop.
                    string faded = FadeOutGameBg(Math.Max(0f, fadeOutSeconds));
                    if (string.IsNullOrEmpty(_savedGameBg) && !string.IsNullOrEmpty(faded))
                        _savedGameBg = faded;

                    _source.Stop();
                    _source.clip = clip;
                    _source.loop = loop;
                    _desiredVolume = ReadGameBgVolume();
                    _fadeTarget = _desiredVolume;
                    if (fadeOutSeconds > 0.01f)
                    {
                        _source.volume = 0f;
                        _fadeSpeed = _desiredVolume / fadeOutSeconds;
                    }
                    else
                    {
                        _source.volume = _desiredVolume;
                        _fadeSpeed = 0f;
                    }
                    _source.Play();

                    TryRegisterNativeClip(_activePath, clip);
                    MelonLogger.Msg("[ArcaneRuntime] Music bed start: " + key +
                                    " (savedBg=" + (_savedGameBg ?? "none") +
                                    " fmt=" + (_lastFormat ?? "?") +
                                    " path=" + (_activePath ?? "n/a") + ")");
                    return true;
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music PlayBed failed: " + ex.Message);
                    return false;
                }
            }
        }

        static void FinishStop(string key, bool restore)
        {
            HardStopSource();
            _activeKey = null;
            _activePath = null;
            _pendingAfterFadeOut = null;
            _fadeSpeed = 0f;
            MelonLogger.Msg("[ArcaneRuntime] Music bed stop: " + (key ?? "none"));
            if (restore)
                RestoreGameBg();
            else
            {
                _savedGameBg = null;
                _lastRestoreHadTarget = false;
                _lastRestoreSucceeded = false;
            }
        }

        static void HardStopSource()
        {
            try
            {
                if (_source != null)
                {
                    _source.Stop();
                    _source.clip = null;
                    _source.volume = 0f;
                }
            }
            catch { }
        }

        static void EnsureHost()
        {
            if (_host != null && _source != null) return;
            _host = new GameObject(HostObjectName);
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _source = _host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
        }

        static string CaptureTopGameBg()
        {
            try
            {
                var sounds = g.sounds;
                if (sounds == null) return null;
                var list = sounds.allBGSounds;
                if (list == null || list.Count == 0) return null;
                var entry = list[list.Count - 1];
                if (entry == null) return null;
                string name = entry.t1;
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Fade/stop native BGs. Returns the last BG name stopped (for capture backfill).</summary>
        static string FadeOutGameBg(float fadeSeconds)
        {
            string last = null;
            try
            {
                var sounds = g.sounds;
                if (sounds == null) return null;

                var list = sounds.allBGSounds;
                if (list != null && list.Count > 0)
                {
                    var names = new List<string>(list.Count);
                    for (int i = 0; i < list.Count; i++)
                    {
                        try
                        {
                            string n = list[i]?.t1;
                            if (!string.IsNullOrEmpty(n)) names.Add(n);
                        }
                        catch { }
                    }
                    foreach (var n in names)
                    {
                        last = n;
                        if (fadeSeconds > 0.01f)
                        {
                            try { sounds.StopBG(n, fadeSeconds); }
                            catch
                            {
                                try { sounds.StopBg(n, 0f, fadeSeconds); } catch { }
                            }
                        }
                        else
                        {
                            try { sounds.StopBG(n, 0f); }
                            catch
                            {
                                try { sounds.StopBg(n, 0f, 0f); } catch { }
                            }
                        }
                    }
                }
                else
                {
                    sounds.StopAllSoundsBG();
                }
            }
            catch
            {
                try { g.sounds?.StopAllSoundsBG(); } catch { }
            }
            return last;
        }

        static void RestoreGameBg()
        {
            string name = _savedGameBg;
            _savedGameBg = null;
            _lastRestoreHadTarget = !string.IsNullOrEmpty(name);
            _lastRestoreSucceeded = false;
            if (string.IsNullOrEmpty(name))
            {
                // Honest: no captured track ⇒ restore did not succeed (not a false PASS).
                MelonLogger.Msg("[ArcaneRuntime] Music restore skipped (no captured game BG).");
                return;
            }
            try
            {
                var sounds = g.sounds;
                if (sounds == null)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music restore failed (" + name +
                                        "): g.sounds is null.");
                    return;
                }
                sounds.PlayBG(name, true, true);
                _lastRestoreSucceeded = true;
                MelonLogger.Msg("[ArcaneRuntime] Music restored game BG: " + name);
            }
            catch (Exception ex)
            {
                _lastRestoreSucceeded = false;
                MelonLogger.Warning("[ArcaneRuntime] Music restore failed (" + name + "): " + ex.Message);
            }
        }

        static float ReadGameBgVolume()
        {
            try
            {
                var s = g.sounds;
                if (s == null) return 1f;
                float master = s.volumeMaster;
                float bg = s.volumeBG;
                float v = master * bg;
                if (float.IsNaN(v) || v < 0f) return 0f;
                if (v > 1f) return 1f;
                return v;
            }
            catch
            {
                return 1f;
            }
        }

        static AudioClip LoadWavClip(string path)
        {
            string cacheKey = CanonicalAssetPath(path) ?? path;
            AudioClip cached;
            if (!string.IsNullOrEmpty(cacheKey) &&
                ClipCache.TryGetValue(cacheKey, out cached) && cached != null)
                return cached;

            AudioClip clip = null;

            try
            {
                clip = ModTool.LoadWavInFile(path, false);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[ArcaneRuntime] ModTool.LoadWavInFile: " + ex.Message);
            }

            if (clip == null)
            {
                try
                {
                    clip = g.mod?.LoadWav(path);
                }
                catch (Exception ex)
                {
                    MelonLogger.Msg("[ArcaneRuntime] ModMgr.LoadWav: " + ex.Message);
                }
            }

            if (clip == null)
                clip = LoadPcmWav(path, Path.GetFileNameWithoutExtension(path) ?? "wav");

            if (clip != null && !string.IsNullOrEmpty(cacheKey))
                ClipCache[cacheKey] = clip;
            return clip;
        }

        static void TryRegisterNativeClip(string canonicalPath, AudioClip clip)
        {
            try
            {
                var mod = g.mod;
                if (mod == null || clip == null || string.IsNullOrEmpty(canonicalPath)) return;
                // Path-derived id so Ogg vs WAV for the same logical key cannot collide.
                string reg = ClipKeyPrefix + canonicalPath
                    .Replace('\\', '/')
                    .Replace(':', '_')
                    .Replace('/', '_');
                if (reg.Length > 180) reg = reg.Substring(0, 180);
                var dict = mod.allAudioClip;
                if (dict != null && !dict.ContainsKey(reg))
                    dict[reg] = clip;
            }
            catch { }
        }

        /// <summary>PCM WAV (format 1) → AudioClip.Create. Matches native ModAssets samples.</summary>
        static AudioClip LoadPcmWav(string path, string name)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes == null || bytes.Length < 44) return null;
                if (bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F')
                    return null;

                int channels = 0;
                int sampleRate = 0;
                int bitsPerSample = 0;
                int dataOffset = -1;
                int dataSize = 0;
                int pos = 12;
                while (pos + 8 <= bytes.Length)
                {
                    string chunkId = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
                    int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
                    int dataStart = pos + 8;
                    if (chunkId == "fmt ")
                    {
                        int audioFormat = BitConverter.ToUInt16(bytes, dataStart);
                        if (audioFormat != 1)
                        {
                            MelonLogger.Warning("[ArcaneRuntime] Music WAV not PCM (format=" +
                                                audioFormat + "): " + path);
                            return null;
                        }
                        channels = BitConverter.ToUInt16(bytes, dataStart + 2);
                        sampleRate = BitConverter.ToInt32(bytes, dataStart + 4);
                        bitsPerSample = BitConverter.ToUInt16(bytes, dataStart + 14);
                    }
                    else if (chunkId == "data")
                    {
                        dataOffset = dataStart;
                        dataSize = chunkSize;
                        break;
                    }
                    pos = dataStart + chunkSize + (chunkSize & 1);
                }

                if (dataOffset < 0 || channels <= 0 || sampleRate <= 0 || bitsPerSample <= 0)
                    return null;
                if (bitsPerSample != 8 && bitsPerSample != 16)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music WAV bits unsupported (" +
                                        bitsPerSample + "): " + path);
                    return null;
                }

                int bytesPerSample = bitsPerSample / 8;
                int sampleCount = dataSize / bytesPerSample;
                int frames = sampleCount / channels;
                if (frames <= 0) return null;

                var samples = new Il2CppStructArray<float>(sampleCount);
                if (bitsPerSample == 16)
                {
                    int end = dataOffset + dataSize;
                    int si = 0;
                    for (int i = dataOffset; i + 1 < end && si < sampleCount; i += 2, si++)
                    {
                        short s = (short)(bytes[i] | (bytes[i + 1] << 8));
                        samples[si] = s / 32768f;
                    }
                }
                else
                {
                    int end = Math.Min(bytes.Length, dataOffset + dataSize);
                    int si = 0;
                    for (int i = dataOffset; i < end && si < sampleCount; i++, si++)
                        samples[si] = (bytes[i] - 128) / 128f;
                }

                var clip = AudioClip.Create(
                    string.IsNullOrEmpty(name) ? "arcane_music" : name,
                    frames,
                    channels,
                    sampleRate,
                    false);
                if (clip == null) return null;
                if (!clip.SetData(samples, 0))
                {
                    MelonLogger.Warning("[ArcaneRuntime] AudioClip.SetData failed: " + path);
                    return null;
                }
                return clip;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] PCM WAV decode failed: " + ex.Message);
                return null;
            }
        }
    }
}
