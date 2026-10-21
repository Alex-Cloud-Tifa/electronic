from pathlib import Path
import hashlib
import json
import re
import xml.etree.ElementTree as ET

deploy = Path(__file__).resolve().parent
audit = deploy.parent
root = deploy.parents[2]
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
log = (deploy/'solution-final.log').read_text('gbk', errors='replace')
calls = [s for s in log.splitlines() if 'csc.exe ' in s and '/out:' in s]
assert len(calls) == 11, len(calls)
assert re.search(r'0 个错误', log)
assert not re.search(r'warning MSB(?:3277|3245|3258)|error [A-Z]+\d+', log)
refs = []
for call in calls:
    for m in re.finditer(r'/reference:(?:"([^"]+)"|([^\s]+))', call):
        p = Path(m[1] or m[2])
        if p.name in ('CommonCls.dll', 'xbVP_Control.dll', 'PipeChanel.dll'):
            assert p.parent.resolve() == (root/'bin').resolve(), p
            refs.append(str(p))
for name in ('CommonCls','VisionControl','VisionApplication'):
    assert re.search(r'0 个错误', (deploy/(name+'-build.log')).read_text('gbk', errors='replace')), name
versions = json.loads((deploy/'versions.json').read_text('utf-8-sig'))
actual = {a['Name']: a['Version'] for a in versions['Managed']}
for a in versions['Managed']:
    for ref in a['References']:
        assert ref['Version'] == actual[ref['Name']], (a, ref)
expected = {'System.Memory':'4.0.1.2','System.Buffers':'4.0.3.0','System.Numerics.Vectors':'4.1.4.0','System.Runtime.CompilerServices.Unsafe':'6.0.0.0'}
for d in versions['Dependencies']:
    assert d['Version'] == expected[Path(d['File']).stem]
ns={'a':'urn:schemas-microsoft-com:asm.v1'}
config=ET.parse(root/'bin/电极帽缺陷检测.exe.config')
redir={e.find('a:assemblyIdentity',ns).attrib['name']:e.find('a:bindingRedirect',ns).attrib['newVersion'] for e in config.findall('.//a:dependentAssembly',ns)}
for name,v in expected.items():
    assert redir[name] == v

before=json.loads((deploy/'bin-before.json').read_text('utf-8-sig'))
changes=[]
for e in before:
    p=Path(e['Path'])
    if sha(p) != e['Hash']:
        assert p.suffix.lower() in ('.exe','.dll','.pdb','.application','.manifest','.xml'), p
        changes.append(e['Relative'])
# 基线采用PowerShell默认枚举，不含隐藏的 .vs IDE缓存；按同一运行文件范围比较。
all_after=[p for p in (root/'bin').rglob('*') if p.is_file()]
ide_cache=[p for p in all_after if '.vs' in p.relative_to(root/'bin').parts]
assert {str(p.relative_to(root/'bin')) for p in all_after if p not in ide_cache} == {e['Relative'] for e in before}
backup=deploy/'config-before'
configs=list(p for p in backup.rglob('*') if p.is_file())
for p in configs:
    assert sha(p) == sha(root/'bin'/p.relative_to(backup)), p
runtime=json.loads((deploy/'runtime-before.json').read_text('utf-8-sig'))
protected=json.loads((audit/'protected-before.json').read_text('utf-8-sig'))
for e in runtime+protected:
    assert sha(Path(e['Path'])) == e['Hash'], e['Path']
checks=(deploy/'checks-results.txt').read_text('utf-8-sig')
assert 'CHECKS=36' in checks and 'FAIL ' not in checks
report={'Solution':'VisionDection.sln','Configuration':'Debug/x64','CompiledProjects':11,'Errors':0,
        'Warnings':int(re.findall(r'(\d+) 个警告',log)[-1]),'ProjectReferences':sorted(set(refs)),
        'ManagedVersions':actual,'Dependencies':expected,'SoftwareChecksAgainstPublicBin':36,
        'PublicBinFilesChecked':len(before),'ChangedBuildArtifacts':changes,'ExistingFileSetPreserved':True,
        'IdeCacheFilesOutsideBaseline':len(ide_cache),
        'ConfigurationsPreserved':len(configs),'RuntimeConfigModelVppFilesPreserved':len(runtime),
        'PriorProtectedFilesPreserved':len(protected),'BuildGeneratedConfigsRestored':json.loads((deploy/'build-generated-configs-restored.json').read_text('utf-8-sig')),
        'PublicBinDeployment':'complete, explicitly authorized by user','CurrentVppReplaced':False,
        'CandidateVppSha256':sha(audit/'LD_现场帧校准候选.vpp'),
        'RealCameraRecapture':False,'AccuracyAcceptance':False,'IoAcceptance':False}
(deploy/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(f'PASS: deployed full Build, 11 projects, 0 errors, {report["Warnings"]} warnings, 36 public-bin checks; {len(configs)} configurations and {len(runtime)} runtime files preserved')
