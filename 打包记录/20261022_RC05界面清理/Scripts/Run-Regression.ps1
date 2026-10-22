param([string]$BuildDirectory)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
if(-not $BuildDirectory) { $BuildDirectory=Join-Path $audit 'Build\Output' }
$regression=Join-Path $audit 'Regression'
$references=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $BuildDirectory 'CommonCls.dll')),('/r:'+(Join-Path $BuildDirectory 'xbVP_Control.dll')))
foreach($file in Get-ChildItem -LiteralPath $BuildDirectory -Filter 'Cognex*.dll') { $references+=('/r:'+$file.FullName) }
$sources=@('CalibrationAndChecks.cs','ParamUiChecks.cs','DisplayChecks.cs') | ForEach-Object { Join-Path $regression $_ }
$executable=Join-Path $regression 'CalibrationAndChecks.exe'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /target:exe "/out:$executable" @references @sources
if($LASTEXITCODE -ne 0) { throw 'Regression compile failed' }
Copy-Item -LiteralPath (Join-Path $BuildDirectory '电极帽缺陷检测.exe.config') -Destination ($executable+'.config')
& $executable $regression $BuildDirectory *> (Join-Path $regression 'checks-results.txt')
if($LASTEXITCODE -ne 0) { Get-Content (Join-Path $regression 'checks-results.txt') -Tail 20;throw 'Regression failed' }
Get-Content (Join-Path $regression 'checks-results.txt') -Tail 8
