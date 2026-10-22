param([string]$InstallRoot)
$ErrorActionPreference='Stop'
. (Join-Path $InstallRoot 'Maintenance\ReleaseFunctions.ps1')
# Covers files introduced by subsequent managed ZIP updates, which are absent from the original Inno file log.
# Only paths in the protected release manifest are removed; machine/user/external data is never traversed.
$entries=@(Read-ReleaseManifest $InstallRoot)
foreach ($entry in $entries) {
    $path=Resolve-ReleasePath $InstallRoot $entry.RelativePath
    if (Test-Path -LiteralPath $path -PathType Leaf) { [IO.File]::Delete($path) }
}
