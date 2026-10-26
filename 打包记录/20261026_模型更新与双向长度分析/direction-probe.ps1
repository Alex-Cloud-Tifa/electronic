$ErrorActionPreference='Stop'
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$env:PATH=$app+';'+$env:PATH
foreach($dll in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){try{[void][Reflection.Assembly]::LoadFrom($dll.FullName)}catch{}}
Add-Type -AssemblyName System.Drawing
$rows=@()
foreach($kind in @('project','rc06')){
    $path=if($kind -eq 'project'){'E:\jieyawenjian\VB_Det\bin\VPP\LD.vpp'}else{Join-Path $app 'VPP\LD.vpp'}
    $jm=[Cognex.VisionPro.CogSerializer]::LoadObjectFromFile($path)
    try{
        for($j=0;$j -lt $jm.JobCount;$j++){
            $g=$jm.Job($j).VisionTool;$ip=$g.Tools['CogIPOneImageToolInfo'];$p=$g.Tools['CogPMAlignTool1']
            $original=$ip.InputImage
            foreach($mode in @('original-narrow','rotate180-narrow','rotate180-wide','mirror-narrow','mirror-wide')){
                $p.RunParams.ZoneAngle.Low=-5*[Math]::PI/180
                $p.RunParams.ZoneAngle.High=5*[Math]::PI/180
                if($mode.EndsWith('wide')){$p.RunParams.ZoneAngle.Low=-[Math]::PI;$p.RunParams.ZoneAngle.High=[Math]::PI}
                $bmp=$original.ToBitmap()
                try{
                    if($mode.StartsWith('rotate')){$bmp.RotateFlip([Drawing.RotateFlipType]::Rotate180FlipNone)}
                    if($mode.StartsWith('mirror')){$bmp.RotateFlip([Drawing.RotateFlipType]::RotateNoneFlipX)}
                    $ip.InputImage=New-Object Cognex.VisionPro.CogImage24PlanarColor -ArgumentList (,$bmp)
                }finally{$bmp.Dispose()}
                $sw=[Diagnostics.Stopwatch]::StartNew();$g.Run();$sw.Stop()
                $r=[ordered]@{file=$kind;job=$j;test=$mode;group=[string]$g.RunStatus.Result;message=$g.RunStatus.Message;pmaCount=$p.Results.Count;elapsedMs=$sw.ElapsedMilliseconds}
                if($p.Results.Count -gt 0){
                    $pose=$p.Results[0].GetPose();$r.score=$p.Results[0].Score;$r.angle=$pose.Rotation*180/[Math]::PI;$r.scale=$pose.Scaling;$r.tx=$pose.TranslationX;$r.ty=$pose.TranslationY
                    for($e=1;$e -le 2;$e++){
                        $c=$g.Tools['CogCaliperTool'+$e];$r['edge'+$e+'Status']=[string]$c.RunStatus.Result;$r['edge'+$e+'Count']=$c.Results.Count
                        $reg=$c.Region;$pts=@()
                        foreach($dx in @(-0.5,0.5)){foreach($dy in @(-0.5,0.5)){
                            $rx=$reg.CenterX+$dx*$reg.SideXLength;$ry=$reg.CenterY+$dy*$reg.SideYLength
                            [double]$px=0;[double]$py=0;$pose.MapPoint($rx,$ry,[ref]$px,[ref]$py);$pts+=@{x=$px;y=$py}
                        }}
                        $r['edge'+$e+'PixelBounds']=@{minX=($pts.x|Measure-Object -Minimum).Minimum;maxX=($pts.x|Measure-Object -Maximum).Maximum;minY=($pts.y|Measure-Object -Minimum).Minimum;maxY=($pts.y|Measure-Object -Maximum).Maximum}
                    }
                }
                if($g.RunStatus.Result -eq [Cognex.VisionPro.CogToolResultConstants]::Accept){$r.result=$g.GetScriptTerminalData('Result');$r.length=$g.GetScriptTerminalData('length')}
                $rows+=[pscustomobject]$r
                [pscustomobject]$r | ConvertTo-Json -Depth 5 -Compress
            }
        }
    }finally{$jm.Shutdown()}
}
$rows | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'direction-results.json') -Encoding UTF8
