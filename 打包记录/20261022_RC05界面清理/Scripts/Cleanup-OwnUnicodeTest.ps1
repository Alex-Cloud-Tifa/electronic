$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$target=Join-Path $audit 'InstalledTest'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
$record=Get-ItemProperty -LiteralPath $key
if([IO.Path]::GetFullPath($record.InstallLocation).TrimEnd('\') -ne [IO.Path]::GetFullPath($target).TrimEnd('\')) { throw 'Refusing to uninstall another installation' }
if((Get-Content -LiteralPath (Join-Path $target 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json).ReleaseId -ne '20261022_50Series_RC05_Installer') { throw 'Unexpected release in own test root' }
$evidence=Join-Path $audit 'unicode-path-trial'
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
foreach($name in @('installer-tests.json','RC05-new-install-strict.log','installer-child-output.txt','installed-runtime-paths.json')) {
    $file=Join-Path $audit $name
    if(Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $evidence }
}
Get-ChildItem -LiteralPath (Join-Path $env:ProgramData 'ElectrodeDet\Logs\Launcher') -File | Where-Object {$_.Name -like '*20261022_125423*'} | Copy-Item -Destination $evidence
$process=Start-Process -FilePath (Join-Path $target 'unins000.exe') -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="'+(Join-Path $evidence 'uninstall-own-test.log')+'"') -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode -ne 0) { throw 'Own test uninstall failed' }
Start-Sleep -Seconds 2
if(Test-Path -LiteralPath $key) { throw 'Test registration remains' }
Write-Output 'Own Unicode-path test installation removed; failure evidence retained'
