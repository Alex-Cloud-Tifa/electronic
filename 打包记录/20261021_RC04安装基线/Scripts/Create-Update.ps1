[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$BaseRelease,[Parameter(Mandatory=$true)][string]$TargetRelease,[Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
[void](Test-ReleaseTree $BaseRelease); [void](Test-ReleaseTree $TargetRelease)
$baseInfo=Get-Content -LiteralPath (Join-Path $BaseRelease 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$targetInfo=Get-Content -LiteralPath (Join-Path $TargetRelease 'Release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($baseInfo.SchemaVersion -ne 1 -or $targetInfo.SchemaVersion -ne 1 -or $baseInfo.ReleaseId -eq $targetInfo.ReleaseId) { throw 'Different, supported release IDs are required' }
if ($baseInfo.AppId -ne $targetInfo.AppId -or $baseInfo.Architecture -ne $targetInfo.Architecture) { throw 'Update product or architecture mismatch' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Refusing to overwrite an existing update bundle' }
$base=@{}; foreach ($entry in @(Read-ReleaseManifest $BaseRelease)) { $base[$entry.RelativePath]=$entry }
$target=@{}; foreach ($entry in @(Read-ReleaseManifest $TargetRelease)) { $target[$entry.RelativePath]=$entry }
$changed=@($target.Keys | Where-Object { -not $base.ContainsKey($_) -or $base[$_].SHA256 -ne $target[$_].SHA256 } | Sort-Object)
$removed=@($base.Keys | Where-Object { -not $target.ContainsKey($_) } | Sort-Object)
[IO.Directory]::CreateDirectory((Join-Path $OutputDirectory 'Payload')) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $OutputDirectory 'Target')) | Out-Null
foreach ($relative in $changed) {
    $source=Resolve-ReleasePath $TargetRelease $relative; $destination=Resolve-ReleasePath (Join-Path $OutputDirectory 'Payload') $relative
    [IO.Directory]::CreateDirectory((Split-Path $destination -Parent)) | Out-Null; [IO.File]::Copy($source,$destination,$false)
}
foreach ($name in @('payload-manifest.csv','payload-manifest.sha256')) { Copy-Item -LiteralPath (Join-Path $TargetRelease $name) -Destination (Join-Path $OutputDirectory 'Target') }
$plan=[ordered]@{SchemaVersion=1;BaseReleaseId=$baseInfo.ReleaseId;TargetReleaseId=$targetInfo.ReleaseId;BaseManifestSHA256=(Get-ReleaseSha256 (Join-Path $BaseRelease 'payload-manifest.csv'));TargetManifestSHA256=(Get-ReleaseSha256 (Join-Path $TargetRelease 'payload-manifest.csv'));Changed=$changed;Removed=$removed}
$plan | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'update-plan.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Start-Update.ps1'),(Join-Path $PSScriptRoot 'Apply-Update.cmd') -Destination $OutputDirectory
Compress-Archive -LiteralPath $OutputDirectory -DestinationPath ($OutputDirectory+'.zip')
((Get-ReleaseSha256 ($OutputDirectory+'.zip'))+'  '+[IO.Path]::GetFileName($OutputDirectory+'.zip')) | Set-Content -LiteralPath ($OutputDirectory+'.zip.sha256') -Encoding ASCII
Write-Host "Update created: $($changed.Count) changed, $($removed.Count) removed. Extract ZIP fully and run Apply-Update.cmd."
