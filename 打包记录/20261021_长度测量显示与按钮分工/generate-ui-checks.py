from pathlib import Path
audit = Path(__file__).resolve().parent
src = (audit.parents[1] / 'VisionApplication/FrmMainUIExtention.cs').read_text('utf-8-sig')
def method(signature):
    a = src.index('        ' + signature)
    b = src.index('\n        }', a) + len('\n        }')
    return src[a:b]
prefix = r'''using System;
using System.Collections.Generic;
using System.Windows.Forms;
using CommonCls;
using VC=VisionControl.VisionControl;
class ParamUiChecks : Form {
    CUserParam cup; VC vpWin; int iJobIndex;
    bool bFindEdgeEdit, bVPPParamChanged;
    class UserState { public int iModelRole=3; }
    UserState rts=new UserState(); OperLog operLog;
    List<OperLog> records=new List<OperLog>();
    NumericUpDown nudLenTh=Number(),nudCLPEdgeThre=Number(),nudCLPRad=Number(),nudCLPRemovePoint=Number(),nudCLPCaliperNum=Number();
    ComboBox cmbCLPPol=Combo(),cmbCLPPol2=Combo(),cmbCLPEdgeLeft=Combo();
    static NumericUpDown Number(){return new NumericUpDown{Minimum=0,Maximum=100000,DecimalPlaces=2};}
    static ComboBox Combo(){var c=new ComboBox();c.Items.AddRange(new object[]{"0","1","2"});c.SelectedIndex=0;return c;}
    bool IsLivePreviewRunning(){return false;}
    bool StopLivePreviewForTrigger(string op){throw new Exception("No hardware in software regression");}
    bool TryGetSelectedPMAJob(string op,out int j){j=iJobIndex;return j==0;}
    void AddLog(){AddLog(operLog);operLog.strFailReason=null;}
    void AddLog(OperLog r,string summary=null){if(summary!=null)r.strFailReason=summary;records.Add(r);}
'''
methods = '\n'.join(method(s) for s in (
    'private bool PrepareLengthParameterOperation(',
    'private void btGetCalipFLParam_Click(',
    'private void btSetCalipFLParam_Click(',
    'private void btLocateEdge1_Click(',
    'private void btLocateEdge2_Click(',
    'private bool UpdateUIFromCLPParam(',
    'private bool UpdateCLPParamFromUI('))
suffix = r'''
    static int checks;
    static void Check(bool ok,string n){if(!ok)throw new Exception("FAIL UI "+n);checks++;Console.WriteLine("PASS UI "+n);}
    public static int Run(VC vp,CUserParam cp){
        using(var u=new ParamUiChecks()){
            u.vpWin=vp;u.cup=cp;u.iJobIndex=0;cp.p_VPPRTP.iXBType=1;
            u.btGetCalipFLParam_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].iEventStatus==0,"get reads settings without measuring");
            var before=new calipFindLineParam();vp.GetCLPParam(ref before,0,1,true);
            u.nudCLPEdgeThre.Value=255;u.nudLenTh.Value=1500;
            u.btLocateEdge2_Click(null,EventArgs.Empty);
            var after=new calipFindLineParam();vp.GetCLPParam(ref after,0,1,true);
            Check(after.dThre==before.dThre && after.dRes1==before.dRes1,"test never applies unsaved UI settings");
            Check(u.records[u.records.Count-1].iEventStatus==0,"test uses selected saved edge");
            Check(!u.bVPPParamChanged,"test does not dirty parameters");
            u.cmbCLPEdgeLeft.SelectedIndex=1;
            u.btGetCalipFLParam_Click(null,EventArgs.Empty);
            u.btLocateEdge2_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].strFailReason.Contains("边缘2"),"test reports selected edge2");
            u.cmbCLPEdgeLeft.SelectedIndex=0;
            u.btGetCalipFLParam_Click(null,EventArgs.Empty);
            u.nudLenTh.Value=1200.25m;
            u.btSetCalipFLParam_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].iEventStatus==0 && !u.bVPPParamChanged,"set explicitly applies and saves");
            var disk=(Cognex.VisionPro.QuickBuild.CogJobManager)Cognex.VisionPro.CogSerializer.LoadObjectFromFile(vp.LoadedVppFilename);
            try {Check(Convert.ToDouble(((Cognex.VisionPro.ToolGroup.CogToolGroup)disk.Job(0).VisionTool).GetScriptTerminalData("lenTh"))==1200.25,"saved value survives reload");}finally{disk.Shutdown();}
            u.rts.iModelRole=0;u.nudLenTh.Value=1800;
            u.btSetCalipFLParam_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].iEventStatus==-1,"parameter save retains permission check");
            u.btLocateEdge2_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].iEventStatus==0,"read only edge test does not require edit permission");
            u.rts.iModelRole=3;u.bFindEdgeEdit=true;
            u.btLocateEdge2_Click(null,EventArgs.Empty);
            Check(u.records[u.records.Count-1].iEventStatus==-1,"active tool editor blocks edge test");
        }
        return checks;
    }
}
'''
(audit/'ParamUiChecks.cs').write_text(prefix+methods+suffix,encoding='utf-8')
print('Generated current button methods')
