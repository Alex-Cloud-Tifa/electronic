$ErrorActionPreference='Stop'
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$env:PATH=$app+';'+$env:PATH
foreach($dll in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){
    try { [void][Reflection.Assembly]::LoadFrom($dll.FullName) } catch { }
}
function Props($obj){
    if($null -eq $obj){return '(null)'}
    $obj | Format-List * | Out-String -Width 240
}
foreach($path in @('E:\jieyawenjian\VB_Det\bin\VPP\LD.vpp',(Join-Path $app 'VPP\LD.vpp'))){
    'FILE '+$path
    $jm=[Cognex.VisionPro.CogSerializer]::LoadObjectFromFile($path)
    try {
        for($j=0;$j -lt $jm.JobCount;$j++){
            'JOB '+$j+' '+$jm.Job($j).Name
            $g=$jm.Job($j).VisionTool
            'GROUP PROPERTIES'; Props $g
            'SCRIPT PROPERTIES'; Props $g.Script
            'SCRIPT TYPE '+$g.Script.GetType().FullName
            'SCRIPT SOURCE'; $g.Script.Source
            'TERMINALS'; Props $g.ScriptData
            for($ti=0;$ti -lt $g.Tools.Count;$ti++){
                $t=$g.Tools[$ti]
                'TOOL '+$t.Name+' '+$t.GetType().FullName+' DISABLED='+$g.DisabledTools.Contains($t)
                Props $t
                if($t.RunParams){'RUN PARAMS';Props $t.RunParams}
                if($t.Pattern){'PATTERN';Props $t.Pattern}
                if($t.Region){'REGION';Props $t.Region}
                if($t.SearchRegion){'SEARCH REGION';Props $t.SearchRegion}
            }
        }
    }finally{$jm.Shutdown()}
}
