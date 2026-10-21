$ErrorActionPreference = 'Stop'
$audit = $PSScriptRoot
$build = Join-Path $audit 'build-final'
$workspace = 'E:\jieyawenjian\VB_Det'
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
    $public = [Reflection.AssemblyName]::GetAssemblyName((Join-Path "$workspace\bin" $file)).Version.ToString()
    if ($actual -ne $expected[$file] -or $public -ne $expected[$file]) {throw "Dependency mismatch: $file"}
    [pscustomobject]@{File=$file;BuildVersion=$actual;PublicBinVersion=$public}
}
foreach ($configPath in @((Join-Path $build '电极帽缺陷检测.exe.config'), "$workspace\bin\电极帽缺陷检测.exe.config")) {
    $config = [xml](Get-Content -LiteralPath $configPath -Raw)
    foreach ($file in $expected.Keys) {
        $name = [IO.Path]::GetFileNameWithoutExtension($file)
        $node = $config.SelectNodes("//*[local-name()='dependentAssembly']") | Where-Object {$_.assemblyIdentity.name -eq $name}
        if ($node.bindingRedirect.newVersion -ne $expected[$file]) {throw "Binding redirect mismatch: $configPath $name"}
    }
}
$before = Get-Content -LiteralPath (Join-Path $audit 'preserved-before.json') -Raw | ConvertFrom-Json
foreach ($entry in $before.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath $entry.Name -Algorithm SHA256).Hash -ne $entry.Value) {throw "Protected file changed: $($entry.Name)"}
}
$publicCount = @($before.PSObject.Properties | Where-Object {$_.Name.StartsWith("$workspace\bin\")}).Count
if ($publicCount -ne @(Get-ChildItem -LiteralPath "$workspace\bin" -File -Recurse -Force).Count) {throw 'Public bin file count changed'}
$log = [IO.File]::ReadAllText((Join-Path $audit 'solution-final.log'),[Text.Encoding]::GetEncoding(936))
if ($log -notmatch '0 个错误' -or $log -match '(?i)warning MSB(3277|3245|3258)|error [A-Z]+\d+') {throw 'Full solution build failed or reference resolution failed'}
$compiled = foreach ($call in @($log -split "`n" | Where-Object {$_ -match 'csc.exe ' -and $_ -match '/out:'})) {
    $outputMatch = [regex]::Match($call,'/out:(?:"([^"]+)"|([^\s]+))')
    $references = foreach ($referenceMatch in [regex]::Matches($call,'/reference:(?:"([^"]+)"|([^\s]+))')) {
        $reference = $referenceMatch.Groups[1].Value+$referenceMatch.Groups[2].Value
        if ([IO.Path]::GetFileName($reference) -in @('CommonCls.dll','xbVP_Control.dll')) {
            if (-not $reference.StartsWith($build,[StringComparison]::OrdinalIgnoreCase)) {throw "Old compiler reference: $reference"}
            $reference
        }
    }
    [pscustomobject]@{Output=($outputMatch.Groups[1].Value+$outputMatch.Groups[2].Value);ProjectReferences=@($references)}
}
if (@($compiled.Output | Sort-Object -Unique).Count -ne 11) {throw 'Expected all 11 projects to compile'}
foreach ($project in @('CommonCls','VisionControl','VisionApplication')) {
    $projectLog = [IO.File]::ReadAllText((Join-Path $audit ($project+'-build.log')),[Text.Encoding]::GetEncoding(936))
    if ($projectLog -notmatch '0 个错误') {throw "$project individual Build failed"}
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
if (-not $hasLogFix) {throw 'New executable is missing the log grid fix'}
$warningMatch = [regex]::Match($log,'(\d+) 个警告\s*\r?\n\s*0 个错误')
$report = [pscustomobject]@{Solution='VisionDection.sln';Configuration='Debug/x64';Errors=0;Warnings=$warningMatch.Groups[1].Value;IndividualBuilds=@('CommonCls','VisionControl','VisionApplication');CompiledProjects=$compiled;Assemblies=$assemblies;Dependencies=$dependencies;BindingRedirectsMatch=$true;PublicBinFiles=$publicCount;ProtectedFiles=@($before.PSObject.Properties).Count;ProtectedChanged=0;LogFixInExecutable=$hasLogFix;HardwareValidation='Not performed'}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $audit 'artifact-verification.json') -Encoding UTF8
$assemblies | Format-Table File,Version
$dependencies | Format-Table
"PASS: 11 projects; 0 errors/$($report.Warnings) warnings; actual compiler references match; $publicCount public bin files unchanged; executable contains log fix."
