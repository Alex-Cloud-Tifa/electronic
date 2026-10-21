$ErrorActionPreference='Stop'
$deploy=$PSScriptRoot
$root=(Resolve-Path (Join-Path $deploy '../../..')).Path
$binRoot=Join-Path $root 'bin'
$managed=@()
foreach($file in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll','电极帽缺陷检测.exe')){
    $a=[Reflection.Assembly]::LoadFrom((Join-Path $binRoot $file))
    $managed+=@{File=$file;Name=$a.GetName().Name;Version=$a.GetName().Version.ToString();References=@($a.GetReferencedAssemblies()|Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')}|ForEach-Object {@{Name=$_.Name;Version=$_.Version.ToString()}})}
}
$expected=@{'System.Memory.dll'='4.0.1.2';'System.Buffers.dll'='4.0.3.0';'System.Numerics.Vectors.dll'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe.dll'='6.0.0.0'}
$deps=@()
foreach($file in $expected.Keys){
    $v=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $binRoot $file)).Version.ToString()
    if($v -ne $expected[$file]){throw "Dependency mismatch: $file"}
    $deps+=@{File=$file;Version=$v}
}
@{Managed=$managed;Dependencies=$deps}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $deploy 'versions.json') -Encoding utf8
$managed|ForEach-Object {$_.File+'='+$_.Version}
