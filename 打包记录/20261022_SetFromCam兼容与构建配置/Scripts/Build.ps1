param([switch]$Deploy)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$msbuild='E:\VS-IDE\MSBuild\Current\Bin\amd64\MSBuild.exe'
$build=Join-Path $audit $(if($Deploy){'Deploy'}else{'Build'})
$output=if($Deploy){Join-Path $root 'bin\'}else{Join-Path $build 'Output\'}
$obj=Join-Path $build 'Obj\'
New-Item -ItemType Directory -Path $build,$output,$obj -Force | Out-Null
if($Deploy -and @(Get-Process -Name '电极帽缺陷检测' -ErrorAction SilentlyContinue).Count){throw 'Production process is running; do not replace loaded assemblies'}
$properties=@('/p:Configuration=Debug','/p:Platform=x64',"/p:OutputPath=$output","/p:ReferencePath=$output","/p:IntermediateOutputPath=$obj",'/p:UseSharedCompilation=false','/nr:false','/m:1','/v:minimal','/fl')
Push-Location $root
try {
    & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-build.log;verbosity=diagnostic" *> "$build\solution-console.txt"
    if($LASTEXITCODE -ne 0){Get-Content "$build\solution-console.txt" -Tail 25;throw 'Full solution Build failed'}
    foreach($project in @('CommonCls','VisionControl','VisionApplication')){
        & $msbuild "$project\$project.csproj" /t:Build @properties "/flp:logfile=$build\$project-build.log;verbosity=diagnostic" *> "$build\$project-console.txt"
        if($LASTEXITCODE -ne 0){Get-Content "$build\$project-console.txt" -Tail 25;throw "$project Build failed"}
    }
    & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-final.log;verbosity=diagnostic" *> "$build\solution-final-console.txt"
    if($LASTEXITCODE -ne 0){Get-Content "$build\solution-final-console.txt" -Tail 25;throw 'Final solution Build failed'}
    if(-not $Deploy){
        $anyBuild=Join-Path $audit 'AnyCPU'
        $anyOutput=Join-Path $anyBuild 'Output\'
        $anyObj=Join-Path $anyBuild 'Obj\'
        New-Item -ItemType Directory -Path $anyOutput,$anyObj -Force | Out-Null
        $anyProperties=@('/p:Configuration=Debug','/p:Platform=Any CPU',"/p:OutputPath=$anyOutput","/p:ReferencePath=$anyOutput","/p:IntermediateOutputPath=$anyObj",'/p:UseSharedCompilation=false','/nr:false','/m:1','/v:minimal','/fl')
        & $msbuild VisionDection.sln '/t:PipeChanel;Build' @anyProperties "/flp:logfile=$anyBuild\solution-build.log;verbosity=diagnostic" *> "$anyBuild\solution-console.txt"
        if($LASTEXITCODE -ne 0){Get-Content "$anyBuild\solution-console.txt" -Tail 25;throw 'Any CPU solution Build failed'}
        if(-not(Test-Path -LiteralPath (Join-Path $anyOutput '电极帽缺陷检测.exe'))){throw 'Any CPU still skipped the startup application'}
    }
    Write-Output "PASS actual solution and principal Builds: $build"
} finally {
    Pop-Location
    if($Deploy){
        foreach($file in Get-ChildItem -LiteralPath (Join-Path $audit 'Before\bin') -Filter '*.config'){
            $target=Join-Path $output $file.Name
            if(-not(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash){
                Copy-Item -LiteralPath $file.FullName -Destination $target
                Add-Content -LiteralPath (Join-Path $build 'preserved-configs.txt') -Value $file.Name -Encoding UTF8
            }
        }
    }
}
