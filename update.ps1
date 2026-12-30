param([int]$WidgetProcess, [string]$Installer, [string]$Digest)
$ErrorActionPreference='Stop'
$widget=Join-Path $PSScriptRoot 'TimeTreeWidget.exe'
$parent=Get-Process -Id $WidgetProcess -ErrorAction SilentlyContinue
if ($parent -and !$parent.WaitForExit(60000)) { exit 1 }
try {
    $sha=[Security.Cryptography.SHA256]::Create()
    $stream=[IO.File]::OpenRead($Installer)
    try { $actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
    finally { $stream.Dispose(); $sha.Dispose() }
    if ($actual -ne $Digest) { throw 'Invalid download' }
    $options=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCLOSEAPPLICATIONS','/NORESTARTAPPLICATIONS','/DAYDESKUPDATE=1',('/DIR="'+$PSScriptRoot+'"'))
    $setup=Start-Process -FilePath $Installer -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    if ($setup.ExitCode -ne 0) { throw 'Installer failed' }
} finally {
    Remove-Item -LiteralPath $Installer -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $widget) { Start-Process -FilePath $widget -WorkingDirectory $PSScriptRoot }
}
