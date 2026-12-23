<#
Builds every mod and packs dist\PlateUp-Mods-v<Version>.zip:
  Mods\<each mod>\<mod>.dll, Mods\Harmony\ (HarmonyX + MonoMod + Mono.Cecil, needed by Restart Day
  and Theme Bonuses), plus README.txt and the "Install or Update PlateUp Mods.bat" updater at the top.
With -Publish it also creates GitHub release v<Version> with that zip (needs the gh CLI, logged in).

  .\tools\build-release.ps1 -Version 1.0.1
  .\tools\build-release.ps1 -Version 1.0.1 -Publish -Notes "Fixed the Hide bonuses label"
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$Publish,
    [string]$Notes = '',
    [string]$GameDir = "${env:ProgramFiles(x86)}\Steam\steamapps\common\PlateUp\PlateUp"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dotnet = "$env:ProgramFiles\dotnet\dotnet.exe"
$ownMods = 'MenuPrices', 'GrabberLock', 'ThemeBonuses', 'QuickPractice', 'ModManager'
$harmonyFiles = '0Harmony.dll', 'Mono.Cecil.dll', 'Mono.Cecil.Mdb.dll', 'Mono.Cecil.Pdb.dll', 'Mono.Cecil.Rocks.dll',
    'MonoMod.Backports.dll', 'MonoMod.Core.dll', 'MonoMod.Iced.dll', 'MonoMod.ILHelpers.dll',
    'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'System.ValueTuple.dll'
$gameMods = Join-Path $GameDir 'Mods'

# 1. Build (each build also copies its DLL into the game's Mods folder).
foreach ($mod in $ownMods) {
    Write-Host "Building $mod..." -ForegroundColor Cyan
    & $dotnet build (Join-Path $root "$mod\$mod.csproj") -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "$mod failed to build." }
}
# Menu Prices Board layout (live-reloadable, installed as Mods\MenuPrices\BoardLayout.live).
Write-Host 'Building MenuPricesBoard...' -ForegroundColor Cyan
& $dotnet build (Join-Path $root 'MenuPricesBoard\MenuPricesBoard.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'MenuPricesBoard failed to build.' }
$restartSrc = Join-Path $root 'RestartDay-src'
if (Test-Path $restartSrc) {
    Write-Host 'Building RestartDay...' -ForegroundColor Cyan
    & $dotnet build (Join-Path $restartSrc 'RestartDay') -c Release -nologo -v q "-p:HarmonyDll=$gameMods\PreferenceSystem\content\0Harmony.dll"
    if ($LASTEXITCODE -ne 0) { throw 'RestartDay failed to build.' }
}

# 2. Assemble.
$name = "PlateUp-Mods-v$Version"
$stage = Join-Path $root "dist\$name"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
foreach ($mod in $ownMods + 'RestartDay') {
    $dll = Join-Path $gameMods "$mod\$mod.dll"
    if (-not (Test-Path $dll)) { throw "Missing $dll" }
    New-Item -ItemType Directory -Force -Path "$stage\Mods\$mod" | Out-Null
    Copy-Item $dll "$stage\Mods\$mod\"
}
Copy-Item (Join-Path $gameMods 'MenuPrices\BoardLayout.live') "$stage\Mods\MenuPrices\"
Copy-Item "$PSScriptRoot\package\licenses\LICENSE-RestartDay.txt" "$stage\Mods\RestartDay\LICENSE.txt"

New-Item -ItemType Directory -Force -Path "$stage\Mods\Harmony" | Out-Null
foreach ($f in $harmonyFiles) { Copy-Item (Join-Path $gameMods "PreferenceSystem\content\$f") "$stage\Mods\Harmony\" }
Copy-Item "$PSScriptRoot\package\licenses\LICENSE-HarmonyX.txt", "$PSScriptRoot\package\licenses\LICENSE-MonoMod.txt" "$stage\Mods\Harmony\"

Copy-Item "$PSScriptRoot\package\README.txt" $stage
# One self-contained updater: launcher lines + the PowerShell script, CRLF line endings for cmd.
$bat = (Get-Content "$PSScriptRoot\package\bat-header.cmd" -Raw) + (Get-Content "$PSScriptRoot\package\update-mods.ps1" -Raw)
$bat = ($bat -replace "`r`n", "`n") -replace "`n", "`r`n"
[IO.File]::WriteAllText((Join-Path $stage 'Install or Update PlateUp Mods.bat'), $bat, (New-Object Text.UTF8Encoding $false))

$zip = Join-Path $root "dist\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$stage\*" -DestinationPath $zip
Write-Host "Packed $zip" -ForegroundColor Green

# 3. Publish.
if ($Publish) {
    if (-not $Notes) { $Notes = "PlateUp mods v$Version. Download $name.zip, extract it, close PlateUp and double-click 'Install or Update PlateUp Mods.bat'." }
    gh release create "v$Version" $zip --repo BrianMMagic/plateup-mods --title "v$Version" --notes $Notes
    if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
    Write-Host "Published v$Version" -ForegroundColor Green
}
