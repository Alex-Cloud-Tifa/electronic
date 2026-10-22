param([string]$BatchRoot='E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$target=Join-Path $env:ProgramFiles 'ElectrodeDet'
$ps="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$setup=Join-Path $BatchRoot 'Output\电极帽缺陷检测_Setup.exe'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
$desktop=Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) '电极帽缺陷检测.lnk'
$menu=Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\电极帽缺陷检测\电极帽缺陷检测.lnk'
if ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $desktop) -or (Test-Path -LiteralPath $menu)) { throw 'Existing installation or shortcuts found; refusing to modify them.' }
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
$results=New-Object 'System.Collections.Generic.List[object]'
function Save-Results { $results | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $audit 'installer-tests.json') -Encoding UTF8 }
function Passed([string]$Name,$Evidence) { $results.Add([pscustomobject]@{Test=$Name;Passed=$true;Evidence=$Evidence}); Save-Results; Write-Host "PASS $Name" }
function Setup([string]$Phase) {
    $argsText='/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /TASKS="desktopicon" /LOG="'+(Join-Path $audit ($Phase+'.log'))+'"'
    $p=Start-Process -FilePath $setup -ArgumentList $argsText -WindowStyle Hidden -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw "$Phase failed: $($p.ExitCode)" }; Passed $Phase @{ExitCode=$p.ExitCode;AllowMissingDependencies=$false}
}
function Child([string]$File,[string[]]$Arguments,[bool]$ExpectedSuccess=$true) {
    & $ps -NoProfile -ExecutionPolicy Bypass -File $File @Arguments
    $status=$LASTEXITCODE
    if (($ExpectedSuccess -and $status -ne 0) -or (-not $ExpectedSuccess -and $status -eq 0)) { throw "Unexpected result $status from $File" }
    return $status
}
function Assert-FieldData {
    $entries=@(Get-Content -LiteralPath (Join-Path $audit 'field-data-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
    foreach ($entry in $entries) { if ((Get-ReleaseSha256 $entry.Path) -ne $entry.SHA256) { throw "Field data changed: $($entry.Path)" } }
    return $entries.Count
}
function Manifest([string]$Root) {
    $entries=@(foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName) {
        if ($file.Name -in @('payload-manifest.csv','payload-manifest.sha256','RuntimePaths.json')) { continue }
        [pscustomobject]@{RelativePath=$file.FullName.Substring($Root.Length+1);Bytes=$file.Length;SHA256=(Get-ReleaseSha256 $file.FullName)}
    })
    $entries | Export-Csv -LiteralPath (Join-Path $Root 'payload-manifest.csv') -NoTypeInformation -Encoding UTF8
    ((Get-ReleaseSha256 (Join-Path $Root 'payload-manifest.csv'))+'  payload-manifest.csv') | Set-Content -LiteralPath (Join-Path $Root 'payload-manifest.sha256') -Encoding ASCII
}
Setup 'install-default-strict'
[void](Test-ReleaseTree $target)
$config=Get-Content -LiteralPath (Join-Path $target 'RuntimePaths.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$config | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $audit 'installed-runtime-paths.json') -Encoding UTF8
if (-not $config.MvsBin -or $config.SchemaVersion -ne 2 -or -not $config.LogDirectory.StartsWith($env:ProgramData)) { throw 'Incorrect runtime path configuration' }
Passed 'actual-GPU-and-MVS-paths-generated' $config
$wsh=New-Object -ComObject WScript.Shell
foreach ($path in @($desktop,$menu)) {
    $link=$wsh.CreateShortcut($path)
    if ($link.TargetPath -ne (Join-Path $target 'Launch.cmd') -or $link.WorkingDirectory -ne (Join-Path $target 'App')) { throw 'Shortcut bypasses dedicated entry' }
}
Passed 'desktop-and-start-menu-dedicated-entry' $true
$ordinary=Join-Path $config.LogDirectory ('RC04-restricted-'+(Get-Date -Format yyyyMMdd_HHmmss)+'.json')
& 'E:\jieyawenjian\VB_Det\打包记录\20261020_RC03安装候选包\Scripts\Test-RestrictedPermissions.ps1' -InstallRoot $target -ReportFile $ordinary
Copy-Item -LiteralPath $ordinary -Destination (Join-Path $audit 'restricted-permissions.json')
Passed 'restricted-token-filesystem-permissions' 'Medium integrity; program files read-only; ProgramData Launcher writable. Separate real account not tested.'
[void](Child (Join-Path $target 'Launch.ps1') @('-CheckOnly'))
Passed 'installed-launcher-precheck' $true
[void](Child (Join-Path $target 'Launch.ps1') @('-VerifyGpu'))
Passed 'installed-native-GPU-inference' 'Independent memory-image probe; no camera, serial or main application.'
$bad=Join-Path $audit 'invalid-runtime-paths.json'
@{SchemaVersion=2;CudaRoot='Z:\RC04_missing_cuda';CudnnBin=$config.CudnnBin;MvsBin=$config.MvsBin;MvsSHA256=$config.MvsSHA256} | ConvertTo-Json | Set-Content -LiteralPath $bad -Encoding UTF8
[void](Child (Join-Path $target 'Launch.ps1') @('-CheckOnly','-RuntimePathsFile',$bad,'-RecordDirectory',(Join-Path $audit 'negative-launch')) $false)
Passed 'missing-CUDA-rejected' $true
Setup 'upgrade-default-strict'
[void](Test-ReleaseTree $target)
Passed 'data-preserved-after-upgrade' (Assert-FieldData)

# Clearly isolated mechanism fixtures: these are NOT production releases and never enter delivery.
$fixtureRoot=Join-Path $BatchRoot 'TestFixtures'
if (Test-Path -LiteralPath $fixtureRoot) { throw 'Test fixture directory already exists' }
[IO.Directory]::CreateDirectory($fixtureRoot) | Out-Null
$candidate=Join-Path $fixtureRoot 'TEST_ONLY_target'
Copy-Item -LiteralPath (Join-Path $BatchRoot 'Input') -Destination $candidate -Recurse
$release=Get-Content -LiteralPath (Join-Path $candidate 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$release.ReleaseId='RC04_TEST_ONLY_SUCCESS';$release | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $candidate 'Release.json') -Encoding UTF8
'RC04 mechanism self-test; not a production file.' | Set-Content -LiteralPath (Join-Path $candidate 'Maintenance\UpdateSelfTest.txt') -Encoding ASCII
Manifest $candidate
$bundle=Join-Path $fixtureRoot 'TEST_ONLY_update'
[void](Child (Join-Path $BatchRoot 'Installer\更新工具\Create-Update.ps1') @('-BaseRelease',(Join-Path $BatchRoot 'Input'),'-TargetRelease',$candidate,'-OutputDirectory',$bundle))
$planFile=Join-Path $bundle 'update-plan.json';$planOriginal=[IO.File]::ReadAllText($planFile)
$plan=$planOriginal | ConvertFrom-Json;$plan.BaseReleaseId='WRONG_BASE';$plan | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $planFile -Encoding UTF8
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$bundle) $false)
[IO.File]::WriteAllText($planFile,$planOriginal,(New-Object Text.UTF8Encoding($true)))
[void](Test-ReleaseTree $target);Passed 'update-wrong-base-rejected-before-write' $true
$change=Join-Path $bundle 'Payload\Maintenance\UpdateSelfTest.txt';$original=[IO.File]::ReadAllBytes($change)
'tamper' | Add-Content -LiteralPath $change
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$bundle) $false)
[IO.File]::WriteAllBytes($change,$original)
[void](Test-ReleaseTree $target);Passed 'update-tamper-rejected-before-write' $true
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$bundle))
if ((Get-Content -LiteralPath (Join-Path $target 'Release.json') -Raw | ConvertFrom-Json).ReleaseId -ne $release.ReleaseId) { throw 'Update target ID missing' }
[void](Test-ReleaseTree $target)
$backup=Get-ChildItem -LiteralPath (Join-Path $target '.ElectrodeDetUpdate') -Directory | Sort-Object Name -Descending | Select-Object -First 1
Passed 'file-level-update-applied' @{BackupId=$backup.Name;Changed=@((Get-Content -LiteralPath $planFile -Raw | ConvertFrom-Json).Changed).Count;ZipBytes=(Get-Item -LiteralPath ($bundle+'.zip')).Length}
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-Rollback','-BackupId',$backup.Name))
[void](Test-ReleaseTree $target)
if (Test-Path -LiteralPath (Join-Path $target 'Maintenance\UpdateSelfTest.txt')) { throw 'Rollback retained a newly introduced software file' }
Passed 'explicit-update-rollback-restores-RC04' $true

