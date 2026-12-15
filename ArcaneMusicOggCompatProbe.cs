using System;
using System.IO;
using MelonLoader;
using UnityEngine;

namespace ArcaneRuntime
{
    /// <summary>
    /// Fail-closed Ogg Vorbis compatibility probe for Tale of Immortal / Il2Cpp.
    /// Arm: empty <c>Mods/ArcaneRuntime/enable_ogg_compat_probe.txt</c>
    /// (or <c>UserData/ArcaneRuntime/enable_ogg_compat_probe.txt</c>).
    /// Requires fixture <c>ogg_compat_probe.ogg</c> and twin <c>ogg_compat_probe_wav.wav</c>.
    /// PASS only after: exact-key Ogg decode+play, loop wrap, native BG restore, Ogg→WAV transition + restore.
    /// Does not alter Dynasty production music. Disarms after one attempt.
    /// </summary>
    internal static class ArcaneMusicOggCompatProbe
    {
        const string ArmFileName = "enable_ogg_compat_probe.txt";
        const string ProbeKey = "ogg_compat_probe";
        const string ProbeWavKey = "ogg_compat_probe_wav";

        static bool _armed;
        static bool _started;
        static float _t0;
        static int _phase;

        static string _oggPath;
        static string _wavPath;
        static string _capturedBgAtOgg;
        static bool _oggPlayingExact;
        static bool _loopSawIncrease;
        static bool _loopWrapped;
        static float _loopMaxTime;
        static bool _oggRestoreOk;
        static bool _wavPlayingExact;
        static bool _wavRestoreOk;

        /// <summary>True while the fail-closed probe owns the music bed (skip title/login Abandon).</summary>
        public static bool IsRunning
        {
            get { return _armed && _phase < 99; }
        }

        public static void TryArmOnStart()
        {
            try
            {
                string game = MelonUtils.GameDirectory ?? "";
                string modsArm = Path.Combine(game, "Mods", "ArcaneRuntime", ArmFileName);
                string udArm = Path.Combine(game, "UserData", "ArcaneRuntime", ArmFileName);
                _armed = File.Exists(modsArm) || File.Exists(udArm);
                if (!_armed) return;

                _oggPath = ArcaneMusic.ResolvePath(ProbeKey);
                _wavPath = ArcaneMusic.ResolveWavPath(ProbeWavKey);

                MelonLogger.Msg("[ArcaneRuntime] Ogg compat probe ARMED (fail-closed). ogg=" +
                                (_oggPath ?? "MISSING") + " wavTwin=" + (_wavPath ?? "MISSING"));

                if (string.IsNullOrEmpty(_oggPath) || !ArcaneMusic.IsOggPath(_oggPath))
                {
                    Fail("preflight: " + ProbeKey + ".ogg required (got " + (_oggPath ?? "null") + ")");
                    return;
                }

                if (string.IsNullOrEmpty(_wavPath) || !ArcaneMusic.IsWavPath(_wavPath))
                {
                    Fail("preflight: " + ProbeWavKey + ".wav required for cross-format transition (got " +
                         (_wavPath ?? "null") + ")");
                    return;
                }

                _t0 = Time.realtimeSinceStartup;
                _phase = 0;
                _started = false;
                _oggPlayingExact = false;
                _loopSawIncrease = false;
                _loopWrapped = false;
                _loopMaxTime = 0f;
                _oggRestoreOk = false;
                _wavPlayingExact = false;
                _wavRestoreOk = false;
                _capturedBgAtOgg = null;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[ArcaneRuntime] Ogg probe arm: " + ex.Message);
                _armed = false;
            }
        }

