param([string]$BuildPath,[string]$ChecksName='Checks')
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$build=if($BuildPath){$BuildPath}else{Join-Path $audit 'Build\Output'}
$checks=Join-Path $audit $ChecksName
New-Item -ItemType Directory -Path $checks -Force | Out-Null
$references=@('/r:System.Windows.Forms.dll','/r:System.Drawing.dll',('/r:'+(Join-Path $build 'CommonCls.dll')),('/r:'+(Join-Path $build 'xbVP_Control.dll')))
foreach($file in Get-ChildItem -LiteralPath $build -Filter 'Cognex*.dll') { $references+=('/r:'+$file.FullName) }
$exe=Join-Path $checks 'FromCamChecks.exe'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:exe "/out:$exe" @references (Join-Path $PSScriptRoot 'FromCamChecks.cs')
if($LASTEXITCODE -ne 0) { throw 'Check compilation failed' }
$legacy='E:\jieyawenjian\VB_Det\打包记录\20261022_权限与新机初始化\Build\Output\xbVP_Control.dll'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:library ('/out:'+(Join-Path $checks 'LegacyCaller.dll')) /r:System.Windows.Forms.dll /r:System.Drawing.dll ('/r:'+$legacy) (Join-Path $PSScriptRoot 'LegacyCaller.cs')
if($LASTEXITCODE -ne 0) { throw 'Original binary interface caller compilation failed' }
Copy-Item -LiteralPath (Join-Path $build '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
$start=New-Object System.Diagnostics.ProcessStartInfo
$start.FileName=$exe
$start.Arguments='"'+$build+'" "'+$checks+'" "E:\jieyawenjian\VB_Det\bin\VPP\LD.vpp"'
$start.UseShellExecute=$false
$start.CreateNoWindow=$true
$start.RedirectStandardOutput=$true
$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start)
$stdout=$process.StandardOutput.ReadToEnd()
$stderr=$process.StandardError.ReadToEnd()
$process.WaitForExit()
($stdout+$stderr) | Set-Content -LiteralPath (Join-Path $checks 'checks.txt') -Encoding UTF8
Get-Content -LiteralPath (Join-Path $checks 'checks.txt') -Tail 12
if($process.ExitCode -ne 0) { throw 'Actual assembly regression failed' }
