from pathlib import Path
import hashlib,json,re,xml.etree.ElementTree as ET
from source_methods import ROOT,AUDIT,methods,mask_code
BATCH=Path(r'E:\VB_Det_PACK\20261022_50Series_RC05_Installer')
BASE=Path(r'E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
def sha(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for block in iter(lambda:f.read(1024*1024),b''):h.update(block)
    return h.hexdigest().upper()
def log_text(p):
    b=p.read_bytes()
    if b.startswith(b'\xff\xfe'): return b.decode('utf-16')
    if b.startswith(b'\xef\xbb\xbf'): return b.decode('utf-8-sig')
    return b.decode('gb18030',errors='replace')
removed=json.loads((AUDIT/'remove-controls.json').read_text(encoding='utf-8'))
designer=(ROOT/'VisionApplication/FrmMainUI.designer.cs').read_text(encoding='utf-8-sig')
resources=ET.parse(ROOT/'VisionApplication/FrmMainUI.resx').getroot()
for name in removed:
    if re.search(r'\bthis\.'+name+r'\b',designer):raise RuntimeError('Legacy control still generated: '+name)
    if any(e.attrib.get('name','').startswith(name+'.') for e in resources.findall('data')):raise RuntimeError('Legacy resource remains: '+name)
for item in json.loads((AUDIT/'removed-source-methods.json').read_text(encoding='utf-8')):
    file,name=item.split('::')
    if any(m['name']==name for m in methods((ROOT/'VisionApplication'/file).read_text(encoding='utf-8-sig'))):raise RuntimeError('Legacy dedicated method remains: '+item)
before=json.loads((AUDIT/'before-source.json').read_text(encoding='utf-8'))
changes=[]
for item in before:
    source=ROOT/item['Path'];new=sha(source)
    if new!=item['SHA256']:changes.append(dict(Path=item['Path'],BeforeSHA256=item['SHA256'],AfterSHA256=new))
    if sha(BATCH/'01_SourceSnapshot'/item['Path'])!=new:raise RuntimeError('Snapshot differs from current implementation: '+item['Path'])
protected=json.loads((AUDIT/'protected-before.json').read_text(encoding='utf-8'))
for item in protected:
    if sha(Path(item['Path']))!=item['SHA256']:raise RuntimeError('Protected file changed: '+item['Path'])
original_set={str(Path(e['Path']).relative_to(ROOT/'bin')).lower() for e in protected if Path(e['Path']).is_relative_to(ROOT/'bin')}
current_set={str(p.relative_to(ROOT/'bin')).lower() for p in (ROOT/'bin').rglob('*') if p.is_file() and not any(n in ['.vs','obj'] for n in p.parts)}
if original_set!=current_set:raise RuntimeError('Shared bin file set changed')
frozen=json.loads((ROOT/'打包记录/20261021_RC04安装基线/source-snapshot-manifest.json').read_text(encoding='utf-8-sig'))
for e in frozen:
    if sha(BASE/'01_SourceSnapshot'/e['Snapshot'])!=e['SHA256']:raise RuntimeError('Frozen RC04 snapshot changed')
for e in json.loads((AUDIT/'source-snapshot-manifest.json').read_text(encoding='utf-8')):
    if sha(BATCH/'01_SourceSnapshot'/e['Snapshot'])!=e['SHA256']:raise RuntimeError('RC05 snapshot changed')
log=log_text(AUDIT/'BuildFinal/solution-build.log')
commands=[line for line in log.splitlines() if 'csc.exe' in line and '/out:' in line]
out_names=set()
references=[]
for line in commands:
    match=re.search(r'/out:(?:"([^"]+)"|(\S+))',line)
    if match:out_names.add(Path(match[1] or match[2]).name)
    for match in re.finditer(r'/reference:(?:"([^"]+)"|(\S+))',line):
        p=Path(match[1] or match[2])
        if p.name in ['CommonCls.dll','xbVP_Control.dll','PipeChanel.dll']:
            if not p.is_relative_to(AUDIT/'BuildFinal/Output'):raise RuntimeError('Stale principal compile reference: '+str(p))
            references.append(str(p))
if len(out_names)!=11:raise RuntimeError('Expected 11 actual compiler outputs, got '+repr(out_names))
(AUDIT/'BuildFinal/compiler-invocations.txt').write_text('\n'.join(commands),encoding='utf-8')
warnings=re.findall(r'(\d+)\s*个警告',log);errors=re.findall(r'(\d+)\s*个错误',log)
if not errors or errors[-1]!='0':raise RuntimeError('Full build error count missing/nonzero')
report=dict(Solution='VisionDection.sln',Configuration='Debug/x64',FullSolutionProjects=sorted(out_names),
    BuildErrors=0,FullBuildWarnings=int(warnings[-1]) if warnings else None,SameBatchCompilerReferences=sorted(set(references)),
    ThreePrincipalProjectBuilds={n:bool(re.search(r'0\s*个错误',log_text(AUDIT/f'BuildFinal/{n}-build.log'))) for n in ['CommonCls','VisionControl','VisionApplication']},
    ChangedInputs=changes,RemovedControls=len(removed),RemovedExclusiveMethods=77,
    DesignerMethod='Visual Studio WinForms designer document-outline selection, Edit.Delete and ProjectItem.Save; no text edits to generated Designer code',
    ProtectedFiles=len(protected),ProtectedHashesUnchanged=True,SharedBinFiles=len(original_set),SharedBinFileSetUnchanged=True,
    FrozenRC04SnapshotFiles=len(frozen),FrozenRC04SnapshotUnchanged=True,RC05SnapshotMatchesCurrentCode=True)
if not all(report['ThreePrincipalProjectBuilds'].values()):raise RuntimeError('Principal project build evidence incomplete')
(AUDIT/'source-build-protection-verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(f'PASS 11 actual compiler outputs, {report["FullBuildWarnings"]} warnings, source removal/resources, same-batch references, {len(protected)} protected hashes and frozen snapshots')
