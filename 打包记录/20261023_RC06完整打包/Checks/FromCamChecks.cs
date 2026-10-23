using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.ImageProcessing;
using CommonCls;
using VC = VisionControl.VisionControl;

class FromCamChecks
{
    static string build, audit, vpp;
    static void LegacySwitch(VC vp, bool value)
    {
        var caller = Assembly.LoadFrom(Path.Combine(audit, "LegacyCaller.dll")).GetType("LegacyCaller");
        try { caller.GetMethod("Switch").Invoke(null, new object[] { vp, value }); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    static int checks;
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Get(object o, string name) { return o.GetType().GetField(name, F).GetValue(o); }
    static void Set(object o, string name, object value) { o.GetType().GetField(name, F).SetValue(o, value); }
    static object Call(object o, string name, params object[] args)
    {
        try { return o.GetType().GetMethod(name, F).Invoke(o, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + (++checks) + " " + name);
    }
    static CogToolGroup Group(CogJobManager jm, int job) { return (CogToolGroup)jm.Job(job).VisionTool; }
    static bool Source(CogJobManager jm, int job) { return (bool)Group(jm, job).GetScriptTerminalData("bAcqFromCam"); }
    static void SetBoth(CogJobManager jm, bool value)
    {
        for (int i = 0; i < 2; i++) Group(jm, i).SetScriptTerminalData("bAcqFromCam", value);
    }
    [STAThread] static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        build = Path.GetFullPath(args[0]); audit = Path.GetFullPath(args[1]); vpp = Path.GetFullPath(args[2]);
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            string path = Path.Combine(build, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { Run(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Shutdown(); }
    }
    static void Shutdown() { RuntimeLog.Shutdown(1500); }
    static void Run()
    {
        RuntimeLog.Configure(Path.Combine(audit, "Logs"));
        var jm = (CogJobManager)CogSerializer.LoadObjectFromFile(vpp);
        try
        {
            Check(jm.JobCount == 2, "actual VPP contains Job0 and Job1");
            bool oldCrash = false;
            try { jm.Job(-1); } catch (ArgumentOutOfRangeException) { oldCrash = true; }
            Check(oldCrash, "original Job(-1) access reproduces the reported exception");
            using (var vp = new VC(false))
            {
                var cup = new CUserParam();
                cup.p_VPPRTP.bVisionInfer = true;
                cup.p_CD.bListProcess[0] = cup.p_CD.bListProcess[1] = true;
                vp._cup = cup; Set(vp, "mJM", jm);
                string error;
                Check(vp.SetFromCam(false, out error) && error == null, "actual VPP without legacy source terminals remains compatible");
                var acq = new ImgAcqFIFO(); acq._cup = cup; vp.SetAcqFIFO(acq);
                cup.p_RTSP.bUpdateImage = false;
                for (int job = 0; job < 2; job++)
                {
                    cup.p_CD.camInd[job] = job; cup.p_Cam[job].iMonoType = 1;
                    acq.ci24ColorAcq[job] = (CogImage24PlanarColor)((CogIPOneImageTool)Group(jm, job).Tools["CogIPOneImageToolInfo"]).InputImage;
                    VC.LengthMeasurementResult measurement;
                    bool measured = vp.TryMeasureCurrentLength(job, out measurement, out error);
                    Console.WriteLine("MEASUREMENT Job" + job + ": " + (measured ? measurement.ToString() : error));
                    Check(measured, "actual unchanged VPP saved-frame length remains valid after source change for Job" + job);
                }
                Check(vp.SetFromCam(true, out error) && error == null, "actual VPP without legacy terminals also accepts camera source");
                for (int j = 0; j < 2; j++)
                    Check(Group(jm, j).DefineScriptTerminal(false, "bAcqFromCam", true), "define legacy Boolean terminal in memory for Job" + j);
                var oldMethod = typeof(VC).GetMethod("SetFromCam", new[] { typeof(bool) });
                Check(oldMethod != null && oldMethod.ReturnType == typeof(void), "old void SetFromCam(Boolean) binary signature is preserved");
                vp._iJobIndex = -1;
                LegacySwitch(vp, false);
                Check(!Source(jm, 0) && !Source(jm, 1), "caller compiled against original DLL switches both Jobs off in synchronous mode");
                LegacySwitch(vp, true);
                Check(Source(jm, 0) && Source(jm, 1), "caller compiled against original DLL switches both Jobs on in synchronous mode");
                foreach (int selected in new[] { 0, 1, -1, 2 })
                {
                    vp._iJobIndex = selected;
                    foreach (bool value in new[] { false, true })
                    {
                        bool updated = vp.SetFromCam(value, out error);
                        if (!updated) Console.WriteLine(error);
                        Check(updated && error == null && Source(jm, 0) == value && Source(jm, 1) == value,
                            "global source updates both enabled Jobs with selection=" + selected + ", value=" + value);
                        Check(vp._iJobIndex == selected, "source update preserves workstation selection=" + selected);
                    }
                }
                SetBoth(jm, false); cup.p_CD.bListProcess[1] = false;
                Check(vp.SetFromCam(true, out error) && Source(jm, 0) && !Source(jm, 1), "disabled B Job is untouched");
                cup.p_CD.bListProcess[0] = false; cup.p_CD.bListProcess[1] = true;
                Check(vp.SetFromCam(false, out error) && Source(jm, 0) && !Source(jm, 1), "B-only update leaves A Job untouched");
                cup.p_CD.bListProcess[1] = false;
                Check(!vp.SetFromCam(true, out error) && error.Contains("没有已启用"), "no enabled Jobs returns a diagnosed failure");
                cup.p_CD.bListProcess = null;
                Check(!vp.SetFromCam(true, out error) && error.Contains("数组无效"), "null enable array is rejected safely");
                cup.p_CD.bListProcess = new bool[1];
                Check(!vp.SetFromCam(true, out error) && error.Contains("数组无效"), "short enable array is rejected safely");
                cup.p_CD.bListProcess = new[] { true, true };
                SetBoth(jm, false);
                var original = jm.Job(1).VisionTool;
                jm.Job(1).VisionTool = new CogToolGroup();
                Check(vp.SetFromCam(true, out error) && Source(jm, 0), "optional missing B terminal does not prevent A update");
                Group(jm, 0).SetScriptTerminalData("bAcqFromCam", false);
                jm.Job(1).VisionTool = original;
                jm.Job(1).VisionTool = null;
                Check(!vp.SetFromCam(true, out error) && !Source(jm, 0) && error.Contains("CogToolGroup") && error.Contains("jobIndex=1") && error.Contains("jobCount=2") && error.Contains("VisionControl.VisionControl.SetFromCam"), "missing B group leaves A unchanged with index/count/full stack");
                jm.Job(1).VisionTool = original;
                var empty = new CogJobManager();
                try
                {
                    Set(vp, "mJM", empty);
                    Check(!vp.SetFromCam(true, out error) && error.Contains("jobCount=0"), "empty Job manager returns failure without indexing it");
                }
                finally { empty.Shutdown(); }
                Set(vp, "mJM", null);
                Check(!vp.SetFromCam(true, out error) && error.Contains("视觉工程未初始化"), "uninitialized VPP returns failure");
                int errorJob = 99; string legacyError = null;
                vp.VisionErrorOccurred += (job, detail) => { errorJob = job; legacyError = detail; };
                LegacySwitch(vp, false);
                Check(errorJob == -1 && legacyError != null && legacyError.Contains("视觉工程未初始化") && legacyError.Contains("VisionControl.VisionControl.SetFromCam"), "legacy caller reports global failure with a full stack through the existing event");
                cup.p_VPPRTP.bVisionInfer = false;
                Check(vp.SetFromCam(false, out error) && error == null, "deep inference source switch does not access VPP");
                legacyError = null; LegacySwitch(vp, true);
                Check(legacyError == null, "legacy caller deep inference path succeeds without VPP");
                vp._cup = null;
                Check(!vp.SetFromCam(false, out error) && error.Contains("用户参数未初始化"), "missing parameters return failure");
            }
            Ui(jm);
            Console.WriteLine("CHECKS=" + checks);
        }
        finally { jm.Shutdown(); }
    }
    static void Ui(CogJobManager jm)
    {
        var type = Assembly.LoadFrom(Path.Combine(build, "电极帽缺陷检测.exe")).GetType("VisionApplication.FrmMainUI", true);
        using (var form = (Form)Activator.CreateInstance(type))
        {
            // No Show/Load/production startup; existing save gate prevents machine parameter writes.
            Check(!(bool)Get(form, "parametersLoaded"), "actual form parameter persistence remains disabled during tests");
            var cup = (CUserParam)Get(form, "cup");
            var rts = (RunTimeStatus)Get(form, "rts");
            var vp = (VC)Get(form, "vpWin");
            cup.p_VPPRTP.bVisionInfer = true; cup.p_VPPRTP.bAcqFromIDB = true;
            cup.p_CD.bListProcess[0] = cup.p_CD.bListProcess[1] = true;
            cup.p_Paf.strLogPath = Path.Combine(audit, "Logs");
            cup.p_Paf.strSigSavePath = Path.Combine(audit, "Single");
            cup.p_Paf.strConSavePath = Path.Combine(audit, "Continuous");
            cup.p_Paf.strErrPath = Path.Combine(audit, "ErrorImages");
            cup.p_Paf.strPlaybackPath = Path.Combine(audit, "Playback", "20261022");
            vp._cup = cup; vp._iJobIndex = -1; Set(vp, "mJM", jm);
            var button = (ToolStripButton)Get(form, "toolBtSta_FromCam");
            var auto = (ToolStripButton)Get(form, "toolBtSta_LockImage");
            try
            {
                cup.p_VPPRTP.bAcqFromCam = true; rts.onLS.bAcqFromCam = true; button.Checked = true; SetBoth(jm, true);
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(!cup.p_VPPRTP.bAcqFromCam && !rts.onLS.bAcqFromCam && !button.Checked && !Source(jm, 0) && !Source(jm, 1), "actual click cancels camera source in synchronous mode");
                var fileIcon = button.Image;
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(cup.p_VPPRTP.bAcqFromCam && rts.onLS.bAcqFromCam && button.Checked && Source(jm, 0) && Source(jm, 1) && button.Image != fileIcon, "actual click restores camera source and icon");
                var cameraIcon = button.Image;
                Set(vp, "mJM", null);
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(cup.p_VPPRTP.bAcqFromCam && rts.onLS.bAcqFromCam && button.Checked && button.Image == cameraIcon, "failed cancellation preserves parameter/RTS/check/icon");
                cup.p_VPPRTP.bAcqFromCam = false; rts.onLS.bAcqFromCam = false; button.Checked = false; button.Image = fileIcon;
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(!cup.p_VPPRTP.bAcqFromCam && !rts.onLS.bAcqFromCam && !button.Checked && button.Image == fileIcon, "failed camera enable preserves parameter/RTS/check/icon");
                var lockIcon = auto.Image;
                Call(form, "toolBtSta_LockImage_Click", auto, EventArgs.Empty);
                Check(!auto.Checked && !rts.onLS.bTrigg && auto.Image == lockIcon && !cup.p_VPPRTP.bAcqFromCam, "failed automatic source lock leaves all lock/source states unchanged");
                Set(vp, "mJM", jm); SetBoth(jm, false);
                Call(form, "toolBtSta_LockImage_Click", auto, EventArgs.Empty);
                Check(auto.Checked && rts.onLS.bTrigg && cup.p_VPPRTP.bAcqFromCam && rts.onLS.bAcqFromCam && Source(jm, 0) && Source(jm, 1), "successful automatic lock commits source and trigger states");
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(cup.p_VPPRTP.bAcqFromCam && Source(jm, 0) && Source(jm, 1), "automatic mode retains its existing source-change prohibition");
                Call(form, "toolBtSta_LockImage_Click", auto, EventArgs.Empty);
                Check(!auto.Checked && !rts.onLS.bTrigg && cup.p_VPPRTP.bAcqFromCam, "unlock preserves camera source and clears automatic state");
                cup.p_VPPRTP.bAcqFromIDB = false;
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(!cup.p_VPPRTP.bAcqFromCam && Source(jm, 0) && Source(jm, 1), "existing non-IDB argument expression is preserved");
                Set(vp, "mJM", null); cup.p_VPPRTP.bVisionInfer = false;
                Call(form, "toolBtSta_FromCam_Click", button, EventArgs.Empty);
                Check(cup.p_VPPRTP.bAcqFromCam && rts.onLS.bAcqFromCam && button.Checked, "actual deep inference click succeeds without VPP");
            }
            finally { Set(vp, "mJM", null); }
        }
    }
}
