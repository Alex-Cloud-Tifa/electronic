$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$build=Join-Path $audit 'Build\Output'
$tests=Join-Path $audit ('Checks-'+(Get-Date -Format 'HHmmss'))
New-Item -ItemType Directory -Path $tests -Force | Out-Null
$references=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $build 'CommonCls.dll')),('/r:'+(Join-Path $build 'xbVP_Control.dll')))
foreach($file in Get-ChildItem -LiteralPath $build -Filter 'Cognex*.dll') { $references+=('/r:'+$file.FullName) }
foreach($name in @('AuditChecks','PackageProbe')) {
    $exe=Join-Path $tests ($name+'.exe')
    & 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:exe "/out:$exe" @references (Join-Path $PSScriptRoot ($name+'.cs'))
    if($LASTEXITCODE -ne 0) { throw "$name compile failed" }
    Copy-Item -LiteralPath (Join-Path $build '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
}
& (Join-Path $tests 'AuditChecks.exe') $build $tests *> (Join-Path $tests 'checks.txt')
if($LASTEXITCODE -ne 0) { Get-Content (Join-Path $tests 'checks.txt') -Tail 18; throw 'Authorization/UI checks failed' }
foreach($batch in @('20261021_50Series_RC04_Installer','20261022_50Series_RC05_Installer')) {
    $app="E:\VB_Det_PACK\$batch\Input\App"
    & (Join-Path $tests 'PackageProbe.exe') $app (Join-Path $tests $batch) *> (Join-Path $tests ($batch+'.txt'))
    if($LASTEXITCODE -ne 0) { Get-Content (Join-Path $tests ($batch+'.txt')) -Tail 12; throw "$batch actual VPP check failed" }
}
Get-Content (Join-Path $tests 'checks.txt') -Tail 4
Write-Output "Actual RC04 and RC05 VPP checks passed. Evidence: $tests"
