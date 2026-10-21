param([string]$BuildRoot='')
$ErrorActionPreference='Stop'
$audit=$PSScriptRoot
$build=if($BuildRoot){$BuildRoot}else{Join-Path $audit 'build'}
python (Join-Path $audit 'generate-ui-checks.py')
if($LASTEXITCODE -ne 0){throw 'UI extraction failed'}
$refs=@('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll')
$refs+=@(Get-ChildItem -LiteralPath $build -Filter 'Cognex*.dll' | ForEach-Object {$_.FullName})
$refs+=@((Join-Path $build 'CommonCls.dll'),(Join-Path $build 'xbVP_Control.dll'),(Join-Path $build 'HalconDotNet.dll'))
$compilerArgs=@('/nologo','/target:exe','/platform:x64',"/out:$audit\CalibrationAndChecks.exe")
$compilerArgs+=@($refs|ForEach-Object {"/reference:$_"})
$compilerArgs+=@((Join-Path $audit 'CalibrationAndChecks.cs'),(Join-Path $audit 'ParamUiChecks.cs'),(Join-Path $audit 'DisplayChecks.cs'))
& 'E:/VS-IDE/MSBuild/Current/Bin/Roslyn/csc.exe' @compilerArgs
if($LASTEXITCODE -ne 0){throw 'Check compilation failed'}
Copy-Item -LiteralPath (Join-Path $build '电极帽缺陷检测.exe.config') -Destination (Join-Path $audit 'CalibrationAndChecks.exe.config') -Force
$ErrorActionPreference='Continue'
& (Join-Path $audit 'CalibrationAndChecks.exe') $audit $build *> (Join-Path $audit 'checks-results.txt')
$status=$LASTEXITCODE
Get-Content -LiteralPath (Join-Path $audit 'checks-results.txt') -Tail 24
exit $status
