# Ogg Vorbis — production policy (Arcane Runtime 0.1.28+)

Ogg Vorbis compatibility on Tale of Immortal IL2CPP is **accepted** (owner live smoke 2026-12-15, Runtime 0.1.27 probe PASS).

## Policy

| Rule | Detail |
|---|---|
| Primary format | **Ogg Vorbis** for all future Arcane music beds |
| Legacy | WAV still loads via `PlayBed` when only `.wav` exists |
| No dual-ship | Do **not** distribute both `.ogg` and `.wav` for the same key |
| No Ogg→WAV fallback | Ogg decode failure fails closed |
| Decoder | Unity `UnityWebRequestMultimedia.GetAudioClip` + `AudioType.OGGVORBIS` only |
| Cache | Canonical absolute **file path** (not logical key) |
| Restore | `LastRestoreSucceeded` requires a captured native BG; vacuous skip is **not** success |
| Packaging | Compat fixtures / `enable_ogg_compat_probe.txt` are **not** production artifacts |

## Public API (unchanged)

```csharp
ArcaneMusic.PlayBed("suqin_evening"); // prefers .ogg then .wav
ArcaneMusic.StopBed();
```

Search roots: `Mods\ArcaneMusic\` → `Mods\ArcaneRuntime\content\music\` → Dynasty `content\music\` → Dynasty `music\`.

## Async / cancellation

- Ogg decode is queued and pumped on Melon `OnUpdate` (no main-thread sync wait).
- Pending requests are aborted+disposed on supersede, `StopBed`, `Abandon`, or timeout; completed requests are disposed without Abort.

## Dynasty migration

After Runtime **0.1.28** GPT approval: convert Dynasty production beds to Ogg Vorbis q5; keep original WAV masters in the development archive only (not player distribution).
