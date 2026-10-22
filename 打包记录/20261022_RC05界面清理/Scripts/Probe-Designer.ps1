$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
Start-Transcript -Path (Join-Path $audit 'designer-probe.log') -Force
try {
    $dte=New-Object -ComObject VisualStudio.DTE.18.0
    $dte.SuppressUI=$true
    $dte.MainWindow.Visible=$false
    $dte.Solution.Open('E:\jieyawenjian\VB_Det\VisionDection.sln')
    Start-Sleep -Seconds 15
    Write-Output ('Projects='+$dte.Solution.Projects.Count)
    $item=$dte.Solution.FindProjectItem('E:\jieyawenjian\VB_Det\VisionApplication\FrmMainUI.cs')
    Write-Output ('Item='+$item.Name)
    $window=$item.Open('{7651A700-06E5-11D1-8EBD-00A0C90F26EA}')
    if ($window) { $window.Activate() }
    Start-Sleep -Seconds 20
    foreach ($w in $dte.Windows) { Write-Output ('LoadedWindow='+$w.Caption+'; Kind='+$w.Kind) }
    Write-Output ('Window='+$window.Caption)
    $obj=$window.Object
    if (-not $obj) { throw 'Designer Window.Object is null' }
    Write-Output ('ObjectType='+$obj.GetType().FullName)
    Write-Output ($obj | Get-Member | Out-String)
    Add-Type -AssemblyName System.Design
    $hostObject=$obj -as [System.ComponentModel.Design.IDesignerHost]
    if ($hostObject) {
        Write-Output ('Root='+$hostObject.RootComponentClassName)
        @($hostObject.Container.Components | ForEach-Object { [pscustomobject]@{Name=$_.Site.Name;Type=$_.GetType().FullName} }) | ConvertTo-Json | Set-Content (Join-Path $audit 'designer-components.json') -Encoding UTF8
    }
    else { Write-Output 'No IDesignerHost exposed' }
} catch { Write-Output $_.Exception.ToString(); exit 1 }
finally { if ($dte) { $dte.Quit() }; Stop-Transcript }
