$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$app='E:\VB_Det_PACK\20261023_50Series_RC06_Installer\Input\App'
$refs=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $app 'CommonCls.dll')),('/r:'+(Join-Path $app 'xbVP_Control.dll')))
foreach($file in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){$refs+=('/r:'+$file.FullName)}
$exe=Join-Path $audit 'Checks\SaveRoundtrip.exe'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:exe "/out:$exe" @refs (Join-Path $PSScriptRoot 'SaveRoundtrip.cs')
if($LASTEXITCODE -ne 0){throw 'SaveRoundtrip compile failed'}
Copy-Item -LiteralPath (Join-Path $app '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
$start=New-Object Diagnostics.ProcessStartInfo
$start.FileName=$exe;$start.Arguments='"'+$app+'" "'+(Join-Path $audit 'Checks\SaveRoundtrip')+'"'
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start);$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
if(-not $process.WaitForExit(90000)){$process.Kill();throw 'Save check timeout'}
($stdout.Result+$stderr.Result)|Set-Content -LiteralPath (Join-Path $audit 'Checks\SaveRoundtrip.txt') -Encoding UTF8
if($process.ExitCode -ne 0){Get-Content (Join-Path $audit 'Checks\SaveRoundtrip.txt') -Tail 12;throw 'SaveRoundtrip failed'}
Get-Content (Join-Path $audit 'Checks\SaveRoundtrip.txt')
