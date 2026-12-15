using System;
using System.IO;
using MelonLoader;
using UnityEngine;

namespace ArcaneRuntime
{
    /// <summary>
    /// Isolated Ogg Vorbis compatibility probe for Tale of Immortal / Il2Cpp.
    /// Arm by creating empty file: <c>Mods/ArcaneRuntime/enable_ogg_compat_probe.txt</c>
    /// (or <c>UserData/ArcaneRuntime/enable_ogg_compat_probe.txt</c>).
    /// Places a test bed as <c>Mods/ArcaneMusic/ogg_compat_probe.ogg</c> (see docs).
    /// Does not alter Dynasty production music. Disarms itself after one run attempt.
    /// </summary>
    internal static class ArcaneMusicOggCompatProbe
    {
        const string ArmFileName = "enable_ogg_compat_probe.txt";
        const string ProbeKey = "ogg_compat_probe";
        /// <summary>Optional WAV-only twin key for Ogg→WAV transition (not preferred over .ogg).</summary>
        const string ProbeWavKey = "ogg_compat_probe_wav";
        static bool _armed;
        static bool _started;
        static bool _playedOgg;
        static bool _playedWav;
        static float _t0;
        static int _phase; // 0 wait load, 1 playing ogg, 2 stop, 3 wav, 4 done

        public static void TryArmOnStart()
        {
            try
            {
                string game = MelonUtils.GameDirectory ?? "";
                string modsArm = Path.Combine(game, "Mods", "ArcaneRuntime", ArmFileName);
                string udArm = Path.Combine(game, "UserData", "ArcaneRuntime", ArmFileName);
                _armed = File.Exists(modsArm) || File.Exists(udArm);
                if (!_armed) return;
                MelonLogger.Msg("[ArcaneRuntime] Ogg compat probe ARMED — resolve " + ProbeKey +
                                ".ogg under ArcaneMusic/ or ArcaneRuntime/content/music/.");
                _t0 = Time.realtimeSinceStartup;
                _phase = 0;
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
                    case 0:
                        if (!_started)
                        {
                            _started = true;
                            bool ok = ArcaneMusic.PlayBed(ProbeKey, fadeOutSeconds: 0.2f, loop: true);
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe PlayBed accepted=" + ok +
                                            " path=" + (ArcaneMusic.ResolvePath(ProbeKey) ?? "null") +
                                            " pending=" + ArcaneMusic.IsLoadPending);
                            if (!ok)
                            {
                                Fail("PlayBed returned false (missing ogg/wav under ArcaneMusic/)");
                                return;
                            }
                        }
                        if (ArcaneMusic.IsPlaying)
                        {
                            _playedOgg = ArcaneMusic.IsOggPath(ArcaneMusic.ResolvePath(ProbeKey));
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe PLAYING key=" + ArcaneMusic.CurrentKey +
                                            " oggFile=" + _playedOgg + " t=" + elapsed.ToString("0.00"));
                            _phase = 1;
                            _t0 = Time.realtimeSinceStartup;
                        }
                        else if (elapsed > 15f)
                        {
                            Fail("timeout waiting for audible bed (async Ogg decode?)");
                        }
                        break;
                    case 1:
                        // Hold loop ~2s then stop
                        if (elapsed > 2f)
                        {
                            ArcaneMusic.StopBed(0.15f);
                            MelonLogger.Msg("[ArcaneRuntime] Ogg probe StopBed issued");
                            _phase = 2;
                            _t0 = Time.realtimeSinceStartup;
                        }
                        break;
                    case 2:
                        if (!ArcaneMusic.IsPlaying || elapsed > 3f)
                        {
                            string wavPath = ArcaneMusic.ResolvePath(ProbeWavKey);
                            if (!string.IsNullOrEmpty(wavPath) && ArcaneMusic.IsWavPath(wavPath))
                            {
                                bool ok = ArcaneMusic.PlayBed(ProbeWavKey, 0.1f, true);
                                _playedWav = ok;
                                MelonLogger.Msg("[ArcaneRuntime] Ogg probe WAV transition PlayBed ok=" + ok +
                                                " path=" + wavPath);
                                _phase = 3;
                                _t0 = Time.realtimeSinceStartup;
                            }
                            else
                            {
                                MelonLogger.Msg("[ArcaneRuntime] Ogg probe: no " + ProbeWavKey +
                                                ".wav — skipping WAV transition (Ogg-only PASS still valid).");
                                Pass();
                            }
                        }
                        break;
                    case 3:
                        if (ArcaneMusic.IsPlaying || elapsed > 8f)
                        {
                            if (!ArcaneMusic.IsPlaying && elapsed > 8f)
                            {
                                Fail("timeout waiting for WAV twin audible");
                                return;
                            }
                            if (ArcaneMusic.IsPlaying && elapsed > 1.2f)
                            {
                                ArcaneMusic.StopBed(0.1f);
                                Pass();
                            }
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                Fail(ex.Message);
            }
        }

        static void Pass()
        {
            MelonLogger.Msg("[ArcaneRuntime] Ogg compat probe PASS — playedOgg=" + _playedOgg +
                            " (Unity AudioType.OGGVORBIS path exercised if ogg was resolved).");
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
            _phase = 4;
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
