using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using UnhollowerBaseLib;
using UnityEngine;

namespace ArcaneRuntime
{
    /// <summary>
    /// Custom background music beds for Arcane content mods — no Fatury / FlexiX / Phoenix.
    /// Search order (first hit wins), PCM <c>.wav</c>:
    /// <list type="number">
    /// <item><c>Mods\ArcaneMusic\&lt;key&gt;.wav</c> (shared)</item>
    /// <item><c>Mods\ArcaneDynasty\content\music\&lt;key&gt;.wav</c> (Dynasty Activate payload)</item>
    /// <item><c>Mods\ArcaneDynasty\music\&lt;key&gt;.wav</c></item>
    /// </list>
    /// Callers own when to start/stop; Runtime fades out the active game BGM, plays the bed
    /// looping, then restores the previous game track on <see cref="StopBed"/>.
    /// </summary>
    public static class ArcaneMusic
    {
        const string HostObjectName = "ArcaneRuntimeMusicBed";
        const string ClipKeyPrefix = "arcane_music_";
        static readonly string[] WavExts = { ".wav", ".WAV" };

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

        /// <summary>Shared Melon drop folder (optional overrides / shared beds).</summary>
        public static string MusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneMusic");

        /// <summary>Dynasty Activate content payload music folder.</summary>
        public static string DynastyContentMusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneDynasty", "content", "music");

        /// <summary>Dynasty sidecars next to the Melon DLL.</summary>
        public static string DynastyMusicRoot =>
            Path.Combine(MelonUtils.GameDirectory ?? "", "Mods", "ArcaneDynasty", "music");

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

        public static bool Exists(string key) => !string.IsNullOrEmpty(ResolvePath(key));

        /// <summary>Ordered roots Runtime searches for <c>&lt;key&gt;.wav</c>.</summary>
        public static IEnumerable<string> SearchRoots()
        {
            yield return MusicRoot;
            yield return DynastyContentMusicRoot;
            yield return DynastyMusicRoot;
        }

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
                        foreach (var ext in WavExts)
                        {
                            string path = Path.Combine(root, name + ext);
                            if (File.Exists(path)) return path;
                        }
                        string direct = Path.Combine(root, name);
                        if (File.Exists(direct) &&
                            direct.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                            return direct;
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Fade out the current game BGM and play <paramref name="key"/> on loop
        /// (see class remarks for search paths). Returns false if missing or load fails.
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
                    ".wav (checked ArcaneMusic/, ArcaneDynasty/content/music/, ArcaneDynasty/music/)");
                return false;
            }

            AudioClip clip = LoadClip(key, path);
            if (clip == null)
            {
                MelonLogger.Warning("[ArcaneRuntime] Music load failed: " + path);
                return false;
            }

            lock (Gate)
            {
                try
                {
                    EnsureHost();
                    if (_source == null) return false;

                    // Switching beds: tear down current custom bed without restoring yet.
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
                                    " (savedBg=" + (_savedGameBg ?? "none") + ")");
                    return true;
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning("[ArcaneRuntime] Music PlayBed failed: " + ex.Message);
                    return false;
                }
            }
        }

        /// <summary>
        /// Stop the custom bed (optional fade) and restore the game BGM captured at PlayBed.
        /// </summary>
        public static void StopBed(float fadeOutSeconds = 0.8f, bool? restorePrevious = null)
        {
            lock (Gate)
            {
                if (string.IsNullOrEmpty(_activeKey) && (_source == null || !_source.isPlaying))
                {
                    // Nothing custom playing — still allow an explicit restore if we held a key.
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

        /// <summary>Per-frame fade + volume sync. Called from <see cref="RuntimeMod"/>.</summary>
        public static void Tick()
        {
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
                // Top / last entry is the audible bed (UpdateTopBG).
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
                    // Copy names first — StopBG mutates the list.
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

        static AudioClip LoadClip(string key, string path)
        {
            AudioClip cached;
            if (ClipCache.TryGetValue(key, out cached) && cached != null)
                return cached;

            AudioClip clip = null;

            // 1) Official ModTool WAV loader (handles optional encrypt).
            try
            {
                clip = ModTool.LoadWavInFile(path, false);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[ArcaneRuntime] ModTool.LoadWavInFile: " + ex.Message);
            }

            // 2) ModMgr path (same family as ModAssets Sounds).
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

            // 3) Managed PCM WAV decode — no third-party frameworks.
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
