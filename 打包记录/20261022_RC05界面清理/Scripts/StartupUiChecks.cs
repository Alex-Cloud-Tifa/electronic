using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using CommonCls;
class StartupUiChecks {
    delegate bool WindowCallback(IntPtr window,IntPtr data);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread,WindowCallback callback,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr wparam,IntPtr lparam);
    static string build,audit; static Type type; static int checks;
    static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Get(object o,string name) { return o.GetType().GetField(name,Flags).GetValue(o); }
    static void Set(object o,string name,object value) { o.GetType().GetField(name,Flags).SetValue(o,value); }
    static object Call(object o,string name,params object[] args) {
        var method=o.GetType().GetMethods(Flags).Single(m=>m.Name==name && m.GetParameters().Length==args.Length);
        try { return method.Invoke(o,args); } catch(TargetInvocationException e) { throw e.InnerException; }
    }
    static void Check(bool ok,string name) { if(!ok)throw new Exception("FAIL "+name);checks++;Console.WriteLine("PASS "+name); }
    [STAThread] static int Main(string[] args) {
        build=Path.GetFullPath(args[0]);audit=Path.GetFullPath(args[1]);
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=> { var p=Path.Combine(build,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null; };
        try { Run();Console.WriteLine("CHECKS="+checks);return 0; }catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }
    static void Run() {
        RuntimeLog.Configure(Path.Combine(audit,"Logs"));
        Application.EnableVisualStyles();
        type=Assembly.LoadFrom(Path.Combine(build,"电极帽缺陷检测.exe")).GetType("VisionApplication.FrmMainUI",true);
        using(var form=(Form)Activator.CreateInstance(type)) {
            // The actual constructor now builds only the current UI, before reading authorization or parameters.
            Check(!(bool)Get(form,"parametersLoaded"),"actual constructor does not load machine parameters");
            Check(Get(form,"mPasswordFile")==null,"actual constructor does not read authorization");
            Check(((Array)Get(form,"pmaV2")).Length==2,"both PMA tool slots retained");
            var tabs=(TabControl)Get(form,"tabControl1");
            Check(string.Join(",",tabs.TabPages.Cast<TabPage>().Select(p=>p.Name))=="tabPageCam,tabPageFindLine","only current parameter pages are constructed");
            foreach(var name in File.ReadAllLines(Path.Combine(audit,"remove-control-names.txt")))
                Check(type.GetField(name,Flags)==null,"legacy field absent: "+name);
            var vp=Get(form,"vpWin");
            Check(vp!=null && Get(vp,"mJM")==null,"display shell has no VPP manager");
            var runtime=(RunTimeStatus)Get(form,"rts");
            var one=(Button)Get(form,"btFunRunOneTime");
            var registration=(ToolStripMenuItem)Get(form,"menuManage_authorize");
            foreach(var state in new[]{"unlicensed","expired","first-password-cancelled","model-init-failed"}) {
                runtime.initStatus.bModelRoleCert=state!="unlicensed";
                runtime.iModelRole=state=="expired"?-2:state=="model-init-failed"?0:-1;
                Set(form,"businessInitialized",false);
                Call(form,"SetBusinessControlsEnabled",false,state);
                Check(!one.Enabled && !tabs.Enabled && registration.Enabled,state+" shows disabled business controls and reachable registration");
                Check(!(bool)Call(form,"EnsureBusinessReady","test "+state),state+" business guard rejects execution");
                Call(form,"btFun_Click",null,EventArgs.Empty);
                Call(form,"InitSerial");
                Check(!(bool)Call(form,"TryConnectCameras","software authorization test"),state+" rejects camera entry before enumeration");
                var task=(Task)Call(form,"RunOneTimeForFace",0,true);task.GetAwaiter().GetResult();
                Check(Get(vp,"mJM")==null,state+" entries leave VPP unloaded");
            }
            // Date verification reads/writes only an isolated Protect fixture.
            string fixture=Path.Combine(audit,"authorization-fixture-"+Guid.NewGuid().ToString("N")+".txt");
            var protect=Protect.LoadOrCreate(fixture);
            protect.SetDate(DateType.LastLog,DateTime.Now.AddDays(-2));
            protect.SetDate(DateType.DeadLine,DateTime.Now.AddDays(-1));
            protect.WritePasswordFile();Set(form,"mPasswordFile",protect);
            Call(form,"DateVerify",0);
            Check(runtime.iModelRole==-2,"actual expired-date validator uses isolated fixture");
            protect.SetDate(DateType.LastLog,DateTime.Now.AddMinutes(-5));
            protect.SetDate(DateType.DeadLine,DateTime.Now.AddDays(30));protect.WritePasswordFile();
            Call(form,"DateVerify",0);Check(runtime.iModelRole==0,"actual valid-date validator uses isolated fixture");
            byte[] beforeCancel=File.ReadAllBytes(fixture);
            bool passwordDialogCancelled=false;int ticks=0;
            uint testThread=GetCurrentThreadId();
            using(var timer=new System.Windows.Forms.Timer { Interval=100 }) {
                timer.Tick+=(sender,eventArgs)=> {
                    if(++ticks>100) { Console.Error.WriteLine("Password dialog cancellation timed out");Environment.Exit(3); }
                    EnumThreadWindows(testThread,(window,data)=> {
                        var cls=new StringBuilder(128);GetClassName(window,cls,cls.Capacity);
                        if(cls.ToString()=="#32770") {
                            var title=new StringBuilder(256);GetWindowText(window,title,title.Capacity);
                            Console.WriteLine("Isolated prompt="+title);
                            PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero);
                        }
                        return true;
                    },IntPtr.Zero);
                    IntPtr prompt=FindWindow("#32770","首次设置");uint process;
                    if(prompt!=IntPtr.Zero) {
                        GetWindowThreadProcessId(prompt,out process);
                        if(process==(uint)Process.GetCurrentProcess().Id)PostMessage(prompt,0x111,new IntPtr(1),IntPtr.Zero);
                    }
                    foreach(Form dialog in Application.OpenForms.Cast<Form>().ToArray())
                        if(dialog.GetType().Name=="FormSetPasswords") {
                            passwordDialogCancelled=true;dialog.DialogResult=DialogResult.Cancel;dialog.Close();
                        }
                };
                timer.Start();
                Check(!(bool)Call(form,"EnsureInitialPasswords") && passwordDialogCancelled && runtime.iModelRole==-1,
                    "actual first-password dialog cancellation rejects initialization");
                timer.Stop();
            }
            Check(File.ReadAllBytes(fixture).SequenceEqual(beforeCancel),"password cancellation preserves the isolated authorization fixture");
            foreach(CommonCls.AccessLevel level in Enum.GetValues(typeof(CommonCls.AccessLevel)))
                protect.SetPasswordForAccessLevel(level,"RC05-test-only-"+level);
            protect.WritePasswordFile();runtime.iModelRole=0;
            Check((bool)Call(form,"EnsureInitialPasswords"),"configured isolated passwords pass without a dialog");
            runtime.initStatus.bModelRoleCert=true;Set(form,"parametersLoaded",true);Set(form,"businessInitialized",true);
            Call(form,"SetBusinessControlsEnabled",true,"");
            Check(one.Enabled && tabs.Enabled,"initialized authorized state restores current controls");
            Check(!((Control)Get(form,"nudSharp")).Enabled,"retired camera setting stays disabled after unlock");
            Set(form,"parametersLoaded",false);Set(form,"businessInitialized",false);
            Call(form,"SetBusinessControlsEnabled",false,"未授权，请通过管理菜单进行软件授权。");
            form.Load-=(EventHandler)Delegate.CreateDelegate(typeof(EventHandler),form,type.GetMethod("FrmMainUI_Load",Flags));
            form.FormClosing-=(FormClosingEventHandler)Delegate.CreateDelegate(typeof(FormClosingEventHandler),form,type.GetMethod("FrmMainUI_FormClosing",Flags));
            form.Size=new Size(1500,950);form.ShowInTaskbar=false;form.Show();Application.DoEvents();
            using(var bitmap=new Bitmap(form.Width,form.Height)) {
                form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                bitmap.Save(Path.Combine(audit,"RC05-unlicensed-ui.png"));
            }
            Check(Get(vp,"mJM")==null,"rendering the complete current UI does not load VPP");
        }
        RuntimeLog.Shutdown(1500);
    }
}