        public static void Tick()
        {
            if (!_armed) return;
            try
            {
                float elapsed = Time.realtimeSinceStartup - _t0;
                switch (_phase)
                {
                    case 0: // start Ogg PlayBed for exact key
                        if (!_started)
                        {
                            _started = true;
                            bool ok = ArcaneMusic.PlayBed(ProbeKey, fadeOutSeconds: 0.15f, loop: true,
                                restorePreviousOnStop: true);
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe PlayBed accepted=" + ok +
                                            " path=" + (_oggPath ?? "null") +
                                            " pending=" + ArcaneMusic.IsLoadPending +
                                            " pendingKey=" + (ArcaneMusic.PendingKey ?? "null"));
                            if (!ok)
                            {
                                Fail("PlayBed returned false for key=" + ProbeKey);
                                return;
                            }
                        }

                        if (IsExactOggAudible())
                        {
                            _oggPlayingExact = true;
                            _capturedBgAtOgg = ArcaneMusic.CapturedGameBg;
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe PLAYING exact key=" +
                                            ArcaneMusic.CurrentKey +
                                            " fmt=" + ArcaneMusic.LastFormat +
                                            " path=" + ArcaneMusic.ActivePath +
                                            " loop=" + ArcaneMusic.ActiveIsLooping +
                                            " len=" + ArcaneMusic.ActiveClipLength.ToString("0.###") +
                                            " savedBg=" + (_capturedBgAtOgg ?? "none") +
                                            " t=" + elapsed.ToString("0.00"));
                            if (!ArcaneMusic.ActiveIsLooping)
                            {
                                Fail("Ogg bed started without loop=true");
                                return;
                            }
                            if (ArcaneMusic.ActiveClipLength < 0.5f)
                            {
                                Fail("Ogg clip length too short: " + ArcaneMusic.ActiveClipLength);
                                return;
                            }
                            _phase = 1;
                            _t0 = Time.realtimeSinceStartup;
                            _loopMaxTime = ArcaneMusic.ActiveSourceTime;
                        }
                        else if (string.Equals(ArcaneMusic.LastFormat, "wav", StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(ArcaneMusic.CurrentKey, ProbeKey, StringComparison.OrdinalIgnoreCase) &&
                                 ArcaneMusic.IsPlaying)
                        {
                            Fail("Ogg decode fell back to WAV for probe key — Unity Ogg path not proven");
                        }
                        else if (elapsed > 20f)
                        {
                            Fail("timeout waiting for exact-key Ogg audible playback (pending=" +
                                 ArcaneMusic.IsLoadPending + " key=" + (ArcaneMusic.CurrentKey ?? "null") +
                                 " fmt=" + (ArcaneMusic.LastFormat ?? "null") + ")");
                        }
                        break;

                    case 1: // observe loop wraparound
                        ObserveLoop();
                        if (_loopWrapped)
                        {
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe LOOP wrap confirmed maxTime=" +
                                            _loopMaxTime.ToString("0.###") +
                                            " now=" + ArcaneMusic.ActiveSourceTime.ToString("0.###"));
                            ArcaneMusic.StopBed(0.1f, restorePrevious: true);
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe StopBed issued (expect native BG restore)");
                            _phase = 2;
                            _t0 = Time.realtimeSinceStartup;
                        }
                        else if (elapsed > Math.Max(18f, ArcaneMusic.ActiveClipLength + 10f))
                        {
                            Fail("timeout waiting for AudioSource loop wrap (maxTime=" +
                                 _loopMaxTime.ToString("0.###") + " len=" +
                                 ArcaneMusic.ActiveClipLength.ToString("0.###") +
                                 " looping=" + ArcaneMusic.ActiveIsLooping + ")");
                        }
                        break;

                    case 2: // Ogg stop + restore
                        if (ArcaneMusic.IsLoadPending) break;
                        if (ArcaneMusic.IsPlaying && elapsed < 5f) break;

                        if (ArcaneMusic.IsPlaying && elapsed >= 5f)
                        {
                            Fail("bed still playing after StopBed");
                            return;
                        }

                        _oggRestoreOk = ArcaneMusic.LastRestoreHadTarget && ArcaneMusic.LastRestoreSucceeded;
                        MelonLogger.Msg("[ArcaneRuntime] Ogg probe restore hadTarget=" +
                                        ArcaneMusic.LastRestoreHadTarget +
                                        " ok=" + ArcaneMusic.LastRestoreSucceeded +
                                        " capturedAtPlay=" + (_capturedBgAtOgg ?? "none"));
                        if (!ArcaneMusic.LastRestoreHadTarget)
                        {
                            Fail("no captured native BGM to restore after Ogg StopBed (not a vacuous PASS)");
                            return;
                        }
                        if (!ArcaneMusic.LastRestoreSucceeded)
                        {
                            Fail("native BGM restore failed after Ogg StopBed");
                            return;
                        }

                        bool okWav = ArcaneMusic.PlayBed(ProbeWavKey, 0.1f, true, true);
                        MelonLogger.Msg("[ArcaneRuntime] Ogg probe WAV transition PlayBed ok=" + okWav +
                                        " path=" + _wavPath);
                        if (!okWav)
                        {
                            Fail("WAV transition PlayBed failed");
                            return;
                        }
                        _phase = 3;
                        _t0 = Time.realtimeSinceStartup;
                        break;

                    case 3: // WAV audible exact key
                        if (IsExactWavAudible())
                        {
                            _wavPlayingExact = true;
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe WAV PLAYING exact key=" +
                                            ArcaneMusic.CurrentKey + " fmt=" + ArcaneMusic.LastFormat);
                            ArcaneMusic.StopBed(0.1f, restorePrevious: true);
                            _phase = 4;
                            _t0 = Time.realtimeSinceStartup;
                        }
                        else if (elapsed > 12f)
                        {
                            Fail("timeout waiting for exact-key WAV audible after Ogg→WAV transition");
                        }
                        break;

