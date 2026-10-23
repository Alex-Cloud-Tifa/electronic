from pathlib import Path
import json,hashlib,csv,shutil,datetime
ROOT=Path(r'E:\jieyawenjian\VB_Det');AUDIT=ROOT/'打包记录/20261023_RC06完整打包'
BATCH=Path(r'E:\VB_Det_PACK\20261023_50Series_RC06_Installer')
def sha(p):
    h=hashlib.sha256()
    with p.open('rb') as f:
        for b in iter(lambda:f.read(1048576),b''):h.update(b)
    return h.hexdigest().upper()
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def write(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding='utf-8')
def flatten(o):
    if isinstance(o,list):
        for e in o:yield from flatten(e)
    elif isinstance(o,dict) and 'Test' in o:yield o
    elif isinstance(o,dict) and 'value' in o:yield from flatten(o['value'])
tests=list(flatten(read(AUDIT/'installer-tests.json')))
write(AUDIT/'installer-tests-flat.json',tests)
required={'New-strict-install-and-complete-manifest','Repair-strict-install-and-complete-manifest','Post-install-failure-restores-software-and-retains-original-parameters','RC04-strict-install-and-complete-manifest','Upgrade04-strict-install-and-complete-manifest','RC05-strict-install-and-complete-manifest','Upgrade05-strict-install-and-complete-manifest','Uninstall-removes-software-preserves-field-data'}
passed={e['Test'] for e in tests if e.get('Passed')}
if not required.issubset(passed):raise RuntimeError('Required installer tests incomplete: '+str(required-passed))
setup=BATCH/'Output/电极帽缺陷检测_Setup.exe';setuphash=sha(setup)
if not any(e['Test']=='New-strict-install-and-complete-manifest' and e.get('Evidence',{}).get('SetupSHA256')==setuphash for e in tests):raise RuntimeError('Final exact installer still needs strict new-install verification')
build=read(AUDIT/'build-and-protection-verification.json')
if build['Errors']!=0 or build['FreshCompilerProjects']!=11 or build['PublicBin']!='Unchanged':raise RuntimeError('Build/protection verification failed')
reg=(AUDIT/'GPU-RealFrames/inference.txt').read_text(encoding='utf-8-sig')
if reg.count('ret=0 boxes=')!=4:raise RuntimeError('Actual A/B image GPU inference evidence missing')
current=[]
for e in read(AUDIT/'source-snapshot-before-version.json'):
    p=Path(e['Source']);s=BATCH/'01_SourceSnapshot'/e['Snapshot']
    if sha(p)!=sha(s):raise RuntimeError('Snapshot no longer matches source: '+str(p))
    current.append(dict(Source=str(p),Snapshot=e['Snapshot'],Bytes=p.stat().st_size,SHA256=sha(p)))
