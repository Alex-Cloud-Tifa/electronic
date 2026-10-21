using System;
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
        private bool PrepareLengthParameterOperation(string operation, out int jobIndex, bool saving = false, bool acquireImage = false)
        {
            jobIndex = -1;
            if (!TryGetSelectedPMAJob(operation, out jobIndex)) return false;
            if (saving && rts.iModelRole < 3)
            {
                operLog.strOperEvent = operation;
                operLog.iEventStatus = -1;
                operLog.strFailReason = $"jobIndex={jobIndex} 用户权限不够";
                AddLog();
                return false;
            }
            if ((saving || acquireImage) && IsLivePreviewRunning())
            {
                if (!StopLivePreviewForTrigger(operation)) return false;
            }
            if (bFindEdgeEdit || !vpWin.bMainTaskFinished || vpWin._bContRun)
            {
                operLog.strOperEvent = operation;
                operLog.iEventStatus = -1;
                operLog.strFailReason = $"jobIndex={jobIndex} 请先结束当前检测或找边工具编辑";
                AddLog();
                return false;
            }
            // 相机校准必须取当前工位的新原图，不能沿用切换来源前留在缓冲中的回放图。
            if (acquireImage && cup.p_VPPRTP.bAcqFromCam && !vpWin.PreViewOneImage(jobIndex)) return false;
            cup.p_VPPRTP.iXBType = 1;
            return true;
        }
        private void btGetCalipFLParam_Click(object sender, EventArgs e)
        {
            try
            {
                int jobIndex;
                if (!PrepareLengthParameterOperation("获取边缘定位参数", out jobIndex)) return;
                calipFindLineParam parameters = new calipFindLineParam();
                if (!vpWin.GetCLPParam(ref parameters, jobIndex, 1, cmbCLPEdgeLeft.SelectedIndex == 0) ||
                    !UpdateUIFromCLPParam(parameters)) return;
                operLog.strOperEvent = "获取边缘定位参数";
                operLog.iEventStatus = 0;
                operLog.strFailReason = $"jobIndex={jobIndex} 已读取边缘{cmbCLPEdgeLeft.SelectedIndex + 1}参数";
                AddLog();
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "获取边缘定位参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = $"jobIndex={iJobIndex} {ex}";
                AddLog();
            }
        }
        private void btSetCalipFLParam_Click(object sender, EventArgs e)
        {
            try
            {
                int jobIndex;
                if (!PrepareLengthParameterOperation("保存边缘对参数", out jobIndex, true)) return;
                calipFindLineParam parameters = new calipFindLineParam();
                if (!UpdateCLPParamFromUI(ref parameters)) return;
                bVPPParamChanged = true;
                if (!vpWin.SetCLPParam(parameters, jobIndex, 1, cmbCLPEdgeLeft.SelectedIndex == 0)) return;
                int status = vpWin.SaveVPP();
                if (status == 0) bVPPParamChanged = false;
                operLog.strOperEvent = "保存边缘对参数";
                operLog.iEventStatus = status == 0 ? 0 : -1;
                operLog.strFailReason = status == 0
                    ? $"{(jobIndex == 0 ? "A面" : "B面")} jobIndex={jobIndex} 边缘{cmbCLPEdgeLeft.SelectedIndex + 1} 参数保存成功，长度阈值={parameters.dRes1:F2}px，路径={vpWin.LoadedVppFilename}"
                    : $"jobIndex={jobIndex} 参数已应用到内存，保存失败：{vpWin.LastVppSaveError}";
                AddLog();
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "保存边缘对参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = $"jobIndex={iJobIndex} {ex}";
                AddLog();
            }
        }
        private void btLocateEdge1_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!PrepareLengthParameterOperation("设置定位搜索区域", out jobIndex, true, true)) return;
            int edge = cmbCLPEdgeLeft.SelectedIndex + 1;
            if (edge < 1 || edge > 2)
            {
                operLog.strOperEvent = "设置定位搜索区域";
                operLog.iEventStatus = -1;
                operLog.strFailReason = "请选择边缘1或边缘2";
                AddLog();
                return;
            }
            if (vpWin.SetFindLineSearchRegion(jobIndex, edge, 1)) bVPPParamChanged = true;
        }
        private void btLocateEdge2_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!PrepareLengthParameterOperation("定位边缘测试", out jobIndex, acquireImage: true)) return;
            int edge = cmbCLPEdgeLeft.SelectedIndex + 1;
            string detail, error;
            bool valid = vpWin.TryTestCurrentLengthEdge(jobIndex, edge, out detail, out error);
            OperLog record = new OperLog();
            record.strOperEvent = "定位边缘测试";
            record.iEventStatus = valid ? 0 : -1;
            record.strFailReason = $"{(jobIndex == 0 ? "A面" : "B面")} jobIndex={jobIndex} 边缘{edge} " + (valid ? detail : error);
            AddLog(record, valid ? null : $"{(jobIndex == 0 ? "A面" : "B面")} {detail}");
        }
        private bool UpdateUIFromCLPParam(calipFindLineParam cflParam)
        {
            try
            {
                decimal lenTh = (decimal)cflParam.dRes1;
                if (lenTh < nudLenTh.Minimum || lenTh > nudLenTh.Maximum)
                    throw new InvalidOperationException($"当前Job的lenTh={lenTh}超出界面可显示范围");
                nudLenTh.Value = lenTh;
                if(cup.p_VPPRTP.iXBType==0)
                {
                  //   chkUseTuneLocation.Checked = cflParam.bUseTuneLocation;
                    cmbCLPPol.SelectedIndex = cflParam.bPolarity;
                    nudCLPEdgeThre.Value = Math.Max((decimal)cflParam.dThre,1);
                    nudCLPRad.Value = Math.Max((decimal)cflParam.iRadius, 1);
                    nudCLPRemovePoint.Value = Math.Max((decimal)cflParam.iRemovePoint, 1);
                    nudCLPCaliperNum.Value = Math.Max((decimal)cflParam.iCaliperNum, 1);
                }
                else  
                {
              //     chkUseTuneLocation.Checked = cflParam.bUseTuneLocation;
                    cmbCLPPol.SelectedIndex = cflParam.bPolarity;
                    cmbCLPPol2.SelectedIndex = cflParam.iCaliperNum; 

                    nudCLPEdgeThre.Value = Math.Max((decimal)cflParam.dThre,1);
                    nudCLPRad.Value = Math.Max((decimal)cflParam.iRadius, 1);
                    //    nudCLPRemovePoint.Value = (decimal)cflParam.iRemovePoint;
                    //    nudCLPCaliperNum.Value = (decimal)cflParam.iCaliperNum;
                }

                return true;
            }
            catch(Exception ex)
            {
                operLog.strOperEvent = "获取边缘定位参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = ex.ToString();
                AddLog();
                return false;
            }

        }
        private bool UpdateCLPParamFromUI(ref calipFindLineParam cflParam)
        {
            try
            {
                if (cup.p_VPPRTP.iXBType == 0)
                {
                  //  cflParam.bUseTuneLocation = chkUseTuneLocation.Checked;
                    cflParam.bPolarity = cmbCLPPol.SelectedIndex;
                    cflParam.iCaliperNum = (int)nudCLPCaliperNum.Value; 
                    cflParam.dThre = (double)nudCLPEdgeThre.Value;
                    cflParam.iRadius = (int)nudCLPRad.Value;
                    cflParam.iRemovePoint = (int)nudCLPRemovePoint.Value;
                    cflParam.dRes1 = (double)nudLenTh.Value;
                }
               else if (cup.p_VPPRTP.iXBType == 1)
                {
                  //  cflParam.bUseTuneLocation = chkUseTuneLocation.Checked;
                    cflParam.bPolarity = cmbCLPPol.SelectedIndex;
                    cflParam.iCaliperNum = cmbCLPPol2.SelectedIndex;
                    cflParam.dThre = (double)nudCLPEdgeThre.Value;
                    cflParam.iRadius = (int)nudCLPRad.Value;
                    cflParam.dRes1 = (double)nudLenTh.Value;
                    //cflParam.iRemovePoint = (int)nudCLPRemovePoint.Value;
                }
                else
                    throw new ArgumentOutOfRangeException("iXBType");
                return true;
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "修改边缘定位参数";
                operLog.iEventStatus = -1;
                operLog.strFailReason = ex.ToString();
                AddLog();
                return false;
            }
        }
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
