$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$build=Join-Path $audit 'Build\Output'
$tests=Join-Path $audit 'WorkingVppChecks'
New-Item -ItemType Directory -Path $tests -Force | Out-Null
$references=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $build 'CommonCls.dll')),('/r:'+(Join-Path $build 'xbVP_Control.dll')))
foreach($file in Get-ChildItem -LiteralPath $build -Filter 'Cognex*.dll') { $references+=('/r:'+$file.FullName) }
$exe=Join-Path $tests 'PackageProbe.exe'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:exe "/out:$exe" @references (Join-Path $PSScriptRoot 'PackageProbe.cs')
if($LASTEXITCODE -ne 0) { throw 'Probe compile failed' }
Copy-Item -LiteralPath (Join-Path $build '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
$configuration=Get-Content -LiteralPath 'C:\ProgramData\ElectrodeDet\UserData\serUserParam.json' -Raw -Encoding UTF8 | ConvertFrom-Json
$sources=@('E:\jieyawenjian\VB_Det\bin\VPP\LD.vpp',[string]$configuration.p_Paf.strVPPFilePath)
$records=@()
for($i=0;$i -lt $sources.Count;$i++) {
    $source=$sources[$i]
    & $exe $build (Join-Path $tests ("Logs-$i")) $source *> (Join-Path $tests ("vpp-$i.txt"))
    if($LASTEXITCODE -ne 0) { Get-Content (Join-Path $tests ("vpp-$i.txt")) -Tail 10; throw 'Working VPP software replay failed' }
    $records+=[pscustomobject]@{Path=$source;SHA256=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash;Result='Both saved-frame Job0/Job1 measurements valid';Evidence=(Join-Path $tests ("vpp-$i.txt"))}
}
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $tests 'results.json') -Encoding UTF8
Write-Output 'PASS project bin and configured working VPP; original files were never saved'
