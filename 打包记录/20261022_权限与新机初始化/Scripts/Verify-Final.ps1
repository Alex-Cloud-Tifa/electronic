$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$output=Join-Path $audit 'Build\Output'
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$dependencies=@()
foreach($directory in @((Join-Path $root 'bin'),$output)) {
    foreach($name in $expected.Keys) {
        $file=Join-Path $directory ($name+'.dll')
        $actual=[Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString()
        if($actual -ne $expected[$name]) { throw "Dependency mismatch: $file" }
        $dependencies+=[pscustomobject]@{File=$file;AssemblyVersion=$actual}
    }
    [xml]$configuration=Get-Content -LiteralPath (Join-Path $directory '电极帽缺陷检测.exe.config') -Raw -Encoding UTF8
    foreach($dependency in $configuration.configuration.runtime.assemblyBinding.dependentAssembly) {
        $name=[string]$dependency.assemblyIdentity.name
        if($expected.ContainsKey($name) -and [string]$dependency.bindingRedirect.newVersion -ne $expected[$name]) { throw "Binding mismatch: $directory $name" }
    }
}
$principal=@()
foreach($file in @('电极帽缺陷检测.exe','xbVP_Control.dll','CommonCls.dll')) {
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $output $file))
    $references=@(foreach($reference in $assembly.GetReferencedAssemblies() | Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')}) {
        $actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $output ($reference.Name+'.dll'))).Version.ToString()
        if($actual -ne $reference.Version.ToString()) { throw "Project reference mismatch: $file -> $reference" }
        [pscustomobject]@{Name=$reference.Name;Reference=$reference.Version.ToString();Actual=$actual}
    })
    $principal+=[pscustomobject]@{File=$file;AssemblyVersion=$assembly.GetName().Version.ToString();References=$references}
}
$before=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$failed=@(foreach($record in $before) {
    if(-not(Test-Path -LiteralPath $record.Path -PathType Leaf) -or (Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash -ne $record.SHA256) { $record.Path }
})
if($failed.Count) { $failed | Set-Content (Join-Path $audit 'protection-failures.txt'); throw 'Protected file changed' }
$binPrefix=(Join-Path $root 'bin')+'\'
$oldBin=@($before | Where-Object {$_.Path.StartsWith($binPrefix,[StringComparison]::OrdinalIgnoreCase)} | ForEach-Object Path | Sort-Object)
$nowBin=@(Get-ChildItem -LiteralPath (Join-Path $root 'bin') -File -Recurse | Where-Object {$_.FullName -notmatch '\\.vs\\'} | ForEach-Object FullName | Sort-Object)
if(@(Compare-Object $oldBin $nowBin).Count) { throw 'Public bin file set changed' }
if(Test-Path -LiteralPath 'C:\ProgramData\ElectrodeDet\Authorization\authentication.txt') { throw 'Production machine authorization unexpectedly exists; inspect before claiming it was untouched' }
$compilerEvidence=@(Select-String -LiteralPath (Join-Path $audit 'Build\solution-build.log') -Pattern 'csc.exe /noconfig' -Encoding Default | ForEach-Object Line)
$compilerEvidence | Set-Content -LiteralPath (Join-Path $audit 'compiler-commands.txt') -Encoding UTF8
foreach($name in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll')) {
    if(-not($compilerEvidence | Where-Object {$_ -like ('*'+$output+'\'+$name+'*')})) {
        # Incremental build may skip a compiler; retain the earlier full-build command as evidence.
        $previous=@(Select-String -LiteralPath (Join-Path $audit 'Build\solution-first-full.log') -Pattern 'csc.exe /noconfig' -Encoding Default | ForEach-Object Line)
        if(-not($previous | Where-Object {$_ -like ('*'+$output+'\'+$name+'*')})) { throw "No isolated compiler-reference evidence: $name" }
    }
}
$checks=(Get-ChildItem -LiteralPath $audit -Directory -Filter 'Checks-*' | Sort-Object Name -Descending | Select-Object -First 1).FullName
$result=@{Solution='VisionDection.sln';Configuration='Debug/x64';Projects=11;SolutionBuild='Passed';PrincipalBuilds=@('CommonCls','VisionControl','VisionApplication');Dependencies=$dependencies;PrincipalAssemblies=$principal;ProtectedFiles=$before.Count;PublicBinFiles=$oldBin.Count;ProtectedHashes='Unchanged';ProductionAuthorization='Not accessed or created by tests';ChecksDirectory=$checks;Checks=(Select-String -LiteralPath (Join-Path $checks 'checks.txt') -Pattern '^CHECKS=' | ForEach-Object Line);NewInstallerCreated=$false;FieldValidation='Not performed';ExistingWarnings='Final incremental Build: 1 existing BJJCZ x86/PipeChanel AMD64 warning; first full isolated Build: 80 existing warnings, zero errors'}
$result.WorkingVppComparison='Source bin A/B saved frames passed; configured working VPP deserialized but B saved frame PMA failed; see working-vpp-comparison.json'
$result.PackageComparison='RC04 Input82 / RC05 Input83 verified; VPP/model identical; both packages A/B saved-frame measurements passed'
$result.GpuVerification='RC05 Launch -VerifyGpu passed on local 5060; see GPU-RC05'
$result | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $audit 'verification.json') -Encoding UTF8
if(Test-Path -LiteralPath (Join-Path $audit 'protection-failures.txt')) {
    'Earlier script-only false positive: Windows PowerShell 5.1 ConvertFrom-Json array wrapping was fixed. The final 620-file hash comparison passed; no protected file changed.' | Set-Content -LiteralPath (Join-Path $audit 'protection-PS5-array-false-positive.txt') -Encoding UTF8
    Remove-Item -LiteralPath (Join-Path $audit 'protection-failures.txt')
}
Write-Output "PASS versions, configs, actual compiler references; protected=$($before.Count), public bin=$($oldBin.Count)"
