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
    if ($null -eq $versionField -or $versionField.GetRawConstantValue() -ne '0.2.32') {
        throw 'Update launcher version is not 0.2.32.'
    }

    $cleanupMethod = $launcherType.GetMethod('CleanupObsoleteApplicationIcons', [Reflection.BindingFlags]'Static,NonPublic')
    if ($null -eq $cleanupMethod) { throw 'Launcher icon cleanup method is missing.' }
    $cleanupTestRoot = Join-Path $env:TEMP ('SummerLink-IconCleanupTest-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $cleanupTestRoot -Force | Out-Null
    try {
        $currentTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.32.ico'
        $oldTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.31.ico'
        $abandonedTestIcon = Join-Path $cleanupTestRoot 'SummerLink-icon-0.2.30.ico.new'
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
