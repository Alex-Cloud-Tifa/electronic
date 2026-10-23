$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$csc='E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe'
$checks=Join-Path $audit 'Checks';New-Item -ItemType Directory -Path $checks -Force|Out-Null
$refs=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $app 'CommonCls.dll')),('/r:'+(Join-Path $app 'xbVP_Control.dll')),('/r:'+(Join-Path $app 'Newtonsoft.Json.dll')))
foreach($dll in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){$refs+=('/r:'+$dll.FullName)}
$probe=Join-Path $app 'DeploymentProbe.exe'
& $csc /nologo /platform:x64 /target:exe "/out:$probe" @refs (Join-Path $PSScriptRoot 'DeploymentProbe.cs')
if($LASTEXITCODE -ne 0){throw 'DeploymentProbe compile failed'}
Copy-Item -LiteralPath (Join-Path $app '电极帽缺陷检测.exe.config') -Destination ($probe+'.config')
foreach($name in @('AuditChecks','FromCamChecks')){
    $old=if($name -eq 'AuditChecks'){'20261022_权限与新机初始化'}else{'20261022_SetFromCam兼容与构建配置'}
    $source=[IO.File]::ReadAllText((Join-Path $root ('打包记录\'+$old+'\Scripts\'+$name+'.cs')))
    $source=$source.Replace('E:\VB_Det_PACK\20261022_50Series_RC05_Installer\Input\App\VPP\LD.vpp',(Join-Path $app 'VPP\LD.vpp'))
    [IO.File]::WriteAllText((Join-Path $checks ($name+'.cs')),$source,(New-Object Text.UTF8Encoding($true)))
    $exe=Join-Path $checks ($name+'.exe')
    & $csc /nologo /platform:x64 /target:exe "/out:$exe" @refs (Join-Path $checks ($name+'.cs'))
    if($LASTEXITCODE -ne 0){throw "$name compile failed"}
    Copy-Item -LiteralPath (Join-Path $app '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
}
& $csc /nologo /platform:x64 /target:library ('/out:'+(Join-Path $checks 'LegacyCaller.dll')) /r:System.Windows.Forms.dll /r:System.Drawing.dll ('/r:'+(Join-Path $root '打包记录\20261022_权限与新机初始化\Build\Output\xbVP_Control.dll')) (Join-Path $root '打包记录\20261022_SetFromCam兼容与构建配置\Scripts\LegacyCaller.cs')
if($LASTEXITCODE -ne 0){throw 'Legacy caller compile failed'}
Write-Output 'Compiled current payload DeploymentProbe and isolated authorization/source regressions'
