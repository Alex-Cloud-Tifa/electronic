from pathlib import Path
import re,json,hashlib,shutil
ROOT=Path(r'E:\jieyawenjian\VB_Det')
AUDIT=ROOT/'打包记录/20261022_RC05界面清理'
files=['VisionApplication/FrmMainUI.cs','VisionApplication/FrmMain_Laser.cs','VisionApplication/FrmMainUIExtention.cs','VisionApplication/FrmMainUI.designer.cs','VisionApplication/FrmMainUI.resx','VisionApplication/VisionApplication.csproj','VisionControl/VisionControl.cs']
backup=AUDIT/'Before'
backup.mkdir(exist_ok=True)
records=[]
for name in files:
    src=ROOT/name; dest=backup/name
    if dest.exists(): raise RuntimeError('Backup already exists')
    dest.parent.mkdir(exist_ok=True,parents=True)
    shutil.copy2(src,dest)
    records.append(dict(Path=name,SHA256=hashlib.sha256(src.read_bytes()).hexdigest().upper()))
protected=[]
for directory in [ROOT/'bin']:
    for src in directory.rglob('*'):
        if src.is_file() and not any(p in ['.vs','obj'] for p in src.parts):
            protected.append(dict(Path=str(src),SHA256=hashlib.sha256(src.read_bytes()).hexdigest().upper()))
for old in json.loads((ROOT/'打包记录/20261021_RC04安装基线/field-data-before.json').read_text(encoding='utf-8-sig')):
    src=Path(old['Path'])
    if src.is_file(): protected.append(dict(Path=str(src),SHA256=hashlib.sha256(src.read_bytes()).hexdigest().upper()))
(AUDIT/'before-source.json').write_text(json.dumps(records,ensure_ascii=False,indent=2),encoding='utf-8')
(AUDIT/'protected-before.json').write_text(json.dumps(protected,ensure_ascii=False,indent=2),encoding='utf-8')
designer=(ROOT/'VisionApplication/FrmMainUI.designer.cs').read_text(encoding='utf-8-sig')
edges={}
for parent,child in re.findall(r'this\.(\w+)\.Controls\.Add\(this\.(\w+)\)',designer): edges.setdefault(parent,[]).append(child)
remove=set()
def collect(name):
    remove.add(name)
    for child in edges.get(name,[]): collect(child)
for name in ['tabPageBase','tabPageEdge','tabPageCalib','rdBT_FindLine','cmbCLPPol2','nudCLPRemovePoint','nudCLPCaliperNum','label70','label56','label62']: collect(name)
(AUDIT/'remove-controls.json').write_text(json.dumps(sorted(remove),ensure_ascii=False,indent=2),encoding='utf-8')
report=[]
for name in files[:3]:
    for line,text in enumerate((ROOT/name).read_text(encoding='utf-8-sig').splitlines(),1):
        hits=[n for n in remove if re.search(r'\b'+re.escape(n)+r'\b',text)]
        if hits: report.append(f'{name}:{line}: {text.strip()}')
(AUDIT/'legacy-references.txt').write_text('\n'.join(report),encoding='utf-8')
print(f'{len(remove)} legacy controls; {len(report)} source references; {len(protected)} protected files')
