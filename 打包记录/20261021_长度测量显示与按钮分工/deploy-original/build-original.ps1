$ErrorActionPreference='Stop'
$deploy=$PSScriptRoot
$root=(Resolve-Path (Join-Path $deploy '../../..')).Path
$binRoot=Join-Path $root 'bin/'
$msbuild='E:/VS-IDE/MSBuild/Current/Bin/amd64/MSBuild.exe'
$configBackup=Join-Path $deploy 'config-before'
if(-not(Test-Path -LiteralPath (Join-Path $deploy 'bin-before.json'))){throw 'Missing pre-deployment baseline'}
$running=Get-Process -Name '电极帽缺陷检测' -ErrorAction SilentlyContinue
if($running){throw 'The production application is running; shared bin has not been updated'}
Push-Location -LiteralPath $root
try {
    try {
        foreach($name in @('CommonCls','VisionControl','VisionApplication')){
            $obj=Join-Path $deploy ('obj-'+$name+'/')
            & $msbuild "$name/$name.csproj" /t:Build /p:Configuration=Debug /p:Platform=x64 "/p:OutputPath=$binRoot" "/p:ReferencePath=$binRoot" "/p:IntermediateOutputPath=$obj" /p:UseSharedCompilation=false /nr:false /m:1 /v:minimal /fl "/flp:logfile=$deploy/$name-build.log;verbosity=diagnostic" *> (Join-Path $deploy ($name+'-console.txt'))
            if($LASTEXITCODE -ne 0){throw "$name Build failed"}
            Write-Output "$name Debug/x64 Build passed"
        }
        $obj=Join-Path $deploy 'obj-solution/'
        & $msbuild VisionDection.sln '/t:PipeChanel;Build' /p:Configuration=Debug /p:Platform=x64 "/p:OutputPath=$binRoot" "/p:ReferencePath=$binRoot" "/p:IntermediateOutputPath=$obj" /p:UseSharedCompilation=false /nr:false /m:1 /v:minimal /fl "/flp:logfile=$deploy/solution-final.log;verbosity=diagnostic" *> (Join-Path $deploy 'solution-console.txt')
        if($LASTEXITCODE -ne 0){throw 'Complete solution Build failed'}
        Write-Output 'VisionDection.sln Debug/x64 complete Build passed'
    } finally {
        # 部分既有工程会重新生成工具exe.config；按照用户要求保留已有配置字节。
        $base=(Resolve-Path $configBackup).Path
        $restored=@()
        foreach($file in Get-ChildItem -LiteralPath $base -Recurse -File){
            $relative=$file.FullName.Substring($base.Length+1)
            $target=Join-Path $binRoot $relative
            if(-not(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash){
                Copy-Item -LiteralPath $file.FullName -Destination $target -Force
                $restored+=$relative
            }
        }
        ConvertTo-Json -InputObject @($restored) | Set-Content -LiteralPath (Join-Path $deploy 'build-generated-configs-restored.json') -Encoding utf8
    }
} finally { Pop-Location }
