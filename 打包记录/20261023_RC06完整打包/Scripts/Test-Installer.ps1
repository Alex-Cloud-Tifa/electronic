param([ValidateSet('New','Repair','RC04','Upgrade04','RC05','Upgrade05','FailRollback','Uninstall')][string]$Phase)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261023_50Series_RC06_Installer'
$target=Join-Path $env:ProgramFiles 'ElectrodeDet'
$data=Join-Path $audit 'InstallerData'
if($Phase -eq 'New' -and (Test-Path -LiteralPath (Join-Path $data 'UserData\serUserParam.json'))){$data=Join-Path $audit ('InstallerDataNew_'+(Get-Date -Format HHmmss))}
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
$owned=Join-Path $audit 'own-test-installation.json'
. (Join-Path $batch 'Input\Maintenance\ReleaseFunctions.ps1')
function Assert-Protected {
    $changes=@()
    foreach($entry in (Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8|ConvertFrom-Json)){
        if($entry.Path -eq 'E:\jieyawenjian\VB_Det\VisionApplication\Properties\AssemblyInfo.cs'){continue}
        if(-not(Test-Path -LiteralPath $entry.Path) -or (Get-ReleaseSha256 $entry.Path) -ne $entry.SHA256){$changes+=$entry.Path}
    }
    if($changes.Count){throw ('Protected files changed: '+($changes -join ';'))}
}
function Assert-Owned {
    if(-not(Test-Path -LiteralPath $owned)){throw 'Own test marker missing'}
    $marker=Get-Content -LiteralPath $owned -Raw -Encoding UTF8|ConvertFrom-Json
    if($marker.InstallRoot -ne $target){throw 'Own target mismatch'}
    $registered=(Get-ItemProperty -LiteralPath $key).InstallLocation
    if([IO.Path]::GetFullPath($registered).TrimEnd('\') -ne [IO.Path]::GetFullPath($target)){throw 'Registered installation mismatch'}
    if(@(Get-Process -Name '电极帽缺陷检测' -ErrorAction SilentlyContinue).Count){throw 'Production process running'}
}
function Record([string]$name,$evidence){
    $report=Join-Path $audit 'installer-tests.json'
    function Expand-Tests($entry){
        if($entry -is [Array]){foreach($item in $entry){Expand-Tests $item}}
        elseif($entry.PSObject.Properties['Test']){Write-Output $entry}
        elseif($entry.PSObject.Properties['value']){Expand-Tests $entry.value}
    }
    $tests=@();if(Test-Path -LiteralPath $report){$parsed=Get-Content -LiteralPath $report -Raw -Encoding UTF8|ConvertFrom-Json;$tests=@(Expand-Tests $parsed)}
    $tests+=@{Test=$name;Passed=$true;Evidence=$evidence;Time=(Get-Date).ToString('o')}
    ConvertTo-Json -InputObject @($tests) -Depth 12|Set-Content -LiteralPath $report -Encoding UTF8
    Write-Output "PASS $name"
}
if($Phase -eq 'New' -or $Phase -in @('RC04','RC05')){
    if((Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath (Join-Path $target 'App\电极帽缺陷检测.exe'))){throw 'Existing installation found; refusing to overwrite'}
}else{Assert-Owned}
if($Phase -eq 'Uninstall'){
    $p=Start-Process -FilePath (Join-Path $target 'unins000.exe') -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="'+(Join-Path $audit ('uninstall_'+(Get-Date -Format HHmmss)+'.log'))+'"') -WindowStyle Hidden -PassThru -Wait
    if($p.ExitCode -ne 0){throw 'Uninstall failed'}
    Start-Sleep -Seconds 2
    if((Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath (Join-Path $target 'App\电极帽缺陷检测.exe'))){throw 'Product retained after uninstall'}
    Assert-Protected;Record 'Uninstall-removes-software-preserves-field-data' $true;exit 0
}
$setup=Join-Path $batch 'Output\电极帽缺陷检测_Setup.exe'
if($Phase -eq 'RC04'){$setup='E:\VB_Det_PACK\20261021_50Series_RC04_Installer\Output\电极帽缺陷检测_Setup.exe'}
if($Phase -eq 'RC05'){$setup='E:\VB_Det_PACK\20261022_50Series_RC05_Installer\Output\电极帽缺陷检测_Setup.exe'}
$baseline=if($Phase -eq 'Repair' -or $Phase -eq 'FailRollback'){'0'}else{'1'}
if($Phase -eq 'Repair'){
    $cfg=Get-Content -LiteralPath (Join-Path $data 'UserData\serUserParam.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $script:workingPath=$cfg.p_Paf.strVPPFilePath
    # Change only an isolated test file; repair must preserve it rather than restore the seed.
    [IO.File]::AppendAllText($workingPath,"`r`nRC06_TEST_ONLY_REPAIR_SENTINEL")
    $script:workingHash=Get-ReleaseSha256 $workingPath
    [IO.File]::AppendAllText((Join-Path $target 'App\电极帽缺陷检测.exe'),'RC06_TEST_ONLY_CORRUPTED_MANAGED_FILE')
}
if($Phase -in @('Upgrade04','Upgrade05')){
    $configPath=Join-Path $data 'UserData\serUserParam.json'
    $fixture=Get-Content -LiteralPath $configPath -Raw -Encoding UTF8|ConvertFrom-Json
    $oldVpp=Join-Path $data ($Phase+'-old-working.vpp')
    Copy-Item -LiteralPath (Join-Path $target 'App\VPP\LD.vpp') -Destination $oldVpp -Force
    $fixture.p_Paf.strVPPFilePath=$oldVpp
    $fixture.p_CD.camSerial[0]='RC06_TEST_ONLY_TARGET_CAMERA'
    $fixture.p_CD.camInd[0]=1;$fixture.p_CD.camInd[1]=0
    $fixture.p_CD.bListProcess[0]=$true;$fixture.p_CD.bListProcess[1]=$true
    $fixture.p_SD.portNames[0]='RC06_TEST_ONLY_TARGET_PORT'
    $fixture.p_RTSP.bAutoConnCam=$true
    $fixture.p_DL.fThreshold=0.61
    $fixture|ConvertTo-Json -Depth 100|Set-Content -LiteralPath $configPath -Encoding UTF8
    $script:oldVppHash=Get-ReleaseSha256 $oldVpp
    $auth=Join-Path $data 'Authorization\authentication.txt'
    [IO.Directory]::CreateDirectory((Split-Path $auth -Parent))|Out-Null
    [IO.File]::WriteAllText($auth,'RC06_TEST_ONLY_NOT_A_REAL_AUTHORIZATION')
}
if($Phase -eq 'FailRollback'){
    $cfgPath=Join-Path $data 'UserData\serUserParam.json'
    $script:goodConfig=[IO.File]::ReadAllBytes($cfgPath)
    [IO.File]::WriteAllText($cfgPath,'{"TEST_ONLY_CORRUPT":true}')
    $script:beforeManifest=Get-ReleaseSha256 (Join-Path $target 'payload-manifest.csv')
}
$phaseLog=Join-Path $audit ($Phase+'-install.log')
if(Test-Path -LiteralPath $phaseLog){Copy-Item -LiteralPath $phaseLog -Destination ($phaseLog+'.previous_'+(Get-Date -Format HHmmss))}
$args='/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /TASKS="" /DIR="'+$target+'" /APPLYBASELINE='+$baseline+' /AUDITDATAROOT="'+$data+'" /LOG="'+$phaseLog+'"'
$p=Start-Process -FilePath $setup -ArgumentList $args -WindowStyle Hidden -PassThru -Wait
if($Phase -eq 'FailRollback'){
    if($p.ExitCode -eq 0){throw 'Intentional invalid post-install parameters unexpectedly passed'}
    if((Get-ReleaseSha256 (Join-Path $target 'payload-manifest.csv')) -ne $beforeManifest){throw 'Failed install did not restore software manifest'}
    if([IO.File]::ReadAllText($cfgPath) -ne '{"TEST_ONLY_CORRUPT":true}'){throw 'Failed install changed original invalid configuration'}
    [IO.File]::WriteAllBytes($cfgPath,$goodConfig)
    Assert-Protected;Record 'Post-install-failure-restores-software-and-retains-original-parameters' @{ExitCode=$p.ExitCode};exit 0
}
if($p.ExitCode -ne 0){throw "$Phase install failed with exit=$($p.ExitCode); see log"}
@{InstallRoot=$target;DataRoot=$data;Batch=$batch}|ConvertTo-Json|Set-Content -LiteralPath $owned -Encoding UTF8
[void](Test-ReleaseTree $target)
if($Phase -eq 'Repair'){
    if((Get-ReleaseSha256 $workingPath) -ne $workingHash){throw 'Repair overwrote customer working VPP'}
    # Restore the test copy to valid VPP for subsequent diagnostic tests.
    Copy-Item -LiteralPath (Join-Path $target 'App\VPP\LD.vpp') -Destination $workingPath -Force
}
if($Phase -in @('New','Upgrade04','Upgrade05')){
    $cfg=Get-Content -LiteralPath (Join-Path $data 'UserData\serUserParam.json') -Raw -Encoding UTF8|ConvertFrom-Json
    if((Get-ReleaseSha256 $cfg.p_Paf.strVPPFilePath) -ne 'ABF58B941443C87812DC8D32514957E4AA140C5FE8144C0233DA584D439DD5EB'){throw 'Wrong active VPP'}
    if($Phase -eq 'New' -and @($cfg.p_CD.bListProcess|Where-Object {$_}).Count){throw 'New machine cloned device bindings'}
    if($Phase -in @('Upgrade04','Upgrade05')){
        if($cfg.p_CD.camSerial[0] -ne 'RC06_TEST_ONLY_TARGET_CAMERA' -or $cfg.p_SD.portNames[0] -ne 'RC06_TEST_ONLY_TARGET_PORT' -or $cfg.p_DL.fThreshold -ne 0.61){throw 'Upgrade changed existing machine binding or business threshold'}
        if($cfg.p_CD.camInd[0] -ne 1 -or $cfg.p_CD.camInd[1] -ne 0 -or -not $cfg.p_CD.bListProcess[0] -or -not $cfg.p_CD.bListProcess[1] -or -not $cfg.p_RTSP.bAutoConnCam){throw 'Upgrade changed target workstation mapping or auto-connect choice'}
        if((Get-ReleaseSha256 $oldVpp) -ne $oldVppHash){throw 'Upgrade overwrote old working VPP'}
        if([IO.File]::ReadAllText((Join-Path $data 'Authorization\authentication.txt')) -ne 'RC06_TEST_ONLY_NOT_A_REAL_AUTHORIZATION'){throw 'Upgrade touched existing authorization'}
    }
}
Assert-Protected
Record ($Phase+'-strict-install-and-complete-manifest') @{ExitCode=$p.ExitCode;Target=$target;AuditDataRoot=$data;AllowMissingDependencies=$false;SetupSHA256=(Get-ReleaseSha256 $setup)}
