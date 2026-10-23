param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if(-not $OutputDirectory){$OutputDirectory=Join-Path ([Environment]::GetFolderPath('Desktop')) ('ElectrodeDet_Diagnostics_'+(Get-Date -Format yyyyMMdd_HHmmss))}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
$data=Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'ElectrodeDet'
$paths=@(Join-Path $data 'Logs')
$config=Join-Path $data 'UserData\serUserParam.json'
if(Test-Path -LiteralPath $config){
    $p=Get-Content -LiteralPath $config -Raw -Encoding UTF8|ConvertFrom-Json
    $paths+=@($p.p_Paf.strLogPath)
    @{Paths=$p.p_Paf;Model=$p.p_DL;ConfigReadable=$true}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $OutputDirectory 'paths-and-model.json') -Encoding UTF8
}
$i=0
foreach($logRoot in @($paths|Where-Object {$_}|Select-Object -Unique)){
    if(-not(Test-Path -LiteralPath $logRoot)){continue};$i++
    # Exclude Runtime/RTS identity snapshots and all software/data backups.
    foreach($folder in @('Oper','Error','Camera','Model','Launcher','Installer')){
        $source=Join-Path $logRoot $folder
        if(-not(Test-Path -LiteralPath $source)){continue}
        $dest=Join-Path $OutputDirectory ("Logs$i\$folder");[IO.Directory]::CreateDirectory($dest)|Out-Null
        Get-ChildItem -LiteralPath $source -File|Sort-Object LastWriteTime -Descending|Select-Object -First 8|ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $dest}
        if($folder -eq 'Installer'){
            foreach($session in Get-ChildItem -LiteralPath $source -Directory|Sort-Object LastWriteTime -Descending|Select-Object -First 8){
                $sessionDest=Join-Path $dest $session.Name;[IO.Directory]::CreateDirectory($sessionDest)|Out-Null
                foreach($name in @('dependency-report.json','dependency-summary.txt','configure-error.txt','lifecycle-error.txt','deployment-result.json','vpp-check.txt','gpu-check.txt','parameter-check.txt')){
                    $file=Join-Path $session.FullName $name
                    if(Test-Path -LiteralPath $file -PathType Leaf){Copy-Item -LiteralPath $file -Destination $sessionDest}
                }
            }
        }
    }
}
if($p){
    $vpp=[string]$p.p_Paf.strVPPFilePath
    $model=[string]$p.p_DL.modelPath
    if(-not [IO.Path]::IsPathRooted($model)){$model=Join-Path (Join-Path $root 'App') $model}
    $resources=@()
    if(Test-Path -LiteralPath $vpp -PathType Leaf){$resources+=@{Role='WorkingVPP';Path=$vpp;SHA256=(Get-FileHash -LiteralPath $vpp).Hash}}
    if(Test-Path -LiteralPath $model -PathType Container){foreach($file in Get-ChildItem -LiteralPath $model -File){$resources+=@{Role='Model';Path=$file.FullName;SHA256=(Get-FileHash -LiteralPath $file.FullName).Hash}}}
    $resources|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $OutputDirectory 'resource-hashes.json') -Encoding UTF8
}
foreach($name in @('Release.json','RuntimePaths.json','payload-manifest.csv')){if(Test-Path -LiteralPath (Join-Path $root $name)){Copy-Item -LiteralPath (Join-Path $root $name) -Destination $OutputDirectory}}
Get-ChildItem -LiteralPath (Join-Path $root 'App') -Filter '*.dll' -File|ForEach-Object {[pscustomobject]@{Name=$_.Name;FileVersion=$_.VersionInfo.FileVersion;SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $OutputDirectory 'software-files.json') -Encoding UTF8
Write-Output "Saved diagnostics without passwords, authorization files or RTS: $OutputDirectory"
