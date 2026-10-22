$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$expected=@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$assemblies=@();$dependencies=@();$configs=@()
foreach($directory in @((Join-Path $audit 'Build\Output'),(Join-Path $audit 'AnyCPU\Output'),(Join-Path $root 'bin'))){
    foreach($name in $expected.Keys){
        $path=Join-Path $directory ($name+'.dll')
        $version=[Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString()
        if($version -ne $expected[$name]){throw "Dependency mismatch: $path $version"}
        $dependencies+=[pscustomobject]@{File=$path;AssemblyVersion=$version}
    }
    $config=Join-Path $directory '电极帽缺陷检测.exe.config'
    [xml]$xml=Get-Content -LiteralPath $config -Raw -Encoding UTF8
    $found=@()
    foreach($binding in $xml.configuration.runtime.assemblyBinding.dependentAssembly){
        $name=[string]$binding.assemblyIdentity.name
        if($expected.ContainsKey($name)){
            if([string]$binding.bindingRedirect.newVersion -ne $expected[$name]){throw "Config mismatch: $config $name"}
            $found+=$name
        }
    }
    if($found.Count -ne 4){throw "Missing dependency redirects: $config"}
    $configs+=$config
}
foreach($report in @('assemblies-build.json','assemblies-anycpu.json','assemblies-public.json')){
    $parsed=Get-Content -LiteralPath (Join-Path $audit $report) -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach($entry in $parsed){$assemblies+=$entry}
}
$compiler=@()
foreach($folder in @('Build','AnyCPU','Deploy')){
    $log=Join-Path $audit ($folder+'\solution-build.log')
    $lines=@(Select-String -LiteralPath $log -Pattern 'csc.exe /noconfig' -Encoding Default | ForEach-Object Line)
    if($lines.Count -ne 11){throw "Expected 11 fresh compiler commands in $folder, actual=$($lines.Count)"}
    $referenceRoot=if($folder -eq 'Deploy'){Join-Path $root 'bin'}else{Join-Path $audit ($folder+'\Output')}
    foreach($name in @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll')){
        if(-not($lines | Where-Object {$_.Contains($referenceRoot+'\'+$name)})){throw "Missing current-batch compiler reference: $folder $name"}
    }
    $lines | Set-Content -LiteralPath (Join-Path $audit ($folder+'\compiler-commands.txt')) -Encoding UTF8
    $compiler+=[pscustomobject]@{Configuration=if($folder -eq 'AnyCPU'){'Debug/Any CPU'}else{'Debug/x64'};Folder=$folder;FreshCompilerCommands=$lines.Count}
}
$protection=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($record in $protection){if(-not(Test-Path -LiteralPath $record.Path) -or (Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash -ne $record.SHA256){throw "Protected source/data changed: $($record.Path)"}}
$before=Get-Content -LiteralPath (Join-Path $audit 'bin-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$generated=@('电极帽缺陷检测','BJJCZ_Server','CamDebug','CommonCls','LS_UartAssist','MarkManager','ParamSet','PerMang','PipeChanel','xbDet','xbVP_Control')
$changed=@()
foreach($record in $before){
    if(-not(Test-Path -LiteralPath $record.Path)){throw "Public file removed: $($record.Path)"}
    $hash=(Get-FileHash -LiteralPath $record.Path -Algorithm SHA256).Hash
    if($hash -ne $record.SHA256){
        $relative=$record.Path.Substring((Join-Path $root 'bin').Length+1)
        $allowed=$relative -eq 'app.publish\电极帽缺陷检测.exe'
        foreach($stem in $generated){if($relative -in @(($stem+'.exe'),($stem+'.dll'),($stem+'.pdb'),($stem+'.exe.manifest'),($stem+'.application'))){$allowed=$true}}
        if(-not $allowed){throw "Unexpected public file changed: $relative"}
        $changed+=[pscustomobject]@{Path=$record.Path;Before=$record.SHA256;After=$hash}
    }
}
$current=@(Get-ChildItem -LiteralPath (Join-Path $root 'bin') -Recurse -File | Where-Object {$_.FullName -notmatch '\\.vs\\'} | ForEach-Object FullName | Sort-Object)
$original=@($before | ForEach-Object Path | Sort-Object)
if(@(Compare-Object $original $current).Count){throw 'Public bin file set changed'}
foreach($folder in @('Checks','Checks-PublicBin')){
    if(@(Select-String -LiteralPath (Join-Path $audit ($folder+'\checks.txt')) -Pattern '^CHECKS=51$').Count -ne 1){throw "Actual regression failed: $folder"}
}
$mapping='{0135AB58-3551-425B-BF24-CF40606AEA54}.Debug|Any CPU.Build.0 = Debug|x64'
if(-not([IO.File]::ReadAllText((Join-Path $root 'VisionDection.sln')).Contains($mapping))){throw 'Startup project build mapping missing'}
$interfaces=Get-Content -LiteralPath (Join-Path $audit 'interfaces-public.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$legacyInterfaces=Get-Content -LiteralPath (Join-Path $audit 'interfaces-legacy.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$result=[ordered]@{
    Solution='VisionDection.sln';FinalConfiguration='Debug/x64';ProjectCount=11;Builds=$compiler
    PrincipalBuilds=@('CommonCls','VisionControl','VisionApplication');PrincipalAssemblies=$assemblies;Dependencies=$dependencies;BindingRedirects=$configs
    CurrentInterface=$interfaces;LegacyInterface=$legacyInterfaces;IsolatedChecks=51;ActualPublicBinChecks=51;ProtectedFiles=$protection.Count
    PublicBinFiles=$current.Count;PublicBinFileSet='Unchanged';BuildOutputsChanged=$changed;ConfigsModelsVpp='Unchanged'
    SourceChangesThisTurn=@('VisionControl/VisionControlExtention.cs','VisionDection.sln');PreviousFrmMainUISource='Preserved byte for byte'
    Deployed=$true;DeploymentMethod='Actual solution and all dependencies Build to public bin; no manual DLL copies'
    InstallerCreated=$false;HardwareValidation='Not performed; no real camera/serial/GPU or full production startup'
}
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $audit 'verification.json') -Encoding UTF8
Write-Output "PASS same-batch public bin, both signatures, 51+51 actual checks, protected=$($protection.Count), public files=$($current.Count), build outputs updated=$($changed.Count)"
