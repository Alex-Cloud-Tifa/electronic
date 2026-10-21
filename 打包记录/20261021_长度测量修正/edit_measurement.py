from pathlib import Path

root = Path(__file__).resolve().parents[2]
def read(name): return (root / name).read_text(encoding='utf-8-sig')
def write(name, source): (root / name).write_text(source, encoding='utf-8', newline='\r\n')
def method(source, signature, replacement):
    start = source.index('        ' + signature)
    end = source.index('\n        }', start) + len('\n        }')
    return source[:start] + replacement.strip('\n') + source[end:]

name = 'VisionControl/VisionControlExtention.cs'
s = read(name)
s = method(s, 'public void SetUseTuneLocation(', '''
        public void SetUseTuneLocation(int jobIndex, bool bUseTureLocation, int iTuneType)
        {
            CogToolGroup group;
            string error;
            if (!TryGetJobToolGroup(jobIndex, "设置边缘对", out group, out error))
            {
                OnVisionError(jobIndex, error);
                return;
            }
            try { ConfigureLengthEdgePair(group); }
            catch (Exception ex) { OnVisionError(jobIndex, $"设置边缘对失败：jobIndex={jobIndex}, {ex}"); }
        }
''')
s = method(s, 'public int SaveVPP()', '''
        public string LastVppSaveError { get; private set; }

        public int SaveVPP()
        {
            LastVppSaveError = null;
            bool reserved = false;
            bool wasAttached = false;
            string temporary = null;
            int status = 2;
            try
            {
                BeginLengthParameterOperation();
                reserved = true;
                wasAttached = mAttached;
                string vpp = mLoadedVppFilename;
                if (string.IsNullOrWhiteSpace(vpp) || !File.Exists(vpp))
                    throw new IOException("当前工作VPP路径不存在");
                if (wasAttached) AttachToJobManager(false);
                temporary = Path.Combine(Path.GetDirectoryName(vpp),
                    Path.GetFileNameWithoutExtension(vpp) + ".saving-" + Guid.NewGuid().ToString("N") + ".vpp");
                CogSerializer.SaveObjectToFile(mJM, temporary);
                string backup = vpp + ".bak";
                File.Replace(temporary, vpp, backup);
                status = 0;
            }
            catch (Exception ex) { LastVppSaveError = ex.ToString(); }
            finally
            {
                try { if (wasAttached && !mAttached) AttachToJobManager(true); }
                catch (Exception ex) { status = 2; LastVppSaveError = (LastVppSaveError ?? "VPP已写入，但恢复订阅失败") + "\\n" + ex; }
                try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { /* 保留临时文件，不覆盖真实保存/订阅状态。 */ }
                if (reserved) EndLengthParameterOperation();
            }
            return status;
        }
''')
write(name, s)

name = 'VisionApplication/FrmMainUIExtention.cs'
s = read(name)
s = method(s, 'private void btGetCalipFLParam_Click(', '''
        private bool PrepareLengthParameterOperation(string operation, out int jobIndex, bool saving = false)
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
            if (IsLivePreviewRunning() && !StopLivePreviewForTrigger(operation)) return false;
            if (bFindEdgeEdit || !vpWin.bMainTaskFinished || vpWin._bContRun)
            {
                operLog.strOperEvent = operation;
                operLog.iEventStatus = -1;
                operLog.strFailReason = $"jobIndex={jobIndex} 请先结束当前检测或找边工具编辑";
                AddLog();
                return false;
            }
            cup.p_VPPRTP.iXBType = 1;
            return true;
        }

        private void LogCurrentLengthMeasurement(int jobIndex, string operation)
        {
            VisionControl.VisionControl.LengthMeasurementResult measurement;
            string error;
            bool valid = vpWin.TryMeasureCurrentLength(jobIndex, out measurement, out error);
            operLog.strOperEvent = operation;
            operLog.iEventStatus = valid ? (measurement.IsOk ? 2 : -2) : -1;
            operLog.strFailReason = $"{(jobIndex == 0 ? "A面" : "B面")} jobIndex={jobIndex} " +
                (valid ? measurement.ToString() : error);
            AddLog();
        }

        private void btGetCalipFLParam_Click(object sender, EventArgs e)
        {
            try
            {
                int jobIndex;
                if (!PrepareLengthParameterOperation("获取边缘对参数与长度", out jobIndex)) return;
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
''')
s = method(s, 'private void btSetCalipFLParam_Click(', '''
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
''')
s = method(s, 'private void btLocateEdge1_Click(', '''
        private void btLocateEdge1_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!PrepareLengthParameterOperation("设置定位搜索区域", out jobIndex, true)) return;
            int edge = cmbCLPEdgeLeft.SelectedIndex + 1;
            if (edge < 1 || edge > 2)
            {
                operLog.strOperEvent = "设置定位搜索区域";
                operLog.iEventStatus = -1;
                operLog.strFailReason = "请选择边缘1或边缘2";
                AddLog();
                return;
            }
            vpWin.SetFindLineSearchRegion(jobIndex, edge, 1);
            bVPPParamChanged = true;
        }
''')
s = method(s, 'private void btLocateEdge2_Click(', '''
        private void btLocateEdge2_Click(object sender, EventArgs e)
        {
            int jobIndex;
            if (!PrepareLengthParameterOperation("定位边缘对测试", out jobIndex)) return;
            LogCurrentLengthMeasurement(jobIndex, "定位边缘对测试");
        }
''')
s = method(s, 'private void rdBT_FindLine_Click(', '''
        private void rdBT_FindLine_Click(object sender, EventArgs e)
        {
            cup.p_VPPRTP.iXBType = 1;
            rdBT_FindLine.Visible = false;
            rdBT_Caliper.Checked = true;
            CaliperControlVisSet(1);
            int jobIndex;
            if (!TryGetSelectedPMAJob("设置边缘对", out jobIndex)) return;
            calipFindLineParam parameters = new calipFindLineParam();
            if (!vpWin.GetCLPParam(ref parameters, jobIndex, 1, cmbCLPEdgeLeft.SelectedIndex == 0)) return;
            UpdateUIFromCLPParam(parameters);
            vpWin.SetUseTuneLocation(jobIndex, true, 1);
        }
''')
# 两个工具各测一侧；SingleEdge模式的第二极性不参与运算，避免误导调参。
s = s.replace('label70.Visible = true; \n                cmbCLPPol2.Visible = true;',
              'label70.Visible = false;\n                cmbCLPPol2.Visible = false;')
write(name, s)

name = 'VisionApplication/FrmMain_Laser.cs'
s = read(name)
a = s.index('            //精定位界面初始化。')
b = s.index('          //  menuWSJobS_Click', a)
s = s[:a] + '''            // 长度由边缘1、边缘2两侧卡尺的间距计算。
            cup.p_VPPRTP.iXBType = 1;
            rdBT_FindLine.Visible = false;
            rdBT_Caliper.Checked = true;
            CaliperControlVisSet(1);
            cmbCLPEdgeLeft.SelectedIndex = 0;
            if (IsValidSinglePMAJob(iJobIndex)) rdBT_FindLine_Click(null, null);

''' + s[b:]
write(name, s)

name = 'VisionApplication/FrmMainUI.cs'
s = read(name)
s = s.replace('operLog.strFailReason = bOk ? $"OK，长度: {length:F2}" : $"NG，长度: {length:F2}";',
              'operLog.strFailReason = vpWin.GetLengthMeasurementDetails(jobIndex);')
write(name, s)
