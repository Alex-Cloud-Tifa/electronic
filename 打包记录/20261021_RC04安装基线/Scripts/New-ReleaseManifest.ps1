param([Parameter(Mandatory=$true)][string]$ReleaseRoot,[Parameter(Mandatory=$true)][string]$ReleaseId,[Parameter(Mandatory=$true)][string]$Version)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
if (Test-Path -LiteralPath (Join-Path $ReleaseRoot 'RuntimePaths.json')) { throw 'Use a new staging release directory, not an installed application directory' }
$infoPath=Join-Path $ReleaseRoot 'Release.json'
$info=Get-Content -LiteralPath $infoPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($info.SchemaVersion -ne 1 -or $ReleaseId -eq $info.ReleaseId) { throw 'A new supported release ID is required' }
$info.ReleaseId=$ReleaseId;$info.Version=$Version
$info.InitialVppSHA256=Get-ReleaseSha256 (Join-Path $ReleaseRoot 'App\VPP\LD.vpp')
$info | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $infoPath -Encoding UTF8
$lockPath=Join-Path $ReleaseRoot 'Prerequisites\GPU50-runtime-lock.json'
$lock=Get-Content -LiteralPath $lockPath -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($entry in $lock.Files) {
    if ($entry.Root -notin @('App','Diagnostics')) { continue }
    $file=Resolve-ReleasePath $ReleaseRoot ($entry.Root+'\'+$entry.File)
    $entry.Bytes=(Get-Item -LiteralPath $file).Length;$entry.SHA256=Get-ReleaseSha256 $file
}
# The GPU environment family/batch stays RC04; version/hash requirements for external vendor files remain locked.
$lock | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $lockPath -Encoding UTF8
$entries=@(foreach($file in Get-ChildItem -LiteralPath $ReleaseRoot -Recurse -File | Sort-Object FullName) {
    if ($file.Name -in @('payload-manifest.csv','payload-manifest.sha256')) { continue }
    [pscustomobject]@{RelativePath=$file.FullName.Substring($ReleaseRoot.TrimEnd('\').Length+1);Bytes=$file.Length;SHA256=(Get-ReleaseSha256 $file.FullName)}
})
$entries | Export-Csv -LiteralPath (Join-Path $ReleaseRoot 'payload-manifest.csv') -NoTypeInformation -Encoding UTF8
((Get-ReleaseSha256 (Join-Path $ReleaseRoot 'payload-manifest.csv'))+'  payload-manifest.csv') | Set-Content -LiteralPath (Join-Path $ReleaseRoot 'payload-manifest.sha256') -Encoding ASCII
[void](Test-ReleaseTree $ReleaseRoot)
Write-Host 'New staged release metadata, app lock hashes and complete manifest prepared. Validate the complete build/runtime before creating an update.'
