[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$DotNet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$solution = Join-Path $PSScriptRoot '../Qaltiq.sln'
& $DotNet restore $solution
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $DotNet build $solution -c $Configuration --no-restore
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $DotNet test $solution -c $Configuration --no-build --no-restore
if ($LASTEXITCODE) { exit $LASTEXITCODE }
