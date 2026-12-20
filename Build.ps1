#Requires -Version 7.0
<#
    Builds and checks the isolated Dalamud development plugin.
    The ZIP contains only the release files, documents and the two embedded bridge sources.
    All optional test data, including the tour, stays outside the ZIP.
#>
[CmdletBinding()]
param(
    [switch]$Mcp,
    [switch]$Clients,
    [switch]$Render,
    [string]$Sqpack,
    [string]$ThumbnailList,
    [string]$PenumbraApi,
    [string]$GlamourerApi
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
function Invoke-ClosetBuildStep([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    if ([bool]$PenumbraApi -xor [bool]$GlamourerApi) { throw 'Supply both -PenumbraApi and -GlamourerApi for the IPC checks.' }
    $project = 'tests/ClosetTests/ClosetTests.csproj'
    $runner = 'tests/ClosetTests/bin/Release/net10.0-windows/ClosetTests.dll'
    Invoke-ClosetBuildStep @('build',$project,'-c','Release','-warnaserror','-p:NuGetAudit=false','--nologo')
    Invoke-ClosetBuildStep @('test','tests/FitTests/FitTests.csproj','-c','Release','-p:NuGetAudit=false','--nologo','--verbosity','quiet')
    if ($Mcp) { Invoke-ClosetBuildStep @($runner) }
    else { Invoke-ClosetBuildStep @($runner,'--logic') }
    if ($Clients) { Invoke-ClosetBuildStep @($runner,'--clients') }
    if ($Sqpack) { Invoke-ClosetBuildStep @($runner,'--game',(Resolve-Path -LiteralPath $Sqpack).Path) }
    if ($PenumbraApi) {
        Invoke-ClosetBuildStep @($runner,'--contracts',(Resolve-Path -LiteralPath $PenumbraApi).Path,(Resolve-Path -LiteralPath $GlamourerApi).Path)
    }
    if ($Render) {
        $renderArgs = @($runner,'--render','.local/renders')
        if ($ThumbnailList) { $renderArgs += (Resolve-Path -LiteralPath $ThumbnailList).Path }
        Invoke-ClosetBuildStep $renderArgs
        & (Join-Path $PSScriptRoot 'tools/MakeTour.ps1')
    }

    $manifest = Get-Content -Raw -LiteralPath 'bin/Release/FormaCloset.json' | ConvertFrom-Json
    $binary = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $PSScriptRoot 'bin/Release/FormaCloset.dll'))
    if ($manifest.InternalName -cne 'FormaCloset' -or $binary.Name -cne $manifest.InternalName -or
        $binary.Version.ToString() -cne $manifest.AssemblyVersion) { throw 'Manifest and plugin identities do not match' }
    $version = $binary.Version.ToString(3)
    $allow = [ordered]@{
        'FormaCloset.dll' = 'bin/Release/FormaCloset.dll'
        'FormaCloset.json' = 'bin/Release/FormaCloset.json'
        'FormaCloset.deps.json' = 'bin/Release/FormaCloset.deps.json'
        'README.md' = 'README.md'
        'docs/STYLIST.md' = 'docs/STYLIST.md'
        'docs/TESTING.md' = 'docs/TESTING.md'
        'tools/ClosetChat.ps1' = 'tools/ClosetChat.ps1'
        'tools/ClosetMcp.ps1' = 'tools/ClosetMcp.ps1'
        'LICENSE' = 'LICENSE'
        'NOTICE' = 'NOTICE'
    }
    $output = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'artifacts')).FullName
    $zip = Join-Path $output "FormaCloset-$version-dev.zip"
    function Write-ClosetArchive([string]$zip,[Collections.IDictionary]$allow) {
    $buffer = [IO.MemoryStream]::new()
    try {
        $archive = [IO.Compression.ZipArchive]::new($buffer,'Create',$true)
        try {
            foreach ($key in $allow.Keys) {
                $file = Join-Path $PSScriptRoot $allow[$key]
                $bytes = [IO.File]::ReadAllBytes($file)
                foreach ($encoding in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
                    $plain = $encoding.GetString($bytes)
                    if ($plain.Contains($env:USERPROFILE,[StringComparison]::OrdinalIgnoreCase) -or
                        $plain.Contains($PSScriptRoot,[StringComparison]::OrdinalIgnoreCase)) { throw "Local path in $key" }
                }
                $entry = $archive.CreateEntry($key,[IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
                $stream = $entry.Open()
                try { $stream.Write($bytes) } finally { $stream.Dispose() }
            }
        } finally { $archive.Dispose() }
        $buffer.Position=0
        $check = [IO.Compression.ZipArchive]::new($buffer,'Read',$true)
        try {
            if ($check.Entries.Count -ne $allow.Count) { throw 'Unexpected release contents' }
            foreach ($key in $allow.Keys) {
                $hash = (Get-FileHash -LiteralPath $allow[$key] -Algorithm SHA256).Hash
                $stream = $check.GetEntry($key).Open()
                try {
                    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -cne $hash) { throw "Hash mismatch in $key" }
                } finally { $stream.Dispose() }
            }
        } finally { $check.Dispose() }
        [IO.File]::WriteAllBytes($zip,$buffer.ToArray())
    } finally { $buffer.Dispose() }
    Write-Host "Verified $($allow.Count) files in $zip"
    }
    Write-ClosetArchive $zip $allow
    $sourceZip = Join-Path $output "FormaCloset-$version-dev-source.zip"
    $sources = [ordered]@{}
    foreach($path in '.gitignore','Build.ps1','FormaCloset.csproj','FormaCloset.json','LICENSE','NOTICE','README.md',
                     'docs/STYLIST.md','docs/TESTING.md','docs/Walkthrough.template.html','tools/ClosetChat.ps1',
                     'tools/ClosetMcp.ps1','tools/MakeTour.ps1','tests/TourSmoke.cjs','Lang/de.json') {
        $sources[$path] = $path
    }
    foreach($sourceFile in (Get-ChildItem -LiteralPath 'src','tests' -Recurse -File |
        Where-Object { $_.Extension -in '.cs','.csproj' } |
        Sort-Object -Property FullName)) {
        $path = [IO.Path]::GetRelativePath($PSScriptRoot,$sourceFile.FullName).Replace('\','/')
        if ($path -match '/(bin|obj|\.local)/') { continue }
        if ($path -notmatch '^(src/|tests/(ClosetTests|FitTests)/)' -or $sourceFile.LinkType) {
            throw "Unexpected source path $path"
        }
        $sources[$path] = $path
    }
    foreach ($required in 'src/Plugin.cs','src/Studio/StudioWindow.cs','src/Connection/StylistLink.cs',
                             'tests/ClosetTests/ClosetTests.csproj','tests/FitTests/FitTests.csproj') {
        if (-not $sources.Contains($required)) { throw "Required source file not found $required" }
    }
    Write-ClosetArchive $sourceZip $sources
    $checksums = foreach ($path in $zip,$sourceZip,'bin/Release/FormaCloset.dll') {
        $entry = Get-FileHash -LiteralPath $path -Algorithm SHA256
        $relative = [IO.Path]::GetRelativePath($output,$entry.Path).Replace('\','/')
        "$($entry.Hash.ToLowerInvariant())  $relative"
    }
    $checksums | Set-Content -LiteralPath (Join-Path $output "FormaCloset-$version-dev-SHA256SUMS.txt") -Encoding utf8NoBOM
    $checksums
} finally {
    Pop-Location
}
