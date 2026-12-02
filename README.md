# Arcane Runtime v0.1.6

Lightweight shared Melon framework for Arcane content mods for **鬼谷八荒 / Tale of Immortal**. **Not a ModLib clone.**

- Repo: https://github.com/arcaneink/ArcaneRuntime  
- Login tip: **Powered by Arcane Runtime** (bottom-right, under Support) opens this page. Placement uses resolution-independent screen-normalized coords (verified in-game).

**Standing rule:** new functionality → individual mods; reusable infrastructure → here. Keep this API small, versioned, and backward-compatible. Do not expand Runtime opportunistically. **Both drama backends must be verified in-game** before other narrative mods depend on this foundation.

## Public API

| Module | Responsibility |
|--------|----------------|
| `ArcaneDrama` | Illustrated dramas, choices, continuations (backend-opaque) |
| `ArcaneBattle` | Honor duel (`StartHonorDuel`); `ExemptTaoistTownLaw` soft-reflect for Taoist 6.5+ |
| `ArcaneCompat` | ModLib/Taoist detection + backend resolve |
| `ArcaneGame` | Save/NPC id, calendar, traits, grade |
| `ArcaneAssets` | Background key fallback |
| `ArcaneStorage` | Versioned per-save path helper |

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
