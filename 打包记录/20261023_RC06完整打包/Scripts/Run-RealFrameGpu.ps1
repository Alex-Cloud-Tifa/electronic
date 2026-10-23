$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$app=Join-Path $env:ProgramFiles 'ElectrodeDet\App'
$installed=Split-Path $app -Parent
$report=Join-Path $audit 'GPU-RealFrames';New-Item -ItemType Directory -Path $report -Force|Out-Null
$refs=@('/r:System.Drawing.dll')
foreach($dll in Get-ChildItem -LiteralPath $app -Filter 'Cognex*.dll'){$refs+=('/r:'+$dll.FullName)}
$exe=Join-Path $report 'RealFrameGpuProbe.exe'
& 'E:\VS-IDE\MSBuild\Current\Bin\Roslyn\csc.exe' /nologo /platform:x64 /target:exe "/out:$exe" @refs (Join-Path $PSScriptRoot 'RealFrameGpuProbe.cs')
if($LASTEXITCODE -ne 0){throw 'Real frame GPU probe compile failed'}
Copy-Item -LiteralPath (Join-Path $app '电极帽缺陷检测.exe.config') -Destination ($exe+'.config')
$settings=Get-Content -LiteralPath (Join-Path $installed 'RuntimePaths.json') -Raw -Encoding UTF8|ConvertFrom-Json
$si=New-Object Diagnostics.ProcessStartInfo
$si.FileName=$exe;$si.Arguments='"'+$app+'" "'+(Join-Path $report 'modules.txt')+'"'
$si.UseShellExecute=$false;$si.CreateNoWindow=$true;$si.WorkingDirectory=$app
$si.EnvironmentVariables['PATH']=$settings.CudnnBin+';'+(Join-Path $settings.CudaRoot 'bin')+';'+$settings.MvsBin+';'+$env:PATH
$si.EnvironmentVariables['CUDA_PATH']=$settings.CudaRoot
$si.EnvironmentVariables['CUDA_CACHE_PATH']=Join-Path $report 'CudaCache'
$si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true
$p=[Diagnostics.Process]::Start($si);$stdout=$p.StandardOutput.ReadToEndAsync();$stderr=$p.StandardError.ReadToEndAsync()
if(-not $p.WaitForExit(90000)){$p.Kill();throw 'Real frame GPU timeout'}
$text=$stdout.Result+$stderr.Result
$text|Set-Content -LiteralPath (Join-Path $report 'inference.txt') -Encoding UTF8
if($p.ExitCode -ne 0 -or @([regex]::Matches($text,'REAL_FRAME Job[01].*ret=0')).Count -ne 4){throw 'Actual saved frame GPU inference failed'}
if($text -match 'compiled with CUDNN|incompatible bug'){throw 'GPU runtime version mismatch'}
Copy-Item -LiteralPath (Join-Path $installed 'RuntimePaths.json') -Destination (Join-Path $report 'RuntimePaths.json')
$text|Select-String -Pattern 'REAL_FRAME'
