$ErrorActionPreference='Stop'
$Resume=$args -contains '-Resume'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261022_50Series_RC05_Installer'
$base='E:\VB_Det_PACK\20261021_50Series_RC04_Installer'
$target=Join-Path $env:ProgramFiles 'ElectrodeDet'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
$ps="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
if(-not $Resume -and ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath $key))) { throw 'Existing installation/test root found; refusing to overwrite it' }
. (Join-Path $batch 'Installer\更新工具\ReleaseFunctions.ps1')
if($Resume) {
    $record=Get-ItemProperty -LiteralPath $key
    if([IO.Path]::GetFullPath($record.InstallLocation).TrimEnd('\') -ne [IO.Path]::GetFullPath($target).TrimEnd('\')) { throw 'Resume is limited to this exact isolated test installation' }
    if(-not (Test-Path -LiteralPath (Join-Path $audit 'RC05-new-install-strict.log'))) { throw 'Own first-install log is required for resume' }
    [void](Test-ReleaseTree $target)
    if((Get-Content -LiteralPath (Join-Path $target 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json).ReleaseId -ne '20261022_50Series_RC05_Installer') { throw 'Resume expected the just-installed RC05 test release' }
}
$results=New-Object 'System.Collections.Generic.List[object]'
function Passed([string]$name,$evidence=$true) {
    $results.Add([pscustomobject]@{Test=$name;Passed=$true;Evidence=$evidence})
    $results | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $audit 'installer-tests.json') -Encoding UTF8
    Write-Output "PASS $name"
}
function Assert-Fields {
    $protected=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach($file in $protected) {
        if((Get-ReleaseSha256 $file.Path) -ne $file.SHA256) { throw "Protected file changed: $($file.Path)" }
    }
}
function Install([string]$setup,[string]$phase) {
    $arguments='/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /TASKS="" /DIR="'+$target+'" /LOG="'+(Join-Path $audit ($phase+'.log'))+'"'
    $process=Start-Process -FilePath $setup -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if($process.ExitCode -ne 0) { throw "$phase failed: $($process.ExitCode)" }
    [void](Test-ReleaseTree $target)
    Assert-Fields
    Passed $phase @{ExitCode=$process.ExitCode;InstallDirectory=$target;AllowMissingDependencies=$false}
}
function Child([string]$script,[string[]]$arguments,[bool]$success=$true) {
    $preference=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $output=& $ps -NoProfile -ExecutionPolicy Bypass -File $script @arguments 2>&1
        $code=$LASTEXITCODE
    } finally { $ErrorActionPreference=$preference }
    $output | Out-String | Add-Content -LiteralPath (Join-Path $audit 'installer-child-output.txt') -Encoding UTF8
    if(($success -and $code -ne 0) -or (-not $success -and $code -eq 0)) { throw "Unexpected exit code $code from $script" }
}
function Uninstall([string]$phase) {
    $uninstaller=Join-Path $target 'unins000.exe'
    if(-not (Test-Path -LiteralPath $uninstaller)) { throw 'Test uninstaller is missing' }
    $record=Get-ItemProperty -LiteralPath $key
    if([IO.Path]::GetFullPath($record.InstallLocation).TrimEnd('\') -ne [IO.Path]::GetFullPath($target).TrimEnd('\')) { throw 'Uninstall registry does not identify this isolated test root' }
    $process=Start-Process -FilePath $uninstaller -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="'+(Join-Path $audit ($phase+'.log'))+'"') -WindowStyle Hidden -PassThru -Wait
    if($process.ExitCode -ne 0) { throw "Uninstall failed: $($process.ExitCode)" }
    Start-Sleep -Seconds 2
    if((Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath (Join-Path $target 'App\电极帽缺陷检测.exe'))) { throw 'Uninstall retained product registration or main program' }
    Assert-Fields
    Passed $phase
}
function Assert-Release([string]$expected) {
    [void](Test-ReleaseTree $target)
    if((Get-Content -LiteralPath (Join-Path $target 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json).ReleaseId -ne $expected) { throw 'Unexpected installed release ID' }
}
function BackupId {
    return (Get-ChildItem -LiteralPath (Join-Path $target '.ElectrodeDetUpdate') -Directory | Sort-Object Name -Descending | Select-Object -First 1).Name
}
function Apply([string]$package) { Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$package) }
function Rollback([string]$id) { Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-Rollback','-BackupId',$id) }

$setup=Join-Path $batch 'Output\电极帽缺陷检测_Setup.exe'
$baseSetup=Join-Path $base 'Output\电极帽缺陷检测_Setup.exe'
$bundle=Join-Path $batch 'Updates\RC04_to_RC05'
if($Resume) { Assert-Fields;Passed 'RC05-new-install-strict' 'First install completed before a PS5 audit-array parsing issue; own target manifest and all protected hashes now verified' }
else { Install $setup 'RC05-new-install-strict' }
Child (Join-Path $target 'Launch.ps1') @('-CheckOnly')
Passed 'RC05-installed-launcher-precheck'
Child (Join-Path $target 'Launch.ps1') @('-VerifyGpu')
Passed 'RC05-installed-independent-GPU-inference'
Install $setup 'RC05-same-version-repair-strict'
Uninstall 'RC05-new-install-uninstall-preserves-field-data'

Install $baseSetup 'RC04-baseline-install-strict'
Assert-Release '20261021_50Series_RC04_Installer'
$tests=Join-Path $audit 'UpdateTests'
New-Item -ItemType Directory -Path $tests -Force | Out-Null
$wrong=Join-Path $tests 'WrongBase'
Copy-Item -LiteralPath $bundle -Destination $wrong -Recurse
$planPath=Join-Path $wrong 'update-plan.json'
$plan=Get-Content -LiteralPath $planPath -Raw -Encoding UTF8 | ConvertFrom-Json
$plan.BaseReleaseId='TEST_ONLY_WRONG_BASE';$plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $planPath -Encoding UTF8
Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$wrong) $false
Assert-Release '20261021_50Series_RC04_Installer';Passed 'wrong-base-update-rejected-before-write'
$tampered=Join-Path $tests 'Tampered'
Copy-Item -LiteralPath $bundle -Destination $tampered -Recurse
'TEST_ONLY_TAMPER' | Add-Content -LiteralPath (Join-Path $tampered 'Payload\App\电极帽缺陷检测.exe') -Encoding ASCII
Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$tampered) $false
Assert-Release '20261021_50Series_RC04_Installer';Passed 'tampered-update-rejected-before-write'
# Exercise the customer entry wrapper, which locates the installed RC04 updater through its normal registry entry.
Child (Join-Path $bundle 'Start-Update.ps1') @()
Assert-Release '20261022_50Series_RC05_Installer'
$formalBackup=BackupId
Passed 'formal-RC04-to-RC05-customer-entry-upgrade' @{BackupId=$formalBackup;MainSHA256=(Get-ReleaseSha256 (Join-Path $target 'App\电极帽缺陷检测.exe'))}
Assert-Fields
Rollback $formalBackup
Assert-Release '20261021_50Series_RC04_Installer'
if(Test-Path -LiteralPath (Join-Path $target 'Maintenance\UiRemovalAudit.json')) { throw 'Rollback retained RC05-only audit file' }
Passed 'formal-update-rollback-restores-RC04'
Apply $bundle
Assert-Release '20261022_50Series_RC05_Installer'
Install $setup 'RC04-patched-to-RC05-full-Setup-overlay-upgrade'

# Isolated mechanism fixtures prove a non-empty Removed list deletes a software file and rollback restores it.
$fixtures=Join-Path $tests 'TEST_ONLY_Fixtures'
New-Item -ItemType Directory -Path $fixtures | Out-Null
$withOld=Join-Path $fixtures 'WithObsolete'
Copy-Item -LiteralPath (Join-Path $batch 'Input') -Destination $withOld -Recurse
'TEST_ONLY old software artifact, never delivered.' | Set-Content -LiteralPath (Join-Path $withOld 'Maintenance\TEST_ONLY_ObsoleteUI.txt') -Encoding ASCII
$manifestTool=Join-Path $batch 'Installer\更新工具\New-ReleaseManifest.ps1'
& $manifestTool -ReleaseRoot $withOld -ReleaseId 'RC05_TEST_ONLY_WITH_OBSOLETE' -Version '2026.10.22.5'
$withoutOld=Join-Path $fixtures 'WithoutObsolete'
Copy-Item -LiteralPath $withOld -Destination $withoutOld -Recurse
$obsolete=[IO.Path]::GetFullPath((Join-Path $withoutOld 'Maintenance\TEST_ONLY_ObsoleteUI.txt'))
if(-not $obsolete.StartsWith([IO.Path]::GetFullPath($fixtures)+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Fixture path escapes the isolated directory' }
Remove-Item -LiteralPath $obsolete
& $manifestTool -ReleaseRoot $withoutOld -ReleaseId 'RC05_TEST_ONLY_REMOVED' -Version '2026.10.22.5'
$create=Join-Path $batch 'Installer\更新工具\Create-Update.ps1'
$addPackage=Join-Path $fixtures 'AddPackage'
& $create -BaseRelease (Join-Path $batch 'Input') -TargetRelease $withOld -OutputDirectory $addPackage
Apply $addPackage;$addBackup=BackupId
$removePackage=Join-Path $fixtures 'RemovePackage'
& $create -BaseRelease $withOld -TargetRelease $withoutOld -OutputDirectory $removePackage
$removedPlan=Get-Content -LiteralPath (Join-Path $removePackage 'update-plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if(@($removedPlan.Removed).Count -ne 1 -or $removedPlan.Removed[0] -ne 'Maintenance\TEST_ONLY_ObsoleteUI.txt') { throw 'Removed fixture does not contain the expected deletion' }
Apply $removePackage;$removeBackup=BackupId
if(Test-Path -LiteralPath (Join-Path $target 'Maintenance\TEST_ONLY_ObsoleteUI.txt')) { throw 'Removed file is still present' }
Passed 'nonempty-Removed-deletes-obsolete-software-file'
Rollback $removeBackup
if((Get-ReleaseSha256 (Join-Path $target 'Maintenance\TEST_ONLY_ObsoleteUI.txt')) -ne (Get-ReleaseSha256 (Join-Path $withOld 'Maintenance\TEST_ONLY_ObsoleteUI.txt'))) { throw 'Rollback did not restore the removed file' }
Passed 'Removed-file-rollback-restores-original-hash'
Rollback $addBackup
Assert-Release '20261022_50Series_RC05_Installer'
Passed 'mechanism-fixtures-rolled-back-to-formal-RC05'

$failure=Join-Path $fixtures 'PostcheckFailure'
Copy-Item -LiteralPath (Join-Path $batch 'Input') -Destination $failure -Recurse
$configure=Join-Path $failure 'Prerequisites\Configure-Runtime.ps1'
$content=[IO.File]::ReadAllText($configure)
$modified=$content.Replace("`$ErrorActionPreference = 'Stop'","throw 'RC05_TEST_ONLY_INTENTIONAL_POSTCHECK_FAILURE'")
if($content -eq $modified) { throw 'Failure fixture insertion point missing' }
[IO.File]::WriteAllText($configure,$modified,(New-Object Text.UTF8Encoding($true)))
& $manifestTool -ReleaseRoot $failure -ReleaseId 'RC05_TEST_ONLY_FAILURE' -Version '2026.10.22.5'
$failurePackage=Join-Path $fixtures 'FailurePackage'
& $create -BaseRelease (Join-Path $batch 'Input') -TargetRelease $failure -OutputDirectory $failurePackage
Child (Join-Path $target 'Maintenance\Apply-Update.ps1') @('-PackageDirectory',$failurePackage) $false
Assert-Release '20261022_50Series_RC05_Installer'
if(Test-Path -LiteralPath (Join-Path $target 'update-in-progress.json')) { throw 'Automatic rollback left an update marker' }
Passed 'postcheck-failure-automatically-rolls-back'
Assert-Fields;Passed 'all-original-bin-and-field-protection-hashes-preserved'
Uninstall 'RC05-final-uninstall-cleans-up-test-installation'
