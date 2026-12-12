[CmdletBinding()]
param([switch]$VerifyInstaller)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$portable = Join-Path $root 'artifacts/win-x64/Qaltiq.exe'
$installer = Join-Path $root 'artifacts/installer/Qaltiq-Setup.exe'

function Assert-Starts([string]$Executable) {
    $app = Start-Process -FilePath $Executable -PassThru
    try {
        $limit = [DateTime]::UtcNow.AddSeconds(25)
        do {
            if ($app.HasExited) { throw "Qaltiq exited before opening its window (code $($app.ExitCode))." }
            $app.Refresh()
            if ($app.MainWindowHandle -ne [IntPtr]::Zero) {
                if ($app.MainWindowTitle -ne 'Qaltiq') { throw "Unexpected window title: $($app.MainWindowTitle)." }
                return
            }
            Start-Sleep -Milliseconds 200
        } while ([DateTime]::UtcNow -lt $limit)
        throw 'Qaltiq did not open its window within 25 seconds.'
    } finally {
        if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
        $app.Dispose()
    }
}

$previousBundle = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $root '.build/bundle-smoke'
try {
    Assert-Starts $portable
    Write-Host 'Portable startup verified.'
    if (!$VerifyInstaller) { return }

    $uninstallId = '{39B1E4F6-35C5-4534-BEBF-4F29DCCA1672}_is1'
    $existing = @(
        "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$uninstallId",
        "HKCU:\Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\$uninstallId"
    )
    if ($existing | Where-Object { Test-Path -LiteralPath $_ }) { throw 'Qaltiq is already installed for this user.' }

    $target = Join-Path $root ('.build/installer-smoke-' + [Guid]::NewGuid().ToString('N'))
    $appPath = Join-Path $target 'Qaltiq.exe'
    $installed = $false
    try {
        $setup = Start-Process -FilePath $installer -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
            '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS', ('"/DIR=' + $target + '"'))
        if ($setup.ExitCode -or !(Test-Path -LiteralPath $appPath)) { throw "Setup failed with code $($setup.ExitCode)." }
        $installed = $true
        if ((Get-FileHash $portable).Hash -ne (Get-FileHash $appPath).Hash) { throw 'Installed executable hash differs from portable build.' }
        Assert-Starts $appPath
    } finally {
        $uninstaller = Get-ChildItem -LiteralPath $target -Filter 'unins*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($uninstaller) {
            $remove = Start-Process -FilePath $uninstaller.FullName -WindowStyle Hidden -Wait -PassThru -ArgumentList @(
                '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
            if ($remove.ExitCode -or (Test-Path -LiteralPath $appPath) -or ($existing | Where-Object { Test-Path -LiteralPath $_ })) {
                throw "Uninstall check failed (exit code $($remove.ExitCode))."
            }
        }
        elseif ($installed) { throw 'Setup did not create an uninstaller.' }
    }
    Write-Host 'Setup, installed startup, and uninstall verified.'
} finally {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $previousBundle
}
