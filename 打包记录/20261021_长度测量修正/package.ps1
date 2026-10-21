$ErrorActionPreference = 'Stop'
$audit = $PSScriptRoot
$build = Join-Path $audit 'build-final'
$source = 'E:\VB_Det_PACK\20261020_50Series_RC02\03_Release'
$batch = 'E:\VB_Det_PACK\20261021_LengthMeasure_RC01'
$release = Join-Path $batch '03_Release'
$resolved = [IO.Path]::GetFullPath($batch)
if (-not $resolved.StartsWith('E:\VB_Det_PACK\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $batch)) {throw 'New independent batch is required; existing batches are never overwritten'}
New-Item -ItemType Directory -Path $release | Out-Null
foreach ($item in Get-ChildItem -LiteralPath $source -Force) {Copy-Item -LiteralPath $item.FullName -Destination $release -Recurse}
$owned = @('电极帽缺陷检测.exe','电极帽缺陷检测.exe.config','电极帽缺陷检测.pdb','CommonCls.dll','CommonCls.pdb','xbVP_Control.dll','xbVP_Control.pdb','PipeChanel.dll','PipeChanel.pdb')
foreach ($file in $owned) {
    $target = Join-Path "$release\App" $file
    if (Test-Path -LiteralPath $target) {[IO.File]::SetAttributes($target,[IO.FileAttributes]::Normal)}
    Copy-Item -LiteralPath (Join-Path $build $file) -Destination $target -Force
    if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath (Join-Path $build $file)).Hash) {throw "Payload copy mismatch: $file"}
}
$lockPath = Join-Path $release 'Prerequisites\GPU50-runtime-lock.json'
$lock = Get-Content -LiteralPath $lockPath -Raw -Encoding UTF8 | ConvertFrom-Json
$lock.Batch = '20261021_LengthMeasure_RC01'
foreach ($entry in $lock.Files) {
    if ($entry.Root -eq 'App') {
        $path = Join-Path "$release\App" $entry.File
        $entry.Bytes = (Get-Item -LiteralPath $path).Length
        $entry.SHA256 = (Get-FileHash -LiteralPath $path).Hash
        if ($entry.File -in $owned) {$entry.SourceAtFreeze=Join-Path $build $entry.File;$entry.Reason='2026-10-21 same full solution Debug/x64 build'}
    }
}
$lock | ConvertTo-Json -Depth 15 | Set-Content -LiteralPath $lockPath -Encoding UTF8
$launcher = Join-Path $release 'Launch.ps1'
$text = [IO.File]::ReadAllText($launcher).Replace('20261020_50Series_RC02','20261021_LengthMeasure_RC01').Replace('RC02启动/检查失败','长度测量修正版启动/检查失败')
[IO.File]::WriteAllText($launcher,$text,(New-Object Text.UTF8Encoding($true)))
$settingsPath = Join-Path $release 'RuntimePaths.json'
$settings = Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
$settings.LogDirectory = 'C:\ProgramData\ElectrodeDet\Logs\Launcher\LengthMeasure_20261021'
$settings | ConvertTo-Json | Set-Content -LiteralPath $settingsPath -Encoding UTF8
$working = Join-Path $batch '05_Workspace'
New-Item -ItemType Directory -Path $working | Out-Null
Copy-Item -LiteralPath 'D:\data\LD.vpp' -Destination "$working\LD.vpp"
[IO.File]::SetAttributes("$working\LD.vpp",[IO.FileAttributes]::Archive)
if ((Get-FileHash -LiteralPath "$working\LD.vpp").Hash -ne (Get-FileHash -LiteralPath 'D:\data\LD.vpp').Hash) {throw 'Workspace copy mismatch'}
$readme = @'
# 长度测量修正版测试入口

启动：本目录 Launch.cmd。App使用2026-10-21当前源码完整解决方案Debug/x64构建，含同批CommonCls、VisionControl和PDB。公共bin、RC01/RC02/RC03、现场配置及D:\data\LD.vpp均未覆盖。

只保留边缘对界面：边缘1、边缘2是两个SingleEdge工具，取两侧X间距。参数测试和单次检测共用结果校验。先采集当前工位图像，再设置两侧区域、测试或获取参数；获取结果日志包含两侧坐标、长度、阈值及OK/NG，缺边会报告具体错误。设置参数会真实保存工作VPP并恢复事件订阅。

现有 D:\data\LD.vpp 是只读文件。已有机器配置仍会选择此路径，换运行目录不会自动更改配置。为保留现场原件，本批提供可写副本：../05_Workspace/LD.vpp。请在路径设置中选择该副本，再分别设置A/B边缘区域和参数。只有实际写入成功才提示“参数保存成功”。不要把原文件的只读失败误认为按钮未执行。

测试顺序：A面采集→边缘1/2设置→定位边缘测试/获取参数→设置参数保存→继续单次检测→B面重复→同步单次→重启获取参数核对保存值。方向相反时须按当前图像校准模板/ROI，程序不会自动猜测镜像或把缺边报成有效NG。

已完成：11项目完整Build，0错误/81既有警告；三主项目分别Build；真实SDK/VPP副本软件回归、保存重载及保存后真实Job事件验证。未启动完整主程序、未做真实相机/IO/测量准确率验收。CUDA12.8/cuDNN9.14仅为进程设置，沿用已验证的RC02原生运行库锁定方案。

检查记录：E:\jieyawenjian\VB_Det\打包记录\20261021_长度测量修正\DELIVERY.md。
'@
[IO.File]::WriteAllText((Join-Path $release 'README.md'),$readme,(New-Object Text.UTF8Encoding($true)))
$manifest = foreach ($file in Get-ChildItem -LiteralPath $release -Recurse -File) {
    if ($file.Name -in @('release-manifest.csv','release-manifest.sha256')) {continue}
    [pscustomobject]@{RelativePath=$file.FullName.Substring($release.Length+1).Replace('\','/');Bytes=$file.Length;SHA256=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
$manifest | Export-Csv -LiteralPath "$release\release-manifest.csv" -NoTypeInformation -Encoding UTF8
((Get-FileHash -LiteralPath "$release\release-manifest.csv").Hash+'  release-manifest.csv') | Set-Content -LiteralPath "$release\release-manifest.sha256" -Encoding ascii
& "$release\Verify-Release.ps1"
[pscustomobject]@{Batch=$batch;Entry="$release\Launch.cmd";Workspace="$working\LD.vpp";PayloadFiles=$manifest.Count;OwnedFiles=$owned;OriginalVppChanged=$false;PublicBinChanged=$false} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $audit 'package-result.json') -Encoding UTF8
Write-Output "New entry: $release\Launch.cmd"
