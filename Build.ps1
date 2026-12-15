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

# Optional Ogg compat fixtures (does not arm the probe — create enable_ogg_compat_probe.txt to run).
$rtMusic = Join-Path $mods "ArcaneRuntime\content\music"
New-Item -ItemType Directory -Force -Path $rtMusic | Out-Null
foreach ($name in @("ogg_compat_probe.ogg", "ogg_compat_probe_wav.wav")) {
  $fixture = Join-Path $PSScriptRoot "content\music\$name"
  if (Test-Path -LiteralPath $fixture) {
    Copy-Item -LiteralPath $fixture -Destination (Join-Path $rtMusic $name) -Force
    Write-Host "Deployed compat fixture $name → $rtMusic"
  }
}

Write-Host "Done."
