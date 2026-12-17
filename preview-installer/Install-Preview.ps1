param(
    [Parameter(Mandatory=$true)][ValidateSet('JohnLook','TempoMenu')][string]$Product,
    [switch]$Restore,
    [string]$GamePath
)
$ErrorActionPreference = 'Stop'

function Select-GameFolder {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object Windows.Forms.FolderBrowserDialog
    $dialog.Description = 'Select the folder containing RDR2.exe.'
    $dialog.ShowNewFolderButton = $false
    try {
        if ($dialog.ShowDialog() -ne [Windows.Forms.DialogResult]::OK) { throw 'Cancelled.' }
        $dialog.SelectedPath
    } finally { $dialog.Dispose() }
}

function Get-Digest([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
    return ''
}

function Copy-Verified([string]$Source, [string]$Target, [string]$Hash) {
    if ((Get-Digest $Source) -ne $Hash) { throw "Unexpected SHA-256: $Source" }
    $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Target)
    Copy-Item -LiteralPath $Source -Destination $Target -Force
    if ((Get-Digest $Target) -ne $Hash) { throw "Copy did not verify: $Target" }
}

function Update-GameplayIni([string]$InputPath, [string]$OutputPath) {
    $contents = [IO.File]::ReadAllText($InputPath)
    $section = [regex]'(?im)^\[Gameplay\][ \t]*\r?\n(?<body>[\s\S]*?)(?=^\[|\z)'
    $matches = $section.Matches($contents)
    if ($matches.Count -ne 1) { throw 'Expected one [Gameplay] section in scripts\RDR2Coop.ini.' }
    $body = $matches[0].Groups['body']
    $updated = [regex]::Replace($body.Value, '(?im)^[ \t]*(RealtimeAbilities|LiveSessionMenu|HostPauseForAll)[ \t]*=[^\r\n]*\r?\n?', '')
    $newline = if ($contents.Contains("`r`n")) { "`r`n" } else { "`n" }
    # Keep native pause controls as the easy-install default until the replacement menu supports controllers.
    $updated = $updated.TrimEnd("`r", "`n") + $newline +
        (@('RealtimeAbilities=Yes','LiveSessionMenu=No','HostPauseForAll=No') -join $newline) + $newline + $newline
    $result = $contents.Substring(0,$body.Index) + $updated + $contents.Substring($body.Index + $body.Length)
    [IO.File]::WriteAllText($OutputPath,$result,[Text.UTF8Encoding]::new($false))
}

function Restore-Entries($Entries, [string]$Backup, [bool]$CheckInstalled) {
    if ($CheckInstalled) {
        foreach ($entry in $Entries) {
            if ((Get-Digest $entry.Target) -ne $entry.NewHash) {
                throw "This file changed since installation: $($entry.Target). Your backup is in $Backup."
            }
        }
    }
    foreach ($entry in $Entries) {
        if ($entry.OldHash -and (Get-Digest $entry.Backup) -ne $entry.OldHash) { throw "Backup verification failed: $($entry.Backup)" }
    }
    foreach ($entry in $Entries) {
        if ((Get-Digest $entry.Target) -eq $entry.OldHash) { continue }
        if ($entry.OldHash) {
            Copy-Verified -Source $entry.Backup -Target $entry.Target -Hash $entry.OldHash
        } elseif (Test-Path -LiteralPath $entry.Target -PathType Leaf) {
            Remove-Item -LiteralPath $entry.Target
        }
    }
}

if (Get-Process RDR2,PlayRDR2,ModManager.UI -ErrorAction SilentlyContinue) { throw 'Close RDR2 and Lenny Mod Loader, then retry.' }
if (-not $GamePath) { $GamePath = Select-GameFolder }
$game = (Resolve-Path -LiteralPath $GamePath).Path
if (-not (Test-Path -LiteralPath (Join-Path $game 'RDR2.exe') -PathType Leaf)) { throw "RDR2.exe was not found in $game" }
$sha = [Security.Cryptography.SHA256]::Create()
try { $key = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($game.ToLowerInvariant()))).Replace('-','') } finally { $sha.Dispose() }
$state = Join-Path $env:LOCALAPPDATA "RDR2-Preview-Backups\$Product\$key"
$active = Join-Path $state 'active.json'

