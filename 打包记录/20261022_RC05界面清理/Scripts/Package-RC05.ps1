$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261022_50Series_RC05_Installer'
$base='E:\VB_Det_PACK\20261021_50Series_RC04_Installer'
$inputRoot=Join-Path $batch 'Input'
$tools=Join-Path $batch 'Installer\更新工具'
& (Join-Path $tools 'New-ReleaseManifest.ps1') -ReleaseRoot $inputRoot -ReleaseId '20261022_50Series_RC05_Installer' -Version '2026.10.22.5'
& (Join-Path $inputRoot 'Verify-Installed.ps1') -InstallRoot $inputRoot
& 'E:\jieyawenjian\Inno-Setup\Inno Setup 7\ISCC.exe' (Join-Path $batch 'Installer\ElectrodeDet.iss') *> (Join-Path $audit 'installer-build.log')
if($LASTEXITCODE -ne 0) { throw 'RC05 Setup compile failed' }
New-Item -ItemType Directory -Path (Join-Path $batch 'Updates') -Force | Out-Null
& (Join-Path $tools 'Create-Update.ps1') -BaseRelease (Join-Path $base 'Input') -TargetRelease $inputRoot -OutputDirectory (Join-Path $batch 'Updates\RC04_to_RC05')
if($LASTEXITCODE -ne 0) { throw 'RC05 update creation failed' }
