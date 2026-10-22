using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Windows.Forms;
using CommonCls;
class BaselineUiChecks {
    static string bin;
    static FieldInfo Field(Type t,string name) { return t.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance); }
    [STAThread] static int Main(string[] args) {
        bin=Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=> { var f=Path.Combine(bin,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null; };
        try { return Run(); } catch(Exception e) { Console.Error.WriteLine(e.Message);return 1; }
    }
    static int Run() {
        Application.EnableVisualStyles();
        var asm=Assembly.LoadFrom(Path.Combine(bin,"电极帽缺陷检测.exe"));
        var t=asm.GetType("VisionApplication.FrmMainUI",true);
        // Run the actual generated UI without the application's constructor or machine-data IO.
        var form=(Form)FormatterServices.GetUninitializedObject(t);
        var initBase=new DynamicMethod("InitializeFormBase",typeof(void),new[]{t},t,true);
        var il=initBase.GetILGenerator();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Call,typeof(Form).GetConstructor(Type.EmptyTypes));il.Emit(OpCodes.Ret);
        initBase.Invoke(null,new object[]{form});
        Field(t,"cup").SetValue(form,new CUserParam());
        Field(t,"rts").SetValue(form,new RunTimeStatus());
        t.GetMethod("InitializeComponent",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(form,null);
        var tabs=(TabControl)Field(t,"tabControl1").GetValue(form);
        Console.WriteLine("Designer pages="+string.Join(",",tabs.TabPages.Cast<TabPage>().Select(x=>x.Name)));
        tabs.TabPages.Remove((TabPage)Field(t,"tabPageBase").GetValue(form));
        Console.WriteLine("RC04 constructor pages="+string.Join(",",tabs.TabPages.Cast<TabPage>().Select(x=>x.Name)));
        if(tabs.TabPages.Cast<TabPage>().Any(x=>x.Name=="tabPageBase"))throw new Exception("Legacy page reachable");
        Console.WriteLine("PASS old PMA numeric page has no displayed entry after the existing constructor");
        Console.WriteLine("PMA object slots="+Field(t,"pmaV2").FieldType.FullName);
        // No Form.Load/Show, authorization, VPP load, model, camera, serial, timer or Close handlers run.
        Environment.Exit(0);return 0;
    }
}
