$audit=Split-Path $PSScriptRoot -Parent
$entries=@(Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
Write-Output ('OuterCount='+$entries.Count+' FirstType='+$entries[0].GetType().FullName)
Write-Output ('PathType='+$entries[0].Path.GetType().FullName)
$direct=Get-Content -LiteralPath (Join-Path $audit 'protected-before.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Output ('DirectCount='+$direct.Count+' FirstPath='+$direct[0].Path)
