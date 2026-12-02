$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# Live game install is I: only. Do not mirror to E: (legacy deposit/workspace).
$gameRoot = "I:\SteamLibrary\steamapps\common\鬼谷八荒\"
$managed = Join-Path $gameRoot "MelonLoader\Managed\Assembly-CSharp.dll"
if (-not (Test-Path $managed)) { throw "Melon Managed missing: $managed" }

Write-Host "Building ArcaneRuntime..."
dotnet build .\ArcaneRuntime.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$dll = ".\bin\Release\ArcaneRuntime.dll"
if (-not (Test-Path $dll)) { throw "Missing $dll" }

$mods = Join-Path $gameRoot "Mods"
if (-not (Test-Path $mods)) { throw "Missing Mods: $mods" }
Copy-Item $dll (Join-Path $mods "ArcaneRuntime.dll") -Force
Write-Host "Deployed ArcaneRuntime to $mods"
Write-Host "Done."
