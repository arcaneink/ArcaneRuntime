# Changelog — Arcane Runtime

All notable changes to this Melon library are listed here.

## [0.1.29] — 2026-12-15

### Fixed
- `RestoreGameBg`: do not report success when `g.sounds` is null.
- Dispose locally created `UnityWebRequest` if handler setup / `SendWebRequest` fails before pending ownership.

## [0.1.28] — 2026-12-15

### Production finalization (Ogg primary)
- **Ogg Vorbis** is the primary Arcane music format; WAV remains legacy-only (no automatic Ogg→WAV fallback).
- Clip cache keyed by **canonical absolute asset path** (format-safe; no key-only collisions).
- Native BGM restore is honest: no captured track ⇒ `LastRestoreSucceeded=false` (no vacuous PASS); capture backfills from faded BG names when possible.
- Async Ogg load / cancel / dispose unchanged in spirit; failures fail closed.
- Production `Build.ps1` **does not** ship compat fixtures or `enable_ogg_compat_probe.txt` (purges live copies on deploy).
- Public `PlayBed` / `StopBed` API preserved. No third-party decoder.

## [0.1.27] — 2026-12-15

### Fixed
- Skip `ArcaneMusic.Abandon("title-or-login")` while the Ogg compat probe is running so Login/MainMenu scene load cannot abort decode/loop/WAV evidence mid-test.

## [0.1.26] — 2026-12-15

### Fixed (Ogg corrective review)
- Cancel superseded pending Ogg requests before cached-track playback.
- Safe WAV fallback when Ogg URI/decode/timeout fails and a matching `.wav` exists for the same key.
- Dispose completed Ogg requests without Abort; clear pending state on cancel/timeout.
- Fail-closed compat probe: exact-key Ogg decode+play, loop wraparound, native BGM restore, required Ogg→WAV twin transition + restore. No false PASS.

### Notes
- Public `PlayBed` / `StopBed` API unchanged. Dynasty production music not converted.
- Probe requires both `ogg_compat_probe.ogg` and `ogg_compat_probe_wav.wav`.

## [0.1.25] — 2026-12-15

