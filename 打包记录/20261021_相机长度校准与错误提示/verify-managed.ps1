$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$audit = 'E:\jieyawenjian\VB_Det\打包记录\20261021_相机长度校准与错误提示'
$build = 'E:\jieyawenjian\VB_Det\bin'
$assemblies = foreach ($file in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll','电极帽缺陷检测.exe')) {
    $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $build $file))
    [pscustomobject]@{File=$file;Name=$assembly.GetName().Name;Version=$assembly.GetName().Version.ToString();References=@($assembly.GetReferencedAssemblies() | Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')} | ForEach-Object {[pscustomobject]@{Name=$_.Name;Version=$_.Version.ToString()}})}
}
foreach ($assembly in $assemblies) {
    foreach ($reference in $assembly.References) {
        $target = $assemblies | Where-Object Name -eq $reference.Name
        if ($reference.Version -ne $target.Version) {throw "Project dependency mismatch: $($assembly.Name)"}
    }
}
$expected = @{'System.Memory.dll'='4.0.1.2';'System.Buffers.dll'='4.0.3.0';'System.Numerics.Vectors.dll'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe.dll'='6.0.0.0'}
$dependencies = foreach ($file in $expected.Keys) {
    $actual = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $build $file)).Version.ToString()
    if ($actual -ne $expected[$file]) {throw "Dependency mismatch: $file"}
    [pscustomobject]@{File=$file;Version=$actual}
}
$app = [Reflection.Assembly]::LoadFrom((Join-Path $build '电极帽缺陷检测.exe'))
$constructor = $app.GetType('VisionApplication.FrmMainUI',$true).GetConstructor([Type[]]@())
$il = $constructor.GetMethodBody().GetILAsByteArray()
$hasLogFix = $false
for ($i=0;$i -lt $il.Length-4;$i++) {
    if ($il[$i] -eq 0x28 -or $il[$i] -eq 0x6f) {
        try {if ($app.ManifestModule.ResolveMethod([BitConverter]::ToInt32($il,$i+1)).Name -eq 'set_AllowUserToAddRows') {$hasLogFix=$true}} catch {}
    }
}
if (-not $hasLogFix) {throw 'Original bin executable is missing log grid fix'}
[pscustomobject]@{Assemblies=$assemblies;Dependencies=$dependencies;LogFixInOriginalExecutable=$hasLogFix;ProjectReferencesMatch=$true} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $audit 'managed-verification.json') -Encoding UTF8
$assemblies | Format-Table File,Version
$dependencies | Format-Table
Write-Output 'PASS: original bin references, dependency versions and log fix match'
