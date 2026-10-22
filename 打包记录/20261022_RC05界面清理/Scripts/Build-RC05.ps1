param([switch]$Final,[string]$BuildName='Build')
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$root='E:\jieyawenjian\VB_Det'
if($BuildName -notmatch '^Build[A-Za-z0-9_-]*$') { throw 'Invalid isolated build name' }
$build=Join-Path $audit $BuildName
$output=Join-Path $build 'Output\'
$obj=Join-Path $build 'Obj\'
New-Item -ItemType Directory -Path $output,$obj -Force | Out-Null
$msbuild='E:\VS-IDE\MSBuild\Current\Bin\amd64\MSBuild.exe'
$properties=@('/p:Configuration=Debug','/p:Platform=x64',"/p:OutputPath=$output","/p:ReferencePath=$output","/p:IntermediateOutputPath=$obj",'/p:UseSharedCompilation=false','/nr:false','/m:1','/v:minimal','/fl')
Push-Location $root
try {
    if (-not $Final) {
        & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-build.log;verbosity=diagnostic" *> (Join-Path $build 'solution-console.txt')
        if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $build 'solution-console.txt') -Tail 45; throw 'Full solution Build failed' }
        foreach ($project in @('CommonCls','VisionControl','VisionApplication')) {
            & $msbuild "$project\$project.csproj" /t:Build @properties "/flp:logfile=$build\$project-build.log;verbosity=diagnostic" *> (Join-Path $build "$project-console.txt")
            if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $build "$project-console.txt") -Tail 45; throw "$project Build failed" }
        }
    }
    & $msbuild VisionDection.sln '/t:PipeChanel;Build' @properties "/flp:logfile=$build\solution-final.log;verbosity=diagnostic" *> (Join-Path $build 'solution-final-console.txt')
    if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $build 'solution-final-console.txt') -Tail 45; throw 'Final full solution Build failed' }
    Get-Content (Join-Path $build 'solution-final-console.txt') -Tail 15
} finally { Pop-Location }
