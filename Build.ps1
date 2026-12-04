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

$roots = @(
  "E:\SteamLibrary\steamapps\common\鬼谷八荒",
  "I:\SteamLibrary\steamapps\common\鬼谷八荒"
)
foreach ($r in $roots) {
  $mods = Join-Path $r "Mods"
  if (-not (Test-Path $mods)) {
    Write-Host "Skip missing Mods: $r"
    continue
  }
  Copy-Item $dll (Join-Path $mods "ArcaneRuntime.dll") -Force
  Write-Host "Deployed ArcaneRuntime to $mods"
}

Write-Host "Done."
