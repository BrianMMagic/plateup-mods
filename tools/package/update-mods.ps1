# Installs or updates the mods from https://github.com/BrianMMagic/plateup-mods into PlateUp's Mods folder.
# Source of the updater. tools\build-release.ps1 appends it to "Install or Update PlateUp Mods.bat", so
# players get one file that also works when double-clicked straight from inside the zip.
$ErrorActionPreference = 'Stop'
# Folder of the .bat (it sets PUM_SELF), or of this script when run on its own.
$ScriptDir = if ($env:PUM_SELF) { Split-Path $env:PUM_SELF } elseif ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$Repo = 'BrianMMagic/plateup-mods'
$AppId = '1599600'

function Say($text, $colour = 'Gray') { Write-Host $text -ForegroundColor $colour }

function Find-PlateUp {
    $libraries = New-Object System.Collections.Generic.List[string]
    $steam = $null
    try { $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath } catch {}
    if ($steam) {
        $libraries.Add($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libraries.Add(($m.Groups[1].Value -replace '\\\\', '\'))
            }
        }
    }
    $libraries.Add("${env:ProgramFiles(x86)}\Steam")
    foreach ($lib in $libraries) {
        $dir = Join-Path $lib 'steamapps\common\PlateUp\PlateUp'
        if (Test-Path (Join-Path $dir 'PlateUp.exe')) { return (Resolve-Path $dir).Path }
    }
    return $null
}

try {
    Say "PlateUp mods updater ($Repo)" 'Cyan'

    if (Get-Process -Name PlateUp -ErrorAction SilentlyContinue) {
        Say 'PlateUp is running. Close it first, then run this again.' 'Yellow'
        exit 1
    }

    $game = Find-PlateUp
    if (-not $game) {
        Say "Couldn't find PlateUp automatically."
        $game = (Read-Host 'Paste the folder that contains PlateUp.exe').Trim('"', ' ')
        if (-not (Test-Path (Join-Path $game 'PlateUp.exe'))) { throw "PlateUp.exe not found in '$game'." }
    }
    Say "PlateUp folder: $game"

    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $headers = @{ 'User-Agent' = 'plateup-mods-updater' }
    $release = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/latest" -Headers $headers
    $asset = $release.assets | Where-Object { $_.name -like 'PlateUp-Mods-*.zip' } | Select-Object -First 1
    if (-not $asset) { throw "The latest release ($($release.tag_name)) has no PlateUp-Mods zip." }

    $versionFile = Join-Path $ScriptDir 'installed-version.txt'
    $installed = if (Test-Path $versionFile) { (Get-Content $versionFile -Raw).Trim() } else { '' }
    if ($installed -eq $release.tag_name -and (Test-Path (Join-Path $game 'Mods\MenuPrices'))) {
        Say "Already up to date ($installed)." 'Green'
        exit 0
    }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ("plateup-mods-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    try {
        $zip = Join-Path $temp $asset.name
        Say "Downloading $($release.tag_name)..."
        Invoke-WebRequest $asset.browser_download_url -OutFile $zip -Headers $headers -UseBasicParsing
        Expand-Archive $zip -DestinationPath (Join-Path $temp 'x')
        $source = Join-Path $temp 'x\Mods'
        if (-not (Test-Path $source)) { throw 'The download has no Mods folder.' }

        $mods = Join-Path $game 'Mods'
        New-Item -ItemType Directory -Force -Path $mods | Out-Null
        foreach ($file in Get-ChildItem $source -Recurse -File) {
            $relative = $file.FullName.Substring($source.Length + 1)
            $target = Join-Path $mods $relative
            New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
            # A mod switched off in Mod Manager has X.dll.off instead of X.dll: keep it off.
            if ($file.Extension -eq '.dll' -and (Test-Path "$target.off") -and -not (Test-Path $target)) {
                $target = "$target.off"
            }
            Copy-Item $file.FullName $target -Force
        }
        Set-Content $versionFile $release.tag_name -ErrorAction SilentlyContinue
        Say "Installed $($release.tag_name) into $mods" 'Green'
        Say 'Start PlateUp to use them.'
    }
    finally {
        Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
catch {
    Say "Update failed: $($_.Exception.Message)" 'Red'
    exit 1
}
