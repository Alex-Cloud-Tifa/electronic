using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.ImageProcessing;
using CommonCls;
using VC=VisionControl.VisionControl;
class PackageProbe {
    [STAThread] static int Main(string[] args) {
        string app=args[0], audit=args[1];
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=> { string f=Path.Combine(app,new AssemblyName(e.Name).Name+".dll");return File.Exists(f)?Assembly.LoadFrom(f):null; };
        return Run(app,audit,args.Length>2?args[2]:Path.Combine(app,"VPP","LD.vpp"));
    }
    static int Run(string app,string audit,string file) {
        try {
            RuntimeLog.Configure(audit);
            foreach(string name in new[]{"电极帽缺陷检测.exe","xbVP_Control.dll","CommonCls.dll","Cognex.VisionPro.Core.dll","Cognex.VisionPro.QuickBuild.Core.dll"})
                Console.WriteLine("ASSEMBLY "+name+" "+AssemblyName.GetAssemblyName(Path.Combine(app,name)).Version);
            Console.WriteLine("VPP path="+file);
            var jm=(CogJobManager)CogSerializer.LoadObjectFromFile(file);
            using(var vp=new VC()) {
                var cup=new CUserParam();var acq=new ImgAcqFIFO();
                cup.p_VPPRTP.bVisionInfer=true;cup.p_VPPRTP.bDeepInfer=false;cup.p_VPPRTP.bAcqFromCam=false;
                cup.p_RTSP.bUpdateImage=false;
                vp._cup=cup;acq._cup=cup;vp.SetAcqFIFO(acq);
                typeof(VC).GetField("mJM",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(vp,jm);
                Console.WriteLine("VPP deserialized; jobs="+jm.JobCount);
                for(int job=0;job<2;job++) {
                    cup.p_CD.bListProcess[job]=true;cup.p_CD.camInd[job]=job;cup.p_Cam[job].iMonoType=1;
                    var group=(CogToolGroup)jm.Job(job).VisionTool;
                    acq.ci24ColorAcq[job]=(CogImage24PlanarColor)((CogIPOneImageTool)group.Tools["CogIPOneImageToolInfo"]).InputImage;
                    VC.LengthMeasurementResult measurement;string error;
                    bool valid=vp.TryMeasureCurrentLength(job,out measurement,out error);
                    Console.WriteLine("Job"+job+" saved-frame measurement="+valid+" "+(valid?measurement.ToString():error));
                    if(!valid) throw new Exception("Packaged VPP saved-frame measurement failed");
                }
                jm.Shutdown();typeof(VC).GetField("mJM",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(vp,null);
            }
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a=>a.GetName().Name.StartsWith("Cognex")))
                Console.WriteLine("LOADED "+assembly.FullName+" "+assembly.Location);
            RuntimeLog.Shutdown(1500);return 0;
        }catch(Exception e){Console.Error.WriteLine(e);RuntimeLog.Shutdown(1500);return 1;}
    }
}
