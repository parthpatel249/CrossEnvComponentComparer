# Builds the tool and copies it into your local XrmToolBox Plugins folder so you can try it.
# Usage: powershell -ExecutionPolicy Bypass -File build\deploy-local.ps1 [-Configuration Debug]
param([string]$Configuration = 'Debug')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (Get-Process -Name XrmToolBox -ErrorAction SilentlyContinue) {
    Write-Host 'XrmToolBox is running. Close it, then run this script again (Windows locks loaded plugin files).' -ForegroundColor Yellow
    exit 2
}

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration -SkipTests -SkipPack

$plugins = Join-Path $env:APPDATA 'MscrmTools\XrmToolBox\Plugins'
if (-not (Test-Path $plugins)) { throw "XrmToolBox Plugins folder not found: $plugins" }

$bin = Join-Path $root "src\CrossEnvComponentComparer\bin\$Configuration\net48"
foreach ($file in 'CrossEnvComponentComparer.dll', 'CrossEnvComponentComparer.pdb') {
    $source = Join-Path $bin $file
    if (Test-Path $source) { Copy-Item $source $plugins -Force }
}
Write-Host "Deployed to $plugins. Start XrmToolBox and open 'Cross-Environment Component Comparer'." -ForegroundColor Green
