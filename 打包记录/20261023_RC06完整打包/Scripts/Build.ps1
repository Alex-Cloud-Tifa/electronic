$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
$build=Join-Path $audit 'Build'
$output=Join-Path $build 'Output\'
$obj=Join-Path $build 'Obj\'
New-Item -ItemType Directory -Path $output,$obj -Force | Out-Null
$msbuild='E:\VS-IDE\MSBuild\Current\Bin\amd64\MSBuild.exe'
$properties=@('/p:Configuration=Debug','/p:Platform=x64',"/p:OutputPath=$output","/p:ReferencePath=$output","/p:IntermediateOutputPath=$obj",'/p:UseSharedCompilation=false','/nr:false','/m:1','/v:minimal','/fl')
Push-Location $root
try {
    & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-build.log;verbosity=diagnostic" *> "$build\solution-console.txt"
    if($LASTEXITCODE -ne 0){Get-Content "$build\solution-console.txt" -Tail 30;throw 'Full solution build failed'}
    foreach($project in @('CommonCls','VisionControl','VisionApplication')){
        & $msbuild "$project\$project.csproj" /t:Build @properties "/flp:logfile=$build\$project-build.log;verbosity=diagnostic" *> "$build\$project-console.txt"
        if($LASTEXITCODE -ne 0){throw "$project build failed"}
    }
    & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-final.log;verbosity=diagnostic" *> "$build\solution-final-console.txt"
    if($LASTEXITCODE -ne 0){throw 'Final solution build failed'}
    Get-Content "$build\solution-final-console.txt" -Tail 10
} finally { Pop-Location }