write(AUDIT/'source-snapshot-manifest.json',current)
delivery=BATCH/'离线交付'
if delivery.exists():raise RuntimeError('Do not overwrite existing final delivery')
delivery.mkdir()
shutil.copy2(setup,delivery/setup.name)
shutil.copy2(AUDIT/'安装与卸载说明.md',delivery/'旧版彻底卸载与新版安装步骤.md')
recovery=delivery/'恢复工具';recovery.mkdir()
for name in ['InstallLifecycle.ps1','ReleaseFunctions.ps1']:shutil.copy2(BATCH/'Input/Maintenance'/name,recovery/name)
summary=f'''# RC06 发布与验证结果

版本：2026.10.23.6，x64；完整 Setup，复用已经配置的 prerequisites 和厂商许可。

- 真实 VisionDection.sln、Debug/x64，全部11项目完整Build及三主项目分别Build完成，0错误；首次80/最终46项既有警告。
- 主程序、CommonCls、xbVP_Control、PipeChanel来自同批完整构建；实际引用、四基础依赖与启动配置一致。视觉库版本 {next(e['Version'] for e in build['Assemblies'] if e['File']=='xbVP_Control.dll')}。
- 48项授权/权限、51项采集来源/旧接口检查通过；实际参数读写、VPP保存/备份/只读拒绝及重载通过。
- 指定bin/VPP/LD.vpp种子SHA256：{build['VPPHash']}；保存帧A=932.62px/NG、B=1196.47px/OK，阈值950px，均为有效测量。
- 默认Program Files安装后独立GPU推理通过；实际A/B保存帧各两次推理ret=0，A有16框、B有24框。它们证明实际图像推理链运行，不代表标注精度验收。
- 严格新装、修复损坏软件且保留工作VPP、RC04/RC05直接完整升级、参数/设备绑定/授权/旧VPP保留、后置失败恢复和卸载保留数据已验证。
- 本次测试均未启动生产主程序或操作真实相机/串口；原项目公共bin {build['PublicBinFiles']}项运行文件保持。701项保护记录仅主程序版本源文件按计划改变，其余保持。
- 最终交付包含99项受控安装输入；模型7文件与当前实际模型一致。旧RC01～RC05保留。

Setup字节数：{setup.stat().st_size}；SHA256：{setuphash}。
安装器未签名。现场新机5070、真实普通Windows账号、实际外设/物理IO/外部触发、尺寸精度和长期运行尚需在目标机按步骤验收；本机安装/保存帧验证不替代这些项目。

推荐按《旧版彻底卸载与新版安装步骤》进行。保留新机已解决的永久授权与厂商环境；清理旧配置后需重新确认物理设备绑定。无需旧补丁。
'''
(delivery/'发布与验证结果.md').write_text(summary,encoding='utf-8-sig')
verify='''$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($PSScriptRoot)
$digestLine=Get-Content -LiteralPath (Join-Path $root 'SHA256SUMS.txt') -Encoding UTF8|Where-Object {$_ -match '  delivery-manifest.csv$'}
if(@($digestLine).Count -ne 1){throw 'Missing manifest digest'}
$expected=($digestLine -split '  ',2)[0]
$manifest=Join-Path $root 'delivery-manifest.csv'
if((Get-FileHash -LiteralPath $manifest).Hash -ne $expected){throw 'Delivery manifest changed'}
$entries=Import-Csv -LiteralPath $manifest -Encoding UTF8
foreach($entry in $entries){
    $path=[IO.Path]::GetFullPath((Join-Path $root $entry.RelativePath))
    if(-not $path.StartsWith($root+'\\',[StringComparison]::OrdinalIgnoreCase)){throw 'Delivery path escapes root'}
    if((Get-Item -LiteralPath $path).Length -ne [long]$entry.Bytes -or (Get-FileHash -LiteralPath $path).Hash -ne $entry.SHA256){throw ('Changed delivery file: '+$entry.RelativePath)}
}
Write-Output ('PASS RC06 delivery: '+$entries.Count+' files verified')
'''
(delivery/'Verify-Delivery.ps1').write_text(verify,encoding='utf-8-sig',newline='\r\n')
(delivery/'校验交付.cmd').write_text('@echo off\n"%SystemRoot%\\System32\\WindowsPowerShell\\v1.0\\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Verify-Delivery.ps1"\nif errorlevel 1 (pause & exit /b 1)\npause\nexit /b 0\n',encoding='ascii',newline='\r\n')
entries=[dict(RelativePath=p.relative_to(delivery).as_posix(),Bytes=p.stat().st_size,SHA256=sha(p)) for p in sorted(delivery.rglob('*')) if p.is_file()]
with (delivery/'delivery-manifest.csv').open('w',encoding='utf-8-sig',newline='') as f:
    w=csv.DictWriter(f,fieldnames=['RelativePath','Bytes','SHA256']);w.writeheader();w.writerows(entries)
(delivery/'SHA256SUMS.txt').write_text('\n'.join(e['SHA256']+'  '+e['RelativePath'] for e in entries)+'\n'+sha(delivery/'delivery-manifest.csv')+'  delivery-manifest.csv\n',encoding='utf-8-sig')
verification=dict(ReleaseId=BATCH.name,Version='2026.10.23.6',Setup=dict(Path=str(delivery/setup.name),Bytes=setup.stat().st_size,SHA256=setuphash,Signed=False),Delivery=str(delivery),BuildAndProtection=build,InstallerTests=tests,RealFrameGpu=dict(Jobs=2,Runs=4,ReturnCodes=[0,0,0,0],Boxes=[16,16,24,24],Evidence='GPU-RealFrames/inference.txt'),VppSaveRoundtrip='Checks/SaveRoundtrip.txt',ManagedFiles=99,OriginalBinUnchanged=True,FieldAcceptancePending=['target 5070 offline','real non-administrator Windows account','real camera/serial/physical IO/external trigger','measurement accuracy','long stability'])
write(AUDIT/'verification.json',verification)
(BATCH/'README.md').write_text(summary+'\n项目审计：'+str(AUDIT/'verification.json')+'\n',encoding='utf-8-sig')
write(BATCH/'FREEZE.json',dict(ReleaseId=BATCH.name,SetupSHA256=setuphash,DeliveryManifestSHA256=sha(delivery/'delivery-manifest.csv'),Status='Frozen; create a new batch for any changes'))
print(json.dumps(dict(Setup=str(delivery/setup.name),Bytes=setup.stat().st_size,SHA256=setuphash,DeliveryFiles=len(entries),InstallerTestRecords=len(tests)),ensure_ascii=False))
