# Restore -> build -> test -> pack.
# Usage: powershell -ExecutionPolicy Bypass -File build\build.ps1 [-Configuration Release] [-SkipTests] [-SkipPack]
param(
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$SkipPack
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $path = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($path) { return $path }
    }
    $cmd = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'MSBuild not found. Install Visual Studio (Community is fine) with the ".NET desktop development" workload.'
}

$props = [xml](Get-Content (Join-Path $root 'Directory.Build.props'))
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$repoUrl = ($props.Project.PropertyGroup | Where-Object { $_.RepositoryUrl } | Select-Object -First 1).RepositoryUrl
Write-Host "Version $version ($Configuration)" -ForegroundColor Cyan

$msbuild = Find-MSBuild
& $msbuild CrossEnvComponentComparer.sln -restore "-p:Configuration=$Configuration" -m -v:minimal -nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }

if (-not $SkipTests) {
    dotnet test tests\CrossEnvComponentComparer.Tests\CrossEnvComponentComparer.Tests.csproj --no-build -c $Configuration --logger "trx;LogFileName=results.trx" --results-directory artifacts\TestResults
    if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }
}

if (-not $SkipPack) {
    $tools = Join-Path $root 'build\tools'
    $nuget = Join-Path $tools 'nuget.exe'
    if (-not (Test-Path $nuget)) {
        New-Item -ItemType Directory -Force $tools | Out-Null
        Write-Host 'Downloading nuget.exe...'
        Invoke-WebRequest 'https://dist.nuget.org/win-x86-commandline/v6.11.1/nuget.exe' -OutFile $nuget -UseBasicParsing
    }

    $dll = Join-Path $root "src\CrossEnvComponentComparer\bin\$Configuration\net48\CrossEnvComponentComparer.dll"
    $dllVersion = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString()
    if ($dllVersion -ne $version) { throw "Assembly version $dllVersion does not match package version $version" }

    $notes = 'See CHANGELOG.md'
    $changelog = Join-Path $root 'CHANGELOG.md'
    if (Test-Path $changelog) {
        $section = (Get-Content $changelog -Raw) -split '(?m)^## ' | Where-Object { $_ -like "$version*" } | Select-Object -First 1
        if ($section) { $notes = ($section -replace "^$([regex]::Escape($version))[^\r\n]*\r?\n", '').Trim() }
    }

    New-Item -ItemType Directory -Force (Join-Path $root 'artifacts') | Out-Null
    $iconUrl = ($repoUrl -replace '^https://github.com/', 'https://raw.githubusercontent.com/') + '/main/package/icon.png'
    $propsArg = "version=$version;configuration=$Configuration;projectUrl=$repoUrl;iconUrl=$iconUrl;releaseNotes=$($notes -replace ';', ',')"
    & $nuget pack package\CrossEnvComponentComparer.nuspec -Properties $propsArg -OutputDirectory artifacts -NoPackageAnalysis
    if ($LASTEXITCODE -ne 0) { throw "Pack failed ($LASTEXITCODE)" }
    Write-Host "Package: artifacts\CrossEnvComponentComparer.$version.nupkg" -ForegroundColor Green
}
