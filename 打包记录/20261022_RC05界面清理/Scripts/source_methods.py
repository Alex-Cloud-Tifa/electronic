from pathlib import Path
import re,json
ROOT=Path(r'E:\jieyawenjian\VB_Det')
AUDIT=ROOT/'打包记录/20261022_RC05界面清理'
def mask_code(s):
    # Preserve offsets while excluding comments and string/character literals from brace matching.
    pattern=r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\''
    return re.sub(pattern,lambda m:re.sub(r'[^\n]',' ',m.group()),s)
def methods(s):
    mask=mask_code(s); result=[]
    pattern=r'^        (?:private|public|protected|internal)\s+(?:(?:static|async|override|virtual|unsafe|sealed)\s+)*(?:[\w.<>,\[\]?]+\s+)?(\w+)\s*\([^;{}]*\)\s*\{'
    for m in re.finditer(pattern,mask,re.M):
        a=m.end()-1; depth=1; b=a+1
        while depth and b<len(mask):
            depth+=(mask[b]=='{')-(mask[b]=='}'); b+=1
        if depth: raise RuntimeError('Unmatched method '+m[1])
        result.append(dict(name=m[1],start=m.start(),end=b,text=s[m.start():b],body=mask[a:b]))
    return result
if __name__=='__main__':
    removed=set(json.loads((AUDIT/'remove-controls.json').read_text(encoding='utf-8')))
    designer=(ROOT/'VisionApplication/FrmMainUI.designer.cs').read_text(encoding='utf-8-sig')
    legacy_events=[]; current_events=[]
    for control,event,handler in re.findall(r'this\.(\w+)\.(\w+)\s*\+=\s*new\s+[\w.]+\(this\.(\w+)\)',designer):
        (legacy_events if control in removed else current_events).append(handler)
    entries=[]
    for f in ['FrmMainUI.cs','FrmMain_Laser.cs','FrmMainUIExtention.cs']:
        for m in methods((ROOT/'VisionApplication'/f).read_text(encoding='utf-8-sig')):
            m['file']=f
            m['legacy_refs']=[n for n in removed if re.search(r'\b'+n+r'\b',m['body'])]
            entries.append(m)
    lines=[]
    for m in entries:
        if m['name'] in legacy_events or m['legacy_refs']:
            refs=[f"{e['file']}:{e['name']}" for e in entries if e is not m and re.search(r'\b'+m['name']+r'\s*\(',e['body'])]
            lines.append(f"{m['file']}::{m['name']} legacy_event={m['name'] in legacy_events} current_event={m['name'] in current_events} callers={refs}")
    (AUDIT/'method-dependencies.txt').write_text('\n'.join(lines),encoding='utf-8')
    print('\n'.join(lines))
