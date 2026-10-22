param([switch]$Apply,[switch]$CompileOnly)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
Add-Type -Path 'E:\VS-IDE\Common7\IDE\PublicAssemblies\Microsoft.VisualStudio.Interop.dll'
Add-Type -Path (Join-Path $PSScriptRoot 'DesignerAutomation.cs') -ReferencedAssemblies @('E:\VS-IDE\Common7\IDE\PublicAssemblies\Microsoft.VisualStudio.Interop.dll','System.Design.dll','System.Drawing.dll','C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll','C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll','C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll')
if ($CompileOnly) { return }
[DesignerAutomation]::Probe($audit,[bool]$Apply)
