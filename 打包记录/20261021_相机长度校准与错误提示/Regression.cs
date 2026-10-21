using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Drawing;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.Caliper;
using CommonCls;
using VC = VisionControl.VisionControl;

class Regression
{
    static int checks;
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object o, string name, object value) { o.GetType().GetField(name, flags).SetValue(o, value); }
    static object Get(object o, string name) { return o.GetType().GetField(name, flags).GetValue(o); }
    static object Call(object o, string name, params object[] args) { return o.GetType().GetMethod(name, flags).Invoke(o, args); }
    static void Check(bool condition, string label) { if (!condition) throw new Exception("FAIL " + label); checks++; Console.WriteLine("PASS " + label); }

    [STAThread]
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string path=Path.Combine(@"E:\jieyawenjian\VB_Det\bin", new AssemblyName(e.Name).Name+".dll");
            return File.Exists(path)?Assembly.LoadFrom(path):null;
        };
        try { Run(args[0]); Console.WriteLine("CHECKS=" + checks); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static void Run(string audit)
    {
        var jm = (CogJobManager)CogSerializer.LoadObjectFromFile(@"D:\data\LD.vpp");
        var vp = new VC();
        var cup = new CUserParam();
        cup.p_VPPRTP.bVisionInfer = true;
        cup.p_VPPRTP.bDeepInfer = false;
        cup.p_VPPRTP.bAcqFromCam = false;
        cup.p_RTSP.bUpdateImage = false;
        for (int j = 0; j < 2; j++) { cup.p_CD.bListProcess[j] = true; cup.p_CD.camInd[j] = j; cup.p_Cam[j].iMonoType = 1; }
        vp._cup = cup;
        var acq = new ImgAcqFIFO(); acq._cup = cup; vp.SetAcqFIFO(acq);
        Set(vp, "mJM", jm);
        var idleTimer = new Timer(o => { }, null, Timeout.Infinite, Timeout.Infinite);
        Set(vp, "mMinimumGuiPeriodTimer", idleTimer);
        Set(vp, "mMaximumGuiPeriodTimer", new Timer(o => { }, null, Timeout.Infinite, Timeout.Infinite));
        var images = new CogImage24PlanarColor[2];
        for (int j = 0; j < 2; j++)
        {
            var group = (CogToolGroup)jm.Job(j).VisionTool;
            images[j] = (CogImage24PlanarColor)((Cognex.VisionPro.ImageProcessing.CogIPOneImageTool)group.Tools["CogIPOneImageToolInfo"]).InputImage;
            acq.ci24ColorAcq[j] = images[j];
        }
        try
        {
            for (int j = 0; j < 2; j++)
            {
                VC.LengthMeasurementResult result; string error;
                Check(vp.TryMeasureCurrentLength(j, out result, out error), "current image Job" + j + " " + error);
                Check(result.Length > 0 && result.ToString().Contains("边缘1=") && result.ToString().Contains("边缘2="), "both edges and length Job" + j);
                var group = (CogToolGroup)jm.Job(j).VisionTool;
                var caliper = (CogCaliperTool)group.Tools["CogCaliperTool1"];
                double original = caliper.RunParams.ContrastThreshold;
                caliper.RunParams.ContrastThreshold = 255;
                Check(!vp.TryMeasureCurrentLength(j, out result, out error) && error.Contains("边缘1未找到"), "empty edge is measurement failure Job" + j);
                Check(group.RunStatus.Result == CogToolResultConstants.Accept && caliper.Results.Count == 0, "Accept does not mean edge found Job" + j);
                Call(vp, "RunOneTimeFinished", j);
                Check(!vp.IsVppJobResultValid(j) && vp._PMARes[j].dPMAScore == 0, "production shares empty-edge rejection Job" + j);
                caliper.RunParams.ContrastThreshold = original;
                Check(vp.TryMeasureCurrentLength(j, out result, out error), "recovery after missing edge Job" + j);
                Call(vp, "RunOneTimeFinished", j);
                Check(vp.IsVppJobResultValid(j) && vp.GetLengthMeasurementDetails(j).Contains("边缘2="), "production uses same valid result Job" + j);
            }
            VC.LengthMeasurementResult measurement; string failure;
            Check(!vp.TryMeasureCurrentLength(-1, out measurement, out failure) && failure.Contains("jobIndex=-1"), "all-job parameter rejection");
            Check(!vp.TryMeasureCurrentLength(2, out measurement, out failure), "reserved-job rejection");
            acq.ci24ColorAcq[0] = null;
            Check(!vp.TryMeasureCurrentLength(0, out measurement, out failure) && failure.Contains("没有当前图像"), "missing image cannot reuse old VPP input");
            acq.ci24ColorAcq[0] = images[0];
            vp.SetJobBusy(0, true);
            Check(!vp.TryMeasureCurrentLength(0, out measurement, out failure), "busy test rejected");
            Check(((bool[])Get(vp, "jobBusy"))[0], "busy rejection does not release another task");
            vp.SetJobBusy(0, false);

            using (var bitmap = images[0].ToBitmap())
            {
                bitmap.RotateFlip(RotateFlipType.RotateNoneFlipX);
                acq.ci24ColorAcq[0] = new CogImage24PlanarColor(bitmap);
                Check(!vp.TryMeasureCurrentLength(0, out measurement, out failure), "reversed image reports failure instead of zero-length success");
            }
            acq.ci24ColorAcq[0] = images[0];
            var parameters = new calipFindLineParam();
            Check(vp.GetCLPParam(ref parameters, 0, 1, true), "read selected caliper settings");
            parameters.dRes1 = 1200.5;
            Check(vp.SetCLPParam(parameters, 0, 1, true), "write and read back threshold");
            string saved = Path.Combine(audit, "saved-test.vpp");
            if (File.Exists(saved)) File.SetAttributes(saved, FileAttributes.Normal);
            File.Copy(@"D:\data\LD.vpp", saved, true);
            Set(vp, "mLoadedVppFilename", saved);
            Call(vp, "AttachToJobManager", true);
            Check((bool)Get(vp, "mAttached"), "subscribed before save");
            Check(vp.SaveVPP() != 0 && vp.LastVppSaveError.Contains("只读"), "read-only VPP explicitly rejected");
            Check((bool)Get(vp, "mAttached"), "read-only failure keeps subscription");
            File.SetAttributes(saved, File.GetAttributes(saved) & ~FileAttributes.ReadOnly);
            Check(vp.SaveVPP() == 0, "real save " + vp.LastVppSaveError);
            Check((bool)Get(vp, "mAttached") && File.Exists(saved + ".bak"), "save restores subscription and backup");
            var reloaded = (CogJobManager)CogSerializer.LoadObjectFromFile(saved);
            try { Check(Convert.ToDouble(((CogToolGroup)reloaded.Job(0).VisionTool).GetScriptTerminalData("lenTh")) == 1200.5, "disk reload retains threshold"); }
            finally { reloaded.Shutdown(); }
            using (var locked = new FileStream(saved, FileMode.Open, FileAccess.Read, FileShare.None))
                Check(vp.SaveVPP() != 0 && !String.IsNullOrWhiteSpace(vp.LastVppSaveError), "save failure is reported");
            Check((bool)Get(vp, "mAttached"), "failed save restores subscription");
            Check(vp.SaveVPP() == 0 && (bool)Get(vp, "mAttached"), "retry save succeeds without losing subscription");
            checks += ParamUiChecks.Run(vp, cup);

            // 真正发起CogJob异步运行，验证保存后的结果/Stopped汇合，不调用完成回调冒充事件。
            vp.SkipImageUpdateForCurrentRun = true;
            jm.UserQueueResultCreation = CogUserQueueResultCreationConstants.Always;
            for (int run = 0; run < 2; run++)
            {
                Check((bool)Call(vp, "TryBeginVppJobCompletion", 0), "begin after saved subscription " + run);
                vp.SetVPPImage(0);
                jm.Job(0).Run();
                var until = DateTime.UtcNow.AddSeconds(10);
                while (vp._bRunOneTimeFinished[0] != 2 && DateTime.UtcNow < until) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(5); }
                Check(vp._bRunOneTimeFinished[0] == 2 && vp.IsVppJobResultValid(0), "real result and Stopped events after save " + run);
            }
            using (var grid = new System.Windows.Forms.DataGridView { ColumnCount = 5, AllowUserToAddRows = false })
            {
                for (int i = 0; i < 60; i++) { while (grid.RowCount >= 20) grid.Rows.RemoveAt(grid.RowCount - 1); grid.Rows.Insert(0, i, "测量", "正常", "长度=" + i, ""); }
                Check(grid.RowCount == 20 && Convert.ToInt32(grid.Rows[0].Cells[0].Value) == 59, "log retains newest result after 60 entries");
            }
            checks += UiLogChecks.Run(vp, audit);
        }
        finally { jm.Shutdown(); idleTimer.Dispose(); }
    }
}
