#Requires -Version 7.0
# Rendered thumbnails can be private. Keep this HTML separate from distribution packages.
[CmdletBinding()]
param([string]$Renders = (Join-Path $PSScriptRoot '..\.local\renders'))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$template = Get-Content -Raw -LiteralPath (Join-Path $root 'docs\Walkthrough.template.html')
$screens = [ordered]@{}
foreach ($name in 'wardrobe','colors','details','setup','ask','stylist','choice-c','choice-b','preview','confirm','save','outfits','compare','mod-options','toggle-on','paired','priorities','priority-defaults','priority-review') {
    foreach ($lang in 'en','de') {
        $key = "$name-$lang"
        $data = [IO.File]::ReadAllBytes((Join-Path $Renders "$key.png"))
        $screens[$key] = 'data:image/png;base64,' + [Convert]::ToBase64String($data)
    }
}
$folder = [IO.Directory]::CreateDirectory((Join-Path $root 'artifacts\private'))
$target = Join-Path $folder.FullName 'FormaCloset-Tour.html'
[IO.File]::WriteAllText($target, $template.Replace('__RENDERED_SCREENS__', ($screens | ConvertTo-Json -Compress)))
Write-Host "Local walkthrough saved to $target"
