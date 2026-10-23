$ErrorActionPreference='Stop'
foreach($phase in @('FailRollback','Uninstall','RC04','Upgrade04','Uninstall','RC05','Upgrade05','Uninstall','New','Uninstall')){
    Write-Output "RUN $phase"
    & (Join-Path $PSScriptRoot 'Test-Installer.ps1') -Phase $phase
}
