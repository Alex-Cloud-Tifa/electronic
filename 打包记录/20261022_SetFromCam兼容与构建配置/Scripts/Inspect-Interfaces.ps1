param([string]$Directory,[string]$ReportName='interfaces-public.json',[switch]$Legacy)
$ErrorActionPreference='Stop'
$audit=Split-Path $PSScriptRoot -Parent
if(-not $Directory){$Directory='E:\jieyawenjian\VB_Det\bin'}
[AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve({
    param($sender,$request)
    $name=New-Object Reflection.AssemblyName($request.Name)
    $path=Join-Path $Directory ($name.Name+'.dll')
    if(Test-Path -LiteralPath $path){return [Reflection.Assembly]::ReflectionOnlyLoadFrom($path)}
    return [Reflection.Assembly]::ReflectionOnlyLoad($request.Name)
})
$control=[Reflection.Assembly]::ReflectionOnlyLoadFrom((Join-Path $Directory 'xbVP_Control.dll'))
$methods=@($control.GetType('VisionControl.VisionControl').GetMethods() | Where-Object Name -eq 'SetFromCam' | ForEach-Object {$_.ToString()})
if($methods -notcontains 'Void SetFromCam(Boolean)' -or $methods -notcontains 'Boolean SetFromCam(Boolean, System.String ByRef)'){throw 'Both binary signatures must exist'}
$calls=@()
foreach($file in @($(if($Legacy){Join-Path $audit 'Before\bin\电极帽缺陷检测.exe'}else{Join-Path $Directory '电极帽缺陷检测.exe'}))){
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($file))
    $type=$assembly.GetType('VisionApplication.FrmMainUI')
    foreach($methodName in @('toolBtSta_FromCam_Click','LockWithFromCam')){
        $method=$type.GetMethod($methodName,[Reflection.BindingFlags]'Instance,NonPublic')
        $bytes=$method.GetMethodBody().GetILAsByteArray()
        $resolved=@()
        for($index=0;$index -lt ($bytes.Length-4);$index++){
            if(($bytes[$index] -eq 40 -or $bytes[$index] -eq 111) -and $bytes[$index+4] -eq 10){
                $token=[BitConverter]::ToInt32($bytes,$index+1)
                try {
                    $called=$method.Module.ResolveMethod($token)
                    if($called.Name -eq 'SetFromCam'){$resolved+=$called.ToString()}
                }catch{
                    if($_.Exception.Message -match 'SetFromCam'){throw}
                }
            }
        }
        if($resolved.Count -ne 1){throw "Expected one resolvable SetFromCam call: $file $methodName"}
        $calls+=[pscustomobject]@{File=$file;Method=$methodName;ResolvedCall=$resolved[0]}
    }
}
[pscustomobject]@{Directory=$Directory;ControlAssembly=$control.FullName;Signatures=$methods;Calls=$calls} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $audit $ReportName) -Encoding UTF8
Write-Output "PASS both signatures; EXE source-button/automatic-lock calls resolve; legacy=$Legacy"
