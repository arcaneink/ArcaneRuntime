# Changelog — Arcane Runtime

All notable changes to this Melon library are listed here.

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
