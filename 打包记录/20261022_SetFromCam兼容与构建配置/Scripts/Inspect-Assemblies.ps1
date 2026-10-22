param([string]$Directory,[string]$ReportName)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
$records=@(foreach($name in @('电极帽缺陷检测.exe','xbVP_Control.dll','CommonCls.dll','PipeChanel.dll')){
    $path=Join-Path $Directory $name
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoadFrom($path)
    $references=@(foreach($reference in $assembly.GetReferencedAssemblies() | Where-Object {$_.Name -in @('CommonCls','xbVP_Control','PipeChanel')}){
        $actual=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $Directory ($reference.Name+'.dll'))).Version.ToString()
        if($reference.Version.ToString() -ne $actual){throw "Reference mismatch: $path $reference actual=$actual"}
        [pscustomobject]@{Name=$reference.Name;ReferencedVersion=$reference.Version.ToString();ActualVersion=$actual}
    })
    [pscustomobject]@{File=$path;AssemblyVersion=$assembly.GetName().Version.ToString();References=$references}
})
$records | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $audit $ReportName) -Encoding UTF8
Write-Output "PASS same-batch assembly references: $Directory"
