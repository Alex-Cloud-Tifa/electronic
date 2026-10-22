[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InstallRoot,
    [Parameter(Mandatory=$true)][string]$ReportDirectory,
    [string]$CudaRoot, [string]$CudnnBin, [string]$MvsBin,
    [switch]$Apply, [switch]$AllowMissingDependencies
)
throw 'RC05_TEST_ONLY_INTENTIONAL_POSTCHECK_FAILURE'
try {
    if (-not [Environment]::Is64BitProcess) { throw 'Use x64 Windows PowerShell.' }
    . (Join-Path $PSScriptRoot 'RuntimeSupport.ps1')
    [IO.Directory]::CreateDirectory($ReportDirectory) | Out-Null
    $lock = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'GPU50-runtime-lock.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $previous = $null
    $settingsFile = Join-Path $InstallRoot 'RuntimePaths.json'
    if (Test-Path -LiteralPath $settingsFile) {
        try { $previous = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
    }
    if (-not $CudaRoot -and $previous.CudaRoot -and (Test-LockedRoot $previous.CudaRoot 'CudaBin' $lock)) { $CudaRoot = $previous.CudaRoot }
    if (-not $CudnnBin -and $previous.CudnnBin -and (Test-LockedRoot $previous.CudnnBin 'CudnnBin' $lock)) { $CudnnBin = $previous.CudnnBin }
    $gpu = Find-GpuPaths $lock $CudaRoot $CudnnBin
    $mvs = Find-MvsRuntime $MvsBin $previous.MvsBin
    $findings = @(Get-EnvironmentFindings)
    $missing = @($findings | Where-Object { -not $_.Passed } | ForEach-Object Name)
    if (-not $gpu.CudaRoot) { $missing += 'CUDA12.8.0 version and locked hashes' }
    if (-not $gpu.CudnnBin) { $missing += 'cuDNN9.14.0.64 CUDA12 locked hashes' }
    if (-not $mvs.Found) { $missing += 'MVS x64 4.8.x native runtime: signature, dependencies and wrapper exports' }
    $report = [ordered]@{
        Batch='20261021_50Series_RC04_Installer';Time=(Get-Date).ToString('o');Is64BitProcess=$true
        Gpu=$gpu;Mvs=$mvs;Findings=$findings;Missing=$missing;AllowMissingDependencies=[bool]$AllowMissingDependencies
        Halcon=[ordered]@{RequiredForCurrentABFlow=$false;NativeBundled=$false;Reason='Current MVS/Cognex/OpenCV/Paddle/VPP flow; HALCON legacy features require official runtime and license separately.'}
        Boundary='SDK version/exports/load only. Camera/driver communication, licensing, GPU inference and physical IO require corresponding acceptance.'
    }
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $ReportDirectory 'dependency-report.json') -Encoding UTF8
    @('ElectrodeDet RC04 dependency check',('Missing: ' + ($missing -join ', ')),('MVS status: '+$mvs.Status),'HALCON native runtime: optional for current A/B flow.','Boundary: File and API checks do not replace real device acceptance.') |
        Set-Content -LiteralPath (Join-Path $ReportDirectory 'dependency-summary.txt') -Encoding ASCII
    if ($missing.Count -and -not $AllowMissingDependencies) { exit 2 }
    if ($Apply) {
        & (Join-Path $InstallRoot 'Verify-Installed.ps1') -InstallRoot $InstallRoot
        $settings = [ordered]@{
            SchemaVersion=2;CudaRoot=$gpu.CudaRoot;CudnnBin=$gpu.CudnnBin
            MvsBin=$mvs.Directory;MvsVersion=$mvs.FileVersion;MvsSHA256=$mvs.SHA256
            LogDirectory=(Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'ElectrodeDet\Logs\Launcher')
        }
        $temporary=$settingsFile+'.new'
        try {
            $settings | ConvertTo-Json | Set-Content -LiteralPath $temporary -Encoding UTF8
            if (Test-Path -LiteralPath $settingsFile) { [IO.File]::Replace($temporary,$settingsFile,($settingsFile+'.bak')) }
            else { [IO.File]::Move($temporary,$settingsFile) }
        } finally { if (Test-Path -LiteralPath $temporary) { [IO.File]::Delete($temporary) } }
        Copy-Item -LiteralPath $settingsFile -Destination (Join-Path $ReportDirectory 'RuntimePaths.generated.json') -Force
    }
    exit 0
} catch {
    [Console]::Error.WriteLine($_.Exception.ToString())
    if (Test-Path -LiteralPath $ReportDirectory) { $_.Exception.ToString() | Set-Content -LiteralPath (Join-Path $ReportDirectory 'configure-error.txt') -Encoding UTF8 }
    exit 1
}
