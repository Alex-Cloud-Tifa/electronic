using System;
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
            if (IsLivePreviewRunning())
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
        private void LogCurrentLengthMeasurement(int jobIndex, string operation)
        {
            VisionControl.VisionControl.LengthMeasurementResult measurement;
            string error;
            bool valid = vpWin.TryMeasureCurrentLength(jobIndex, out measurement, out error);
            vpWin.ShowCurrentLengthMeasurement(jobIndex, measurement);
            OperLog record = new OperLog();
            record.strOperEvent = operation;
            record.iEventStatus = valid ? (measurement.IsOk ? 2 : -2) : -1;
            record.strFailReason = $"{(jobIndex == 0 ? "A面" : "B面")} jobIndex={jobIndex} " +
                (valid ? measurement.ToString() : error) + "；" + vpWin.GetLengthCalibrationDetails(jobIndex);
            AddLog(record, valid ? null : vpWin.GetLengthFailureSummary(jobIndex));
        }
        private void btGetCalipFLParam_Click(object sender, EventArgs e)
        {
            try
            {
                int jobIndex;
                if (!PrepareLengthParameterOperation("获取边缘对参数与长度", out jobIndex, acquireImage: true)) return;
                calipFindLineParam parameters = new calipFindLineParam();
                if (!vpWin.GetCLPParam(ref parameters, jobIndex, 1, cmbCLPEdgeLeft.SelectedIndex == 0) ||
                    !UpdateUIFromCLPParam(parameters)) return;
                LogCurrentLengthMeasurement(jobIndex, "获取边缘对参数与长度");
            }
            catch (Exception ex)
            {
                operLog.strOperEvent = "获取边缘对参数与长度";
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
        private void btLocateEdge2_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!PrepareLengthParameterOperation("定位边缘对测试", out jobIndex, true, true)) return;
            // 测试必须先应用界面上刚调整的极性/阈值；仅写内存，保存仍由“设置参数”执行。
            calipFindLineParam parameters = new calipFindLineParam();
            if (!UpdateCLPParamFromUI(ref parameters) ||
                !vpWin.SetCLPParam(parameters, jobIndex, 1, cmbCLPEdgeLeft.SelectedIndex == 0)) return;
            bVPPParamChanged = true;
            LogCurrentLengthMeasurement(jobIndex, "定位边缘对测试");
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
