from pathlib import Path
import json, hashlib, shutil
ROOT=Path(r'E:\jieyawenjian\VB_Det')
AUDIT=ROOT/'打包记录/20261023_RC06完整打包'
BATCH=Path(r'E:\VB_Det_PACK\20261023_50Series_RC06_Installer')
BASE=Path(r'E:\VB_Det_PACK\20261022_50Series_RC05_Installer')
def sha(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for b in iter(lambda:f.read(1048576),b''):h.update(b)
    return h.hexdigest().upper()
def save(name,data):
    (AUDIT/name).write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
if BATCH.exists():raise RuntimeError('New batch already exists; do not overwrite')
files=set(p for p in (ROOT/'bin').rglob('*') if p.is_file())
for folder in ['CommonCls','VisionControl','VisionApplication','PipeChanel','BJJCZ_BaseDevelop']:
    for p in (ROOT/folder).rglob('*'):
        if p.is_file() and p.suffix.lower() in ['.cs','.csproj','.resx','.config'] and not {'obj','bin'}.intersection(p.relative_to(ROOT/folder).parts):files.add(p)
files.add(ROOT/'VisionDection.sln')
for folder in [Path(r'C:\ProgramData\ElectrodeDet\UserData'),Path(r'C:\ProgramData\ElectrodeDet\Authorization')]:
    files.update(p for p in folder.rglob('*') if p.is_file())
for batch in BATCH.parent.iterdir():
    if batch.is_dir():
        for folder in ['Input','Output']:
            files.update(p for p in (batch/folder).rglob('*') if p.is_file())
files.update(p for p in Path(r'D:\data\inference_model').rglob('*') if p.is_file())
save('protected-before.json',[dict(Path=str(p),Bytes=p.stat().st_size,SHA256=sha(p)) for p in sorted(files)])
vpp=ROOT/'bin/VPP/LD.vpp'
if sha(vpp)!='ABF58B941443C87812DC8D32514957E4AA140C5FE8144C0233DA584D439DD5EB':raise RuntimeError('Specified VPP changed; review input')
BATCH.mkdir()
shutil.copytree(BASE/'Input',BATCH/'Input')
shutil.copytree(BASE/'Installer',BATCH/'Installer')
manifest=json.loads((ROOT/'打包记录/20261021_RC04安装基线/source-snapshot-manifest.json').read_text(encoding='utf-8-sig'))
snap=[]
for e in manifest:
    src=Path(e['Source']);dest=BATCH/'01_SourceSnapshot'/e['Snapshot']
    dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
    snap.append(dict(Source=str(src),Snapshot=e['Snapshot'],SHA256=sha(src),Bytes=src.stat().st_size))
save('source-snapshot-before-version.json',snap)
shutil.copy2(vpp,BATCH/'Input/App/VPP/LD.vpp')
for p in Path(r'D:\data\inference_model').iterdir():
    if p.is_file():shutil.copy2(p,BATCH/'Input/App/Assets/Models/Default/inference_model'/p.name)
ver=ROOT/'VisionApplication/Properties/AssemblyInfo.cs'
(AUDIT/'AssemblyInfo.before.cs.txt').write_bytes(ver.read_bytes())
s=ver.read_bytes().replace(b'2026.10.22.5',b'2026.10.23.6').replace(b'RC05 ',b'RC06 ')
ver.write_bytes(s)
shutil.copy2(ver,BATCH/'01_SourceSnapshot/VisionApplication/Properties/AssemblyInfo.cs')
save('batch.json',dict(Batch=str(BATCH),Audit=str(AUDIT),Version='2026.10.23.6',VppSHA256=sha(vpp)))
print('Protected',len(files),'files; new RC06 batch and source snapshot prepared; only source version updated.')
