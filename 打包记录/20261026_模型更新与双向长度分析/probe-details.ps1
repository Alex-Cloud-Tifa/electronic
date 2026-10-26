$ErrorActionPreference='Stop'
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$env:PATH=$app+';'+$env:PATH
foreach($dll in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){try{[void][Reflection.Assembly]::LoadFrom($dll.FullName)}catch{}}
Add-Type -AssemblyName System.Drawing
function Dump($label,$obj){$label; $obj | Format-List * | Out-String -Width 240}
foreach($kind in @('project','rc06')){
    $path=if($kind -eq 'project'){'E:\jieyawenjian\VB_Det\bin\VPP\LD.vpp'}else{Join-Path $app 'VPP\LD.vpp'}
    "FILE $kind $path"
    $jm=[Cognex.VisionPro.CogSerializer]::LoadObjectFromFile($path)
    try{
        for($j=0;$j -lt $jm.JobCount;$j++){
            $g=$jm.Job($j).VisionTool
            "JOB $j"
            $ops=$g.Tools['CogIPOneImageToolInfo'].Operators
            for($oi=0;$oi -lt $ops.Count;$oi++){Dump ('IMAGE OPERATOR '+$oi) $ops[$oi]}
            [IO.File]::WriteAllText((Join-Path $PSScriptRoot ($kind+'-job'+$j+'-script.txt')),$g.Script.Source)
            for($i=0;$i -lt $g.ScriptData.Count;$i++){Dump 'TERMINAL' $g.ScriptData[$i]}
            $p=$g.Tools['CogPMAlignTool1']
            Dump 'ZONE ANGLE' $p.RunParams.ZoneAngle
            Dump 'ZONE SCALE' $p.RunParams.ZoneScale
            Dump 'TRAIN REGION' $p.Pattern.TrainRegion
            Dump 'TRAIN ORIGIN' $p.Pattern.Origin
            Dump 'FIXTURE' $g.Tools['CogFixtureTool1'].RunParams.UnfixturedFromFixturedTransform
            for($ti=0;$ti -lt $g.Tools.Count;$ti++){
                $t=$g.Tools[$ti]
                "TOOL $ti $($t.Name) DISABLED=$($g.DisabledTools.Contains($t))"
                for($bi=0;$bi -lt $t.DataBindings.Count;$bi++){Dump 'BINDING' $t.DataBindings[$bi]}
            }
            $image=$g.Tools['CogIPOneImageToolInfo'].InputImage
            "IMAGE $($image.Width)x$($image.Height)"
            $bmp=$image.ToBitmap()
            try{$bmp.Save((Join-Path $PSScriptRoot ($kind+'-job'+$j+'-input.png')),[Drawing.Imaging.ImageFormat]::Png)}finally{$bmp.Dispose()}
            $g.Run()
            "BASELINE GROUP $($g.RunStatus.Result) $($g.RunStatus.Message)"
            "PMA COUNT $($p.Results.Count)"
            if($p.Results.Count -gt 0){Dump 'PMA POSE' $p.Results[0].GetPose();"PMA SCORE $($p.Results[0].Score)"}
            for($e=1;$e -le 2;$e++){
                $c=$g.Tools['CogCaliperTool'+$e]
                "EDGE $e $($c.RunStatus.Result) COUNT=$($c.Results.Count) $($c.RunStatus.Message)"
                if($c.Results.Count -gt 0){Dump 'EDGE RESULT' $c.Results[0].Edge0}
            }
            "RESULT $($g.GetScriptTerminalData('Result')) LENGTH=$($g.GetScriptTerminalData('length'))"
        }
    }finally{$jm.Shutdown()}
}
