$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261021_50Series_RC04_Installer'
$source='E:\VB_Det_PACK\20261020_50Series_RC03_Installer\离线交付\Prerequisites'
$dest=Join-Path $batch 'Prerequisites'
foreach($name in @('DotNet','GPU','VC','VisionPro9_CR2')) {
    if(Test-Path -LiteralPath (Join-Path $dest $name)){throw 'Refusing to overwrite staged media'}
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $dest $name) -Recurse
}
[IO.Directory]::CreateDirectory((Join-Path $dest 'MVS')) | Out-Null
Copy-Item -LiteralPath (Join-Path $source 'PendingVerification\MVS_STD_5.0.1_260512.exe') -Destination (Join-Path $dest 'MVS')
Copy-Item -LiteralPath (Join-Path $audit 'MEDIA-STATUS.md') -Destination $dest
$records=@(foreach($file in Get-ChildItem -LiteralPath $dest -File -Recurse) {
    if($file.Name -eq 'MEDIA-STATUS.md'){continue}
    $relative=$file.FullName.Substring($dest.Length+1)
    $original=if($relative.StartsWith('MVS\')){Join-Path $source ('PendingVerification\'+$file.Name)}else{Join-Path $source $relative}
    $sha=(Get-FileHash -LiteralPath $file.FullName).Hash
    if($sha -ne (Get-FileHash -LiteralPath $original).Hash){throw "Media copy differs: $relative"}
    [pscustomobject]@{RelativePath=$relative;Source=$original;Bytes=$file.Length;SHA256=$sha}
})
$records | Export-Csv -LiteralPath (Join-Path $audit 'media-provenance.csv') -NoTypeInformation -Encoding UTF8
Write-Host "Vendor media staged and compared: $($records.Count) files."
