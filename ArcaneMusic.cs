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
/// Search order (first hit wins). For each key, <c>.ogg</c> is preferred when present, then <c>.wav</c>:
/// <list type="number">
/// <item><c>Mods\ArcaneMusic\&lt;key&gt;.(ogg|wav)</c> (shared)</item>
/// <item><c>Mods\ArcaneRuntime\content\music\&lt;key&gt;.(ogg|wav)</c> (Runtime fixtures)</item>
/// <item><c>Mods\ArcaneDynasty\content\music\&lt;key&gt;.(ogg|wav)</c> (Dynasty Activate payload)</item>
/// <item><c>Mods\ArcaneDynasty\music\&lt;key&gt;.(ogg|wav)</c></item>
/// </list>
    /// WAV loads synchronously via ModTool / ModMgr / managed PCM decode.
    /// Ogg Vorbis loads via Unity <see cref="UnityWebRequestMultimedia.GetAudioClip"/> +
    /// <see cref="AudioType.OGGVORBIS"/> (async across frames — no third-party decoder).
    /// Callers own when to start/stop; Runtime fades out the active game BGM, plays the bed
    /// looping, then restores the previous game track on <see cref="StopBed"/>.
    /// </summary>
    public static class ArcaneMusic
    {
        const string HostObjectName = "ArcaneRuntimeMusicBed";
        const string ClipKeyPrefix = "arcane_music_";
        static readonly string[] AudioExts = { ".ogg", ".OGG", ".wav", ".WAV" };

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

        /// <summary>True while an Ogg bed is queued / decoding (not yet audible).</summary>
        public static bool IsLoadPending
        {
            get { lock (Gate) return _oggOp != null && !_oggOp.isDone; }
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
        public static string ResolvePath(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            try
            {
                string flat = key.Replace('\\', '/').Replace('/', '_');
                var names = new[] { key, flat, Path.GetFileName(key) };
                foreach (var root in SearchRoots())
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    foreach (var name in names)
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        foreach (var ext in AudioExts)
                        {
                            string path = Path.Combine(root, name + ext);
                            if (File.Exists(path)) return path;
                        }
                        string direct = Path.Combine(root, name);
                        if (File.Exists(direct) && IsSupportedAudioPath(direct))
                            return direct;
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
                    " (.ogg/.wav under ArcaneMusic/, ArcaneDynasty/content/music/, ArcaneDynasty/music/)");
                return false;
            }

            if (IsOggPath(path))
                return BeginOggBed(key, path, fadeOutSeconds, loop, restorePreviousOnStop);

            CancelPendingOgg("superseded by wav PlayBed");
            AudioClip clip = LoadWavClip(key, path);
            if (clip == null)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music load failed: " + path);
                return false;
            }

            return StartBedWithClip(key, clip, fadeOutSeconds, loop, restorePreviousOnStop);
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
            AudioClip cached;
            if (ClipCache.TryGetValue(key, out cached) && cached != null)
                return StartBedWithClip(key, cached, fadeOutSeconds, loop, restore);

            try
            {
                CancelPendingOgg("new ogg bed");
                string uri = PathToFileUri(path);
                if (string.IsNullOrEmpty(uri))
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music Ogg URI failed: " + path);
                    return false;
                }

                var req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
                if (req == null)
                {
                    MelonLogger.Warning("[ArcaneRuntime] GetAudioClip returned null for Ogg: " + path);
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
                lock (Gate)
                {
                    _oggReq = req;
                    _oggOp = op;
                    _oggPendingKey = key;
                    _oggPendingPath = path;
                    _oggPendingFade = fadeOutSeconds;
                    _oggPendingLoop = loop;
                    _oggPendingRestore = restore;
                    _oggStartedAt = Time.realtimeSinceStartup;
                }

                MelonLogger.Msg("[ArcaneRuntime] Music Ogg decode queued: " + key + " (" + path + ")");
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music Ogg begin failed: " + ex.Message);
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

                if (clip == null || bad)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music Ogg load failed: " + (path ?? key) +
                                        (string.IsNullOrEmpty(err) ? "" : (" — " + err)));
                    CancelPendingOgg("load failed");
                    return;
                }

                lock (Gate)
                {
                    ClipCache[key] = clip;
                    CancelPendingOgg_NoLock("completed");
                }

                MelonLogger.Msg("[ArcaneRuntime] Music Ogg decoded: " + key +
                                " len=" + clip.length.ToString("0.###") + "s ch=" + clip.channels +
                                " freq=" + clip.frequency);
                StartBedWithClip(key, clip, fade, loop, restore);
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
                    try { _oggReq.Abort(); } catch { }
                    try { _oggReq.Dispose(); } catch { }
                }
            }
            catch { }
            _oggReq = null;
            _oggOp = null;
            _oggPendingKey = null;
            _oggPendingPath = null;
            if (!string.IsNullOrEmpty(reason) && reason != "completed" && reason != "new ogg bed" &&
                reason != "superseded by wav PlayBed" && reason != "StopBed")
            {
                // keep noise low for normal supersede/stop
            }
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
            bool restorePreviousOnStop)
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
                    _pendingAfterFadeOut = null;

                    FadeOutGameBg(Math.Max(0f, fadeOutSeconds));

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

                    TryRegisterNativeClip(key, clip);
                    MelonLogger.Msg("[ArcaneRuntime] Music bed start: " + key +
                                    " (savedBg=" + (_savedGameBg ?? "none") +
                                    " fmt=" + (clip != null ? "clip" : "?") + ")");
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
            _pendingAfterFadeOut = null;
            _fadeSpeed = 0f;
            MelonLogger.Msg("[ArcaneRuntime] Music bed stop: " + (key ?? "none"));
            if (restore)
                RestoreGameBg();
            else
                _savedGameBg = null;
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

        static void FadeOutGameBg(float fadeSeconds)
        {
            try
            {
                var sounds = g.sounds;
                if (sounds == null) return;

                var list = sounds.allBGSounds;
                if (list != null && list.Count > 0 && fadeSeconds > 0.01f)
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
                        try { sounds.StopBG(n, fadeSeconds); }
                        catch
                        {
                            try { sounds.StopBg(n, 0f, fadeSeconds); } catch { }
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
        }

        static void RestoreGameBg()
        {
            string name = _savedGameBg;
            _savedGameBg = null;
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                g.sounds?.PlayBG(name, true, true);
                MelonLogger.Msg("[ArcaneRuntime] Music restored game BG: " + name);
            }
            catch (Exception ex)
            {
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

        static AudioClip LoadWavClip(string key, string path)
        {
            AudioClip cached;
            if (ClipCache.TryGetValue(key, out cached) && cached != null)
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
                clip = LoadPcmWav(path, key);

            if (clip != null)
                ClipCache[key] = clip;
            return clip;
        }

        static void TryRegisterNativeClip(string key, AudioClip clip)
        {
            try
            {
                var mod = g.mod;
                if (mod == null || clip == null) return;
                string reg = ClipKeyPrefix + key;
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
