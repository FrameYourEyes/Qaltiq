[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$InnoSetup,
    [switch]$SkipInstaller
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$desktop = Join-Path $root 'src/Qaltiq.Desktop/Qaltiq.Desktop.csproj'
$portable = Join-Path $root 'artifacts/win-x64'
& $DotNet publish $desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o $portable
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$executable = Join-Path $portable 'Qaltiq.exe'
if (!(Test-Path -LiteralPath $executable -PathType Leaf)) { throw "Missing $executable" }
Write-Host $executable
if ($SkipInstaller) { return }

if (!$InnoSetup) {
    $inPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($inPath) { $InnoSetup = $inPath.Source }
    else {
        $InnoSetup = @(
            (Join-Path $env:ProgramFiles 'Inno Setup 7/ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe')
        ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
}
if (!$InnoSetup) { throw 'Inno Setup was not found. Run Get-InnoSetup.ps1 or pass -SkipInstaller.' }
$setup = Join-Path $root 'installer/Qaltiq.iss'
& $InnoSetup '/Qp' $setup
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$installer = Join-Path $root 'artifacts/installer/Qaltiq-Setup.exe'
if (!(Test-Path -LiteralPath $installer -PathType Leaf)) { throw "Missing $installer" }
Write-Host $installer