                    case 4: // WAV stop + restore → PASS
                        if (ArcaneMusic.IsLoadPending) break;
                        if (ArcaneMusic.IsPlaying && elapsed < 5f) break;
                        if (ArcaneMusic.IsPlaying && elapsed >= 5f)
                        {
                            Fail("WAV bed still playing after StopBed");
                            return;
                        }

                        _wavRestoreOk = ArcaneMusic.LastRestoreHadTarget && ArcaneMusic.LastRestoreSucceeded;
                        if (!ArcaneMusic.LastRestoreHadTarget || !ArcaneMusic.LastRestoreSucceeded)
                        {
                            Fail("native BGM restore incomplete after WAV StopBed (hadTarget=" +
                                 ArcaneMusic.LastRestoreHadTarget + " ok=" + ArcaneMusic.LastRestoreSucceeded + ")");
                            return;
                        }

                        Pass();
                        break;
                }
            }
            catch (Exception ex)
            {
                Fail(ex.Message);
            }
        }

        static bool IsExactOggAudible()
        {
            if (!ArcaneMusic.IsPlaying) return false;
            if (!string.Equals(ArcaneMusic.CurrentKey, ProbeKey, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals(ArcaneMusic.LastFormat, "ogg", StringComparison.OrdinalIgnoreCase))
                return false;
            string path = ArcaneMusic.ActivePath;
            if (string.IsNullOrEmpty(path) || !ArcaneMusic.IsOggPath(path)) return false;
            // Path must be the preflight ogg (or at least same key file).
            if (!string.IsNullOrEmpty(_oggPath) &&
                !string.Equals(Path.GetFullPath(path), Path.GetFullPath(_oggPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                // Allow alternate search-root hit for same filename.
                if (!string.Equals(Path.GetFileName(path), Path.GetFileName(_oggPath),
                        StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return ArcaneMusic.ActiveSourceTime >= 0f;
        }

        static bool IsExactWavAudible()
        {
            if (!ArcaneMusic.IsPlaying) return false;
            if (!string.Equals(ArcaneMusic.CurrentKey, ProbeWavKey, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals(ArcaneMusic.LastFormat, "wav", StringComparison.OrdinalIgnoreCase))
                return false;
            string path = ArcaneMusic.ActivePath;
            return !string.IsNullOrEmpty(path) && ArcaneMusic.IsWavPath(path);
        }

        static void ObserveLoop()
        {
            if (!IsExactOggAudible()) return;
            float t = ArcaneMusic.ActiveSourceTime;
            if (t < 0f) return;
            if (t > _loopMaxTime + 0.02f)
            {
                _loopMaxTime = t;
                if (t > 0.35f) _loopSawIncrease = true;
            }
            // Wrap: time drops materially after we had advanced.
            if (_loopSawIncrease && t + 0.35f < _loopMaxTime && _loopMaxTime > 0.75f)
                _loopWrapped = true;
        }

        static void Pass()
        {
            if (!_oggPlayingExact || !_loopWrapped || !_oggRestoreOk || !_wavPlayingExact || !_wavRestoreOk)
            {
                Fail("internal PASS guard — incomplete evidence " +
                     "oggPlay=" + _oggPlayingExact +
                     " loop=" + _loopWrapped +
                     " oggRestore=" + _oggRestoreOk +
                     " wavPlay=" + _wavPlayingExact +
                     " wavRestore=" + _wavRestoreOk);
                return;
            }

            MelonLogger.Msg("[ArcaneRuntime] Ogg compat probe PASS — exact Ogg decode+play+loop+restore " +
                            "and Ogg→WAV transition+restore verified for keys " + ProbeKey + " / " + ProbeWavKey +
                            ".");
            Disarm();
        }

        static void Fail(string why)
        {
            MelonLogger.Warning("[ArcaneRuntime] Ogg compat probe FAIL — " + why);
            try { ArcaneMusic.StopBed(0f, restorePrevious: true); } catch { }
            Disarm();
        }

        static void Disarm()
        {
            _armed = false;
            _phase = 99;
            try
            {
                string game = MelonUtils.GameDirectory ?? "";
                foreach (var p in new[]
                         {
                             Path.Combine(game, "Mods", "ArcaneRuntime", ArmFileName),
                             Path.Combine(game, "UserData", "ArcaneRuntime", ArmFileName)
                         })
                {
                    if (File.Exists(p))
                    {
                        File.Delete(p);
                        MelonLogger.Msg("[ArcaneRuntime] Ogg probe disarmed (deleted " + p + ")");
                    }
                }
            }
            catch { }
        }
    }
}
