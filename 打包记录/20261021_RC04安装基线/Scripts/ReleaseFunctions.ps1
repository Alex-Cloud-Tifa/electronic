$ErrorActionPreference='Stop'
function Get-ReleaseSha256([string]$Path) {
    $sha=[Security.Cryptography.SHA256]::Create(); $stream=[IO.File]::OpenRead($Path)
    try { ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Resolve-ReleasePath([string]$Root,[string]$Relative) {
    $rootPath=[IO.Path]::GetFullPath($Root).TrimEnd('\')
    if (-not $Relative -or [IO.Path]::IsPathRooted($Relative)) { throw 'Invalid relative release path' }
    $path=[IO.Path]::GetFullPath((Join-Path $rootPath $Relative))
    if (-not $path.StartsWith($rootPath+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Release path escapes root' }
    $check=$path
    while ($check -and $check.Length -ge $rootPath.Length) {
        if ((Test-Path -LiteralPath $check) -and ((Get-Item -LiteralPath $check -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse point is not allowed: $check" }
        if ($check -eq $rootPath) { break }; $check=Split-Path $check -Parent
    }
    return $path
}
function Read-ReleaseManifest([string]$Root) {
    $file=Join-Path $Root 'payload-manifest.csv'
    $digest=([IO.File]::ReadAllText((Join-Path $Root 'payload-manifest.sha256')).Trim() -split '\s+')[0]
    if ((Get-ReleaseSha256 $file) -ne $digest) { throw 'Release manifest digest mismatch' }
    $entries=@(Import-Csv -LiteralPath $file -Encoding UTF8); $seen=@{}
    if ($entries.Count -lt 10) { throw 'Incomplete release manifest' }
    foreach ($entry in $entries) {
        if ($entry.RelativePath -notmatch '^(App\\|Maintenance\\|Prerequisites\\|Diagnostics\\|Launch\.(cmd|ps1)$|Verify-Installed\.ps1$|Release\.json$|安装说明及校验清单\.md$)') { throw 'Manifest includes a path outside managed software' }
        if ($entry.RelativePath -match '(^|\\)\.\.?($|\\)|[:/]') { throw 'Non-canonical manifest path' }
        $path=Resolve-ReleasePath $Root $entry.RelativePath
        if ($seen.ContainsKey($path)) { throw 'Duplicate release entry' }; $seen[$path]=$true
        if ($entry.SHA256 -notmatch '^[A-Fa-f0-9]{64}$' -or [long]$entry.Bytes -lt 0) { throw 'Invalid manifest metadata' }
    }
    return $entries
}
function Test-ReleaseTree([string]$Root) {
    $entries=@(Read-ReleaseManifest $Root); $seen=@{}
    foreach ($entry in $entries) {
        $path=Resolve-ReleasePath $Root $entry.RelativePath
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing release file: $($entry.RelativePath)" }
        if ((Get-Item -LiteralPath $path).Length -ne [long]$entry.Bytes -or (Get-ReleaseSha256 $path) -ne $entry.SHA256) { throw "Changed release file: $($entry.RelativePath)" }
        $seen[$path]=$true
    }
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root 'App') -File -Recurse) {
        if (-not $seen.ContainsKey($file.FullName)) { throw "Unexpected application file: $($file.FullName)" }
    }
    return $entries.Count
}
