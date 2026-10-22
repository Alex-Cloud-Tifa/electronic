$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$output=Join-Path $audit 'Build\Output'
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$dependencies=@()
$configs=@()
foreach($directory in @((Join-Path $root 'bin'),$output)) {
    foreach($name in $expected.Keys) {
        $file=Join-Path $directory ($name+'.dll')
        $actual=[Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString()
        if($actual -ne $expected[$name]) { throw "Dependency mismatch: $file" }
        $dependencies+=[pscustomobject]@{File=$file;AssemblyVersion=$actual}
    }
    $config=Join-Path $directory '电极帽缺陷检测.exe.config'
    [xml]$configuration=Get-Content -LiteralPath $config -Raw -Encoding UTF8
    $found=@()
    foreach($dependency in $configuration.configuration.runtime.assemblyBinding.dependentAssembly) {
        $name=[string]$dependency.assemblyIdentity.name
        if($expected.ContainsKey($name)) {
            if([string]$dependency.bindingRedirect.newVersion -ne $expected[$name]) { throw "Binding mismatch: $config $name" }
            $found+=$name
        }
    }
    if($found.Count -ne 4) { throw "Missing binding redirects: $config" }
    $configs+=$config
}
$principal=@()
foreach($file in @('电极帽缺陷检测.exe','xbVP_Control.dll','CommonCls.dll','PipeChanel.dll')) {
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $output $file))
    $references=@(foreach($reference in $assembly.GetReferencedAssemblies() | Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')}) {
        $actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $output ($reference.Name+'.dll'))).Version.ToString()
        if($actual -ne $reference.Version.ToString()) { throw "Project reference mismatch: $file -> $reference" }
        [pscustomobject]@{Name=$reference.Name;Reference=$reference.Version.ToString();Actual=$actual}
    })
    $principal+=[pscustomobject]@{File=$file;AssemblyVersion=$assembly.GetName().Version.ToString();References=$references}
}
$compilerEvidence=@(Select-String -LiteralPath (Join-Path $audit 'Build\solution-build.log') -Pattern 'csc.exe /noconfig' -Encoding Default | ForEach-Object Line)
if($compilerEvidence.Count -ne 11) { throw "Expected fresh compiler commands for 11 projects; actual=$($compilerEvidence.Count)" }
foreach($name in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll')) {
    if(-not($compilerEvidence | Where-Object { $_.Contains($output+'\'+$name) })) { throw "Missing actual isolated reference: $name" }
}
$compilerEvidence | Set-Content -LiteralPath (Join-Path $audit 'compiler-commands.txt') -Encoding UTF8
$before=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$failed=@(foreach($record in $before) {
    if(-not(Test-Path -LiteralPath $record.Path -PathType Leaf) -or (Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash -ne $record.SHA256) { $record.Path }
})
if($failed.Count) { throw ('Protected file changed: '+($failed -join ', ')) }
$binPrefix=(Join-Path $root 'bin')+'\'
$oldBin=@($before | Where-Object {$_.Path.StartsWith($binPrefix,[StringComparison]::OrdinalIgnoreCase)} | ForEach-Object Path | Sort-Object)
$nowBin=@(Get-ChildItem -LiteralPath (Join-Path $root 'bin') -Recurse -File | Where-Object {$_.FullName -notmatch '\\.vs\\'} | ForEach-Object FullName | Sort-Object)
if(@(Compare-Object $oldBin $nowBin).Count) { throw 'Public bin file set changed' }
$checksFile=Join-Path $audit 'Checks\checks.txt'
$checksLine=@(Select-String -LiteralPath $checksFile -Pattern '^CHECKS=46$')
if($checksLine.Count -ne 1) { throw 'Final actual assembly checks did not pass all 46 checks' }
$result=[ordered]@{
    Solution='VisionDection.sln';Configuration='Debug/x64';Projects=11;FreshCompilerCommands=$compilerEvidence.Count
    SolutionBuild='Passed, fresh empty output and final solution Build';PrincipalBuilds=@('CommonCls','VisionControl','VisionApplication')
    BuildWarnings='Fresh full Build: 80 existing warnings / 0 errors; final solution Build: 46 existing warnings / 0 errors'
    PrincipalAssemblies=$principal;Dependencies=$dependencies;BindingRedirects=$configs
    ProtectedFiles=$before.Count;PublicBinFiles=$oldBin.Count;ProtectedHashes='Unchanged';PublicBinFileSet='Unchanged'
    ActualAssemblyChecks=46;ChecksFile=$checksFile;Vpp='Original bin/VPP/LD.vpp loaded in memory only'
    Compatibility='Original VPP has no legacy bAcqFromCam terminals; external image source preserved. Legacy Boolean terminals tested in memory.'
    SavedFrameMeasurement='Both A/B passed after source change; see checks.txt'
    SourceChanges=@('VisionControl/VisionControlExtention.cs','VisionApplication/FrmMainUI.cs')
    SourceHashes=@(foreach($relative in @('VisionControl/VisionControlExtention.cs','VisionApplication/FrmMainUI.cs')) {
        $path=Join-Path $root $relative
        [pscustomobject]@{Path=$path;SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    })
    Deployed=$false;InstallerCreated=$false;FieldValidation='Not performed: real camera frames, peripherals, full interactive mode switch and long-term stability'
    Environment='Sandbox x86 resource host stalled and was cancelled; final Build and VisionPro checks passed outside sandbox using local installed SDK/license'
}
$result | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $audit 'verification.json') -Encoding UTF8
Write-Output "PASS fresh compiler commands=11, same-batch references/configs, actual checks=46, protected=$($before.Count), public bin=$($oldBin.Count)"
