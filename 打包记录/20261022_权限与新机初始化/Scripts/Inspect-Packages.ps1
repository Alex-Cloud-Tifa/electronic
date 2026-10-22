$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batches=@('20261021_50Series_RC04_Installer','20261022_50Series_RC05_Installer')
$facts=@();$inventories=@{}
foreach($batch in $batches) {
    $root="E:\VB_Det_PACK\$batch\Input"
    $app=Join-Path $root 'App'
    & (Join-Path $root 'Verify-Installed.ps1') -InstallRoot $root *> (Join-Path $audit ($batch+'-manifest.txt'))
    $inventory=@{}
    foreach($item in Get-ChildItem -LiteralPath $app -File -Recurse) {
        $relative=$item.FullName.Substring($app.Length+1)
        $sha=(Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
        $inventory[$relative]=$sha
        $version=if($relative -in @('电极帽缺陷检测.exe','CommonCls.dll','xbVP_Control.dll','Cognex.VisionPro.Core.dll','Cognex.VisionPro.QuickBuild.Core.dll')) {[Reflection.AssemblyName]::GetAssemblyName($item.FullName).Version.ToString()} else {''}
        $facts+=[pscustomobject]@{Batch=$batch;File=$relative;Bytes=$item.Length;SHA256=$sha;AssemblyVersion=$version}
    }
    $inventories[$batch]=$inventory
}
$differences=@(foreach($name in @($inventories[$batches[0]].Keys+$inventories[$batches[1]].Keys | Sort-Object -Unique)) {
    $a=$inventories[$batches[0]][$name];$b=$inventories[$batches[1]][$name]
    if($a -ne $b) { [pscustomobject]@{File=$name;RC04=$a;RC05=$b} }
})
@{Files=$facts;Differences=$differences;VppUnchanged=($inventories[$batches[0]]['VPP\LD.vpp'] -eq $inventories[$batches[1]]['VPP\LD.vpp']);ModelUnchanged=($inventories[$batches[0]]['Assets\Models\Default\inference_model\model.pdiparams'] -eq $inventories[$batches[1]]['Assets\Models\Default\inference_model\model.pdiparams'])} |
    ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $audit 'package-comparison.json') -Encoding UTF8
$differences | Select-Object -ExpandProperty File
Write-Output "Verified both frozen App inventories; file records=$($facts.Count)"
