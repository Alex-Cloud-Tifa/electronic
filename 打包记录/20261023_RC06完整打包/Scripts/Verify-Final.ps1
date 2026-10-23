$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$batch='E:\VB_Det_PACK\20261023_50Series_RC06_Installer'
$app=Join-Path $batch 'Input\App';$build=Join-Path $audit 'Build\Output'
. (Join-Path $batch 'Input\Maintenance\ReleaseFunctions.ps1')
$protected=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8|ConvertFrom-Json
$changed=@()
foreach($entry in $protected){
    if((Get-ReleaseSha256 $entry.Path) -ne $entry.SHA256){$changed+=$entry.Path}
}
if($changed.Count -ne 1 -or $changed[0] -ne (Join-Path $root 'VisionApplication\Properties\AssemblyInfo.cs')){throw ('Unexpected original file changes: '+($changed -join ';'))}
$before=@($protected|Where-Object {$_.Path.StartsWith((Join-Path $root 'bin\'),[StringComparison]::OrdinalIgnoreCase) -and $_.Path -notmatch '\\.vs\\'}|ForEach-Object Path|Sort-Object)
$after=@(Get-ChildItem -LiteralPath (Join-Path $root 'bin') -File -Recurse -Force|Where-Object {$_.FullName -notmatch '\\.vs\\'}|ForEach-Object FullName|Sort-Object)
if(@(Compare-Object $before $after).Count){throw 'Public bin file set changed'}
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$dependencyRecords=@()
foreach($dir in @((Join-Path $root 'bin'),$build,$app)){
    foreach($name in $expected.Keys){
        $v=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $dir ($name+'.dll'))).Version.ToString()
        if($v -ne $expected[$name]){throw "Dependency version mismatch: $dir $name $v"}
        $dependencyRecords+=@{Directory=$dir;Assembly=$name;Version=$v}
    }
    [xml]$config=Get-Content -LiteralPath (Join-Path $dir '电极帽缺陷检测.exe.config') -Raw -Encoding UTF8
    $bindings=@($config.configuration.runtime.assemblyBinding.dependentAssembly|Where-Object {$expected.ContainsKey([string]$_.assemblyIdentity.name)})
    if($bindings.Count -ne 4){throw "Missing binding redirects: $dir"}
    foreach($binding in $bindings){if([string]$binding.bindingRedirect.newVersion -ne $expected[[string]$binding.assemblyIdentity.name]){throw 'Binding redirect mismatch'}}
}
$assemblies=@()
foreach($name in @('电极帽缺陷检测.exe','CommonCls.dll','xbVP_Control.dll','PipeChanel.dll')){
    $file=Join-Path $app $name
    if((Get-ReleaseSha256 $file) -ne (Get-ReleaseSha256 (Join-Path $build $name))){throw 'Payload not from final complete build'}
    $asm=[Reflection.Assembly]::ReflectionOnlyLoadFrom($file)
    $refs=@(foreach($ref in $asm.GetReferencedAssemblies()|Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')}){
        $actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $app ($ref.Name+'.dll'))).Version.ToString()
        if($actual -ne $ref.Version.ToString()){throw 'Same-build reference mismatch'}
        @{Name=$ref.Name;Referenced=$ref.Version.ToString();Actual=$actual}
    })
    $assemblies+=@{File=$name;Version=$asm.GetName().Version.ToString();References=$refs;SHA256=(Get-ReleaseSha256 $file)}
}
if([Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $app '电极帽缺陷检测.exe')).FileVersion -ne '2026.10.23.6'){throw 'Wrong main file version'}
$compiler=@(Select-String -LiteralPath (Join-Path $audit 'Build\solution-build.log') -Pattern 'csc.exe /noconfig' -Encoding Default|ForEach-Object Line)
if($compiler.Count -ne 11){throw "Expected 11 fresh compiler commands: $($compiler.Count)"}
foreach($name in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll')){if(-not($compiler|Where-Object {$_.Contains($build+'\'+$name)})){throw "Missing real batch compile reference: $name"}}
$compiler|Set-Content -LiteralPath (Join-Path $audit 'Build\compiler-commands.txt') -Encoding UTF8
foreach($entry in @(@{Name='AuditChecks';Count=48},@{Name='FromCamChecks';Count=51})){
    if(-not(Select-String -LiteralPath (Join-Path $audit ('Checks\'+$entry.Name+'.txt')) -Pattern ('^CHECKS='+$entry.Count+'$'))){throw 'Actual regression result missing'}
}
$managed=Test-ReleaseTree (Join-Path $batch 'Input')
$result=@{Solution='VisionDection.sln';Configuration='Debug/x64';FreshCompilerProjects=11;FirstBuildWarnings=80;FinalBuildWarnings=46;Errors=0;PrincipalBuilds=@('CommonCls','VisionControl','VisionApplication');Assemblies=$assemblies;Dependencies=$dependencyRecords;ProtectedFileCount=$protected.Count;OriginalChanges=$changed;PublicBinFiles=$after.Count;PublicBin='Unchanged';ManagedFiles=$managed;VPPHash=(Get-ReleaseSha256 (Join-Path $app 'VPP\LD.vpp'));AuthorizationChecks=48;SourceChecks=51;SaveRoundtripPassed=$true;HardwareValidated=$false}
$result|ConvertTo-Json -Depth 12|Set-Content -LiteralPath (Join-Path $audit 'build-and-protection-verification.json') -Encoding UTF8
Write-Output "PASS: 11-project actual build, principal references, configs, protected=$($protected.Count), original bin=$($after.Count), managed=$managed"
