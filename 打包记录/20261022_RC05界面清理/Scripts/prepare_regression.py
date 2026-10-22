from source_methods import ROOT,AUDIT,methods
import shutil
target=AUDIT/'Regression';target.mkdir(exist_ok=True)
old=ROOT/'打包记录/20261021_RC04安装基线/Regression'
for name in ['CalibrationAndChecks.cs','ParamUiChecks.cs','DisplayChecks.cs']:
    shutil.copy2(old/name,target/name)
p=target/'CalibrationAndChecks.cs'
s=p.read_text(encoding='utf-8-sig')
s=s.replace('            if (!File.Exists(p)) p = Path.Combine(@"E:\\jieyawenjian\\VB_Det\\bin", n);','')
s=s.replace(r'E:\VB_Det_PACK\20261021_LengthMeasure_RC01\05_Workspace\LD.vpp',r'E:\VB_Det_PACK\20261021_50Series_RC04_Installer\Input\App\VPP\LD.vpp')
p.write_text(s,encoding='utf-8-sig')
p=target/'ParamUiChecks.cs';s=p.read_text(encoding='utf-8-sig')
actual=(ROOT/'VisionApplication/FrmMainUIExtention.cs').read_text(encoding='utf-8-sig')
for name in ['PrepareLengthParameterOperation','btGetCalipFLParam_Click','btSetCalipFLParam_Click','btLocateEdge2_Click','UpdateUIFromCLPParam','UpdateCLPParamFromUI']:
    desired=next(m for m in methods(actual) if m['name']==name)['text']
    found=[m for m in methods(s) if m['name']==name]
    if len(found)!=1: raise RuntimeError(name)
    m=found[0];s=s[:m['start']]+desired+s[m['end']:]
s=s.replace('    bool bFindEdgeEdit, bVPPParamChanged;','    bool bFindEdgeEdit, bVPPParamChanged; int selectedSecondEdgePolarity;')
s=s.replace('"set explicitly applies and saves");','"set explicitly applies and saves");\n            var polarityAfter=new calipFindLineParam();vp.GetCLPParam(ref polarityAfter,0,1,true);\n            Check(polarityAfter.iCaliperNum==before.iCaliperNum,"removed secondary-polarity UI preserves the saved VPP polarity");')
p.write_text(s,encoding='utf-8-sig')
print('Regression sources prepared with actual current parameter methods; no fallback to shared bin.')
