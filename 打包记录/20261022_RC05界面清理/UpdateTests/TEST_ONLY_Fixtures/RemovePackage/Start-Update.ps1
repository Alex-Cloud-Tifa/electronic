$ErrorActionPreference='Stop'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1'
$installed=(Get-ItemProperty -LiteralPath $key -ErrorAction Stop).InstallLocation
$script=Join-Path $installed 'Maintenance\Apply-Update.ps1'
if (-not (Test-Path -LiteralPath $script)) { throw 'RC04 or newer full installation is required.' }
$line='-NoLogo -NoProfile -ExecutionPolicy Bypass -File "'+$script+'" -PackageDirectory "'+$PSScriptRoot.TrimEnd('\')+'"'
$args=@{FilePath="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe";ArgumentList=$line;Wait=$true;PassThru=$true;WindowStyle='Hidden'}
$principal=New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { $args.Verb='RunAs' }
$process=Start-Process @args
exit $process.ExitCode
