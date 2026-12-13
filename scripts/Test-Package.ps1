[CmdletBinding()]
param([switch]$VerifyInstaller, [switch]$VerifyPreferences, [string]$PreviousInstaller)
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

function Invoke-Setup([string]$Executable, [string[]]$Options) {
    $setupArguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS') + $Options
    $setup = Start-Process -FilePath $Executable -WindowStyle Hidden -Wait -PassThru -ArgumentList $setupArguments
    if ($setup.ExitCode) { throw "Setup failed with code $($setup.ExitCode)." }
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
    $data = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Qaltiq'
    $workspace = Join-Path $data 'workspace.json'
    $backup = $workspace + '.bak'
    $pending = Join-Path $data 'reset-preferences'
    $dataExisted = Test-Path -LiteralPath $data
    if ($VerifyPreferences -and (@($workspace, $backup, $pending) | Where-Object { Test-Path -LiteralPath $_ })) {
        throw 'Use -VerifyPreferences only with a Windows account that has no saved Qaltiq data.'
    }

    $installed = $false
    $fixtureCreated = $false
    try {
        $initialInstaller = if ($PreviousInstaller) { (Resolve-Path -LiteralPath $PreviousInstaller).Path } else { $installer }
        Invoke-Setup $initialInstaller @(('"/DIR=' + $target + '"'))
        if (!(Test-Path -LiteralPath $appPath)) { throw 'Setup did not install Qaltiq.' }
        $installed = $true
        if ($VerifyPreferences) {
            [IO.Directory]::CreateDirectory($data) | Out-Null
            $fixtureCreated = $true
            $id = [Guid]::NewGuid().ToString()
            $date = [DateTimeOffset]::UtcNow.ToString('O')
            @{
                Version = 1
                Settings = @{ Language = 'en'; Theme = 'ocean'; Precision = 11 }
                History = @(@{ Id = $id; Expression = '6*7'; Result = '42'; Created = $date; Updated = $date
                    Mode = 'Standard'; Settings = @{ Angle = 'Deg'; Precision = 11 }; Note = 'Smoke test' })
                Memory = @(@{ Id = [Guid]::NewGuid().ToString(); Name = 'Smoke test'; Value = '42' })
            } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $workspace
            Copy-Item -LiteralPath $workspace -Destination $backup
            $originalHash = (Get-FileHash $workspace).Hash
            Invoke-Setup $installer @()
            if ((Get-FileHash $workspace).Hash -ne $originalHash -or (Get-FileHash $backup).Hash -ne $originalHash -or
                (Test-Path -LiteralPath $pending)) {
                throw 'An upgrade with default options changed local data.'
            }
            if ((Get-FileHash $portable).Hash -ne (Get-FileHash $appPath).Hash) { throw 'The upgrade did not replace the executable.' }

            Invoke-Setup $installer @('/MERGETASKS=!keeppreferences')
            if (!(Test-Path -LiteralPath $pending) -or (Get-FileHash $workspace).Hash -ne $originalHash) {
                throw 'Setup did not schedule the selected settings reset.'
            }
            Assert-Starts $appPath
            foreach ($file in @($workspace, $backup)) {
                $reset = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
                if ($reset.Settings.Theme -ne 'system' -or $reset.Settings.Language -ne 'fr' -or
                    $reset.History[0].Id -ne $id -or $reset.Memory[0].Value -ne '42' -or
                    (Test-Path -LiteralPath $pending)) {
                    throw 'Settings were not reset correctly, or local history or memory changed.'
                }
            }
            Write-Host 'In-place upgrade, default preservation, and opt-out reset verified.'
        }
        if ((Get-FileHash $portable).Hash -ne (Get-FileHash $appPath).Hash) { throw 'Installed executable hash differs from portable build.' }
        if (!$VerifyPreferences) { Assert-Starts $appPath }
    } finally {
        if ($fixtureCreated) {
            foreach ($file in @($workspace, $backup, $pending)) {
                if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
            }
            if (!$dataExisted -and !(Get-ChildItem -LiteralPath $data -Force)) { Remove-Item -LiteralPath $data }
        }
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
