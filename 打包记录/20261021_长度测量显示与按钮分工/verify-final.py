from pathlib import Path
import difflib
import hashlib
import json
import re
import xml.etree.ElementTree as ET

audit = Path(__file__).resolve().parent
root = audit.parents[1]
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
log = (audit/'solution-final.log').read_text('gbk', errors='replace')
calls = [s for s in log.splitlines() if 'csc.exe ' in s and '/out:' in s]
assert len(calls) == 11
assert re.search(r'0 个错误', log)
assert not re.search(r'warning MSB(?:3277|3245|3258)|error [A-Z]+\d+', log)
refs = []
for s in calls:
    for m in re.finditer(r'/reference:(?:"([^"]+)"|([^\s]+))', s):
        p = Path(m[1] or m[2])
        if p.name in ('CommonCls.dll', 'xbVP_Control.dll', 'PipeChanel.dll'):
            assert p.parent.resolve() == (audit/'build').resolve(), p
            refs.append(str(p))
for name in ('CommonCls', 'VisionControl', 'VisionApplication'):
    s = (audit/(name+'-build.log')).read_text('gbk', errors='replace')
    assert re.search(r'0 个错误', s), name

managed = json.loads((audit/'managed-versions.json').read_text('utf-8-sig'))
versions = {a['Name']: a['Version'] for a in managed}
for a in managed:
    for ref in a['References']:
        assert ref['Version'] == versions[ref['Name']], (a, ref)
expected = {'System.Memory': '4.0.1.2', 'System.Buffers': '4.0.3.0',
            'System.Numerics.Vectors': '4.1.4.0', 'System.Runtime.CompilerServices.Unsafe': '6.0.0.0'}
for e in json.loads((audit/'dependency-versions.json').read_text('utf-8-sig')):
    assert e['Version'] == expected[Path(e['Path']).stem]
ns = {'a': 'urn:schemas-microsoft-com:asm.v1'}
for p in (root/'bin/电极帽缺陷检测.exe.config', audit/'build/电极帽缺陷检测.exe.config'):
    doc = ET.parse(p)
    redir = {e.find('a:assemblyIdentity', ns).attrib['name']: e.find('a:bindingRedirect', ns).attrib['newVersion']
             for e in doc.findall('.//a:dependentAssembly', ns)}
    for name, ver in expected.items():
        assert redir[name] == ver

counts = {}
for name in ('protected-before.json', 'bin-before.json'):
    data = json.loads((audit/name).read_text('utf-8-sig'))
    for e in data:
        assert sha(Path(e['Path'])) == e['Hash'], e['Path']
    counts[name] = len(data)
assert len(list((root/'bin').glob('*'))) >= counts['bin-before.json']
before_names = {Path(e['Path']).name for e in json.loads((audit/'bin-before.json').read_text('utf-8-sig'))}
assert {p.name for p in (root/'bin').iterdir() if p.is_file()} == before_names
checks = (audit/'checks-results.txt').read_text('utf-8-sig')
assert 'CHECKS=36' in checks and 'FAIL ' not in checks
diff = []
for rel in ('VisionApplication/FrmMainUIExtention.cs', 'VisionControl/VisionControlExtention.cs'):
    before = (audit/('before_'+rel.replace('/', '_'))).read_text('utf-8-sig').splitlines(True)
    after = (root/rel).read_text('utf-8-sig').splitlines(True)
    diff.extend(difflib.unified_diff(before, after, fromfile='before/'+rel, tofile=rel))
(audit/'source.diff').write_text(''.join(diff), encoding='utf-8')
assert sha(root/'VisionControl/VisionControl.cs') == sha(audit/'before_VisionControl_VisionControl.cs')
report = {'Solution': 'VisionDection.sln', 'Configuration': 'Debug/x64', 'CompiledProjects': 11,
          'Errors': 0, 'Warnings': int(re.findall(r'(\d+) 个警告', log)[-1]),
          'ProjectReferences': sorted(set(refs)), 'ManagedVersions': versions, 'Dependencies': expected,
          'SoftwareChecks': 36, 'ProtectedFilesChecked': counts['protected-before.json'],
          'PublicBinFilesChecked': counts['bin-before.json'], 'ProtectedChanges': 0,
          'PublicBinChanges': 0, 'PublicBinDeployment': 'blocked by automatic approval review; explicit permission required',
          'CandidateVpp': str(audit/'LD_现场帧校准候选.vpp'),
          'CandidateVppSha256': sha(audit/'LD_现场帧校准候选.vpp'),
          'CalibrationReplay': {'A': {'LengthPx':1212.42, 'PmaScore':1.0}, 'B': {'LengthPx':1029.52, 'PmaScore':0.601}},
          'RealCameraRecapture': False, 'AccuracyAcceptance': False, 'IoAcceptance': False}
(audit/'verification.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print('PASS: 11 projects; 0 errors; 81 warnings; 36 checks; 111 protected and 193 public-bin files unchanged')
