$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$gameRoot = "I:\SteamLibrary\steamapps\common\鬼谷八荒\"
$managed = Join-Path $gameRoot "MelonLoader\Managed\Assembly-CSharp.dll"
if (-not (Test-Path $managed)) { throw "Melon Managed missing: $managed" }

Write-Host "Building ArcaneRuntime..."
dotnet build .\ArcaneRuntime.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$dll = ".\bin\Release\ArcaneRuntime.dll"
if (-not (Test-Path $dll)) { throw "Missing $dll" }

# Live install = I: only (do not mirror to E:)
$mods = Join-Path $gameRoot "Mods"
if (-not (Test-Path $mods)) { throw "Missing Mods: $mods" }
$bak = Join-Path $mods ("ArcaneRuntime.dll.bak_before_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
if (Test-Path (Join-Path $mods "ArcaneRuntime.dll")) {
  Copy-Item (Join-Path $mods "ArcaneRuntime.dll") $bak -Force
  Write-Host "Bak: $bak"
}
Copy-Item $dll (Join-Path $mods "ArcaneRuntime.dll") -Force
Write-Host "Deployed ArcaneRuntime to $mods"

# Production packaging: never ship Ogg compat fixtures or probe arm files.
$rtRoot = Join-Path $mods "ArcaneRuntime"
foreach ($rel in @(
    "enable_ogg_compat_probe.txt",
    "content\music\ogg_compat_probe.ogg",
    "content\music\ogg_compat_probe_wav.wav"
)) {
  $p = Join-Path $rtRoot $rel
  if (Test-Path -LiteralPath $p) {
    Remove-Item -LiteralPath $p -Force
    Write-Host "Purged production non-ship: $rel"
  }
}
$udArm = Join-Path $gameRoot "UserData\ArcaneRuntime\enable_ogg_compat_probe.txt"
if (Test-Path -LiteralPath $udArm) {
  Remove-Item -LiteralPath $udArm -Force
  Write-Host "Purged UserData probe arm file"
}

Write-Host "Done."
