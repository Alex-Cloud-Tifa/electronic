$ErrorActionPreference = 'Stop'
function Get-FileDigest([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Test-LockedRoot([string]$Path, [string]$Kind, $Lock) {
    if (-not $Path -or -not [IO.Path]::IsPathRooted($Path)) { return $false }
    try {
        if ($Kind -eq 'CudaBin') {
            $v = Get-Content -LiteralPath (Join-Path $Path 'version.json') -Raw | ConvertFrom-Json
            if ($v.cuda.version -ne $Lock.CudaToolkitVersion) { return $false }
            $base = Join-Path $Path 'bin'
        } else { $base = $Path }
        foreach ($entry in @($Lock.Files | Where-Object Root -eq $Kind)) {
            $file = Join-Path $base $entry.File
            if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return $false }
            if ((Get-Item -LiteralPath $file).Length -ne [long]$entry.Bytes -or (Get-FileDigest $file) -ne $entry.SHA256) { return $false }
        }
        return $true
    } catch { return $false }
}
function Test-X64Pe([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $reader = New-Object IO.BinaryReader($stream)
    try {
        $stream.Position = 0x3c; $pe = $reader.ReadInt32()
        $stream.Position = $pe
        return ($reader.ReadUInt32() -eq 0x4550 -and $reader.ReadUInt16() -eq 0x8664)
    } catch { return $false }
    finally { $reader.Dispose(); $stream.Dispose() }
}
function Find-GpuPaths($Lock, [string]$CudaRoot, [string]$CudnnBin) {
    $cudaCandidates = @($CudaRoot)
    $cudnnCandidates = @($CudnnBin)
    foreach ($scope in @('Process','Machine','User')) {
        $vars = [Environment]::GetEnvironmentVariables($scope)
        foreach ($key in $vars.Keys) {
            if ($key -match '^CUDA_PATH') { $cudaCandidates += [string]$vars[$key] }
            if ($key -match '^CUDNN') {
                $root = [string]$vars[$key]
                $cudnnCandidates += @($root, "$root\bin", "$root\bin\12.9", "$root\bin\12.8")
            }
        }
    }
    foreach ($base in @("$env:ProgramFiles\NVIDIA GPU Computing Toolkit\CUDA", "$env:ProgramFiles\NVIDIA\CUDNN")) {
        if (Test-Path -LiteralPath $base) {
            foreach ($dir in Get-ChildItem -LiteralPath $base -Directory) {
                if ($base.EndsWith('\CUDA')) { $cudaCandidates += $dir.FullName }
                else {
                    $cudnnCandidates += @($dir.FullName, "$($dir.FullName)\bin")
                    if (Test-Path -LiteralPath "$($dir.FullName)\bin") {
                        $cudnnCandidates += @(Get-ChildItem -LiteralPath "$($dir.FullName)\bin" -Directory | ForEach-Object FullName)
                    }
                }
            }
        }
    }
    foreach ($part in @($env:PATH -split ';' | Where-Object { $_ })) {
        $cudnnCandidates += $part
        if ((Split-Path $part -Leaf) -eq 'bin') { $cudaCandidates += Split-Path $part -Parent }
    }
    # An explicitly selected folder is authoritative: never hide a bad selection with a fallback.
    if ($CudaRoot) { $cudaCandidates = @($CudaRoot) }
    if ($CudnnBin) { $cudnnCandidates = @($CudnnBin) }
    $cudaFound = $null; $cudnnFound = $null
    foreach ($candidate in @($cudaCandidates | Where-Object { $_ } | Select-Object -Unique)) {
        if (Test-LockedRoot $candidate 'CudaBin' $Lock) { $cudaFound = [IO.Path]::GetFullPath($candidate); break }
    }
    foreach ($candidate in @($cudnnCandidates | Where-Object { $_ } | Select-Object -Unique)) {
        if (Test-LockedRoot $candidate 'CudnnBin' $Lock) { $cudnnFound = [IO.Path]::GetFullPath($candidate); break }
    }
    [pscustomobject]@{ CudaRoot = $cudaFound; CudnnBin = $cudnnFound }
}

. (Join-Path $PSScriptRoot 'RuntimeDetection.ps1')
