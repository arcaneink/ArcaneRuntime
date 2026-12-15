# Ogg Vorbis compatibility (Arcane Runtime 0.1.26)

## Static evidence (Tale of Immortal IL2CPP)

Atlas: `GAME_MECHANICS/SYSTEM_ATLAS.md` → `16_audio_fx`. Il2Cpp dump confirms Unity surfaces:

| Surface | Status |
|---|---|
| `UnityEngine.AudioType.OGGVORBIS` = 14 | Present (`dump.cs` / Melon Managed `UnityEngine.AudioModule`) |
| `UnityWebRequestMultimedia.GetAudioClip(uri, AudioType)` | Present (`UnityEngine.UnityWebRequestAudioModule`) |
| `DownloadHandlerAudioClip` | Present |
| Local `file:///` URI | Used by this loader (absolute path → URI) |
| Sync `UnityWebRequest.SendWebRequest` wait | **Unsafe** on main thread — loads must span frames via Melon `OnUpdate` |

Prefer Unity's decoder. No third-party Ogg library in Runtime.

**Live playback** (decode + loop wrap + restore + cross-format) remains OWNER_SMOKE until the opt-in probe logs `PASS` on a disposable boot.

## Playback API

Unchanged for callers:

```csharp
ArcaneMusic.PlayBed("suqin_evening"); // resolves .ogg then .wav
ArcaneMusic.StopBed();
```

Format is auto-detected from the resolved file extension. If Ogg decode fails and a matching `.wav` exists for the same key, Runtime falls back to WAV. WAV↔Ogg transitions use the same fade/restore ownership as WAV-only beds.

Pending Ogg requests are cancelled before cached-track playback, StopBed, superseding PlayBed, or WAV fallback. Completed requests are disposed without Abort.

## Owner compatibility probe (fail-closed)

1. Deploy Runtime **0.1.26+** to `Mods\ArcaneRuntime.dll`.
2. Ensure fixtures (Build.ps1 copies them):
   - `Mods\ArcaneRuntime\content\music\ogg_compat_probe.ogg`
   - `Mods\ArcaneRuntime\content\music\ogg_compat_probe_wav.wav`
3. Create empty `Mods\ArcaneRuntime\enable_ogg_compat_probe.txt`.
4. Boot to title (BGM playing preferred so restore has a target); watch Melon log.
5. Arm file is deleted automatically after one attempt.

**PASS requires all of:**

- Exact key `ogg_compat_probe` audible with `LastFormat=ogg` (WAV fallback for this key = **FAIL**)
- `AudioSource.loop` true and observed **time wraparound**
- `StopBed` → native BGM restore succeeded (`LastRestoreSucceeded`)
- Exact key `ogg_compat_probe_wav` audible as WAV after Ogg stop
- Second restore after WAV `StopBed` succeeded

Anything else logs `Ogg compat probe FAIL` — no soft PASS.

## Production migration

Do **not** convert Dynasty shipped beds until this probe PASSes on a disposable boot. Dynasty music architecture stays unchanged until a separate approved PR.

## Backward compatibility

WAV-only installs keep working. Missing Ogg falls through to WAV. Missing both fails closed with a warning.
