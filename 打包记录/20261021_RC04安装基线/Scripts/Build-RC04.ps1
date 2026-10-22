param([string]$BatchRoot='E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$inputRoot=Join-Path $BatchRoot 'Input'
& (Join-Path $inputRoot 'Verify-Installed.ps1') -InstallRoot $inputRoot
$compiler='E:\jieyawenjian\Inno-Setup\Inno Setup 7\ISCC.exe'
$log=Join-Path $audit 'installer-build.log'
& $compiler (Join-Path $BatchRoot 'Installer\ElectrodeDet.iss') 2>&1 | Tee-Object -FilePath $log
if ($LASTEXITCODE -ne 0) { throw "ISCC failed: $LASTEXITCODE" }
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
$setup=Join-Path $BatchRoot 'Output\电极帽缺陷检测_Setup.exe'
@{File=$setup;Bytes=(Get-Item -LiteralPath $setup).Length;SHA256=(Get-ReleaseSha256 $setup);Signature=(Get-AuthenticodeSignature -LiteralPath $setup).Status.ToString();CompilerExitCode=0} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $audit 'setup-artifact.json') -Encoding UTF8
