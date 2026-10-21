from pathlib import Path
audit = Path(__file__).resolve().parent
source = (audit.parents[1] / 'VisionApplication/FrmMainUIExtention.cs').read_text(encoding='utf-8-sig')
def extract(signature):
    start = source.index('        ' + signature)
    end = source.index('\n        }', start) + len('\n        }')
    return source[start:end]
prefix = '''using System;
using System.Collections.Generic;
using System.Windows.Forms;
using CommonCls;
using VC=VisionControl.VisionControl;
class ParamUiChecks : Form {
    CUserParam cup;
    VC vpWin;
    int iJobIndex;
    bool bFindEdgeEdit, bVPPParamChanged;
    class UserState { public int iModelRole=3; }
    UserState rts=new UserState();
    OperLog operLog;
    List<OperLog> records=new List<OperLog>();
    NumericUpDown nudLenTh=Number(),nudCLPEdgeThre=Number(),nudCLPRad=Number(),nudCLPRemovePoint=Number(),nudCLPCaliperNum=Number();
    ComboBox cmbCLPPol=Combo(),cmbCLPPol2=Combo(),cmbCLPEdgeLeft=Combo();
    static NumericUpDown Number(){return new NumericUpDown { Minimum=0,Maximum=100000,DecimalPlaces=2 };}
    static ComboBox Combo(){var c=new ComboBox();c.Items.AddRange(new object[]{"0","1","2"});c.SelectedIndex=0;return c;}
    bool IsLivePreviewRunning(){return false;}
    bool StopLivePreviewForTrigger(string operation){throw new Exception("test must never access hardware");}
    bool TryGetSelectedPMAJob(string operation,out int jobIndex){jobIndex=iJobIndex;return jobIndex==0;}
    List<OperLog> fullRecords=new List<OperLog>();
    void AddLog(){AddLog(operLog);operLog.strFailReason=null;}
    void AddLog(OperLog record,string uiDetail=null){fullRecords.Add(record);if(uiDetail!=null)record.strFailReason=uiDetail;records.Add(record);}
'''
methods = '\n'.join(extract(s) for s in (
    'private bool PrepareLengthParameterOperation(',
    'private void LogCurrentLengthMeasurement(',
    'private void btGetCalipFLParam_Click(',
    'private void btSetCalipFLParam_Click(',
    'private void btLocateEdge2_Click(',
    'private bool UpdateUIFromCLPParam(',
    'private bool UpdateCLPParamFromUI('))
suffix = '''
    static int checks;
    static void Check(bool condition,string name){if(!condition)throw new Exception("FAIL UI "+name);checks++;Console.WriteLine("PASS UI "+name);}
    public static int Run(VC vp,CUserParam parameters) {
        using(var ui=new ParamUiChecks()) {
            ui.vpWin=vp;ui.cup=parameters;ui.iJobIndex=0;ui.cup.p_VPPRTP.iXBType=1;
            ui.btGetCalipFLParam_Click(null,EventArgs.Empty);
            var log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus!=-1 && log.strFailReason.Contains("边缘1=") && log.strFailReason.Contains("边缘2=") && log.strFailReason.Contains("长度="),"get button logs both edges and length");
            var diagnostic=vp.GetLengthCalibrationDetails(0);
            Check(diagnostic.Contains("PMA结果数=1") && diagnostic.Contains("区域中心=") && diagnostic.Contains("极性="),"calibration diagnostics include PMA and both search regions");
            ui.nudCLPEdgeThre.Value=255;
            ui.btLocateEdge2_Click(null,EventArgs.Empty);
            log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus==-1 && log.strFailReason.StartsWith("A面测量失败：边缘1未找到") && !log.strFailReason.Contains("System."),"test applies new threshold before measuring; UI shows short cause");
            Check(ui.fullRecords[ui.fullRecords.Count-1].strFailReason.Contains("System.InvalidOperationException") && ui.fullRecords[ui.fullRecords.Count-1].strFailReason.Contains("边缘2结果数="),"file record retains exception and both-edge diagnostics");
            Check(ui.bVPPParamChanged,"test marks parameters pending save");
            ui.nudCLPEdgeThre.Value=2;
            ui.btLocateEdge2_Click(null,EventArgs.Empty);
            log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus!=-1 && log.strFailReason.Contains("边缘2="),"test recovers after restoring threshold");
            Check(!vp.GetLengthFailureSummary(0).Contains("边缘1未找到"),"successful measurement clears old failure");
            ui.nudLenTh.Value=1400.25m;
            ui.btSetCalipFLParam_Click(null,EventArgs.Empty);
            log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus==0 && log.strFailReason.Contains("参数保存成功") && log.strFailReason.Contains("1400.25"),"set button confirms actual save");
            Check(!ui.bVPPParamChanged,"successful save clears dirty flag");
            var disk=(Cognex.VisionPro.QuickBuild.CogJobManager)Cognex.VisionPro.CogSerializer.LoadObjectFromFile(vp.LoadedVppFilename);
            try {Check(Convert.ToDouble(((Cognex.VisionPro.ToolGroup.CogToolGroup)disk.Job(0).VisionTool).GetScriptTerminalData("lenTh"))==1400.25,"set button value survives disk reload");}finally{disk.Shutdown();}
            ui.rts.iModelRole=0;ui.nudLenTh.Value=1500;
            ui.btSetCalipFLParam_Click(null,EventArgs.Empty);
            log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus==-1 && log.strFailReason.Contains("权限"),"save permission failure is logged");
            ui.rts.iModelRole=3;ui.bFindEdgeEdit=true;
            ui.btGetCalipFLParam_Click(null,EventArgs.Empty);
            log=ui.records[ui.records.Count-1];
            Check(log.iEventStatus==-1 && log.strFailReason.Contains("结束"),"editing session cannot run measurement");
        }
        return checks;
    }
}
'''
(audit / 'ParamUiChecks.cs').write_text(prefix + methods + suffix,encoding='utf-8')
