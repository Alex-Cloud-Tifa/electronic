from pathlib import Path
import json,shutil,hashlib,csv,re
ROOT=Path(r'E:\jieyawenjian\VB_Det')
AUDIT=ROOT/'打包记录/20261022_RC05界面清理'
BASE=Path(r'E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
BATCH=Path(r'E:\VB_Det_PACK\20261022_50Series_RC05_Installer')
BUILD=AUDIT/'BuildFinal/Output'
def sha(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for block in iter(lambda:f.read(1024*1024),b''):h.update(block)
    return h.hexdigest().upper()
if BATCH.exists():raise RuntimeError('Refusing to overwrite an existing RC05 batch')
if not (BUILD/'电极帽缺陷检测.exe').is_file():raise RuntimeError('Final complete build is required')
BATCH.mkdir()
shutil.copytree(BASE/'Input',BATCH/'Input')
shutil.copytree(BASE/'Installer',BATCH/'Installer')
provenance=[]
for name in ['电极帽缺陷检测.exe','电极帽缺陷检测.exe.config','CommonCls.dll','xbVP_Control.dll','PipeChanel.dll']:
    src=BUILD/name;dest=BATCH/'Input/App'/name
    shutil.copy2(src,dest)
    provenance.append(dict(Source=str(src),Target=str(dest),SHA256=sha(dest)))
iss=BATCH/'Installer/ElectrodeDet.iss'
s=iss.read_text(encoding='utf-8-sig').replace('2026.10.21.4','2026.10.22.5').replace('RC04 安装基线','RC05 当前界面基线')
iss.write_text(s,encoding='utf-8-sig',newline='\r\n')
removal=dict(SchemaVersion=1,Release='RC05',Removed=[],
    Explanation='RC04 has no independent legacy UI files. Obsolete controls/resources were embedded in the replaced main EXE; no SDK, model, working VPP or authorization file is removed.',
    RemovedControls=json.loads((AUDIT/'remove-controls.json').read_text(encoding='utf-8')),
    RemovedExclusiveMethods=json.loads((AUDIT/'removed-source-methods.json').read_text(encoding='utf-8')),
    OriginalSource=json.loads((AUDIT/'before-source.json').read_text(encoding='utf-8')))
(BATCH/'Input/Maintenance/UiRemovalAudit.json').write_text(json.dumps(removal,ensure_ascii=False,indent=2),encoding='utf-8-sig')
readme='''# 电极帽缺陷检测 RC05

本安装包是完整软件包，包含当前程序、初始模型和初始VPP。已安装完整RC04的新机优先使用配套RC04→RC05补丁，无需卸载或重装相同环境。

RC05通过真实WinForms设计器移除旧模板数字参数页、测量1页、激光视觉标定页及旧双边缘选项；启动先构建当前界面，再验证授权/首次密码，之后才加载参数、VPP、模型和设备。未授权/过期/取消首次密码时业务控件禁用，注册入口可用。

升级保留ProgramData机器配置、客户工作VPP、AppData授权及外部日志；不传输或重装相同的MVS、CUDA、cuDNN、VisionPro等厂商环境。SDK许可仍需正常配置。

正式补丁包含update-plan.json的Removed数组和Removed.json说明。RC04没有独立旧UI文件，因此Removed为空；旧UI嵌入主EXE，由重新编译的主EXE整文件替换，旧控件/事件/资源从程序中移除。禁止为凑删除项移除现用依赖。基线校验发现未知App文件时补丁拒绝执行，应先核对其来源。

更新前退出主程序。核对ZIP的SHA256，全部解压，运行Apply-Update.cmd并授予管理员权限。更新会备份、替换、按Removed删除、重新校验。通过原Launch.cmd快捷方式启动。需回退时按补丁说明使用对应BackupId；回退RC04会恢复RC04旧界面行为。

现场仍须确认实际启动路径/哈希、5070新机、相机新帧、测量精度、物理IO/外部触发及长期运行。不得以本机软件检查替代现场验收。
'''
(BATCH/'Input/安装说明及校验清单.md').write_text(readme,encoding='utf-8-sig')
snapshot=BATCH/'01_SourceSnapshot'
manifest=[]
for entry in json.loads((ROOT/'打包记录/20261021_RC04安装基线/source-snapshot-manifest.json').read_text(encoding='utf-8-sig')):
    src=Path(entry['Source']);relative=Path(entry['Snapshot']);dest=snapshot/relative
    if not src.is_file():raise RuntimeError('Snapshot input missing: '+str(src))
    dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
    manifest.append(dict(Source=str(src),Snapshot=str(relative),Bytes=src.stat().st_size,SHA256=sha(src)))
(AUDIT/'source-snapshot-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
(AUDIT/'app-provenance.json').write_text(json.dumps(provenance,ensure_ascii=False,indent=2),encoding='utf-8')
(AUDIT/'batch.json').write_text(json.dumps(dict(Batch=str(BATCH),Base=str(BASE),Build=str(BUILD),Version='2026.10.22.5'),indent=2),encoding='utf-8')
(BATCH/'Symbols').mkdir()
for name in ['电极帽缺陷检测.pdb','CommonCls.pdb','xbVP_Control.pdb','PipeChanel.pdb']:
    if (BUILD/name).exists():shutil.copy2(BUILD/name,BATCH/'Symbols'/name)
print('RC05 staged from verified final build; previous batches unchanged.')
