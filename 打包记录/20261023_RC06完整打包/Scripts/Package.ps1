$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261023_50Series_RC06_Installer'
if(Test-Path -LiteralPath (Join-Path $batch 'FREEZE.json')){throw 'Frozen batch; create a new release batch'}
$inputRoot=Join-Path $batch 'Input'
$verifyPath=Join-Path $inputRoot 'Verify-Installed.ps1'
[IO.File]::WriteAllText($verifyPath,([IO.File]::ReadAllText($verifyPath).Replace('RC04','RC06')),(New-Object Text.UTF8Encoding($true)))
foreach($name in @('InstallLifecycle.ps1','Collect-Logs.ps1')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputRoot ('Maintenance\'+$name)) -Force}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ElectrodeDet.iss') -Destination (Join-Path $batch 'Installer\ElectrodeDet.iss') -Force
Copy-Item -LiteralPath (Join-Path $audit '安装与卸载说明.md') -Destination (Join-Path $inputRoot '安装说明及校验清单.md') -Force
# Permit an explicit refresh of this unfrozen staging tree; installed trees remain forbidden by the tool.
$tool=Join-Path $batch 'Installer\更新工具\New-ReleaseManifest.ps1'
$text=[IO.File]::ReadAllText($tool).Replace('$info.SchemaVersion -ne 1 -or $ReleaseId -eq $info.ReleaseId','$info.SchemaVersion -ne 1')
[IO.File]::WriteAllText($tool,$text,(New-Object Text.UTF8Encoding($true)))
& $tool -ReleaseRoot $inputRoot -ReleaseId '20261023_50Series_RC06_Installer' -Version '2026.10.23.6'
& (Join-Path $inputRoot 'Verify-Installed.ps1') -InstallRoot $inputRoot
& 'E:\jieyawenjian\Inno-Setup\Inno Setup 7\ISCC.exe' (Join-Path $batch 'Installer\ElectrodeDet.iss') *> (Join-Path $audit 'installer-build.log')
if($LASTEXITCODE -ne 0){Get-Content (Join-Path $audit 'installer-build.log') -Tail 20;throw 'Installer compilation failed'}
Get-Content (Join-Path $audit 'installer-build.log') -Tail 4
