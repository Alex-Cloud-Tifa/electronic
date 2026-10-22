$ErrorActionPreference='Stop'
$processes=@(Get-CimInstance Win32_Process)
$targets=@($processes | Where-Object {$_.Name -eq 'MSBuild.exe' -and $_.CommandLine -like '*E:\jieyawenjian\VB_Det\*20261022_RC05*'})
if (-not $targets.Count) { Write-Output 'No matching isolated MSBuild';return }
$ids=New-Object 'System.Collections.Generic.HashSet[int]'
foreach($process in $targets) { [void]$ids.Add([int]$process.ProcessId) }
do {
    $added=$false
    foreach($process in $processes) {
        if ($ids.Contains([int]$process.ParentProcessId) -and $ids.Add([int]$process.ProcessId)) { $added=$true }
    }
} while($added)
foreach($idValue in $ids) {
    $process=$processes | Where-Object {$_.ProcessId -eq $idValue}
    Write-Output ("Stopping isolated build process {0}: {1}" -f $idValue,$process.Name)
    Stop-Process -Id $idValue -ErrorAction SilentlyContinue
}
