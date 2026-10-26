$ErrorActionPreference = 'Stop'
$audit = Split-Path $PSScriptRoot -Parent
$root = 'E:\jieyawenjian\VB_Det'
$output = Join-Path $audit 'Build/Output'
$compiler = 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe'
python (Join-Path $PSScriptRoot 'generate_checks.py')
if ($LASTEXITCODE -ne 0) { throw 'Generate checks failed' }
foreach ($test in @('Checks','AssemblyChecks')) {
    & $compiler /nologo /platform:x64 "/out:$audit/$test.exe" "$audit/$test.cs" *> "$audit/$test-compile.txt"
    if ($LASTEXITCODE -ne 0) { throw "$test compilation failed" }
}
Copy-Item -LiteralPath "$output/电极帽缺陷检测.exe.config" -Destination "$audit/AssemblyChecks.exe.config"
& "$audit/Checks.exe" *> "$audit/check-results.txt"
if ($LASTEXITCODE -ne 0) { throw 'Behavior checks failed' }
& "$audit/AssemblyChecks.exe" $output *> "$audit/assembly-check-results.txt"
if ($LASTEXITCODE -ne 0) { throw 'Real assembly checks failed' }

$protected = @(Get-Content -LiteralPath "$audit/protected-before.json" -Raw | ConvertFrom-Json)
$changed = @($protected | Where-Object { -not (Test-Path -LiteralPath $_.path) -or (Get-FileHash -LiteralPath $_.path).Hash -ne $_.hash })
if ($changed.Count) { throw "Protected files changed: $($changed.path -join ', ')" }
$beforeBin = @($protected | Where-Object { $_.path.StartsWith("$root\bin\", [StringComparison]::OrdinalIgnoreCase) })
$afterBin = @(Get-ChildItem -LiteralPath "$root/bin" -File -Recurse)
if ($beforeBin.Count -ne $afterBin.Count) { throw 'Public bin file set changed' }

$expected = [ordered]@{'System.Memory'='4.0.1.2';'System.Buffers'='4.0.3.0';'System.Numerics.Vectors'='4.1.4.0';'System.Runtime.CompilerServices.Unsafe'='6.0.0.0'}
$dependencies = @()
foreach ($directory in @("$root/bin",$output)) {
    $config = [xml](Get-Content -LiteralPath "$directory/电极帽缺陷检测.exe.config" -Raw)
    foreach ($name in $expected.Keys) {
        $version = [Reflection.AssemblyName]::GetAssemblyName("$directory/$name.dll").Version.ToString()
        $binding = $config.SelectSingleNode("//*[local-name()='dependentAssembly'][*[local-name()='assemblyIdentity']/@name='$name']/*[local-name()='bindingRedirect']")
        if ($version -ne $expected[$name] -or $binding.newVersion -ne $expected[$name]) { throw "Dependency mismatch: $directory/$name" }
        $dependencies += [pscustomobject]@{directory=$directory;name=$name;version=$version;redirect=$binding.newVersion}
    }
}
$assemblies = @('CommonCls.dll','xbVP_Control.dll','PipeChanel.dll','电极帽缺陷检测.exe') | ForEach-Object {
    $file = Join-Path $output $_
    [pscustomobject]@{name=$_;assemblyVersion=[Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString();sha256=(Get-FileHash -LiteralPath $file).Hash}
}
$result = [ordered]@{
    solution='VisionDection.sln';configuration='Debug/x64';solutionProjects=11
    buildOutput=$output;protectedFiles=$protected.Count;publicBinFiles=$beforeBin.Count;protectedChanges=0
    behaviorChecks=(Get-Content -LiteralPath "$audit/check-results.txt" -Tail 1)
    realAssemblyChecks=(Get-Content -LiteralPath "$audit/assembly-check-results.txt" -Tail 1)
    assemblies=$assemblies;dependencies=$dependencies
    deployed=$false;physicalHardwareTested=$false
    buildLogs=@('Build/solution-build.log','Build/CommonCls-build.log','Build/VisionControl-build.log','Build/VisionApplication-build.log','Build/solution-final.log')
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$audit/verification.json" -Encoding utf8
python (Join-Path $PSScriptRoot 'verify_build_logs.py')
if ($LASTEXITCODE -ne 0) { throw 'Build log verification failed' }
Get-Content -LiteralPath "$audit/check-results.txt" -Tail 1
Get-Content -LiteralPath "$audit/assembly-check-results.txt" -Tail 1
Write-Output "PASS $($protected.Count) protected files and $($beforeBin.Count) public bin files unchanged; dependency versions and redirects consistent"
