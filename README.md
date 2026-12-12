# Arcane Runtime v0.1.24

Lightweight shared Melon framework for Arcane content mods for **鬼谷八荒 / Tale of Immortal**. **Not a ModLib clone.**

- Repo: https://github.com/arcaneink/ArcaneRuntime  
- Releases: https://github.com/arcaneink/ArcaneRuntime/releases  
- Changelog: [CHANGELOG.md](CHANGELOG.md)  
- Login tip: native **`ArcaneTitleButtons`** bottom row (`Arcane Runtime x.y.z`) — works with or without Fouru ModLib. Click opens this page. Late Local/Workshop LoadDll also attaches via `TryAttachToOpenLogin`.
- **Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3849703695 (SoleID `4Vv0iN`). Cookbook: `ArcaneIngameModding\ModProject_4Vv0iN\WORKSHOP_RUNTIME.md`. Everyday Local: `Sync-LocalModExport.ps1 -SoleID 4Vv0iN`.
- **Drama art:** Runtime loads `Mods\ArcaneDramaArt\<key>.png|jpg` via `GetSpriteBigTex`. **No Arcane Drama Art Melon** (deprecated). No F7 / no M-map swaps.
- **Custom music:** `ArcaneMusic` plays looping beds (PCM `.wav`). Search: `Mods\ArcaneMusic\` → `Mods\ArcaneDynasty\content\music\` → `Mods\ArcaneDynasty\music\`. Fades out / restores game BGM. No third-party audio frameworks.
- **World-run guards:** Feedback `OnEndCall` null `subLogs` (0.1.15+). Martial Del equip-slot scrub was removed in **0.1.21** (Dao forge junk, not a vanilla Del rewrite).
- **Local Melon pack:** publish as `MOD_4Vv0iN.dll` with `modNamespace=MOD_4Vv0iN` and `MOD_4Vv0iN.ModMain` (GGBH late LoadDll).

**Standing rule:** new functionality → individual mods; reusable infrastructure → here. Keep this API small, versioned, and backward-compatible. Do not expand Runtime opportunistically. **Both drama backends must be verified in-game** before other narrative mods depend on this foundation.

## Public API

| Module | Responsibility |
|--------|----------------|
| `ArcaneDrama` | Illustrated dramas, choices, continuations (backend-opaque) |
| `ArcaneDramaSprites` | Disk sprite override for `GetSpriteBigTex` (`Mods\ArcaneDramaArt`) |
| `ArcaneMusic` | Custom looping BGM beds (`Mods\ArcaneMusic\<key>.wav`); fade out / restore game BGM |
| `ArcaneBattle` | Honor duel (`StartHonorDuel`); `ExemptTaoistTownLaw` soft-reflect for Taoist 6.5+ |
| `ArcaneCompat` | ModLib/Taoist detection + backend resolve |
| `ArcaneGame` | Save/NPC id, calendar, traits, grade |
| `ArcaneAssets` | Background key fallback; `ResolveGendered` / `ResolveGenderedPair` |
| `ArcaneStorage` | Versioned per-save path helper |

### ArcaneMusic (quick use)

```csharp
// Preferred for Dynasty: ship under content/music/ (Activate → Mods/ArcaneDynasty/content/music/)
// Also accepted: Mods/ArcaneMusic/<key>.wav  or  Mods/ArcaneDynasty/music/<key>.wav
ArcaneMusic.PlayBed("suqin_evening");           // fade out game BGM, loop custom
// … scene ends …
ArcaneMusic.StopBed();                          // stop bed, PlayBG previous game track
```

## Drama backends

1. **ModLib** (when `ModLib.Helper.DramaHelper` APIs are present) — uses OpenDrama2 / AsContinuation / IsDramaBusy / ModLib BattleEnd hold. Soft reflection; no compile-time ModLib reference.
2. **Native** — Dominion-style runtime clones (`884212xxx` from vanilla `610325`). Scoped BattleEnd hold **only after** ModLib is confirmed absent (settle window — ModLib patches lazily).

Judgment must not know which backend is active.

## ID reservation

| Band | Owner |
|------|-------|
| 884100000–884199999 | Arcane Dominion |
| 884210001 | Arcane World Builder preview |
| 884210501 | Judgment Pass Judgment option |
| **884212000–884212109** | **ArcaneRuntime native dramas** |

## Build

```powershell
.\Build.ps1
```

Requires a local Tale of Immortal + MelonLoader 0.5.4 install; `ArcaneRuntime.csproj` points at `MelonLoader\Managed`.

## Melon

`MelonPriority(-100)`. Consumers should declare `[assembly: MelonAdditionalDependencies("ArcaneRuntime")]` — no `Assembly.LoadFrom`.

## Credits

- **Fouru** — author of [Fouru's ModLib](https://github.com/4azuo/GuiGuBaHuang-ModLib) and [Taoist](https://github.com/4azuo/GuiGuBaHuang-Taoist). The **0.1.7** release incorporates his review: backend settle when ModLib APIs are missing, drop per-frame `PumpDramaQueue`, and hug `TitleModHelper` for the title tip. Optional ModLib drama backend / BattleEnd hold are his surfaces; ArcaneRuntime soft-reflects them and stays usable alone.
- Tale of Immortal / 鬼谷八荒 — game by GuGuGuGu Games.

See [CHANGELOG.md](CHANGELOG.md) for release history.
