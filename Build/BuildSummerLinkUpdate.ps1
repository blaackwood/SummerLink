$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$release = Join-Path $root 'Build\Release'
$launcher = Join-Path $release 'MSC-Coop-Launcher.exe'
$updater = Join-Path $release 'SummerLinkUpdater.exe'
$plugin = Join-Path $root 'Build\Plugin\MscCoop.dll'
$protocol = Join-Path $root 'Build\Plugin\MscCoop.Protocol.dll'
$zipPath = Join-Path $release 'SummerLink-update.zip'
$stage = Join-Path $env:TEMP ('SummerLink-Update-Package-' + [Guid]::NewGuid().ToString('N'))

$files = @(
    @{ Source = $launcher; Relative = 'Launcher\MSC-Coop-Launcher.exe'; Manifest = 'Launcher/MSC-Coop-Launcher.exe' },
    @{ Source = $plugin; Relative = 'Mods\MscCoop.dll'; Manifest = 'Mods/MscCoop.dll' },
    @{ Source = $protocol; Relative = 'Mods\References\MscCoop.Protocol.dll'; Manifest = 'Mods/References/MscCoop.Protocol.dll' }
)

try {
    foreach ($file in $files) {
        if (-not (Test-Path -LiteralPath $file.Source -PathType Leaf)) {
            throw "Required update file is missing: $($file.Source)"
        }
    }
    if (-not (Test-Path -LiteralPath $updater -PathType Leaf)) {
        throw "Update verifier is missing: $updater"
    }

    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    $manifestLines = @()
    foreach ($file in $files) {
        $destination = Join-Path $stage $file.Relative
        $directory = Split-Path -Parent $destination
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
        Copy-Item -LiteralPath $file.Source -Destination $destination -Force
        $hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
        $manifestLines += "$hash  $($file.Manifest)"
    }

    [System.IO.File]::WriteAllLines(
        (Join-Path $stage 'manifest.sha256'),
        $manifestLines,
        (New-Object System.Text.UTF8Encoding($false))
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $stage,
        $zipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    Add-Type -AssemblyName System.Drawing
    $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($launcher)
    if ($null -eq $icon) { throw 'Launcher executable has no native Windows icon.' }
    $iconBitmap = $icon.ToBitmap()
    try {
        if ($iconBitmap.GetPixel(0, 0).A -ne 0 -or $iconBitmap.GetPixel($iconBitmap.Width - 1, $iconBitmap.Height - 1).A -ne 0) {
            throw 'Launcher icon corners are not transparent; a visible border may be present.'
        }
    }
    finally { $iconBitmap.Dispose(); $icon.Dispose() }
    $launcherAssembly = [Reflection.Assembly]::LoadFile($launcher)
    $launcherType = $launcherAssembly.GetType('MscCoop.Launcher.LauncherForm', $true)
    $versionField = $launcherType.GetField('Version', [Reflection.BindingFlags]'Static,NonPublic')
    if ($null -eq $versionField -or $versionField.GetRawConstantValue() -ne '0.2.38') {
        throw 'Update launcher version is not 0.2.38.'
    }

    $modSourcePath = Join-Path $root 'Plugin\MscCoopMod.cs'
    if (-not (Test-Path -LiteralPath $modSourcePath -PathType Leaf)) { throw 'Multiplayer mod source is missing.' }
    $modSource = Get-Content -LiteralPath $modSourcePath -Raw
    if ($modSource -match 'Input\.GetKeyDown\s*\(\s*KeyCode\.F8\s*\)') {
        throw 'The obsolete F8 diagnostics hotkey is still enabled.'
    }
    if ($modSource -match 'F8:\s*show/hide diagnostics') {
        throw 'The obsolete F8 diagnostics hotkey is still advertised.'
    }
    Write-Output 'F8_DIAGNOSTICS_HOTKEY_DISABLED=PASS'

    $menuSourcePath = Join-Path $root 'Plugin\InGameMenu.cs'
    if (-not (Test-Path -LiteralPath $menuSourcePath -PathType Leaf)) { throw 'In-game multiplayer menu source is missing.' }
    $menuSource = Get-Content -LiteralPath $menuSourcePath -Raw
    if ($menuSource -notmatch 'private int _lobbyPlayerLimit\s*=\s*4;' -or
        $menuSource -notmatch 'Action<int> createLobby' -or
        $menuSource -notmatch '"LOBBY SIZE"' -or
        $menuSource -notmatch '"CREATE LOBBY \("\s*\+' -or
        $menuSource -notmatch '_lobbyPlayerLimit\s*=\s*Math\.Max\(2,' -or
        $menuSource -notmatch '_lobbyPlayerLimit\s*=\s*Math\.Min\(200,' -or
        $menuSource -notmatch '_lobbyCreateFeedback\s*=\s*"LOBBY REQUESTED: "' -or
        $menuSource -notmatch 'float detailsY = infoY;' -or
        $menuSource -notmatch 'if \(showLobbyCreateFeedback\)' -or
        $menuSource -notmatch '_lobbyCreateFeedback,\s*_lobbyFeedbackStyle') {
        throw 'The in-game lobby-size selector, dynamic create button, or visible creation confirmation is missing or incomplete.'
    }
    if ($modSource -notmatch 'LauncherBridge\.BuildCreateLobbyCommand\(playerLimit\)') {
        throw 'The in-game menu player limit is not forwarded to the lobby creation command.'
    }
    Write-Output 'IN_GAME_MENU_PLAYER_LIMIT=PASS (button shows selected count; confirmation renders with active lobby)'

    $cleanupMethod = $launcherType.GetMethod('CleanupObsoleteApplicationIcons', [Reflection.BindingFlags]'Static,NonPublic')
    if ($null -eq $cleanupMethod) { throw 'Launcher icon cleanup method is missing.' }
    $cleanupTestRoot = Join-Path $env:TEMP ('SummerLink-IconCleanupTest-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $cleanupTestRoot -Force | Out-Null
    try {
        $currentTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.38.ico'
        $oldTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.34.ico'
        $abandonedTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.33.ico.new'
        $unrelatedTestFile = Join-Path $cleanupTestRoot 'keep-me.txt'
        foreach ($testFile in @($currentTestIcon, $oldTestIcon, $abandonedTestIcon, $unrelatedTestFile)) {
            [System.IO.File]::WriteAllText($testFile, 'self-test')
        }
        [object[]]$cleanupArguments = @([string]$cleanupTestRoot, [string]$currentTestIcon)
        $cleanupMethod.Invoke($null, $cleanupArguments)
        if (-not (Test-Path -LiteralPath $currentTestIcon)) { throw 'Icon cleanup removed the current version icon.' }
        if (Test-Path -LiteralPath $oldTestIcon) { throw 'Icon cleanup kept an obsolete version icon.' }
        if (Test-Path -LiteralPath $abandonedTestIcon) { throw 'Icon cleanup kept an abandoned temporary icon.' }
        if (-not (Test-Path -LiteralPath $unrelatedTestFile)) { throw 'Icon cleanup removed an unrelated file.' }
        Write-Output 'VERSIONED_ICON_CLEANUP=PASS (old icons removed; current and unrelated files preserved)'
    }
    finally {
        if (Test-Path -LiteralPath $cleanupTestRoot) {
            Remove-Item -LiteralPath $cleanupTestRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    $migrationMethod = $launcherType.GetMethod('MigrateShortcut', [Reflection.BindingFlags]'Static,NonPublic')
    if ($null -eq $migrationMethod) { throw 'Launcher shortcut migration method is missing.' }
    $migrationTestRoot = Join-Path $env:TEMP ('SummerLink-ShortcutMigrationTest-' + [Guid]::NewGuid().ToString('N'))
    $oldShortcutFolder = Join-Path $migrationTestRoot 'OldStartMenu'
    $newShortcutFolder = Join-Path $migrationTestRoot 'SummerLink'
    New-Item -ItemType Directory -Path $oldShortcutFolder -Force | Out-Null
    New-Item -ItemType Directory -Path $newShortcutFolder -Force | Out-Null
    try {
        $testLauncher = Join-Path $migrationTestRoot 'SummerLink-test.exe'
        $otherTarget = Join-Path $migrationTestRoot 'unrelated.exe'
        [System.IO.File]::WriteAllText($testLauncher, 'test-launcher')
        [System.IO.File]::WriteAllText($otherTarget, 'other-app')
        $legacyShortcut = Join-Path $oldShortcutFolder 'MSC Coop Launcher.lnk'
        $newShortcut = Join-Path $newShortcutFolder 'SummerLink Launcher.lnk'
        $shell = New-Object -ComObject WScript.Shell
        try {
            $legacy = $shell.CreateShortcut($legacyShortcut)
            $legacy.TargetPath = $testLauncher
            $legacy.Save()
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($legacy)
        }
        finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }

        [object[]]$migrationArguments = @(
            [string]$legacyShortcut, [string]$newShortcut, [string]$testLauncher,
            [string](Join-Path $migrationTestRoot 'SummerLink-icon-0.2.38.ico'), [string]'SummerLink Launcher'
        )
        $migrated = [bool]$migrationMethod.Invoke($null, $migrationArguments)
        if (-not $migrated) { throw 'Shortcut migration returned failure.' }
        if (-not (Test-Path -LiteralPath $newShortcut)) { throw 'New SummerLink Start Menu shortcut was not created.' }
        if (Test-Path -LiteralPath $legacyShortcut) { throw 'Legacy MSC Coop shortcut was not removed.' }

        $shell = New-Object -ComObject WScript.Shell
        try {
            $created = $shell.CreateShortcut($newShortcut)
            if (-not [String]::Equals([IO.Path]::GetFullPath($created.TargetPath), [IO.Path]::GetFullPath($testLauncher), [StringComparison]::OrdinalIgnoreCase)) {
                throw 'New SummerLink shortcut points to an unexpected executable.'
            }
            if ($created.Description -ne 'SummerLink Launcher') { throw 'New shortcut description is not SummerLink Launcher.' }
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($created)
        }
        finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }

        $conflictLegacy = Join-Path $oldShortcutFolder 'MSC Coop Conflict.lnk'
        $conflictCurrent = Join-Path $newShortcutFolder 'SummerLink Conflict.lnk'
        $shell = New-Object -ComObject WScript.Shell
        try {
            $legacy = $shell.CreateShortcut($conflictLegacy)
            $legacy.TargetPath = $testLauncher
            $legacy.Save()
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($legacy)
            $conflict = $shell.CreateShortcut($conflictCurrent)
            $conflict.TargetPath = $otherTarget
            $conflict.Save()
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($conflict)
        }
        finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }

        [object[]]$conflictArguments = @(
            [string]$conflictLegacy, [string]$conflictCurrent, [string]$testLauncher,
            [string](Join-Path $migrationTestRoot 'SummerLink-icon-0.2.38.ico'), [string]'SummerLink Launcher'
        )
        $conflictResult = [bool]$migrationMethod.Invoke($null, $conflictArguments)
        if ($conflictResult) { throw 'Migration overwrote an unrelated shortcut using the new name.' }
        if (-not (Test-Path -LiteralPath $conflictLegacy)) { throw 'Migration removed a legacy shortcut after a name conflict.' }
        $missingLegacy = Join-Path $oldShortcutFolder 'deleted-by-user.lnk'
        $missingCurrent = Join-Path $newShortcutFolder 'user-deleted-SummerLink.lnk'
        [object[]]$missingArguments = @(
            [string]$missingLegacy, [string]$missingCurrent, [string]$testLauncher,
            [string](Join-Path $migrationTestRoot 'SummerLink-icon-0.2.38.ico'), [string]'SummerLink Launcher'
        )
        $missingResult = [bool]$migrationMethod.Invoke($null, $missingArguments)
        if (-not $missingResult -or (Test-Path -LiteralPath $missingCurrent)) {
            throw 'Migration recreated a shortcut the user had removed.'
        }
        Write-Output 'SHORTCUT_NAME_MIGRATION=PASS (legacy renamed; conflicts and user-deleted shortcuts preserved)'
    }
    finally {
        if (Test-Path -LiteralPath $migrationTestRoot) {
            Remove-Item -LiteralPath $migrationTestRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    $iconResource = $launcherAssembly.GetManifestResourceStream('SummerLink-icon.ico')
    if ($null -eq $iconResource) { throw 'Versioned launcher icon resource is missing.' }
    try {
        $iconMemory = New-Object System.IO.MemoryStream
        $iconResource.CopyTo($iconMemory)
        $embeddedIconHash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($iconMemory.ToArray())).Replace('-', '').ToLowerInvariant()
        $sourceIconHash = (Get-FileHash (Join-Path $root 'Launcher\SummerLink-icon.ico') -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($embeddedIconHash -ne $sourceIconHash) { throw 'Launcher icon resource differs from the current transparent ICO.' }
    }
    finally { $iconResource.Dispose(); if ($iconMemory) { $iconMemory.Dispose() } }

    $verify = Start-Process -FilePath $updater -ArgumentList @('--verify', ('"' + $zipPath + '"')) -Wait -PassThru -NoNewWindow
    if ($verify.ExitCode -ne 0) {
        throw "SummerLink update package verification failed (exit $($verify.ExitCode))."
    }

    Write-Output "Update package created and verified: $zipPath"
    Get-Item -LiteralPath $zipPath | Select-Object FullName, Length, LastWriteTime
    Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
}
finally {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
}
