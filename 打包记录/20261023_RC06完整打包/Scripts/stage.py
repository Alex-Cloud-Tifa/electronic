from pathlib import Path
import json,hashlib,shutil,sys,copy
ROOT=Path(r'E:\jieyawenjian\VB_Det');AUDIT=ROOT/'打包记录/20261023_RC06完整打包'
BATCH=Path(r'E:\VB_Det_PACK\20261023_50Series_RC06_Installer');APP=BATCH/'Input/App';BUILD=AUDIT/'Build/Output'
sys.path.insert(0,str(ROOT/'打包记录/20261020_RC01发布审计'))
from pe_metadata import PE
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def save(n,d):(AUDIT/n).write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding='utf-8')
provenance=[]
for name in ['电极帽缺陷检测.exe','电极帽缺陷检测.exe.config','CommonCls.dll','xbVP_Control.dll','PipeChanel.dll']:
    src=BUILD/name;shutil.copy2(src,APP/name);provenance.append(dict(File=name,Source=str(src),SHA256=sha(src)))
# Resolve the transitive managed closure of every delivered assembly, from this build first.
pending=list(APP.glob('*.dll'))+[APP/'电极帽缺陷检测.exe'];seen=set();metadata=[]
while pending:
    f=pending.pop()
    if f.name.lower() in seen:continue
    seen.add(f.name.lower())
    m=PE(f).managed()
    if not m:continue
    metadata.append(dict(File=f.name,**m))
    for ref in m['References']:
        if ref['Framework']:continue
        dest=APP/(ref['Name']+'.dll')
        if not dest.exists():
            candidates=[BUILD/dest.name,ROOT/'bin'/dest.name,ROOT/'dll'/dest.name]
            for gac in ['GAC_64','GAC_MSIL']:
                candidates.extend(Path(r'C:\Windows\Microsoft.NET\assembly',gac,ref['Name']).glob('v4.0_'+ref['Version']+'__*/'+dest.name))
            for gac in ['GAC','GAC_64','GAC_MSIL']:
                candidates.extend(Path(r'C:\Windows\assembly',gac,ref['Name']).glob(ref['Version']+'__*/'+dest.name))
            src=next((p for p in candidates if p.is_file()),None)
            if not src:raise RuntimeError('Unresolved non-framework dependency: '+str(ref))
            shutil.copy2(src,dest);provenance.append(dict(File=dest.name,Source=str(src),SHA256=sha(src)))
        pending.append(dest)
save('managed-dependency-closure.json',metadata);save('app-provenance.json',provenance)
(BATCH/'Symbols').mkdir(exist_ok=True)
for name in ['电极帽缺陷检测.pdb','CommonCls.pdb','xbVP_Control.pdb','PipeChanel.pdb']:
    shutil.copy2(BUILD/name,BATCH/'Symbols'/name)
machine=json.loads(Path(r'C:\ProgramData\ElectrodeDet\UserData\serUserParam.json').read_text(encoding='utf-8-sig'))
template=copy.deepcopy(machine)
template['p_CD']['camInd']=[-1]*len(template['p_CD']['camInd'])
template['p_CD']['camSerial']=['']*len(template['p_CD']['camSerial'])
template['p_CD']['bListProcess']=[False]*len(template['p_CD']['bListProcess'])
for name,default in [('serInd',-1),('portNames',''),('deviceIds',''),('bUsed',False)]:template['p_SD'][name]=[default]*len(template['p_SD'][name])
for k in template['p_RTSP']:
    if k.startswith('bAuto'):template['p_RTSP'][k]=False
paths={'strVPPFilePath':'@WORKVPP@','strSigSavePath':'Images/Single','strConSavePath':'Images/Continuous','strLogPath':'Logs','strResSavePath':'data','strPlaybackPath':'Images/Playback','strErrPath':'Images/Error','MarkPicPath':'Annotations/Images','AutoMarkPath':'Annotations/Auto','ManuMarkPath':'Annotations/Manual','strExportPath':'Export'}
for k,v in paths.items():template['p_Paf'][k]=v
template['p_DL']['modelPath']='Assets\\Models\\Default\\inference_model'
template['p_VPPRTP']['bRecord']=False;template['p_VPPRTP']['iFeedbackType']=0
deploy=APP/'Assets/Deployment';deploy.mkdir(parents=True,exist_ok=True)
(deploy/'InitialParameters.json').write_text(json.dumps(template,ensure_ascii=False,indent=2),encoding='utf-8-sig')
save('parameter-template-differences.json',[dict(Field=s,Before=before,After=after) for s,before,after in []])
diff=[]
def compare(x,y,path=''):
    if isinstance(x,dict) and isinstance(y,dict):
        for k in x:compare(x[k],y[k],path+'.'+k if path else k)
    elif x!=y:diff.append(dict(Field=path,Before=x,After=y))
compare(machine,template);save('parameter-template-differences.json',diff)
for p in [BATCH/'Input/Launch.ps1',* (BATCH/'Input/Prerequisites').glob('*.ps1')]:
    s=p.read_text(encoding='utf-8-sig').replace('20261021_50Series_RC04_Installer',BATCH.name).replace('RC04','RC06')
    p.write_text(s,encoding='utf-8-sig',newline='\r\n')
lock=BATCH/'Input/Prerequisites/GPU50-runtime-lock.json'
data=json.loads(lock.read_text(encoding='utf-8-sig'));data['Batch']=BATCH.name
lock.write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8-sig')
for name in ['InstallLifecycle.ps1','Collect-Logs.ps1']:
    shutil.copy2(AUDIT/'Scripts'/name,BATCH/'Input/Maintenance'/name)
iss=BATCH/'Installer/ElectrodeDet.iss'
iss.write_text((AUDIT/'Scripts/ElectrodeDet.iss').read_text(encoding='utf-8-sig'),encoding='utf-8-sig',newline='\r\n')
save('staging-summary.json',dict(ManagedAssemblies=len(metadata),TemplateChangedFields=len(diff),InitialVppSHA256=sha(APP/'VPP/LD.vpp')))
print('Staged latest software; managed closure',len(metadata),'assemblies; sanitized template changes',len(diff))
