[CmdletBinding()]
param([string]$Destination = (Join-Path $PSScriptRoot '../.build/inno'))
$ErrorActionPreference = 'Stop'
$Destination = [IO.Path]::GetFullPath($Destination)
$compiler = Join-Path $Destination 'ISCC.exe'
if (Test-Path -LiteralPath $compiler -PathType Leaf) { return $compiler }

$download = Join-Path (Split-Path -Parent $Destination) 'innosetup-7.1.1-x64.exe'
[IO.Directory]::CreateDirectory((Split-Path -Parent $Destination)) | Out-Null
if (!(Test-Path -LiteralPath $download)) {
    Invoke-WebRequest -Uri 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $download
}
$signature = Get-AuthenticodeSignature -LiteralPath $download
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Pyrsys B\.V\.') {
    throw 'The Inno Setup Authenticode signature could not be verified.'
}
$arguments = @('/PORTABLE=1', '/CURRENTUSER', '/NOICONS', '/VERYSILENT', '/SUPPRESSMSGBOXES',
    '/NORESTART', ('"/DIR=' + $Destination + '"'))
$process = Start-Process -FilePath $download -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -or !(Test-Path -LiteralPath $compiler)) {
    throw "Inno Setup extraction failed with exit code $($process.ExitCode)."
}
return $compiler
