$ErrorActionPreference = 'Stop'
$audit = $PSScriptRoot
$build = 'E:\jieyawenjian\VB_Det\bin'
python (Join-Path $audit 'generate-ui-checks.py')
if ($LASTEXITCODE -ne 0) {throw 'Generate UI checks failed'}
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll')
$refs += @(Get-ChildItem -LiteralPath $build -Filter 'Cognex*.dll' | ForEach-Object {$_.FullName})
$refs += @((Join-Path $build 'CommonCls.dll'),(Join-Path $build 'xbVP_Control.dll'),(Join-Path $build 'HalconDotNet.dll'))
$compilerArgs = @('/nologo','/target:exe','/platform:x64',"/out:$audit\Regression.exe")
$compilerArgs += @($refs | ForEach-Object {"/reference:$_"})
$compilerArgs += Join-Path $audit 'Regression.cs'
$compilerArgs += Join-Path $audit 'ParamUiChecks.cs'
$compilerArgs += Join-Path $audit 'UiLogChecks.cs'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' @compilerArgs
if ($LASTEXITCODE -ne 0) {throw 'Regression compile failed'}
$config = [xml](Get-Content -LiteralPath (Join-Path $build '电极帽缺陷检测.exe.config') -Raw)
$binding = $config.SelectSingleNode("//*[local-name()='assemblyBinding']")
$probe = $config.CreateElement('probing','urn:schemas-microsoft-com:asm.v1')
$probe.SetAttribute('privatePath','.')
[void]$binding.AppendChild($probe)
$config.Save((Join-Path $audit 'Regression.exe.config'))
$ErrorActionPreference = 'Continue'
& (Join-Path $audit 'Regression.exe') $audit *> (Join-Path $audit 'regression-results.txt')
$status = $LASTEXITCODE
Get-Content -LiteralPath (Join-Path $audit 'regression-results.txt') -Tail 22
exit $status
