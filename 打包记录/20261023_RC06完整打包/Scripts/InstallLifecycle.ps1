[CmdletBinding()]
param([ValidateSet('Begin','Finish','Rollback')][string]$Action,[Parameter(Mandatory=$true)][string]$InstallRoot,[Parameter(Mandatory=$true)][string]$ReportDirectory,[string]$DataRoot,[switch]$ApplyBaseline)
$ErrorActionPreference='Stop'
$InstallRoot=[IO.Path]::GetFullPath($InstallRoot).TrimEnd('\')
$ReportDirectory=[IO.Path]::GetFullPath($ReportDirectory)
if(-not $DataRoot){$DataRoot=Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'ElectrodeDet'}
$DataRoot=[IO.Path]::GetFullPath($DataRoot).TrimEnd('\')
. (Join-Path $PSScriptRoot 'ReleaseFunctions.ps1')
[IO.Directory]::CreateDirectory($ReportDirectory)|Out-Null
$stateFile=Join-Path $ReportDirectory 'transaction.json'
$config=Join-Path $DataRoot 'UserData\serUserParam.json'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
function Save-State {$script:state|ConvertTo-Json -Depth 15|Set-Content -LiteralPath $stateFile -Encoding UTF8}
function Copy-Verified([string]$source,[string]$dest){
    [IO.Directory]::CreateDirectory((Split-Path $dest -Parent))|Out-Null
    [IO.File]::Copy($source,$dest,$true)
    if((Get-ReleaseSha256 $source) -ne (Get-ReleaseSha256 $dest)){throw 'Backup or deployment copy hash mismatch'}
}
function Run-Probe([string]$exe,[string[]]$arguments,[string]$log){
    $si=New-Object Diagnostics.ProcessStartInfo
    $si.FileName=$exe;$si.Arguments=($arguments|ForEach-Object {'"'+$_+'"'}) -join ' '
    $si.UseShellExecute=$false;$si.CreateNoWindow=$true;$si.WorkingDirectory=Join-Path $InstallRoot 'App'
    $si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true
    $p=New-Object Diagnostics.Process;$p.StartInfo=$si;[void]$p.Start()
    $stdout=$p.StandardOutput.ReadToEndAsync();$stderr=$p.StandardError.ReadToEndAsync()
    if(-not $p.WaitForExit(120000)){$p.Kill();throw 'Deployment diagnostic timed out'}
    [IO.File]::WriteAllText($log,($stdout.Result+"`r`n"+$stderr.Result),(New-Object Text.UTF8Encoding($true)))
    if($p.ExitCode -ne 0){throw "Deployment diagnostic failed: $log"}
}
function Restore-OwnTransaction {
    $s=Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8|ConvertFrom-Json
    if($s.InstallRoot -ne $InstallRoot -or $s.DataRoot -ne $DataRoot -or $s.Status -notin @('Prepared','Applying','Completed')){throw 'Transaction does not match this installation'}
    if($s.Status -eq 'Completed'){
        [void](Test-ReleaseTree $InstallRoot)
        if($s.ConfigChanged -and (Get-ReleaseSha256 $config) -ne $s.ConfigAfterSHA256){throw 'Parameters changed since install; preserve current data before manual rollback'}
    }
    $old=@{};foreach($entry in $s.Files){
        $old[$entry.RelativePath]=$true
        $saved=Resolve-ReleasePath (Join-Path $ReportDirectory 'Software') $entry.RelativePath
        if((Get-ReleaseSha256 $saved) -ne $entry.SHA256){throw 'Software backup hash mismatch'}
    }
    if($s.ConfigChanged -and $s.ConfigExisted -and (Get-ReleaseSha256 (Join-Path $ReportDirectory 'parameters.before.json')) -ne $s.ConfigBeforeSHA256){throw 'Configuration backup hash mismatch'}
    if(Test-Path -LiteralPath (Join-Path $InstallRoot 'payload-manifest.csv')){
        foreach($entry in @(Read-ReleaseManifest $InstallRoot)){
            if(-not $old.ContainsKey($entry.RelativePath)){
                $p=Resolve-ReleasePath $InstallRoot $entry.RelativePath
                if(Test-Path -LiteralPath $p -PathType Leaf){[IO.File]::Delete($p)}
            }
        }
    }
    foreach($entry in $s.Files){Copy-Verified (Resolve-ReleasePath (Join-Path $ReportDirectory 'Software') $entry.RelativePath) (Resolve-ReleasePath $InstallRoot $entry.RelativePath)}
    if($s.ConfigChanged){
        if($s.ConfigExisted){Copy-Verified (Join-Path $ReportDirectory 'parameters.before.json') $config}
        elseif(Test-Path -LiteralPath $config){[IO.File]::Delete($config)}
    }
    if($s.CreatedVpp){
        $v=Resolve-ReleasePath $DataRoot $s.CreatedVpp
        if((Test-Path -LiteralPath $v) -and (Get-ReleaseSha256 $v) -eq $s.InitialVppSHA256){[IO.File]::Delete($v)}
    }
    if($s.PreviousRegistry){foreach($prop in $s.PreviousRegistry.PSObject.Properties){Set-ItemProperty -LiteralPath $key -Name $prop.Name -Value $prop.Value}}
    if($s.HadSoftware -and $s.PreviousSoftwareVerified){[void](Test-ReleaseTree $InstallRoot)}
    $s.Status='RolledBack';$s|ConvertTo-Json -Depth 15|Set-Content -LiteralPath $stateFile -Encoding UTF8
}
try {
    if($Action -eq 'Rollback'){Restore-OwnTransaction;Write-Output 'Rollback completed';exit 0}
    if($Action -eq 'Begin'){
        if(Test-Path -LiteralPath $stateFile){throw 'Transaction already exists'}
        $files=@();$hadSoftware=Test-Path -LiteralPath (Join-Path $InstallRoot 'Release.json');$previousVerified=$false
        if($hadSoftware){
            # A full Setup can repair changed/missing managed files; only a valid, safe manifest is trusted.
            [void](Read-ReleaseManifest $InstallRoot)
            try{[void](Test-ReleaseTree $InstallRoot);$previousVerified=$true}catch{}
            $paths=@(@(Read-ReleaseManifest $InstallRoot|ForEach-Object RelativePath)+@('payload-manifest.csv','payload-manifest.sha256','RuntimePaths.json','RuntimePaths.json.bak')+@(Get-ChildItem -LiteralPath $InstallRoot -Filter 'unins*' -File|ForEach-Object Name))
            foreach($relative in @($paths|Select-Object -Unique)){
                $p=Resolve-ReleasePath $InstallRoot $relative
                if(Test-Path -LiteralPath $p -PathType Leaf){
                    Copy-Verified $p (Resolve-ReleasePath (Join-Path $ReportDirectory 'Software') $relative)
                    $files+=@{RelativePath=$relative;SHA256=(Get-ReleaseSha256 $p)}
                }
            }
        }elseif(Test-Path -LiteralPath (Join-Path $InstallRoot 'App\电极帽缺陷检测.exe')){throw 'Unknown existing installation; uninstall or archive it first'}
        $registry=$null
        if(Test-Path -LiteralPath $key){
            $item=Get-ItemProperty -LiteralPath $key;$registry=@{}
            foreach($prop in $item.PSObject.Properties){if($prop.Name -notmatch '^PS'){$registry[$prop.Name]=$prop.Value}}
        }
        $configExisted=Test-Path -LiteralPath $config -PathType Leaf
        $configHash=$null
        if($configExisted){Copy-Verified $config (Join-Path $ReportDirectory 'parameters.before.json');$configHash=Get-ReleaseSha256 $config}
        $state=[ordered]@{InstallRoot=$InstallRoot;DataRoot=$DataRoot;Status='Prepared';HadSoftware=$hadSoftware;PreviousSoftwareVerified=$previousVerified;Files=$files;ConfigExisted=$configExisted;ConfigBeforeSHA256=$configHash;ConfigChanged=$false;CreatedVpp=$null;InitialVppSHA256=$null;PreviousRegistry=$registry;Time=(Get-Date).ToString('o')}
        Save-State;exit 0
    }
    $state=Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8|ConvertFrom-Json
    if($state.InstallRoot -ne $InstallRoot -or $state.DataRoot -ne $DataRoot -or $state.Status -ne 'Prepared'){throw 'Missing prepared install transaction'}
    $state.Status='Applying';Save-State
    [void](Test-ReleaseTree $InstallRoot)
    $app=Join-Path $InstallRoot 'App';$probe=Join-Path $app 'DeploymentProbe.exe'
    Run-Probe $probe @('vpp',(Join-Path $app 'VPP\LD.vpp'),(Join-Path $ReportDirectory 'VppLogs')) (Join-Path $ReportDirectory 'vpp-check.txt')
    $ps=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    Run-Probe $ps @('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $InstallRoot 'Launch.ps1'),'-VerifyGpu','-RecordDirectory',(Join-Path $ReportDirectory 'GPU')) (Join-Path $ReportDirectory 'gpu-check.txt')
    $newConfig=-not(Test-Path -LiteralPath $config -PathType Leaf)
    $release=Get-Content -LiteralPath (Join-Path $InstallRoot 'Release.json') -Raw -Encoding UTF8|ConvertFrom-Json
    if($newConfig){$parameters=Get-Content -LiteralPath (Join-Path $app 'Assets\Deployment\InitialParameters.json') -Raw -Encoding UTF8|ConvertFrom-Json}
    else {$parameters=Get-Content -LiteralPath $config -Raw -Encoding UTF8|ConvertFrom-Json}
    if(-not $parameters.p_Paf -or -not $parameters.p_DL -or -not $parameters.p_CD){throw 'Invalid existing parameters; original file retained'}
    $vppRelative=$null
    if($newConfig){$vppRelative='Workspaces\Default\VPP\LD.vpp'}
    elseif($ApplyBaseline){$vppRelative='Workspaces\'+$release.ReleaseId+'\VPP\LD.vpp'}
    if($vppRelative){
        $working=Resolve-ReleasePath $DataRoot $vppRelative
        if(Test-Path -LiteralPath $working){
            if((Get-ReleaseSha256 $working) -ne $release.InitialVppSHA256){
                $vppRelative='Workspaces\'+$release.ReleaseId+'_'+[guid]::NewGuid().ToString('N').Substring(0,8)+'\VPP\LD.vpp'
                $working=Resolve-ReleasePath $DataRoot $vppRelative
            }
        }
        if(-not(Test-Path -LiteralPath $working)){
            $state.CreatedVpp=$vppRelative;$state.InitialVppSHA256=$release.InitialVppSHA256;Save-State
            Copy-Verified (Join-Path $app 'VPP\LD.vpp') $working
        }
        $parameters.p_Paf.strVPPFilePath=$working
    }
    if($newConfig){
        foreach($prop in $parameters.p_Paf.PSObject.Properties){
            if($prop.Name -notmatch '^LaserTemplate' -and $prop.Name -ne 'strVPPFilePath'){$prop.Value=Resolve-ReleasePath $DataRoot $prop.Value}
        }
    }
    $model=[string]$parameters.p_DL.modelPath
    $modelPath=if([IO.Path]::IsPathRooted($model)){$model}else{Join-Path $app $model}
    if(-not(Test-Path -LiteralPath $modelPath -PathType Container)){$parameters.p_DL.modelPath='Assets\Models\Default\inference_model'}
    if($newConfig -or $ApplyBaseline -or $parameters.p_DL.modelPath -ne $model){
        $candidate=Join-Path $ReportDirectory 'parameters.candidate.json'
        $parameters|ConvertTo-Json -Depth 100|Set-Content -LiteralPath $candidate -Encoding UTF8
        Run-Probe $probe @('config',$candidate) (Join-Path $ReportDirectory 'parameter-check.txt')
        [IO.Directory]::CreateDirectory((Split-Path $config -Parent))|Out-Null
        $state.ConfigChanged=$true;Save-State
        $temp=$config+'.rc06new';Copy-Verified $candidate $temp
        if(Test-Path -LiteralPath $config){[IO.File]::Replace($temp,$config,$config+'.bak')}else{[IO.File]::Move($temp,$config)}
    }else{Run-Probe $probe @('config',$config) (Join-Path $ReportDirectory 'parameter-check.txt')}
    foreach($relative in @('Authorization','Images\Single','Images\Continuous','Images\Playback','Images\Error','data','Logs','Export','Annotations\Images','Annotations\Auto','Annotations\Manual')){[IO.Directory]::CreateDirectory((Resolve-ReleasePath $DataRoot $relative))|Out-Null}
    $state|Add-Member -NotePropertyName ConfigAfterSHA256 -NotePropertyValue (Get-ReleaseSha256 $config) -Force
    $state.Status='Completed';Save-State
    @{Status='SoftwareDiagnosticsPassed';VppPath=$parameters.p_Paf.strVPPFilePath;WorkingVppSHA256=(Get-ReleaseSha256 $parameters.p_Paf.strVPPFilePath);AppliedBaseline=[bool]$vppRelative;Config=$config;AuthorizationTouched=$false;HardwareValidated=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $ReportDirectory 'deployment-result.json') -Encoding UTF8
    exit 0
}catch{
    $_.Exception.ToString()|Set-Content -LiteralPath (Join-Path $ReportDirectory 'lifecycle-error.txt') -Encoding UTF8
    [Console]::Error.WriteLine($_.Exception.ToString());exit 1
}
