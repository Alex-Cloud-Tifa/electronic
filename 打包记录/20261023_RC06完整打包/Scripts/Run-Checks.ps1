$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$checks=Join-Path $audit 'Checks'
foreach($name in @('AuditChecks','FromCamChecks')){
    $arguments=@($app,$checks)
    if($name -eq 'FromCamChecks'){$arguments+=Join-Path $app 'VPP\LD.vpp'}
    & (Join-Path $checks ($name+'.exe')) @arguments *> (Join-Path $checks ($name+'.txt'))
    if($LASTEXITCODE -ne 0){Get-Content (Join-Path $checks ($name+'.txt')) -Tail 18;throw "$name failed"}
    Get-Content (Join-Path $checks ($name+'.txt')) -Tail 3
}
& (Join-Path $app 'DeploymentProbe.exe') vpp (Join-Path $app 'VPP\LD.vpp') (Join-Path $checks 'VPP') *> (Join-Path $checks 'VppProbe.txt')
if($LASTEXITCODE -ne 0){Get-Content (Join-Path $checks 'VppProbe.txt') -Tail 15;throw 'Actual packaged VPP failed'}
Get-Content (Join-Path $checks 'VppProbe.txt') -First 3
