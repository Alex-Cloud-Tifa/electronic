from pathlib import Path
import csv,hashlib,json,shutil,zipfile,os
ROOT=Path(r'E:\jieyawenjian\VB_Det')
AUDIT=ROOT/'打包记录/20261022_RC05界面清理'
BATCH=Path(r'E:\VB_Det_PACK\20261022_50Series_RC05_Installer')
BASE=Path(r'E:\VB_Det_PACK\20261021_50Series_RC04_Installer')
def sha(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for block in iter(lambda:f.read(1024*1024),b''):h.update(block)
    return h.hexdigest().upper()
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
tests=read(AUDIT/'installer-tests.json')
required={'RC05-installed-independent-GPU-inference','formal-RC04-to-RC05-customer-entry-upgrade',
          'formal-update-rollback-restores-RC04','nonempty-Removed-deletes-obsolete-software-file',
          'Removed-file-rollback-restores-original-hash','postcheck-failure-automatically-rolls-back',
          'all-original-bin-and-field-protection-hashes-preserved','RC05-final-uninstall-cleans-up-test-installation'}
passed={t['Test'] for t in tests if t['Passed']}
if not required.issubset(passed):raise RuntimeError('Finish installer/update/Removed verification first: '+repr(required-passed))
source=read(AUDIT/'source-build-protection-verification.json')
assemblies=read(AUDIT/'assembly-verification.json')
if 'CHECKS=149' not in (AUDIT/'startup-ui-checks.txt').read_text(encoding='utf-8-sig'):raise RuntimeError('149 current UI checks missing')
reg=(AUDIT/'Regression/checks-results.txt').read_bytes()
regtext=reg.decode('utf-16') if reg.startswith(b'\xff\xfe') else reg.decode('utf-8-sig',errors='replace')
if 'CHECKS=35' not in regtext:raise RuntimeError('35 current payload VisionPro checks missing')
package=BATCH/'Updates/RC04_to_RC05'
plan=read(package/'update-plan.json')
def manifest(root):
    with (root/'payload-manifest.csv').open(encoding='utf-8-sig',newline='') as f:return {e['RelativePath']:e for e in csv.DictReader(f)}
old=manifest(BASE/'Input');new=manifest(BATCH/'Input')
for root,entries in [(BASE/'Input',old),(BATCH/'Input',new)]:
    for name,e in entries.items():
        if sha(root/name)!=e['SHA256']:raise RuntimeError('Release manifest mismatch: '+str(root/name))
if sorted(plan['Removed'])!=sorted(set(old)-set(new)):raise RuntimeError('Removed differs from actual software deletion set')
if any(name.startswith('App\\Assets\\') or name.startswith('App\\VPP\\') for name in plan['Changed']):raise RuntimeError('UI-only patch unexpectedly changes a model/VPP')
removal=dict(SchemaVersion=1,BaseReleaseId=plan['BaseReleaseId'],TargetReleaseId=plan['TargetReleaseId'],Removed=plan['Removed'],
    Explanation='RC04 has no independent old-UI files. Legacy UI controls, events and resources embedded in the old EXE are removed by replacing it with the newly compiled EXE. The empty Removed list is intentional; no production dependency or customer data is deleted.',
    RemovedControlCount=source['RemovedControls'],RemovedExclusiveMethodCount=source['RemovedExclusiveMethods'],
    Changed=[dict(RelativePath=name,OldSHA256=old.get(name,{}).get('SHA256'),NewSHA256=new[name]['SHA256']) for name in plan['Changed']],
    NonemptyRemovedDeletionAndRollbackMechanism='Passed with a TEST_ONLY obsolete file; fixture excluded from delivery')
(package/'Removed.json').write_text(json.dumps(removal,ensure_ascii=False,indent=2),encoding='utf-8-sig')
instructions='''# 电极帽缺陷检测 RC05 安装与更新

已安装完整RC04的新机：优先使用RC04_to_RC05.zip。无需先卸载，不用重新安装相同的MVS、CUDA、cuDNN、VisionPro等环境。RC05完整Setup用于后续新装或覆盖升级。

1. 正常退出主程序。核对原快捷方式指向当前安装目录的Launch.cmd。
2. 运行“校验交付.ps1”或用Get-FileHash核对Setup/ZIP旁SHA256；将补丁ZIP全部解压。
3. 运行解压目录中的Apply-Update.cmd并授予管理员权限。工具检查完整RC04基线、备份、替换、执行Removed清单并重新校验；保留配置、工作VPP、授权和外部日志。
4. 通过原快捷方式启动。主程序文件版本应为2026.10.22.5；软件版本以Release.json和文件哈希为准，GPU环境锁沿用经过验证的RC04环境基线。
5. 先确认未授权时仅显示当前界面、业务按钮置灰且注册入口可用，再按正常流程完成授权、首次密码和现场功能验收。

删除清单在update-plan.json的Removed数组，并另附Removed.json。本批Removed为空：RC04旧UI嵌在主EXE中，没有独立旧UI文件。RC05已经通过真实设计器删除120项旧控件及其关联资源，并删除77个旧页专用方法；重新编译后的主EXE整体替换旧EXE。不得为凑删除项移除现用SDK、模型、VPP或授权。非空Removed的真实删除和回退已用独立TEST_ONLY文件验证，测试文件不交付。

备份位于安装目录的.ElectrodeDetUpdate，日志位于ProgramData/ElectrodeDet/Logs。需要回退时，在管理员PowerShell中执行安装目录Maintenance/Apply-Update.ps1 -Rollback -BackupId <本次备份ID>。回退到RC04会恢复RC04旧界面行为；备份目录不作为启动入口。

基线校验不通过时，不要强行手工覆盖某个DLL。先核对实际启动位置和异常文件；受控文件损坏可用RC05完整Setup覆盖升级。未知额外文件需要先确认来源。

本机已验证默认Program Files路径的严格安装/修复、正式RC04→RC05升级/回退、错误包拒绝、Removed删除恢复、后置失败自动回退和独立GPU推理。中文审计目录安装时GPU诊断曾出现0xC0000374异常，同包同环境在默认Program Files路径通过；请使用默认路径，中文安装路径未获支持验证。

新机仍需验收：实际快捷方式/进程路径及哈希、5070断网整机、真实普通账号、双相机新帧、测量精度、光源、物理IO/外部触发和长期稳定性。软件回归不能替代这些现场验收。
'''
(package/'README.md').write_text(instructions,encoding='utf-8-sig')
archive=BATCH/'Updates/RC04_to_RC05.zip'
temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as z:
    for p in sorted(package.rglob('*')):
        if p.is_file():z.write(p,p.relative_to(package.parent).as_posix())
os.replace(temporary,archive)
(archive.with_suffix('.zip.sha256')).write_text(sha(archive)+'  '+archive.name+'\n',encoding='ascii')
setup=BATCH/'Output/电极帽缺陷检测_Setup.exe'
delivery=BATCH/'离线交付'
if delivery.exists():raise RuntimeError('Refusing to overwrite a frozen delivery')
delivery.mkdir()
for p in [setup,archive,archive.with_suffix('.zip.sha256')]:shutil.copy2(p,delivery/p.name)
(delivery/'电极帽缺陷检测_Setup.exe.sha256').write_text(sha(setup)+'  '+setup.name+'\n',encoding='utf-8-sig')
(delivery/'安装与更新说明.md').write_text(instructions,encoding='utf-8-sig')
shutil.copy2(package/'Removed.json',delivery/'删除清单_Removed.json')
verification_script='''$ErrorActionPreference='Stop'
$releaseRoot=$PSScriptRoot
$manifest=Join-Path $releaseRoot 'delivery-manifest.csv'
$expected=([IO.File]::ReadAllText((Join-Path $releaseRoot 'delivery-manifest.sha256')).Trim() -split '\\s+')[0]
if((Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash -ne $expected) { throw 'Delivery manifest SHA256 mismatch' }
$entries=Import-Csv -LiteralPath $manifest -Encoding UTF8
foreach($entry in $entries) {
    $path=[IO.Path]::GetFullPath((Join-Path $releaseRoot $entry.RelativePath))
    if(-not $path.StartsWith([IO.Path]::GetFullPath($releaseRoot)+'\\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid delivery path' }
    if((Get-Item -LiteralPath $path).Length -ne [long]$entry.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.SHA256) { throw "Delivery file mismatch: $($entry.RelativePath)" }
}
Write-Output "PASS RC05 delivery: $($entries.Count) files"
'''
(delivery/'校验交付.ps1').write_text(verification_script,encoding='utf-8-sig',newline='\r\n')
entries=[dict(RelativePath=p.relative_to(delivery).as_posix(),Bytes=p.stat().st_size,SHA256=sha(p)) for p in sorted(delivery.iterdir()) if p.is_file()]
with (delivery/'delivery-manifest.csv').open('w',encoding='utf-8-sig',newline='') as f:
    w=csv.DictWriter(f,fieldnames=['RelativePath','Bytes','SHA256']);w.writeheader();w.writerows(entries)
(delivery/'delivery-manifest.sha256').write_text(sha(delivery/'delivery-manifest.csv')+'  delivery-manifest.csv\n',encoding='ascii')
for name in ['delivery-manifest.csv','delivery-manifest.sha256']:shutil.copy2(delivery/name,AUDIT/name)
verification=dict(Release='RC05',Version='2026.10.22.5',Batch=str(BATCH),Delivery=str(delivery),
    Setup=dict(Path=str(delivery/setup.name),Bytes=setup.stat().st_size,SHA256=sha(setup)),
    Update=dict(Path=str(delivery/archive.name),Bytes=archive.stat().st_size,SHA256=sha(archive),Changed=plan['Changed'],Removed=plan['Removed']),
    SourceAndBuild=source,Assemblies=assemblies,StartupUiChecks=149,VisionProPayloadChecks=35,InstallerAndUpdateTests=tests,
    ProtectedFilesUnchanged=True,FrozenRC04InputFiles=len(old),CurrentManagedInputFiles=len(new),
    KnownBoundary='GPU diagnostic failed with 0xC0000374 in the Chinese audit installation directory; the same payload/environment passed in default Program Files. Chinese installation paths are not validated/supported by this release.',
    FieldAcceptancePending=['5070 offline whole-machine','real separate ordinary account','real camera frames and measurement accuracy','physical IO/external triggers/light output','long stability'],
    RuntimeEnvironment='CUDA12.8/cuDNN9.14 CUDA12 and signed MVS x64 4.8.x requirements retained; no environment installers included in this patch')
(AUDIT/'verification.json').write_text(json.dumps(verification,ensure_ascii=False,indent=2),encoding='utf-8')
(BATCH/'README.md').write_text(instructions+'\n项目审计：'+str(AUDIT/'verification.json')+'\n',encoding='utf-8-sig')
print('RC05 delivery prepared; Setup and ZIP SHA256 recorded in verification.json')
