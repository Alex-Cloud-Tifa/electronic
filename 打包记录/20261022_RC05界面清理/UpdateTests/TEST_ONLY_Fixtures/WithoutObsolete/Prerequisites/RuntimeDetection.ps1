# This file is dot-sourced by RuntimeSupport.ps1. No device is opened by these checks.
function Find-MvsRuntime([string]$RuntimeDirectory, [string]$PreviousDirectory) {
    # Setup can inherit PSModulePath from a PowerShell 7 packaging host. Use this engine's own security module.
    Import-Module (Join-Path $PSHOME 'Modules\Microsoft.PowerShell.Security\Microsoft.PowerShell.Security.psd1') -ErrorAction Stop
    $candidates = @($RuntimeDirectory, $PreviousDirectory)
    foreach ($scope in @('Process','Machine','User')) {
        $vars = [Environment]::GetEnvironmentVariables($scope)
        foreach ($part in @(([string]$vars['PATH']) -split ';' | Where-Object { $_ })) { $candidates += $part }
        $root = [string]$vars['MVCAM_COMMON_RUNENV']
        if ($root) { $candidates += @($root, "$root\Runtime\Win64_x64", "$root\Libraries\win64", "$root\Lib\win64") }
    }
    foreach ($base in @(${env:CommonProgramFiles(x86)}, $env:CommonProgramFiles)) {
        if ($base) { $candidates += (Join-Path $base 'MVS\Runtime\Win64_x64') }
    }
    if ($RuntimeDirectory) { $candidates = @($RuntimeDirectory) }
    $rejections = @()
    foreach ($dir in @($candidates | Where-Object { $_ } | Select-Object -Unique)) {
        $file = Join-Path $dir 'MvCameraControl.dll'
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        try {
            if (-not (Test-X64Pe $file)) { throw 'Not an x64 native DLL' }
            $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($file).FileVersion
            if ($version -notmatch '^4\.8\.') { throw "Runtime family is not validated by this release: $version (expected 4.8.x)" }
            $signature = Get-AuthenticodeSignature -LiteralPath $file
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(Hikrobot|Hikvision|Hangzhou Hik)') { throw "Vendor signature did not validate: $($signature.Status)" }
            $probe = Join-Path $PSScriptRoot 'SdkProbe.exe'
            $exports = Join-Path $PSScriptRoot 'Mvs-required-exports.txt'
            $output = @(& $probe $file $exports 2>&1 | ForEach-Object ToString)
            if ($LASTEXITCODE -ne 0 -or ($output -join "`n") -notmatch 'VerifiedExports=') { throw ($output -join '; ') }
            $apiVersion = (($output | Where-Object { $_ -like 'SdkVersion=*' }) -replace '^SdkVersion=','')
            return [pscustomobject]@{
                Found=$true; Directory=[IO.Path]::GetFullPath($dir); File=[IO.Path]::GetFullPath($file)
                FileVersion=$version; ApiVersion=[string]$apiVersion; SHA256=(Get-FileDigest $file)
                Signature='Valid'; Probe=$output
                Status=if ($version -eq '4.8.0.3') { 'KnownBaselineApiPassed' } else { 'Newer48ApiPassed_HardwareAcceptancePending' }
                HardwareValidated=$false; Rejections=$rejections
            }
        } catch { $rejections += [pscustomobject]@{File=$file;Error=$_.Exception.ToString()} }
    }
    [pscustomobject]@{ Found=$false; Directory=$null; Status='MissingOrRejected'; HardwareValidated=$false; Rejections=$rejections }
}
function Get-EnvironmentFindings {
    $findings = New-Object 'System.Collections.Generic.List[object]'
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
    $findings.Add([pscustomobject]@{Name='.NET Framework >=4.7.2';Passed=($release -ge 461808);Evidence="$release"})
    foreach ($name in @('msvcr100.dll','msvcp100.dll','atl100.dll','msvcr120.dll','msvcp120.dll','vcruntime140.dll','vcruntime140_1.dll','msvcp140.dll','vcomp140.dll','MFPlat.dll')) {
        $file = Join-Path "$env:SystemRoot\System32" $name
        $findings.Add([pscustomobject]@{Name=$name;Passed=(Test-Path -LiteralPath $file);Evidence=$file})
    }
    $root = "$env:SystemRoot\Microsoft.NET\assembly\GAC_64\Cognex.VisionPro.Core"
    $vp = @(if (Test-Path -LiteralPath $root) {
        Get-ChildItem -LiteralPath $root -Filter Cognex.VisionPro.Core.dll -Recurse -File | Where-Object {
            [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Version.ToString() -eq '59.2.0.0'
        } | ForEach-Object FullName
    })
    $findings.Add([pscustomobject]@{Name='VisionPro Core 59.2 registered GAC';Passed=($vp.Count -gt 0);Evidence=($vp -join ';')})
    $findings.Add([pscustomobject]@{Name='NVIDIA x64 driver nvcuda.dll';Passed=(Test-Path -LiteralPath "$env:SystemRoot\System32\nvcuda.dll");Evidence="$env:SystemRoot\System32\nvcuda.dll"})
    return $findings.ToArray()
}
