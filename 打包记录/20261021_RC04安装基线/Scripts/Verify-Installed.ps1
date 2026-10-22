param([string]$InstallRoot=$PSScriptRoot)
$ErrorActionPreference='Stop'
. (Join-Path $InstallRoot 'Maintenance\ReleaseFunctions.ps1')
$count=Test-ReleaseTree $InstallRoot
Write-Host "PASS: $count RC04 release files match SHA256."
