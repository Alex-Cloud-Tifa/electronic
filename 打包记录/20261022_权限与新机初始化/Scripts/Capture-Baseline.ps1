$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
if(Test-Path -LiteralPath (Join-Path $audit 'protected-before.json')) { throw 'Baseline already exists; never overwrite the original protection record' }
$paths=@(Get-ChildItem -LiteralPath "$root\bin" -File -Recurse | Where-Object { $_.FullName -notmatch '\\.vs\\' } | ForEach-Object FullName)
$paths+=@(Get-ChildItem -LiteralPath "$root\VisionApplication","$root\VisionControl" -Recurse -File | Where-Object {$_.Name -match '(?i)\.designer\.cs$'} | ForEach-Object FullName)
$paths+=@('C:\ProgramData\ElectrodeDet\UserData\serUserParam.json','C:\ProgramData\ElectrodeDet\Workspaces\Default\VPP\LD.vpp','C:\Users\Administrator\AppData\Roaming\GearDet\authentication.txt','C:\Users\Administrator\AppData\Roaming\GearDet\authentication.txt.bak','D:\data\LD.vpp','E:\VB_Det_PACK\20261021_LengthMeasure_RC01\05_Workspace\LD.vpp')
$packages=@('E:\VB_Det_PACK\20261021_50Series_RC04_Installer','E:\VB_Det_PACK\20261022_50Series_RC05_Installer')
foreach($package in $packages) {
    foreach($folder in @('Input','Output','离线交付')) {
        $target=Join-Path $package $folder
        if(Test-Path -LiteralPath $target) { $paths+=@(Get-ChildItem -LiteralPath $target -File -Recurse | ForEach-Object FullName) }
    }
}
$records=@(foreach($path in ($paths | Sort-Object -Unique)) {
    if(Test-Path -LiteralPath $path -PathType Leaf) {
        [pscustomobject]@{Path=$path;Bytes=(Get-Item -LiteralPath $path).Length;SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    }
})
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Encoding UTF8
foreach($relative in @('CommonCls\ApplicationPaths.cs','CommonCls\Protect.cs','VisionApplication\FrmMainUI.cs','VisionApplication\FrmMainUIExtention.cs','VisionControl\VisionControl.cs')) {
    $destination=Join-Path $audit ('Before\'+$relative)
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $destination
}
$facts=@(foreach($package in $packages) {
    $app=Join-Path $package 'Input\App'
    foreach($file in @('VPP\LD.vpp','Assets\Models\Default\inference_model\model.pdmodel','Assets\Models\Default\inference_model\model.pdiparams','电极帽缺陷检测.exe','xbVP_Control.dll','CommonCls.dll','Cognex.VisionPro.Core.dll','Cognex.VisionPro.QuickBuild.Core.dll')) {
        $path=Join-Path $app $file
        $item=Get-Item -LiteralPath $path
        $version=if($item.Extension -in @('.exe','.dll')) {[Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString()} else {''}
        [pscustomobject]@{Package=(Split-Path $package -Leaf);File=$file;Bytes=$item.Length;SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;AssemblyVersion=$version}
    }
})
$facts | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $audit 'package-comparison.json') -Encoding UTF8
Write-Output "Protected $($records.Count) files; package facts $($facts.Count)"
