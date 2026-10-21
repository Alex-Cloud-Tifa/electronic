from pathlib import Path
import difflib
import hashlib
import json
import re
import xml.etree.ElementTree as ET

audit = Path(__file__).resolve().parent
root = audit.parents[1]
log = (audit / 'solution-final.log').read_text('gbk', errors='replace')
calls = [line for line in log.splitlines() if 'csc.exe ' in line and '/out:' in line]
outputs, references = [], []
for call in calls:
    match = re.search(r'/out:(?:"([^"]+)"|([^\s]+))', call)
    outputs.append(match.group(1) or match.group(2))
    for match in re.finditer(r'/reference:(?:"([^"]+)"|([^\s]+))', call):
        path = Path(match.group(1) or match.group(2))
        if path.name in ('CommonCls.dll', 'xbVP_Control.dll', 'PipeChanel.dll'):
            assert path.parent.resolve() == (root / 'bin').resolve(), str(path)
            references.append(str(path))
assert len(set(outputs)) == 11
assert '0 个错误' in log
assert not re.search(r'warning MSB(?:3277|3245|3258)|error [A-Z]+\d+', log)
for name in ('CommonCls', 'VisionControl', 'VisionApplication'):
    assert '0 个错误' in (audit / (name + '-build.log')).read_text('gbk', errors='replace')

expected = {'System.Memory': '4.0.1.2', 'System.Buffers': '4.0.3.0',
            'System.Numerics.Vectors': '4.1.4.0', 'System.Runtime.CompilerServices.Unsafe': '6.0.0.0'}
ns = {'a': 'urn:schemas-microsoft-com:asm.v1'}
config = ET.parse(root / 'bin/电极帽缺陷检测.exe.config')
redirects = {node.find('a:assemblyIdentity', ns).attrib['name']:
             node.find('a:bindingRedirect', ns).attrib['newVersion']
             for node in config.findall('.//a:dependentAssembly', ns)}
for name, version in expected.items():
    assert redirects[name] == version

baseline = json.loads((audit / 'preserved-before.json').read_text('utf-8-sig'))
changed, protected = [], []
for entry in baseline:
    path = Path(entry['Path'])
    actual = hashlib.sha256(path.read_bytes()).hexdigest().upper()
    if actual != entry['Hash']:
        changed.append(str(path))
    if root / 'bin' not in path.parents:
        protected.append(str(path))
for item in changed:
    path = Path(item)
    assert root / 'bin' in path.parents, item
    assert path.suffix.lower() in ('.exe', '.dll', '.pdb', '.application', '.manifest', '.xml', '.config'), item
    if path.suffix.lower() == '.config':
        assert path.name in ('BJJCZ_Server.exe.config', 'CamDebug.exe.config', 'LS_UartAssist.exe.config'), item

diff = []
for relative in ('VisionApplication/FrmMainUI.cs', 'VisionApplication/FrmMainUIExtention.cs',
                 'VisionControl/VisionControl.cs', 'VisionControl/VisionControlExtention.cs'):
    before = (audit / ('before_' + relative.replace('/', '_'))).read_text('utf-8-sig').splitlines(True)
    after = (root / relative).read_text('utf-8-sig').splitlines(True)
    diff.extend(difflib.unified_diff(before, after, fromfile='before/' + relative, tofile=relative))
(audit / 'source.diff').write_text(''.join(diff), 'utf-8')
report = {'Solution': 'VisionDection.sln', 'Configuration': 'Debug/x64',
          'CompiledProjects': outputs, 'ProjectReferences': sorted(set(references)),
          'Errors': 0, 'Warnings': re.findall(r'(\d+) 个警告', log)[-1],
          'BindingRedirects': expected, 'ChangedBinFiles': changed,
          'BuildGeneratedToolConfigs': [p for p in changed if p.endswith('.config')],
          'ProtectedFilesChecked': len(protected), 'ProtectedChanges': 0,
          'NewReleaseBatchCreated': False}
(audit / 'verification.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), 'utf-8')
print('PASS: 11 projects compiled; 0 errors; ' + report['Warnings'] + ' warnings; protected files unchanged')
