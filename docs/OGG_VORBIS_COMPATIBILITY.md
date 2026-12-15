# Ogg Vorbis compatibility (Arcane Runtime 0.1.25)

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

**Live playback** (decode + loop + restore) remains OWNER_SMOKE until the opt-in probe logs `PASS` on a disposable boot.

## Playback API

Unchanged for callers:

```csharp
ArcaneMusic.PlayBed("suqin_evening"); // resolves .ogg then .wav
ArcaneMusic.StopBed();
```

Format is auto-detected from the resolved file extension. WAV↔Ogg transitions use the same fade/restore ownership as WAV-only beds.

## Owner compatibility probe

1. Deploy Runtime **0.1.25+** to `Mods\ArcaneRuntime.dll`.
2. Place `ogg_compat_probe.ogg` under `Mods\ArcaneMusic\` **or** `Mods\ArcaneRuntime\content\music\` (Build.ps1 can copy the repo fixture).
3. Optional WAV twin: `ogg_compat_probe_wav.wav` in the same search roots (Ogg→WAV transition).
4. Create empty `Mods\ArcaneRuntime\enable_ogg_compat_probe.txt`.
5. Boot to title; watch Melon log for `[ArcaneRuntime] Ogg compat probe PASS` / `FAIL`.
6. Arm file is deleted automatically after one attempt.

PASS criteria: Ogg clip loads async, loop plays, StopBed restores prior game BGM, optional WAV twin plays after Ogg stop.

## Production migration

Do **not** convert Dynasty shipped beds until this probe PASSes on a disposable boot. Dynasty music architecture stays unchanged until a separate approved PR.

## Backward compatibility

WAV-only installs keep working. Missing Ogg falls through to WAV. Missing both fails closed with a warning.
