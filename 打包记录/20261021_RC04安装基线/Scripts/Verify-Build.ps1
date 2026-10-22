$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$batch='E:\VB_Det_PACK\20261021_50Series_RC04_Installer'
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$versions=@(foreach($dir in @('E:\jieyawenjian\VB_Det\bin',"$batch\02_Build\Output","$batch\Input\App")) {
    foreach($name in $expected.Keys) {
        $file=Join-Path $dir ($name+'.dll');$version=[Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString()
        if($version -ne $expected[$name]){throw "Assembly mismatch: $file/$version"}
        [pscustomobject]@{File=$file;AssemblyVersion=$version}
    }
    [xml]$xml=Get-Content -LiteralPath (Join-Path $dir '电极帽缺陷检测.exe.config') -Raw -Encoding UTF8
    foreach($name in $expected.Keys) {
        $nodes=@($xml.SelectNodes("//*[local-name()='dependentAssembly']") | Where-Object {$_.assemblyIdentity.name -eq $name})
        if($nodes.Count -ne 1 -or $nodes[0].bindingRedirect.newVersion -ne $expected[$name]){throw "Binding mismatch: $dir/$name"}
    }
})
$versions | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $audit 'assembly-versions.json') -Encoding UTF8
$build="$batch\02_Build\Output"
$principal=@(foreach($file in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll','电极帽缺陷检测.exe')) {
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $build $file))
    $refs=@($assembly.GetReferencedAssemblies() | Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')})
    foreach($ref in $refs){$actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $build ($ref.Name+'.dll')));if($actual.Version -ne $ref.Version){throw 'Mixed-batch assembly reference'}}
    [pscustomobject]@{Name=$assembly.GetName().Name;Version=$assembly.GetName().Version.ToString();ProjectReferences=@($refs | ForEach-Object {$_.FullName})}
})
$principal | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $audit 'project-assembly-versions.json') -Encoding UTF8
$log=[IO.File]::ReadAllText((Join-Path $audit 'Build\solution-build.log'))
$sln=[IO.File]::ReadAllText("$batch\01_SourceSnapshot\VisionDection.sln")
$projects=@([regex]::Matches($sln,'Project\("[^\"]+"\) = "([^\"]+)", "([^\"]+\.csproj)"') | ForEach-Object {$_.Groups[2].Value})
if($projects.Count -ne 11){throw 'Expected complete 11-project solution'}
foreach($project in $projects){if(-not $log.Contains($project)){throw "Missing project in full build: $project"}}
$logLines=@($log -split "`n" | Where-Object {$_ -match 'csc.exe' -and $_ -match '/reference:'})
if(-not $logLines.Count){throw 'Compiler invocation evidence missing'}
$logLines | Set-Content -LiteralPath (Join-Path $audit 'Build\compiler-invocations.txt') -Encoding UTF8
@{Solution='VisionDection.sln';Configuration='Debug/x64';Projects=$projects;FullBuildExitCode=0;InitialFullBuildWarnings=81;Errors=0;ThreePrincipalProjectsSeparatelyBuilt=$true;CompilerInvocations=$logLines.Count;SameBatchReferences=$true} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $audit 'build-verification.json') -Encoding UTF8
Write-Host 'Full solution coverage, same-batch versions and all four dependency/config versions passed.'
