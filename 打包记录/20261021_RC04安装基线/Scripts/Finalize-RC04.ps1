$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261021_50Series_RC04_Installer'
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
$tests=@(Get-Content -LiteralPath (Join-Path $audit 'installer-tests.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
if (-not @($tests | Where-Object {$_.Test -eq 'uninstall-removes-full-and-incremental-software' -and $_.Passed}).Count) { throw 'Complete real installer/update/uninstall verification before delivery' }
$protected=@(Get-Content -LiteralPath (Join-Path $audit 'original-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
$intendedDocs=@('E:\jieyawenjian\VB_Det\PROJECT_CONTEXT.md','E:\jieyawenjian\VB_Det\AGENTS.md')
foreach ($entry in $protected) { if ($entry.Path -notin $intendedDocs -and (Get-ReleaseSha256 $entry.Path) -ne $entry.SHA256) { throw "Protected original changed: $($entry.Path)" } }
$fields=@(Get-Content -LiteralPath (Join-Path $audit 'field-data-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
foreach ($entry in $fields) { if ((Get-ReleaseSha256 $entry.Path) -ne $entry.SHA256) { throw "Protected field data changed: $($entry.Path)" } }
[void](Test-ReleaseTree (Join-Path $batch 'Input'))
$tool=Join-Path $batch 'Installer\更新工具'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'New-ReleaseManifest.ps1') -Destination $tool
Copy-Item -LiteralPath (Join-Path $audit '更新工具说明.md') -Destination (Join-Path $tool 'README.md')
Get-ChildItem -LiteralPath $tool -Filter *.ps1 | ForEach-Object { [IO.File]::WriteAllText($_.FullName,[IO.File]::ReadAllText($_.FullName),(New-Object Text.UTF8Encoding($true))) }
$delivery=Join-Path $batch '离线交付'
if (Test-Path -LiteralPath $delivery) { throw 'Refusing to overwrite an existing frozen delivery' }
[IO.Directory]::CreateDirectory($delivery) | Out-Null
$setup=Get-Content -LiteralPath (Join-Path $audit 'setup-artifact.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Copy-Item -LiteralPath $setup.File -Destination (Join-Path $delivery '电极帽缺陷检测_Setup.exe')
if ((Get-ReleaseSha256 (Join-Path $delivery '电极帽缺陷检测_Setup.exe')) -ne $setup.SHA256) { throw 'Delivery Setup differs from tested Setup' }
($setup.SHA256+'  电极帽缺陷检测_Setup.exe') | Set-Content -LiteralPath (Join-Path $delivery '电极帽缺陷检测_Setup.exe.sha256') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $batch 'Prerequisites') -Destination (Join-Path $delivery 'Prerequisites') -Recurse
Copy-Item -LiteralPath (Join-Path $audit '安装说明及校验清单.md') -Destination $delivery
Copy-Item -LiteralPath $tool -Destination (Join-Path $delivery '更新工具') -Recurse
Copy-Item -LiteralPath 'E:\VB_Det_PACK\20261020_50Series_RC03_Installer\离线交付\校验交付.ps1' -Destination $delivery
$manifest=@(foreach ($file in Get-ChildItem -LiteralPath $delivery -Recurse -File | Sort-Object FullName) {
    [pscustomobject]@{RelativePath=$file.FullName.Substring($delivery.Length+1);Bytes=$file.Length;SHA256=(Get-ReleaseSha256 $file.FullName)}
})
$manifest | Export-Csv -LiteralPath (Join-Path $delivery 'delivery-manifest.csv') -NoTypeInformation -Encoding UTF8
((Get-ReleaseSha256 (Join-Path $delivery 'delivery-manifest.csv'))+'  delivery-manifest.csv') | Set-Content -LiteralPath (Join-Path $delivery 'delivery-manifest.sha256') -Encoding ASCII
& (Join-Path $delivery '校验交付.ps1')
Copy-Item -LiteralPath (Join-Path $delivery 'delivery-manifest.csv'),(Join-Path $delivery 'delivery-manifest.sha256') -Destination $audit
$launch=Join-Path $env:ProgramData 'ElectrodeDet\Logs\Launcher'
Get-ChildItem -LiteralPath $launch -File | Where-Object {$_.Name -match '^(launch|gpu).*20261021_223' } | Copy-Item -Destination $audit
$installerLogRoot=Join-Path $env:ProgramData 'ElectrodeDet\Logs\Installer'
$runtimeEvidence=Join-Path $audit 'RuntimeEvidence';[IO.Directory]::CreateDirectory($runtimeEvidence) | Out-Null
Get-ChildItem -LiteralPath $installerLogRoot | Where-Object {$_.LastWriteTime -ge (Get-Item -LiteralPath (Join-Path $audit 'install-default-strict.log')).CreationTime -and $_.Name -match '^(20261021_|precheck_|update_)'} | Copy-Item -Destination $runtimeEvidence -Recurse
$summary=[ordered]@{
    Batch='20261021_50Series_RC04_Installer';Delivery=$delivery;Setup=$setup;ApplicationFiles=67;ManagedPayloadFiles=82
    DeliveryFiles=$manifest.Count;DeliveryBytes=($manifest | Measure-Object Bytes -Sum).Sum
    Solution='VisionDection.sln';Configuration='Debug/x64';FullSolutionProjects=11;BuildErrors=0;BuildWarnings=81;ThreePrincipalProjectsBuild='Passed'
    PrincipalVersion='xbVP_Control 1.0.9790.39931';FourDependenciesAndConfig='Passed';CurrentPayloadVisionProSoftwareChecks=34
    MvsBaselineNative='4.8.0.3 x64, valid vendor signature and 198 wrapper exports passed';MvsManagedWrapper='3.4.0.1 retained';OtherMvs48='Accepted only after actual load/signature/all exports pass; real cameras pending'
    HalconNative='Optional for current A/B flow; invalid source native DLL excluded';DefaultInstallAndUpgrade='Passed without AllowMissingDependencies';UpdateAndRollbackTests=$tests
    ProtectedOriginalFiles=($protected | Where-Object {$_.Path -notin $intendedDocs}).Count;OriginalBusinessFilesUnchanged=$true;ProtectedExistingFieldFiles=$fields.Count;ExistingFieldDataUnchanged=$true
    FrozenOldManifests=@{RC01=79;RC02=88;RC03Delivery=110};OldFrozenManifestChecks='Passed'
    Boundaries=@('No production main application or camera/serial/physical IO started this round','Restricted-token filesystem permissions passed; real separate-user startup pending','No-VS 5070 offline whole-machine, real camera frames/measurement accuracy/external triggers/long stability pending','SDK commercial licensing and machine registration use normal vendor/product process','Setup has no publisher code-signing certificate; verify SHA256','TEST_ONLY updates were validation fixtures and are excluded from delivery')
}
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $audit 'verification.json') -Encoding UTF8
@"
# 电极帽缺陷检测 RC04 软件安装基线

客户交付目录：离线交付。默认入口：离线交付/电极帽缺陷检测_Setup.exe。

当前源码已完整构建；受控Input为82文件，App67文件，初始VPP为当前配置实际工作副本。厂商环境介质独立存放，不分发签名异常的HALCON原生DLL。旧批次冻结保留。

安装器源码：Installer/ElectrodeDet.iss。后续文件级更新工具：Installer/更新工具；更新适用范围和备份/回退说明见同目录README。

本机默认安装/升级、受限令牌文件权限、独立GPU、34项真实VisionPro软件回归、更新成功/拒绝/自动及手动回退、卸载清理新增文件和19项现场数据保护已验证。真实普通账号及无VS的5070断网整机/硬件/精度/稳定性仍待验收。

项目审计：E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/README.md。只向新机传离线交付所需文件；SourceSnapshot/Build/TestFixtures/Symbols属于打包电脑记录。

Setup SHA256：$($setup.SHA256)
"@ | Set-Content -LiteralPath (Join-Path $batch 'README.md') -Encoding UTF8
Write-Host "RC04 frozen: $($manifest.Count) files, Setup SHA256 $($setup.SHA256)"
