$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$build=Join-Path $audit 'BuildFinal\Output'
$payload='E:\VB_Det_PACK\20261022_50Series_RC05_Installer\Input\App'
$original='E:\jieyawenjian\VB_Det\bin'
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$records=@()
foreach($directory in @($original,$build,$payload)) {
    foreach($name in $expected.Keys) {
        $path=Join-Path $directory ($name+'.dll')
        $version=[Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString()
        if($version -ne $expected[$name]) { throw "Dependency mismatch: $path = $version" }
        $records+=[pscustomobject]@{File=$path;AssemblyVersion=$version}
    }
    [xml]$config=Get-Content -LiteralPath (Join-Path $directory '电极帽缺陷检测.exe.config') -Raw -Encoding UTF8
    foreach($dependency in $config.configuration.runtime.assemblyBinding.dependentAssembly) {
        $name=[string]$dependency.assemblyIdentity.name
        if($expected.ContainsKey($name) -and [string]$dependency.bindingRedirect.newVersion -ne $expected[$name]) { throw "Binding redirect mismatch: $directory $name" }
    }
}
$main=[Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $payload '电极帽缺陷检测.exe'))
$principal=@()
foreach($name in @('CommonCls','xbVP_Control','PipeChanel')) {
    $actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $payload ($name+'.dll'))).Version.ToString()
    $reference=@($main.GetReferencedAssemblies() | Where-Object {$_.Name -eq $name})
    if($reference.Count -ne 1 -or $reference[0].Version.ToString() -ne $actual) { throw "Main assembly reference mismatch: $name" }
    $principal+=[pscustomobject]@{Name=$name;AssemblyVersion=$actual;MainReference=$reference[0].Version.ToString()}
    if((Get-FileHash -LiteralPath (Join-Path $payload ($name+'.dll')) -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath (Join-Path $build ($name+'.dll')) -Algorithm SHA256).Hash) { throw 'Payload differs from final build' }
}
$fileVersion=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $payload '电极帽缺陷检测.exe')).FileVersion
if($fileVersion -ne '2026.10.22.5') { throw 'RC05 file version missing' }
@{FourDependencies=$records;PrincipalAssemblies=$principal;MainFileVersion=$fileVersion;Configs='Original bin, final build and staged App binding redirects match'} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $audit 'assembly-verification.json') -Encoding UTF8
Write-Output 'PASS same-build principal references, four dependency versions, configs and RC05 file version'
