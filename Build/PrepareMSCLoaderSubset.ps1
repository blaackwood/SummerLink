$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'Dependencies\MSCLoader-1.4.2.zip'
$output = Join-Path $root 'Dependencies\MSCLoader-1.4.2-SummerLink.zip'
$expectedSourceSha256 = '1ee948c0ccb83bf54f1fae775cc000cc78c77bbf108eb6ced52b1f43e9418ae5'
$requiredEntries = @('core64.pack', 'main_ref.pack', 'main_msc.pack', 'License.txt')

if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
    throw "Official MSCLoader 1.4.2 archive not found: $source"
}

$actualSourceSha256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualSourceSha256 -ne $expectedSourceSha256) {
    throw "The official MSCLoader archive SHA-256 does not match the pinned release. Expected $expectedSourceSha256, got $actualSourceSha256."
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$sourceZip = [IO.Compression.ZipFile]::OpenRead($source)
$outputStream = $null
$outputZip = $null
try {
    $names = @($sourceZip.Entries | ForEach-Object { $_.FullName })
    foreach ($name in $requiredEntries) {
        if (@($names | Where-Object { $_ -ceq $name }).Count -ne 1) {
            throw "Required MSCLoader entry is missing or duplicated: $name"
        }
    }

    if (Test-Path -LiteralPath $output) {
        Remove-Item -LiteralPath $output -Force
    }

    $outputStream = [IO.File]::Open($output, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    $outputZip = New-Object IO.Compression.ZipArchive($outputStream, [IO.Compression.ZipArchiveMode]::Create, $true)

    foreach ($name in $requiredEntries) {
        $sourceEntry = $sourceZip.GetEntry($name)
        $targetEntry = $outputZip.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
        $targetEntry.LastWriteTime = $sourceEntry.LastWriteTime
        $input = $sourceEntry.Open()
        $target = $targetEntry.Open()
        try {
            $input.CopyTo($target)
        }
        finally {
            $target.Dispose()
            $input.Dispose()
        }
    }
}
finally {
    if ($outputZip) { $outputZip.Dispose() }
    if ($outputStream) { $outputStream.Dispose() }
    $sourceZip.Dispose()
}

$actualOutputSha256 = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
$check = [IO.Compression.ZipFile]::OpenRead($output)
try {
    $actualNames = @($check.Entries | ForEach-Object { $_.FullName })
    if ($actualNames.Count -ne $requiredEntries.Count) {
        throw "Curated archive contains an unexpected number of entries: $($actualNames.Count)"
    }
    foreach ($name in $requiredEntries) {
        if ($actualNames -cnotcontains $name) {
            throw "Curated archive verification failed: $name"
        }
    }
    if ($actualNames -contains 'MSCLInstaller.exe') {
        throw 'The unused nested MSCLoader installer must not be embedded.'
    }
}
finally {
    $check.Dispose()
}

Write-Output "SOURCE_SHA256=$actualSourceSha256"
Write-Output "CURATED_ARCHIVE=$output"
Write-Output "CURATED_ENTRIES=$($requiredEntries -join ', ')"
Write-Output "CURATED_SIZE=$((Get-Item -LiteralPath $output).Length)"
Write-Output "CURATED_SHA256=$actualOutputSha256"
exit 0
