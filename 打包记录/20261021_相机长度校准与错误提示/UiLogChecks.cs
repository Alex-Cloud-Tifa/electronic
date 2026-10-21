using System;
using System.IO;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;
using CommonCls;
using Cognex.VisionPro;
using Cognex.VisionPro.Display;
using VC = VisionControl.VisionControl;

static class UiLogChecks
{
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static int checks;
    static void Check(bool condition, string name)
    { if (!condition) throw new Exception("FAIL LOG " + name); checks++; Console.WriteLine("PASS LOG " + name); }
    static void Set(object instance, string name, object value)
    { instance.GetType().GetField(name, flags).SetValue(instance, value); }
    static object Get(object instance, string name)
    { return instance.GetType().GetField(name, flags).GetValue(instance); }
    static object Call(object instance, string name, params object[] args)
    { return instance.GetType().GetMethod(name, flags).Invoke(instance, args); }

    public static int Run(VC vp, string audit)
    {
        Call(vp, "SetLengthFailure", 0, new InvalidOperationException("边缘1未找到，结果数=0\r\n额外堆栈"));
        Call(vp, "SetLengthFailure", 1, new InvalidOperationException("边缘2未找到，结果数=0"));
        Check(vp.GetLengthFailureSummary(0) == "A面测量失败：边缘1未找到，结果数=0", "A cause is one line");
        Check(vp.GetLengthFailureSummary(1) == "B面测量失败：边缘2未找到，结果数=0", "B cause independent of A");
        ((bool[])Get(vp, "vppJobResultValid"))[0] = false;
        var display = (CogDisplay)Get(vp, "cogRDMainUser");
        display.InteractiveGraphics.Clear();
        Call(vp, "AddLengthStatus", display, 0);
        var graphic = display.InteractiveGraphics[0] as CogGraphicLabel;
        Check(graphic != null && graphic.Text == vp.GetLengthFailureSummary(0), "production image uses the shared short cause");

        // Skip the production constructor: it connects hardware and initializes models.
        // Exercise the real compiled logging methods with only their UI/log fields supplied.
        var assembly = Assembly.LoadFrom(@"E:\jieyawenjian\VB_Det\bin\电极帽缺陷检测.exe");
        var ui = FormatterServices.GetUninitializedObject(assembly.GetType("VisionApplication.FrmMainUI", true));
        // IsHandleCreated needs Control's window holder; keep its handle zero so
        // this harness drains the real queue explicitly without opening a window.
        var windowField = typeof(Control).GetField("window", flags);
        windowField.SetValue(ui, Activator.CreateInstance(windowField.FieldType,
            flags, null, new[] { ui }, null));
        var queue = new ConcurrentQueue<OperLog>();
        var grid = new DataGridView { ColumnCount = 5, AllowUserToAddRows = false };
        Set(ui, "vpWin", vp);
        Set(ui, "pendingUiLogs", queue);
        Set(ui, "_errorLogLock", new object());
        Set(ui, "_recentErrorLogs", new List<string>());
        Set(ui, "logUserName", "regression");
        Set(ui, "dgvLog", grid);
        string logRoot = Path.Combine(audit, "actual-ui-logs");
        RuntimeLog.Configure(logRoot);
        Exception workerError = null;
        var threads = new Thread[2];
        for (int job = 0; job < 2; job++)
        {
            int captured = job;
            threads[job] = new Thread(() => {
                try {
                    for (int i = 0; i < 30; i++)
                        Call(ui, "OnVisionErrorFromVP", captured,
                            "jobIndex=" + captured + " 本轮长度测量失败: System.InvalidOperationException: trace-" + captured + "-" + i + "\r\n at RunOneTimeFinished");
                } catch (Exception ex) { workerError = ex; }
            });
            threads[job].Start();
        }
        foreach (var thread in threads) thread.Join();
        if (workerError != null) throw workerError;
        Check(queue.Count == 60, "both concurrent callbacks enqueue all 60 records");
        foreach (var record in queue)
        {
            bool a = record.strOperEvent == "视觉工位1异常";
            if (record.strFailReason != vp.GetLengthFailureSummary(a ? 0 : 1))
                throw new Exception("A/B log fields mixed");
        }
        Check(true, "queued face and cause never cross between workers");
        while (!queue.IsEmpty) Call(ui, "DrainLogUi");
        Check(grid.RowCount == 20 && (int)Get(ui, "pendingUiLogCount") == 0, "real UI drain refreshes beyond 20 records");
        foreach (DataGridViewRow row in grid.Rows)
            if (Convert.ToString(row.Cells[3].Value).Contains("System.")) throw new Exception("Stack leaked to status grid");
        Check(true, "status grid contains short causes without stack traces");
        Check(RuntimeLog.Shutdown(5000), "full file records flushed");
        string errorLog = File.ReadAllText(Path.Combine(logRoot, "Error", "ErrorLog_" + DateTime.Now.ToString("yyyyMMdd") + ".txt"));
        Check(errorLog.Contains("trace-0-29") && errorLog.Contains("trace-1-29") && errorLog.Contains("at RunOneTimeFinished"), "error file retains both faces and full stack");
        grid.Dispose();
        return checks;
    }
}
