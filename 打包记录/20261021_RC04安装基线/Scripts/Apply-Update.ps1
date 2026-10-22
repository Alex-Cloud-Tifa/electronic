[CmdletBinding()]
param([string]$PackageDirectory,[switch]$Rollback,[string]$BackupId)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
$principal=New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Administrator rights required for program updates.' }
$maintenance=Join-Path $root '.ElectrodeDetUpdate'
$marker=Join-Path $root 'update-in-progress.json'
$created=$false; $mutex=New-Object Threading.Mutex($false,'Global\VisionBasedLaser_LaserRemoveGlue',[ref]$created)
if (-not $created) { $mutex.Dispose(); throw 'Close the application normally before updating or recovering.' }
$logRoot=Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'ElectrodeDet\Logs\Installer'
[IO.Directory]::CreateDirectory($logRoot) | Out-Null
$log=Join-Path $logRoot ('update_'+(Get-Date -Format yyyyMMdd_HHmmss_fff)+'.json')
$backup=$null; $journal=$null
function Save-Journal { $script:journal | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $script:backup 'journal.json') -Encoding UTF8 }
function Restore-Update([string]$Directory) {
    $state=Get-Content -LiteralPath (Join-Path $Directory 'journal.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($state.State -eq 'Completed') {
        $current=Get-Content -LiteralPath (Join-Path $script:root 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($current.ReleaseId -ne $state.TargetReleaseId -or (Get-ReleaseSha256 (Join-Path $script:root 'payload-manifest.csv')) -ne $state.TargetManifestSHA256) { throw 'Recovery backup does not match the current release. Recover updates in reverse order.' }
    } elseif ($state.State -notin @('Prepared','Applying')) { throw 'This recovery backup has already been restored or is invalid.' }
    # Verify every recovery file before changing any destination.
    foreach ($entry in $state.Files) {
        [void](Resolve-ReleasePath $script:root $entry.RelativePath)
        if ($entry.Existed -and (Get-ReleaseSha256 (Resolve-ReleasePath (Join-Path $Directory 'Files') $entry.RelativePath)) -ne $entry.SHA256) { throw 'Recovery backup changed' }
    }
    foreach ($entry in $state.Files) {
        $destination=Resolve-ReleasePath $script:root $entry.RelativePath
        if ($entry.Existed) {
            $source=Resolve-ReleasePath (Join-Path $Directory 'Files') $entry.RelativePath
            if ((Get-ReleaseSha256 $source) -ne $entry.SHA256) { throw 'Recovery backup changed' }
            [IO.Directory]::CreateDirectory((Split-Path $destination -Parent)) | Out-Null
            [IO.File]::Copy($source,$destination,$true)
        } elseif (Test-Path -LiteralPath $destination -PathType Leaf) { [IO.File]::Delete($destination) }
    }
    [void](Test-ReleaseTree $script:root)
    $state.State='RolledBack'; $state | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Directory 'journal.json') -Encoding UTF8
    if (Test-Path -LiteralPath $script:marker) { [IO.File]::Delete($script:marker) }
}
try {
    if ($Rollback) {
        if (-not $BackupId -and (Test-Path -LiteralPath $marker)) { $BackupId=(Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json).BackupId }
        if ($BackupId -notmatch '^[a-zA-Z0-9_-]+$') { throw 'A valid BackupId is required' }
        $backup=Resolve-ReleasePath $maintenance $BackupId
        Restore-Update $backup
        @{Status='RolledBack';BackupId=$BackupId;Time=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $log -Encoding UTF8
        exit 0
    }
    if (Test-Path -LiteralPath $marker) { throw 'An unfinished update exists. Run Maintenance\Apply-Update.ps1 -Rollback as administrator.' }
    [void](Test-ReleaseTree $root)
    $package=[IO.Path]::GetFullPath($PackageDirectory)
    $plan=Get-Content -LiteralPath (Join-Path $package 'update-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $release=Get-Content -LiteralPath (Join-Path $root 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($plan.SchemaVersion -ne 1 -or $plan.BaseReleaseId -ne $release.ReleaseId -or $plan.BaseManifestSHA256 -ne (Get-ReleaseSha256 (Join-Path $root 'payload-manifest.csv'))) { throw 'Update base release/hash mismatch. Use the correct update or full Setup.' }
    $targetRoot=Join-Path $package 'Target'
    if ((Get-ReleaseSha256 (Join-Path $targetRoot 'payload-manifest.csv')) -ne $plan.TargetManifestSHA256) { throw 'Target manifest differs from update plan' }
    $targetEntries=@(Read-ReleaseManifest $targetRoot); $targetMap=@{}
    foreach ($entry in $targetEntries) { $targetMap[$entry.RelativePath]=$entry }
    foreach ($relative in @($plan.Changed)) {
        if (-not $targetMap.ContainsKey($relative)) { throw 'Changed path is not in target manifest' }
        $source=Resolve-ReleasePath (Join-Path $package 'Payload') $relative
        if ((Get-ReleaseSha256 $source) -ne $targetMap[$relative].SHA256) { throw "Update payload differs: $relative" }
    }
    # Prove the complete target can be formed, before touching the installed files.
    foreach ($entry in $targetEntries) {
        if ($entry.RelativePath -in @($plan.Changed)) { continue }
        $source=Resolve-ReleasePath $root $entry.RelativePath
        if ((Get-ReleaseSha256 $source) -ne $entry.SHA256) { throw "Unchanged file is not available: $($entry.RelativePath)" }
    }
    $oldMap=@{}; foreach ($entry in @(Read-ReleaseManifest $root)) { $oldMap[$entry.RelativePath]=$entry }
    foreach ($relative in @($plan.Removed)) { if (-not $oldMap.ContainsKey($relative) -or $targetMap.ContainsKey($relative)) { throw 'Invalid removed file list' } }
    foreach ($relative in $oldMap.Keys) { if (-not $targetMap.ContainsKey($relative) -and $relative -notin @($plan.Removed)) { throw 'Incomplete removed file list' } }
    $targetInfoPath=if ('Release.json' -in @($plan.Changed)) { Join-Path $package 'Payload\Release.json' } else { Join-Path $root 'Release.json' }
    $targetInfo=Get-Content -LiteralPath $targetInfoPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($targetInfo.SchemaVersion -ne 1 -or $targetInfo.ReleaseId -ne $plan.TargetReleaseId -or $targetInfo.AppId -ne $release.AppId -or $targetInfo.Architecture -ne $release.Architecture) { throw 'Target release metadata does not match this product' }
    $id=(Get-Date -Format yyyyMMdd_HHmmss)+'_'+[guid]::NewGuid().ToString('N').Substring(0,8)
    $backup=Resolve-ReleasePath $maintenance $id
    [IO.Directory]::CreateDirectory((Join-Path $backup 'Files')) | Out-Null
    $paths=@(@($plan.Changed)+@($plan.Removed)+@('payload-manifest.csv','payload-manifest.sha256','RuntimePaths.json','RuntimePaths.json.bak') | Select-Object -Unique)
    $states=@(foreach ($relative in $paths) {
        $file=Resolve-ReleasePath $root $relative; $exists=Test-Path -LiteralPath $file -PathType Leaf; $sha=$null
        if ($exists) {
            $sha=Get-ReleaseSha256 $file; $copy=Resolve-ReleasePath (Join-Path $backup 'Files') $relative
            [IO.Directory]::CreateDirectory((Split-Path $copy -Parent)) | Out-Null; [IO.File]::Copy($file,$copy,$false)
        }
        [pscustomobject]@{RelativePath=$relative;Existed=$exists;SHA256=$sha}
    })
    $journal=[ordered]@{State='Prepared';BackupId=$id;BaseReleaseId=$plan.BaseReleaseId;TargetReleaseId=$plan.TargetReleaseId;TargetManifestSHA256=$plan.TargetManifestSHA256;Files=$states;Time=(Get-Date).ToString('o')}
    Save-Journal
    @{BackupId=$id;TargetReleaseId=$plan.TargetReleaseId} | ConvertTo-Json | Set-Content -LiteralPath $marker -Encoding UTF8
    $journal.State='Applying'; Save-Journal
    foreach ($relative in @($plan.Changed)) {
        $source=Resolve-ReleasePath (Join-Path $package 'Payload') $relative; $destination=Resolve-ReleasePath $root $relative
        [IO.Directory]::CreateDirectory((Split-Path $destination -Parent)) | Out-Null; [IO.File]::Copy($source,$destination,$true)
    }
    foreach ($relative in @($plan.Removed)) { [IO.File]::Delete((Resolve-ReleasePath $root $relative)) }
    foreach ($name in @('payload-manifest.csv','payload-manifest.sha256')) { [IO.File]::Copy((Join-Path $targetRoot $name),(Join-Path $root $name),$true) }
    [void](Test-ReleaseTree $root)
    $ps="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    & $ps -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Prerequisites\Configure-Runtime.ps1') -InstallRoot $root -ReportDirectory (Join-Path $logRoot ('update_runtime_'+$id)) -Apply
    if ($LASTEXITCODE -ne 0) { throw 'Target runtime configuration failed' }
    $journal.State='Completed'; Save-Journal
    [IO.File]::Delete($marker)
    $journal | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $log -Encoding UTF8
    Write-Host "Update completed. Recovery backup: $id"
    exit 0
} catch {
    $errorText=$_.Exception.ToString()
    if ($backup -and $journal -and (Test-Path -LiteralPath $marker)) {
        try { Restore-Update $backup } catch { $errorText += "`nRecovery also failed: "+$_.Exception.ToString() }
    }
    @{Status='Failed';Error=$errorText;Time=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $log -Encoding UTF8
    [Console]::Error.WriteLine($errorText); exit 1
} finally { $mutex.Dispose() }
