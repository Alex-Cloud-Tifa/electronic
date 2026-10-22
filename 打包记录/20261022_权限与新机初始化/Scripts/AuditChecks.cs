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

class AuditChecks
{
    static string build, audit;
    static int checks;
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Get(object o, string name) { return o.GetType().GetField(name, F).GetValue(o); }
    static void Set(object o, string name, object value) { o.GetType().GetField(name, F).SetValue(o, value); }
    static object Call(object o, string name, params object[] args)
    {
        try { return o.GetType().GetMethods(F).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(o, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    static void Check(bool valid, string name) { if (!valid) throw new Exception("FAIL " + name); ++checks; Console.WriteLine("PASS " + name); }
    static Protect Fixture(string name, bool passwords = true)
    {
        var p = Protect.LoadOrCreate(Path.Combine(audit, name + ".txt"));
        p.SetCID(p.GetMacAddress()); p.SetDate(DateType.LastLog, DateTime.Now.AddDays(-2)); p.SetDate(DateType.DeadLine, DateTime.Now.AddDays(30));
        if (passwords) foreach (CommonCls.AccessLevel level in Enum.GetValues(typeof(CommonCls.AccessLevel))) p.SetPasswordForAccessLevel(level, "audit-only-" + level);
        p.WritePasswordFile(); return p;
    }
    static Protect Migrate(string destination, string legacy)
    {
        return (Protect)typeof(Protect).GetMethod("LoadOrCreateCore", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { destination, legacy });
    }
    [STAThread] static int Main(string[] args)
    {
        build = Path.GetFullPath(args[0]); audit = Path.GetFullPath(args[1]); Directory.CreateDirectory(audit);
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { string p = Path.Combine(build, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(p) ? Assembly.LoadFrom(p) : null; };
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static void Run() { RuntimeLog.Configure(Path.Combine(audit, "Logs")); try { Auth(); Ui(); Console.WriteLine("CHECKS=" + checks); } finally { RuntimeLog.Shutdown(1500); } }
    static void Auth()
    {
        Check(ApplicationPaths.AuthorizationFile.StartsWith(ApplicationPaths.DataDirectory + Path.DirectorySeparatorChar), "authorization uses the machine data directory");
        var fresh = Protect.LoadOrCreate(Path.Combine(audit, "fresh.txt"));
        Check(!fresh.IsPermanentlyAuthorized && !fresh.RememberAdministrator && !fresh.HasConfiguredPasswords, "new machine has no license, passwords or remembered administrator");
        DateTime dt = DateTime.Now;
        byte[] before = File.ReadAllBytes(fresh.PasswordFilename);
        Check(!fresh.Regist("bad", ref dt) && before.SequenceEqual(File.ReadAllBytes(fresh.PasswordFilename)), "malformed code never changes authorization");
        string machine = fresh.GetMacAddress(); Check(Protect.IsValidMachineCode(machine), "local NIC supplies a valid machine identifier");
        string other = machine == "AABBCCDDEEFF" ? "112233445566" : "AABBCCDDEEFF";
        Check(!fresh.Regist(fresh.GetCIDandDTEncode(other, DateTime.Now.AddDays(1)), ref dt), "other-machine activation is rejected");
        Check(!fresh.Regist(fresh.GetCIDandDTEncode(machine, DateTime.Now.AddDays(-1)), ref dt), "expired activation is rejected");
        var twoPasswords = Fixture("two-passwords", false);
        twoPasswords.SetPasswordForAccessLevel(CommonCls.AccessLevel.Operator, "audit-only-Operator");
        twoPasswords.SetPasswordForAccessLevel(CommonCls.AccessLevel.Administrator, "audit-only-Administrator");
        twoPasswords.WritePasswordFile();
        Check(new Protect(twoPasswords.PasswordFilename).HasConfiguredPasswords, "new machine needs only operator and administrator passwords");
        Check(fresh.Regist(fresh.GetCIDandDTEncode(machine, DateTime.Now.AddDays(1)), ref dt), "actual registration persists a permanent local activation");
        var reloaded = new Protect(fresh.PasswordFilename);
        Check(reloaded.IsPermanentlyAuthorized && !reloaded.RememberAdministrator, "activation survives reload without granting administrator");
        reloaded.SetDate(DateType.DeadLine, DateTime.Now.AddDays(-2)); reloaded.SetDate(DateType.LastLog, DateTime.Now.AddDays(2)); reloaded.WritePasswordFile();
        Check(new Protect(reloaded.PasswordFilename).DateVerify(0) == 0, "permanent local activation ignores term expiry and clock rollback");
        bool refused = false; try { reloaded.SetRememberAdministrator(true); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "administrator cannot be remembered before first password setup");
        var legacy = Fixture("legacy"); before = File.ReadAllBytes(legacy.PasswordFilename);
        string shared = Path.Combine(audit, "migration", "authentication.txt");
        var migrated = Migrate(shared, legacy.PasswordFilename);
        Check(migrated.PasswordFileValid && migrated.GetCID() == legacy.GetCID() && migrated.HasConfiguredPasswords, "valid legacy local authorization and passwords migrate");
        Check(before.SequenceEqual(File.ReadAllBytes(legacy.PasswordFilename)), "migration preserves the legacy file byte for byte");
        Check(!migrated.RememberAdministrator, "legacy license and historical roles do not imply administrator login");
        Check(migrated.DateVerify(0) == 0 && new Protect(shared).IsPermanentlyAuthorized, "existing valid machine license becomes permanent only after validation");
        migrated.SetRememberAdministrator(true);
        Check(new Protect(shared).RememberAdministrator, "remembered administrator survives a new Protect instance");
        using (var locked = new FileStream(shared, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            refused = false; try { migrated.SetRememberAdministrator(false); } catch (IOException) { refused = true; }
            Check(refused && migrated.RememberAdministrator && new Protect(shared).RememberAdministrator, "failed atomic write rolls back both session flag and saved administrator state");
        }
        migrated.SetRememberAdministrator(false);
        Check(!new Protect(shared).RememberAdministrator, "explicit logout clears remembered administrator persistently");
        migrated.SetCID(other); migrated.WritePasswordFile();
        Check(!new Protect(shared).IsPermanentlyAuthorized && !new Protect(shared).RememberAdministrator, "copying activation to a different machine never restores authorization or administrator");
        var expired = Fixture("expired-legacy"); expired.SetDate(DateType.DeadLine, DateTime.Now.AddDays(-1)); expired.WritePasswordFile();
        Check(expired.DateVerify(0) == 2 && !expired.IsPermanentlyAuthorized, "expired historical license is never promoted");
        var skipped = Migrate(Path.Combine(audit, "expired-migration.txt"), expired.PasswordFilename);
        Check(!skipped.IsPermanentlyAuthorized && !skipped.HasConfiguredPasswords && string.IsNullOrEmpty(skipped.GetCID()), "expired legacy source is not imported");
        string corrupt = Path.Combine(audit, "corrupt-shared.txt"); File.WriteAllText(corrupt, "invalid");
        Check(!Migrate(corrupt, legacy.PasswordFilename).PasswordFileValid && File.ReadAllText(corrupt) == "invalid", "existing damaged shared file never falls back to a different authorization");
        var p = Fixture("remembered"); p.DateVerify(0); p.SetRememberAdministrator(true);
    }
    static void Ui()
    {
        Application.EnableVisualStyles();
        var main = Assembly.LoadFrom(Path.Combine(build, "电极帽缺陷检测.exe")).GetType("VisionApplication.FrmMainUI", true);
        using (var form = (Form)Activator.CreateInstance(main))
        {
            form.Load -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), form, main.GetMethod("FrmMainUI_Load", F));
            form.FormClosing -= (FormClosingEventHandler)Delegate.CreateDelegate(typeof(FormClosingEventHandler), form, main.GetMethod("FrmMainUI_FormClosing", F));
            form.StartPosition = FormStartPosition.Manual; form.Location = new System.Drawing.Point(-12000, -12000); form.ShowInTaskbar = false;
            form.Show(); Application.DoEvents();
            var runtime = (RunTimeStatus)Get(form, "rts"); var p = Fixture("ui"); p.DateVerify(0);
            Set(form, "mPasswordFile", p); runtime.initStatus.bModelRoleCert = true; runtime.iModelRole = 0;
            Set(form, "parametersLoaded", true); Set(form, "businessInitialized", true);
            var cup = (CUserParam)Get(form, "cup"); cup.p_VPPRTP.bVisionInfer = true; cup.p_VPPRTP.bDeepInfer = false;
            cup.p_VPPRTP.bAcqFromCam = false; cup.p_CD.bListProcess[0] = cup.p_CD.bListProcess[1] = true;
            Call(form, "SetBusinessControlsEnabled", true, "");
            Check(((Button)Get(form, "btFunRunOneTime")).Enabled && (bool)Call(form, "EnsureBusinessReady", "ordinary run"), "ordinary authorized identity can run detection");
            Check(!((Control)Get(form, "tabControl1")).Enabled && !((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled, "ordinary identity cannot edit camera, length or runtime settings");
            Check(!((ToolStripItem)Get(form, "menuManage_User")).Enabled && !((ToolStripItem)Get(form, "menuTask_FeedBack")).Enabled, "ordinary identity cannot manage passwords or feedback configuration");
            Check(!(bool)Call(form, "EnsureAdministrator", "ordinary configuration", true), "direct setting entry rejects ordinary identity");
            int feedbackBefore = cup.p_VPPRTP.iFeedbackType;
            Call(form, "menuTask_FeedBack_OK_Click", null, EventArgs.Empty);
            Check(cup.p_VPPRTP.iFeedbackType == feedbackBefore, "ordinary direct feedback-setting handler leaves configuration unchanged");
            var logs = (System.Threading.ThreadLocal<OperLog[]>)Get(form, "operationLogs");
            logs.Value[0] = new OperLog { strOperEvent = "UI refresh sentinel" };
            Set(form, "_isUpdatingLightUI", true);
            Call(form, "tbContrast_ValueChanged", null, EventArgs.Empty);
            Call(form, "nudContrast_ValueChanged", null, EventArgs.Empty);
            Set(form, "_isUpdatingLightUI", false);
            Check(logs.Value[0].strOperEvent == "UI refresh sentinel", "ordinary programmatic brightness refresh returns before authorization or serial writes");
            bool loginSeen = false; int ticks = 0;
            using (var timer = new System.Windows.Forms.Timer { Interval = 50 })
            {
                timer.Tick += (s, e) => {
                    if (++ticks > 100) Environment.Exit(3);
                    foreach (Form dialog in Application.OpenForms.Cast<Form>().ToArray()) if (dialog.GetType().Name == "Login") {
                        loginSeen = true;
                        ((ComboBox)Get(dialog, "cmbAccessLevel")).SelectedIndex = 1;
                        Check(((ComboBox)Get(dialog, "cmbAccessLevel")).Text == "管理员", "login label matches administrator password slot and role 2");
                        ((TextBox)Get(dialog, "txtPassword")).Text = "audit-only-Administrator";
                        ((Button)Get(dialog, "btOK")).PerformClick();
                    }
                };
                timer.Start(); Call(form, "menuManage_UserLogin_Click", null, EventArgs.Empty); timer.Stop();
            }
            Check(loginSeen && runtime.iModelRole == 2 && new Protect(p.PasswordFilename).RememberAdministrator, "actual administrator password dialog saves remembered role 2");
            Check(((Control)Get(form, "tabControl1")).Enabled && ((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled && ((ToolStripItem)Get(form, "menuManage_User")).Enabled, "administrator role 2 opens all parameter and password-management entries");
            Check(((Control)Get(form, "btFunSet")).Visible && ((Control)Get(form, "btFunSet")).Enabled, "flow configuration is available to role 2");
            var vp = (VC)Get(form, "vpWin");
            Check(vp.iModelRole == 2 && (string)Get(form, "logUserName") == "管理员", "login immediately synchronizes visual role and log user");
            var passwordType = main.Assembly.GetType("VisionApplication.FormSetPasswords", true);
            using (var passwords = (Form)Activator.CreateInstance(passwordType, new object[] { p })) {
                ((TextBox)Get(passwords, "textBox_AdministratorPassword")).Text = "changed-admin";
                ((TextBox)Get(passwords, "textBox_AdministratorConfirm")).Text = "changed-admin";
                ((TextBox)Get(passwords, "textBox_OperaterPassword")).Text = "operator";
                ((TextBox)Get(passwords, "textBox_OperaterPasswordConfirm")).Text = "operator";
                ((TextBox)Get(passwords, "textBox_SupervisorPassword")).Text = "";
                ((TextBox)Get(passwords, "textBox_SupervisorConfirm")).Text = "";
                Call(passwords, "EnableOk");
                Check(((Button)Get(passwords, "button_OK")).Enabled, "actual password window accepts an empty optional supervisor slot");
                Call(passwords, "button_Ok_Click", null, EventArgs.Empty);
                Check(new Protect(p.PasswordFilename).HasConfiguredPasswords && new Protect(p.PasswordFilename).GetPasswordForAccessLevel(CommonCls.AccessLevel.Supervisor) == "", "actual password save persists two required passwords and an empty optional supervisor");
            }
            string vpp = @"E:\VB_Det_PACK\20261022_50Series_RC05_Installer\Input\App\VPP\LD.vpp";
            var jm = (CogJobManager)CogSerializer.LoadObjectFromFile(vpp);
            Set(vp, "mJM", jm); vp._cup = cup; vp.bMainTaskFinished = true; Set(form, "currentJobIndex", 0); runtime.initStatus.bVPPInit = true;
            bool flowSeen = false; ticks = 0;
            using (var timer = new System.Windows.Forms.Timer { Interval = 50 }) {
                timer.Tick += (s, e) => {
                    if (++ticks > 100) Environment.Exit(4);
                    foreach (Form dialog in Application.OpenForms.Cast<Form>().ToArray()) if (dialog.GetType().Name == "FormConfig") { flowSeen = true; dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }
                };
                timer.Start(); Call(form, "btFun_Click", Get(form, "btFunSet"), EventArgs.Empty); timer.Stop();
            }
            Check(flowSeen, "actual flow handler reaches the configuration dialog with administrator role 2");
            calipFindLineParam lengthParameters = new calipFindLineParam();
            Check(vp.GetCLPParam(ref lengthParameters, 0, 1, true), "current build reads actual packaged length tool parameters");
            object[] lengthArgs = { "administrator length edit", -1, true, false };
            Check((bool)Call(form, "PrepareLengthParameterOperation", lengthArgs), "actual length parameter entry accepts administrator role 2");
            runtime.iModelRole = 0;
            lengthArgs = new object[] { "ordinary length edit", -1, true, false };
            Check(!(bool)Call(form, "PrepareLengthParameterOperation", lengthArgs), "actual length parameter entry rejects ordinary writes");
            lengthArgs = new object[] { "ordinary length read", -1, false, false };
            Check((bool)Call(form, "PrepareLengthParameterOperation", lengthArgs), "ordinary identity may read existing length parameters");
            runtime.iModelRole = 2; Set(form, "businessInitialized", false);
            Call(form, "SetBusinessControlsEnabled", false, "VPP load failure");
            Check(((ToolStripItem)Get(form, "menuManage_UserLogin")).Enabled && ((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled, "failed initialization retains login and administrator path repair");
            Check(!((Button)Get(form, "btFunRunOneTime")).Enabled && !(bool)Call(form, "EnsureBusinessReady", "failed run"), "failed initialization still blocks detection");
            runtime.iModelRole = 0; Call(form, "RefreshUserPermissions");
            Check(((ToolStripItem)Get(form, "menuManage_UserLogin")).Enabled && !((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled, "failed initialization allows ordinary login without granting settings");
            Set(form, "mPasswordFile", new Protect(p.PasswordFilename)); Call(form, "RestoreAdministratorLogin"); Call(form, "RefreshUserPermissions");
            Check(runtime.iModelRole == 2 && ((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled, "new startup state restores administrator after actual saved login");
            bool operatorSeen = false; ticks = 0;
            using (var timer = new System.Windows.Forms.Timer { Interval = 50 }) {
                timer.Tick += (s, e) => {
                    if (++ticks > 100) Environment.Exit(5);
                    foreach (Form dialog in Application.OpenForms.Cast<Form>().ToArray()) if (dialog.GetType().Name == "Login") {
                        operatorSeen = true; ((ComboBox)Get(dialog, "cmbAccessLevel")).SelectedIndex = 0;
                        ((TextBox)Get(dialog, "txtPassword")).Text = "operator"; ((Button)Get(dialog, "btOK")).PerformClick();
                    }
                };
                timer.Start(); Call(form, "menuManage_UserLogin_Click", null, EventArgs.Empty); timer.Stop();
            }
            Check(operatorSeen && runtime.iModelRole == 1 && !new Protect(p.PasswordFilename).RememberAdministrator && !((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled, "explicit operator login lowers current role and clears remembered administrator");
            p.SetRememberAdministrator(true); Set(form, "mPasswordFile", p); runtime.iModelRole = 2;
            Call(form, "menuManage_UserLogout_Click", null, EventArgs.Empty);
            Check(runtime.iModelRole == 0 && !new Protect(p.PasswordFilename).RememberAdministrator && vp.iModelRole == 0, "actual logout clears saved state and visual role immediately");
            runtime.initStatus.bModelRoleCert = false; runtime.iModelRole = -1; Call(form, "SetBusinessControlsEnabled", false, "unlicensed");
            Check(!((ToolStripItem)Get(form, "menuManage_UserLogin")).Enabled && !((ToolStripItem)Get(form, "toolBt_RuntimeSet")).Enabled && ((ToolStripItem)Get(form, "menuManage_authorize")).Enabled, "unlicensed state only retains activation without business access");
            Set(form, "parametersLoaded", false); Set(vp, "mJM", null); jm.Shutdown();
        }
        using (var vp = new VC(false))
        {
            string invalid = Path.Combine(audit, "invalid.vpp"); File.WriteAllText(invalid, "not a serialized VPP");
            vp.ReLoadVisionControl(invalid);
            Check(vp.mInitError == 3 && vp.VppLoadError.Contains(invalid) && vp.VppLoadError.Contains("Exception"), "actual VPP loader preserves full deserialization exception and selected file path");
        }
    }
}