### Added
- **`ArcaneMusic` Ogg Vorbis beds:** prefers `.ogg` then `.wav` under `Mods\ArcaneMusic\`, `Mods\ArcaneRuntime\content\music\`, Dynasty `content\music\`, Dynasty `music\`.
- Ogg decode via Unity `UnityWebRequestMultimedia.GetAudioClip` + `AudioType.OGGVORBIS`, pumped asynchronously on Melon `OnUpdate` (no main-thread sync wait; no third-party decoder).
- Opt-in compatibility probe: empty `Mods\ArcaneRuntime\enable_ogg_compat_probe.txt` + fixture `ogg_compat_probe.ogg` (optional `ogg_compat_probe_wav.wav` for Ogg→WAV transition). Logs `[ArcaneRuntime] Ogg compat probe PASS|FAIL`.
- Docs: `docs/OGG_VORBIS_COMPATIBILITY.md`.

### Changed
- WAV playback path unchanged. Existing `PlayBed` / `StopBed` / restore / volume / loop ownership preserved.

### Notes
- Live Ogg decode remains OWNER_SMOKE until the probe PASSes. Do not convert Dynasty production beds until then.

## [0.1.24] — 2026-12-12

### Changed
- **`ArcaneMusic` search paths:** also resolves Dynasty beds from `Mods\ArcaneDynasty\content\music\<key>.wav` (Activate payload) and `Mods\ArcaneDynasty\music\<key>.wav`, after the shared `Mods\ArcaneMusic\` folder.

## [0.1.23] — 2026-12-12

### Added
- **`ArcaneMusic`:** custom looping BGM beds from `Mods\ArcaneMusic\<key>.wav` (PCM WAV). `PlayBed` fades out the active game track, plays the bed under the player’s BG volume, and `StopBed` restores the previous game BGM. No Fatury / FlexiX / Phoenix dependency — Melon + native `SoundsMgr` / `ModTool.LoadWavInFile` only.

### Notes
- Content mods (e.g. Dynasty Su Qin Moments) own when to call Play/Stop. Runtime does not auto-cue scenes.

## [0.1.22] — 2026-12-12

### Changed
- **Login title credit is native-only:** new `ArcaneTitleButtons` draws a bottom-centered button row by cloning vanilla `btnPaperChange` (same layout idea as ModLib’s row). Title credit no longer calls `TitleModHelper.AddModButton`, so the tip still appears when Fouru ModLib is disabled or absent. When ModLib’s row is also present, Arcane sits slightly above it (`BottomShareAboveModLib`).

### Notes
- Feedback `OnEndCall` null-`subLogs` guard remains (0.1.15+). MartialDel scrub stays removed (0.1.21).

## [0.1.21] — 2026-12-08

### Removed
- **MartialDel equip-slot scrub** (`ArcaneMartialDelSlotGuard`). Owner: junk slots were Dao forge, not a vanilla Del rewrite. Leave vanilla Del alone.

## [0.1.16] — 2026-12-08

### Fixed
- **Martial delete leaves equip slots:** *(superseded / removed in 0.1.21)* Harmony on `UnitActionMartialDel.OnCreate` / `DelActionMartial`.

## [0.1.15] — 2026-12-08

### Fixed
- **Feedback `OnEndCall` NRE:** Prefix on `UnitActionFeedbackBase.OnEndCall` fills a null `subLogs` list before native (and CMP Social) run, so mid-WORLD_RUN feedback cannot stick `mIsRunning` from a null-ref. Installed once at MelonPriority −100 for all Arcane consumers.

## [0.1.13] — 2026-12-04

### Fixed
- Title credit with ModLib present: restore **`TitleModHelper.AddModButton`** (bottom row next to Taoist/Dao). Native DLC-tip clone was logging “ready” but sitting where players don’t look / off ultrawide. Retry AddModButton during late ModMain attach.

## [0.1.12] — 2026-12-04

### Fixed
- Title credit on Local/Workshop late LoadDll: `UILogin.Init` already ran, so the badge never appeared until a full login re-open. `TryAttachToOpenLogin` after ModMain start.

## [0.1.11] — 2026-12-04

### Added
- Official **`ArcaneRuntime.ModMain`** / **`MOD_4Vv0iN.ModMain`** so Local GGBH LoadDll starts Runtime after Melon `Core.Start`.
- Restored source for `ResolveGenderedPair` + `ExemptTaoistTownLaw` (were in 0.1.10 binary only).

### Notes
- Local pack: publish as `MOD_4Vv0iN.dll`, `modNamespace=MOD_4Vv0iN`. Re-Upload Workshop after Sync when publishing.

## [0.1.10] — 2026-12-02

### Added
- **Drama sprite loader** (`ArcaneDramaSprites`): Harmony Postfix on `SpriteTool.GetSpriteBigTex` serves `Mods\ArcaneDramaArt\<key>.png|jpg|…`. Content mods keep owning the files; no separate Arcane Drama Art Melon required.

### Removed (not ported from DramaArt Melon)
- F7 last-key probe
- Region Map / `UIMinMap` `ditu`/`ditubg` swaps

### Notes
- Disable/remove `Mods\ArcaneDramaArt.dll` after upgrading Runtime. Art folder path unchanged.
- Workshop Runtime item **3849703695** — re-Upload after Sync-LocalModExport.

## [0.1.9] — 2026-12-02

### Added
- `ArcaneAssets.ResolveGenderedPair(base, playerSex, npcSex)` → `{base}_{p}{n}` with `f`/`m` (sex **2** = female). Legacy `ResolveGendered` / `_f`/`_m` remain **male-victor** panels (NPC axis).

### Notes
- Workshop pack scaffold: `ArcaneIngameModding\ModProject_aRcRt01\` + `PROVEN_PUBLISHING_THROUGH_GAME.md`. Melon **0.1.9** SHA live build must be prepared before Upload.

## [0.1.8] — 2026-12-02

### Fixed
- Title credit with ModLib: use **`AddModButton`** (bottom row next to Taoist / Dao), not `AddCornerButton` (same slot as Support — looked “missing”). Fouru’s API advice was right; we picked the wrong helper.

## [0.1.7] — 2026-12-02

Hardening from a review by **Fouru** ([Fouru's ModLib](https://github.com/4azuo/GuiGuBaHuang-ModLib) / [Taoist](https://github.com/4azuo/GuiGuBaHuang-Taoist)). Credit for catching these before they bit other installs.

### Fixed
- **Backend resolve:** if `ModLib.dll` is loaded but drama APIs are missing (ModLib older than ~2.3.10), fall back to **Native** after the settle window. Previously `Resolved` stayed false and `ScanAssemblies` ran every frame forever.
- **Pump:** stop calling `DramaHelper.PumpDramaQueue` every Melon `OnUpdate`. ModLib already pumps (~500 ms) and runs `UpdateBattleHold`; the extra invoke was wasted reflection.
- **Title credit paths:** probe dump is read only from `UserData/ArcaneUiProbe/latest.json` relative to the launched game — removed hardcoded `I:\` / `E:\` Steam paths from release builds.

### Changed
- **Title credit + ModLib:** when ModLib is present, use soft-reflected `TitleModHelper.AddCornerButton` so the tip sits in ModLib’s bottom-right chrome instead of overlapping the mod button row. Native DLC-tip clone remains the fallback without ModLib.
- **Native BattleEnd hold:** allowed whenever the chosen backend is Native (including “old ModLib, no drama APIs”).

## [0.1.6] — 2026-12-02

### Added
- `ArcaneBattle.ExemptTaoistTownLaw()` — soft-reflects Taoist 6.5+ `BattleEvent.TownLawExempt` before mod-started fights.
- `StartHonorDuel` sets the exempt flag automatically so town/sect guards do not join Judgment rematches.

## [0.1.5] — 2026-12-02

### Added
- Login **Powered by Arcane Runtime** tip (screen-normalized placement under Support).
- Click opens this repository.

### Notes
- Dual drama backends (ModLib when compatible APIs exist, else Native).
- In-game dual-backend smoke still recommended before new narrative mods depend on Runtime.