if ($Restore) {
    if (-not (Test-Path -LiteralPath $active -PathType Leaf)) { throw 'There is no active Easy Install backup for this game folder.' }
    $manifest = Get-Content -LiteralPath $active -Raw | ConvertFrom-Json
    Restore-Entries -Entries $manifest.Entries -Backup $manifest.Backup -CheckInstalled (-not $manifest.Incomplete)
    Remove-Item -LiteralPath $active
    Write-Host "Restored $Product. Backup retained at $($manifest.Backup)."
    return
}

if (Test-Path -LiteralPath $active -PathType Leaf) { throw 'An Easy Install backup already exists for this preview. Run Restore Previous first.' }
$mod = Join-Path $game 'RDR2Coop\RDR2Coop.dll'
if (-not (Get-Digest $mod) -or -not (Get-Digest (Join-Path $game 'RDR2Coop.asi'))) { throw 'Install the full upstream RDR2 Co-op .NET 9 edition first.' }
$backup = Join-Path $state ((Get-Date -Format 'yyyyMMdd-HHmmssfff') + '-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $backup

if ($Product -eq 'JohnLook') {
    $paths = [ordered]@{'RDR2Coop\JohnLook.dll' = (Join-Path $PSScriptRoot 'JohnLook.dll')}
} else {
    $generatedIni = Join-Path $backup 'preview.ini'
    Update-GameplayIni -InputPath (Join-Path $game 'scripts\RDR2Coop.ini') -OutputPath $generatedIni
    $paths = [ordered]@{
        'RDR2Coop\RDR2Coop.dll' = (Join-Path $PSScriptRoot 'RDR2Coop.dll')
        'scripts\RDR2Coop.ini' = $generatedIni
    }
    $legacy = 'lml\replace\data_0\data\playerspecialabilities.ymt'
    $legacyPath = Join-Path $game $legacy
    $known = @(
        '2F410CDEBC71776C67B3C937E308E679E772065F7C3D85ABA41B7C4FEA0D2716',
        'D114863CA4AB94E46D83EDE6B233C5B5DB247C3F4F5BC5625DBA69E76E53B56D'
    )
    $lml = Join-Path $game 'lml'
    if (Test-Path -LiteralPath $lml -PathType Container) {
        foreach ($override in (Get-ChildItem -LiteralPath $lml -Recurse -File -Filter 'playerspecialabilities.ymt')) {
            if ($override.FullName -ne $legacyPath -or (Get-Digest $override.FullName) -notin $known) {
                throw "Another mod supplies ability data: $($override.FullName). Review its Lenny profile before using this preview."
            }
            $paths[$legacy] = $null
        }
    }
}

$entries = @(foreach ($path in $paths.Keys) {
    $target = Join-Path $game $path
    $source = $paths[$path]
    $newHash = if ($source) { Get-Digest $source } else { '' }
    if ($source -and -not $newHash) { throw "Extract the entire release ZIP first. Missing: $source" }
    $oldHash = Get-Digest $target
    $saved = Join-Path $backup ('original-' + (Split-Path -Leaf $target))
    if ($oldHash) { Copy-Verified -Source $target -Target $saved -Hash $oldHash }
    [pscustomobject]@{Target=$target;Source=$source;Backup=$saved;OldHash=$oldHash;NewHash=$newHash}
})
$manifest = [pscustomobject]@{Backup=$backup;Entries=$entries;Incomplete=$true}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $active -Encoding UTF8
try {
    foreach ($entry in $entries) {
        if ($entry.Source) {
            Copy-Verified -Source $entry.Source -Target $entry.Target -Hash $entry.NewHash
        } elseif ($entry.OldHash) {
            if ((Get-Digest $entry.Target) -ne $entry.OldHash) { throw "Ability data changed during installation: $($entry.Target)" }
            Remove-Item -LiteralPath $entry.Target
        }
    }
    $manifest.Incomplete = $false
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $active -Encoding UTF8
} catch {
    $installError = $_
    try {
        Restore-Entries -Entries $entries -Backup $backup -CheckInstalled $false
        Remove-Item -LiteralPath $active
    } catch { throw "Installation failed: $installError. Automatic restore failed: $_. Backup: $backup" }
    throw "Installation failed and original files were restored: $installError"
}
Write-Host "Installed $Product for Story Mode. Backup: $backup"
