using System;
using System.IO;
using System.Reflection;
using CommonCls;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using VC=VisionControl.VisionControl;
class SaveRoundtrip {
    [STAThread]static int Main(string[] a){
        string app=a[0],audit=a[1];
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{string f=Path.Combine(app,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null;};
        try{return Run(app,audit);}catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{Shutdown();}
    }
    static void Shutdown(){RuntimeLog.Shutdown(1500);}
    static int Run(string app,string audit){
        Directory.CreateDirectory(audit);RuntimeLog.Configure(Path.Combine(audit,"Logs"));
        string file=Path.Combine(audit,"save-copy.vpp");File.Copy(Path.Combine(app,"VPP","LD.vpp"),file,false);
        var jm=(CogJobManager)CogSerializer.LoadObjectFromFile(file);
        var field=typeof(VC).GetField("mJM",BindingFlags.Instance|BindingFlags.NonPublic);
        double expected=0;
        try{using(var vp=new VC(false)){
            var cup=new CUserParam();cup.p_CD.bListProcess[0]=cup.p_CD.bListProcess[1]=true;cup.p_VPPRTP.bVisionInfer=true;vp._cup=cup;field.SetValue(vp,jm);
            typeof(VC).GetField("mLoadedVppFilename",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(vp,file);
            try{
                for(int j=0;j<2;j++)for(int side=0;side<2;side++){
                    var p=new calipFindLineParam();if(!vp.GetCLPParam(ref p,j,1,side==0))throw new Exception("Parameter read failed");
                    if(j==0){p.dRes1+=1;expected=p.dRes1;}
                    if(!vp.SetCLPParam(p,j,1,side==0))throw new Exception("Parameter write/readback failed");
                    Console.WriteLine("PASS Get/Set/readback Job"+j+" side"+side);
                }
                if(vp.SaveVPP()!=0)throw new Exception(vp.LastVppSaveError);
                if(!File.Exists(file+".bak"))throw new Exception("Missing VPP backup");
                Console.WriteLine("PASS actual SaveVPP atomic replacement and backup");
                File.SetAttributes(file,File.GetAttributes(file)|FileAttributes.ReadOnly);
                if(vp.SaveVPP()==0||String.IsNullOrEmpty(vp.LastVppSaveError))throw new Exception("Read-only VPP falsely reported success");
                File.SetAttributes(file,File.GetAttributes(file)&~FileAttributes.ReadOnly);
                Console.WriteLine("PASS read-only save rejected with complete error");
            }finally{field.SetValue(vp,null);}
        }}finally{jm.Shutdown();}
        var loaded=(CogJobManager)CogSerializer.LoadObjectFromFile(file);
        try{
            if(Convert.ToDouble(((CogToolGroup)loaded.Job(0).VisionTool).GetScriptTerminalData("lenTh"))!=expected)throw new Exception("Saved threshold not persisted");
            Console.WriteLine("PASS real saved VPP reload preserves changed length threshold");
        }finally{loaded.Shutdown();}
        return 0;
    }
}
