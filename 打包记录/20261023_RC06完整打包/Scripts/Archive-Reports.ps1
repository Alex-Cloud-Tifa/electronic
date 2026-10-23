$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$sourceRoot=Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'ElectrodeDet\Logs\Installer'
$destinationRoot=Join-Path $audit 'InstallerReports'
[IO.Directory]::CreateDirectory($destinationRoot)|Out-Null
$archive=@()
foreach($directory in Get-ChildItem -LiteralPath $sourceRoot -Directory){
    $transaction=Join-Path $directory.FullName 'transaction.json'
    if(-not(Test-Path -LiteralPath $transaction)){continue}
    $state=Get-Content -LiteralPath $transaction -Raw -Encoding UTF8|ConvertFrom-Json
    if(-not ([string]$state.DataRoot).StartsWith($audit+'\InstallerData',[StringComparison]::OrdinalIgnoreCase)){continue}
    if($state.InstallRoot -ne (Join-Path $env:ProgramFiles 'ElectrodeDet')){throw 'Unexpected test transaction target'}
    $resolved=[IO.Path]::GetFullPath($directory.FullName)
    if(-not $resolved.StartsWith([IO.Path]::GetFullPath($sourceRoot)+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Report path escapes intended source'}
    $dest=Join-Path $destinationRoot $directory.Name
    foreach($file in Get-ChildItem -LiteralPath $resolved -File -Recurse){
        $relative=$file.FullName.Substring($resolved.Length+1)
        if($relative -match '^(Software|.*CudaCache)\\|\\CudaCache\\'){continue}
        $target=Join-Path $dest $relative
        [IO.Directory]::CreateDirectory((Split-Path $target -Parent))|Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw 'Archived report differs'}
    }
    $archive+=@{Source=$resolved;Destination=$dest;Status=$state.Status;BinaryBackup='TEST_ONLY backup binaries removed after test uninstall; frozen installers retained'}
    # Only this task's proved, completed test transactions are removed after report verification.
    if($state.Status -notin @('Completed','RolledBack')){throw 'Incomplete transaction cannot be cleaned'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
ConvertTo-Json -InputObject @($archive) -Depth 6|Set-Content -LiteralPath (Join-Path $audit 'archived-test-reports.json') -Encoding UTF8
Write-Output "Archived $($archive.Count) own test transactions; original field data unaffected"