$release.ReleaseId='RC04_TEST_ONLY_FAILURE';$release | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $candidate 'Release.json') -Encoding UTF8
$configure=Join-Path $candidate 'Prerequisites\Configure-Runtime.ps1'
$content=[IO.File]::ReadAllText($configure).Replace("`$ErrorActionPreference = 'Stop'","throw 'RC04_TEST_ONLY_INTENTIONAL_RUNTIME_FAILURE'")
[IO.File]::WriteAllText($configure,$content,(New-Object Text.UTF8Encoding($true)))
Manifest $candidate
$failure=Join-Path $fixtureRoot 'TEST_ONLY_failure_update'
[void](Child (Join-Path $BatchRoot 'Installer\更新工具\Create-Update.ps1') @('-BaseRelease',(Join-Path $BatchRoot 'Input'),'-TargetRelease',$candidate,'-OutputDirectory',$failure))
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$failure) $false)
[void](Test-ReleaseTree $target)
if ((Get-Content -LiteralPath (Join-Path $target 'Release.json') -Raw | ConvertFrom-Json).ReleaseId -ne $BatchRoot.Split('\')[-1] -or (Test-Path -LiteralPath (Join-Path $target 'update-in-progress.json'))) { throw 'Automatic recovery did not restore base release' }
Passed 'post-write-runtime-failure-automatically-rolled-back' $true

# Apply the success fixture again to prove uninstall removes files unknown to original Inno file log.
[void](Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$bundle))
Passed 'data-preserved-after-updates-and-rollbacks' (Assert-FieldData)
$uninstall=Start-Process -FilePath (Join-Path $target 'unins000.exe') -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="'+(Join-Path $audit 'uninstall.log')+'"') -WindowStyle Hidden -PassThru -Wait
if ($uninstall.ExitCode -ne 0) { throw "Uninstall failed: $($uninstall.ExitCode)" }
foreach ($path in @($key,$desktop,$menu,(Join-Path $target 'App\电极帽缺陷检测.exe'),(Join-Path $target 'Maintenance\UpdateSelfTest.txt'),(Join-Path $target '.ElectrodeDetUpdate'))) { if(Test-Path -LiteralPath $path){throw "Uninstall retained software: $path"} }
Passed 'uninstall-removes-full-and-incremental-software' @{ExitCode=$uninstall.ExitCode;PreservedFieldFiles=(Assert-FieldData)}
Write-Host 'RC04 installation and update mechanism tests completed. Full main application and hardware were not started.'
