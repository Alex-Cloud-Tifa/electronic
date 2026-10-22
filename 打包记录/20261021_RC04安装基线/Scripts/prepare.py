import csv, hashlib, io, json, shutil
from pathlib import Path

project=Path(r'E:\jieyawenjian\VB_Det')
audit=Path(__file__).resolve().parent.parent
scripts=audit/'Scripts'
batch=Path(r'E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
old=Path(r'E:\VB_Det_PACK\20261020_50Series_RC03_Installer')
payload=batch/'Input'
build=batch/'02_Build'/'Output'
def digest(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for b in iter(lambda:f.read(4*1024*1024),b''): h.update(b)
    return h.hexdigest().upper()
def write(p,text):
    p.parent.mkdir(parents=True,exist_ok=True)
    with p.open('w',encoding='utf-8-sig',newline='') as f:f.write(text)
def copy(src,dst):
    dst.parent.mkdir(parents=True,exist_ok=True); shutil.copy2(src,dst)

# Protect existing field data as well as snapshot/source/bin inputs. No production application is started.
protect=[]
roots=[Path(r'C:\ProgramData\ElectrodeDet'),Path.home()/'AppData'/'Roaming'/'GearDet']
cfg=json.loads(Path(r'C:\ProgramData\ElectrodeDet\UserData\serUserParam.json').read_text(encoding='utf-8-sig'))
vpp=Path(cfg['strFile']['strVPPFilePath']) if 'strFile' in cfg else None
if vpp is None:
    def find(obj,key):
        if isinstance(obj,dict):
            if key in obj:return obj[key]
            for val in obj.values():
                got=find(val,key)
                if got is not None:return got
        return None
    vpp=Path(find(cfg,'strVPPFilePath'))
model=Path(cfg['p_DL']['modelPath'])
for root in roots+[model]:
    if root.exists():
        for p in sorted(root.rglob('*')):
            if p.is_file() and '\\Logs\\Installer\\' not in str(p) and '\\Logs\\Launcher\\' not in str(p):
                protect.append(dict(Path=str(p),SHA256=digest(p),Bytes=p.stat().st_size))
protect.append(dict(Path=str(vpp),SHA256=digest(vpp),Bytes=vpp.stat().st_size))
baseline=audit/'field-data-before.json'
if not baseline.exists():write(baseline,json.dumps(protect,ensure_ascii=False,indent=2))

provenance=[]
for item in sorted((old/'Input'/'App').rglob('*')):
    if not item.is_file():continue
    rel=item.relative_to(old/'Input'/'App')
    if str(rel).startswith('Assets\\Models\\Default\\inference_model\\'):
        source=model/rel.relative_to(Path('Assets/Models/Default/inference_model'))
    elif str(rel)=='VPP\\LD.vpp':source=vpp
    elif (build/rel).is_file():source=build/rel
    else:source=project/'bin'/rel
    if not source.is_file():raise RuntimeError(f'Missing current input {rel}: {source}')
    copy(source,payload/'App'/rel)
    provenance.append(dict(RelativePath='App\\'+str(rel),Source=str(source),Bytes=source.stat().st_size,SHA256=digest(source)))
assert len(provenance)==67
assert len(list((payload/'App').rglob('LD.vpp')))==1
assert not (payload/'App'/'halcon.dll').exists()
write(audit/'app-provenance.json',json.dumps(provenance,ensure_ascii=False,indent=2))
for p in build.glob('*.pdb'):copy(p,batch/'Symbols'/p.name)

for name in ['RuntimeSupport.ps1','RuntimeDetection.ps1','Configure-Runtime.ps1','SdkProbe.exe','Mvs-required-exports.txt']:
    copy(scripts/name,payload/'Prerequisites'/name)
for name in ['ReleaseFunctions.ps1','Apply-Update.ps1','Remove-ManagedFiles.ps1']:
    copy(scripts/name,payload/'Maintenance'/name)
copy(scripts/'Verify-Installed.ps1',payload/'Verify-Installed.ps1')
copy(old/'Input'/'Launch.cmd',payload/'Launch.cmd')
copy(old/'Input'/'Diagnostics'/'GpuProbe.exe',payload/'Diagnostics'/'GpuProbe.exe')
lock=json.loads((old/'Input'/'Prerequisites'/'GPU50-runtime-lock.json').read_text(encoding='utf-8-sig'))
lock['Batch']=batch.name
for entry in lock['Files']:
    if entry['Root'] in ['App','Diagnostics']:
        p=payload/entry['Root']/entry['File'];entry.update(Bytes=p.stat().st_size,SHA256=digest(p))
        if 'SourceAtFreeze' in entry:entry['SourceAtFreeze']=str(p)
write(payload/'Prerequisites'/'GPU50-runtime-lock.json',json.dumps(lock,ensure_ascii=False,indent=2))

launch=(old/'Input'/'Launch.ps1').read_text(encoding='utf-8-sig')
launch=launch.replace('20261020_50Series_RC03_Installer',batch.name).replace('20261020_50Series_RC02',batch.name).replace('RC02锁定','RC04锁定').replace('RC03启动','RC04启动')
launch=launch.replace("    & (Join-Path $release 'Verify-Installed.ps1') -InstallRoot $release", """    if (Test-Path -LiteralPath (Join-Path $release 'update-in-progress.json')) { throw '存在未完成的更新；请由管理员执行 Maintenance\\Apply-Update.ps1 -Rollback 恢复。' }
    & (Join-Path $release 'Verify-Installed.ps1') -InstallRoot $release
    . (Join-Path $release 'Prerequisites\\RuntimeSupport.ps1')""")
launch=launch.replace("    $cuda = Full-Path $settings.CudaRoot $release", """    if ($settings.SchemaVersion -ne 2) { throw '本机运行库配置版本不匹配，请重新运行RC04或更新安装器。' }
    $mvs = Find-MvsRuntime $settings.MvsBin ''
    if (-not $mvs.Found -or $mvs.SHA256 -ne $settings.MvsSHA256) { throw 'MVS原生运行库缺失、改变或接口不匹配，请重新运行Setup配置本机运行库。' }
    $cuda = Full-Path $settings.CudaRoot $release""")
launch=launch.replace('$parts = @($roots.CudnnBin, $roots.CudaBin)', '$parts = @($roots.CudnnBin, $roots.CudaBin, $mvs.Directory)')
launch=launch.replace('PathPrefix = @($roots.CudnnBin, $roots.CudaBin);','PathPrefix = @($roots.CudnnBin, $roots.CudaBin, $mvs.Directory); MvsRuntime = $mvs;')
launch=launch.replace('PASS: CUDA12.8 / cuDNN9.14 CUDA12版依赖校验通过。','PASS: CUDA12.8 / cuDNN9.14及MVS原生运行库接口校验通过。')
write(payload/'Launch.ps1',launch)
info=dict(SchemaVersion=1,ReleaseId=batch.name,Version='2026.10.21.4',AppId='E38CA144-9F6A-4980-BB09-AC7CB6FB3030',Architecture='x64',Solution='VisionDection.sln',Configuration='Debug/x64',UpdateSchema=1,HalconNativeRequiredForCurrentABFlow=False,InitialVppSHA256=digest(vpp))
write(payload/'Release.json',json.dumps(info,ensure_ascii=False,indent=2))
copy(audit/'安装说明及校验清单.md',payload/'安装说明及校验清单.md')

# Precheck helpers are placed first so solid compression does not require scanning the 1GB App block.
iss=(old/'Installer'/'ElectrodeDet.iss').read_text(encoding='utf-8-sig')
iss=iss.replace('2026.10.20.3','2026.10.21.4').replace('RC03 安装候选包','RC04 安装基线')
start=iss.index('[Files]');end=iss.index('[Icons]')
helpers=['Configure-Runtime.ps1','RuntimeSupport.ps1','RuntimeDetection.ps1','GPU50-runtime-lock.json','SdkProbe.exe','Mvs-required-exports.txt']
section='[Files]\n'+''.join(f'Source: "{{#BatchRoot}}\\Input\\Prerequisites\\{n}"; Flags: dontcopy\n' for n in helpers)
section+='Source: "{#BatchRoot}\\Input\\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs solidbreak; Excludes: "RuntimePaths.json"\n\n'
iss=iss[:start]+section+iss[end:]
iss=iss.replace("'GPU 运行库路径'","'GPU / MVS 运行库路径'")
iss=iss.replace('CUDA 12.8.0 根目录（包含 version.json）；cuDNN 9.14 CUDA12 的 DLL 目录。安装时逐项核对版本与哈希，不改变全局 PATH。','CUDA12.8、cuDNN9.14 CUDA12按哈希检查；MVS x64 4.8.x按厂家签名、实际加载和封装导出接口检查。HALCON原生库不作为当前A/B流程必需项。')
iss=iss.replace("  RuntimePage.Values[0] :=", "  RuntimePage.Add('MVS x64原生DLL目录（可留空）：', False);\n  RuntimePage.Values[2] := ExpandConstant('{param:MVSBIN|}');\n  RuntimePage.Values[0] :=")
iss=iss.replace('  if AllowMissing then Args :=', "  if RuntimePage.Values[2] <> '' then Args := Args + ' -MvsBin ' + Quote(RuntimePage.Values[2]);\n  if AllowMissing then Args :=")
iss=iss.replace("  ExtractTemporaryFile('RuntimeSupport.ps1');", "  ExtractTemporaryFile('RuntimeSupport.ps1');\n  ExtractTemporaryFile('RuntimeDetection.ps1');\n  ExtractTemporaryFile('SdkProbe.exe');\n  ExtractTemporaryFile('Mvs-required-exports.txt');")
iss=iss.replace('var Code: Integer; Summary: AnsiString;', 'var Code: Integer; Summary: AnsiString; PrecheckReport: String;')
iss=iss.replace("  Result := '';\n  if CheckForMutexes", "  Result := '';\n  PrecheckReport := ExpandConstant('{commonappdata}\\ElectrodeDet\\Logs\\Installer\\precheck_') + GetDateTimeString('yyyymmdd_hhnnss', '-', ':');\n  if CheckForMutexes")
iss=iss.replace("RunConfiguration(False, ExpandConstant('{tmp}\\ElectrodeDet-check'), Code)", "RunConfiguration(False, PrecheckReport, Code)")
iss=iss.replace("LoadStringFromFile(ExpandConstant('{tmp}\\ElectrodeDet-check\\dependency-summary.txt'), Summary);", "LoadStringFromFile(PrecheckReport + '\\dependency-summary.txt', Summary);")
iss=iss.replace("'环境检查未通过。请补齐匹配的厂商组件后重试。' + #13#10 + Summary", "'环境检查未通过。请补齐匹配的厂商组件后重试。报告：' + PrecheckReport + #13#10 + Summary")
iss=iss.replace('Type: files; Name: "{app}\\RuntimePaths.json.new"', 'Type: files; Name: "{app}\\RuntimePaths.json.new"\nType: files; Name: "{app}\\update-in-progress.json"\nType: filesandordirs; Name: "{app}\\.ElectrodeDetUpdate"')
iss += '''
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Code: Integer; Args: String;
begin
  if CurUninstallStep = usUninstall then begin
    if CheckForMutexes('Global\\VisionBasedLaser_LaserRemoveGlue') then RaiseException('请正常退出检测程序/更新工具后再卸载。');
    Args := '-NoProfile -ExecutionPolicy Bypass -File ' + Quote(ExpandConstant('{app}\\Maintenance\\Remove-ManagedFiles.ps1')) + ' -InstallRoot ' + Quote(ExpandConstant('{app}'));
    if not Exec(ExpandConstant('{sys}\\WindowsPowerShell\\v1.0\\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code) then RaiseException('无法清理安装器管理的更新文件');
    if Code <> 0 then RaiseException('文件清单校验失败，请先修复安装或恢复更新后再卸载。');
  end;
end;
'''
write(scripts/'ElectrodeDet.iss',iss);copy(scripts/'ElectrodeDet.iss',batch/'Installer'/'ElectrodeDet.iss')
for n in ['Create-Update.ps1','ReleaseFunctions.ps1','Start-Update.ps1','Apply-Update.cmd']:
    copy(scripts/n,batch/'Installer'/'更新工具'/n)

for p in list(payload.rglob('*.ps1'))+list((batch/'Installer').rglob('*.ps1')):
    write(p,p.read_text(encoding='utf-8-sig'))
manifest=[]
for p in sorted(payload.rglob('*')):
    if p.is_file() and p.name not in ['payload-manifest.csv','payload-manifest.sha256','RuntimePaths.json']:
        manifest.append(dict(RelativePath=str(p.relative_to(payload)),Bytes=p.stat().st_size,SHA256=digest(p)))
f=io.StringIO(newline='');w=csv.DictWriter(f,['RelativePath','Bytes','SHA256']);w.writeheader();w.writerows(manifest)
write(payload/'payload-manifest.csv',f.getvalue())
(payload/'payload-manifest.sha256').write_text(digest(payload/'payload-manifest.csv')+'  payload-manifest.csv\n',encoding='ascii')
print(f'RC04 prepared: {len(provenance)} App files, {len(manifest)} managed files. Initial VPP: {vpp}, SHA256 {digest(vpp)}')
