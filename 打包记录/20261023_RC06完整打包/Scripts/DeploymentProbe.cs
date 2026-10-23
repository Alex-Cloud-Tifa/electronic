using System;
using System.IO;
using System.Reflection;
using CommonCls;
using Newtonsoft.Json;
using VC=VisionControl.VisionControl;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.ImageProcessing;
class DeploymentProbe {
    [STAThread] static int Main(string[] a) {
        try {
            if(a[0]=="config") {
                var p=JsonConvert.DeserializeObject<CUserParam>(File.ReadAllText(a[1]));
                if(p==null)throw new InvalidDataException("Empty parameters");
                ApplicationPaths.Normalize(p);
                if(!File.Exists(p.p_Paf.strVPPFilePath)||!Directory.Exists(p.p_DL.modelPath))throw new FileNotFoundException("VPP or model path unavailable");
                Console.WriteLine("CONFIG VALID VPP="+p.p_Paf.strVPPFilePath+" MODEL="+p.p_DL.modelPath);return 0;
            }
            string file=a[1];RuntimeLog.Configure(a[2]);
            var jm=(CogJobManager)CogSerializer.LoadObjectFromFile(file);
            try {
                if(jm.JobCount!=2)throw new InvalidDataException("Expected two jobs");
                using(var vp=new VC(false)) {
                    var p=new CUserParam();var acq=new ImgAcqFIFO();
                    p.p_VPPRTP.bVisionInfer=true;p.p_VPPRTP.bDeepInfer=false;p.p_VPPRTP.bAcqFromCam=false;p.p_RTSP.bUpdateImage=false;
                    vp._cup=p;acq._cup=p;vp.SetAcqFIFO(acq);
                    var f=typeof(VC).GetField("mJM",BindingFlags.Instance|BindingFlags.NonPublic);f.SetValue(vp,jm);
                    try {
                        for(int j=0;j<2;j++) {
                            p.p_CD.bListProcess[j]=true;p.p_CD.camInd[j]=j;p.p_Cam[j].iMonoType=1;
                            var g=(CogToolGroup)jm.Job(j).VisionTool;
                            acq.ci24ColorAcq[j]=(CogImage24PlanarColor)((CogIPOneImageTool)g.Tools["CogIPOneImageToolInfo"]).InputImage;
                            VC.LengthMeasurementResult m;string e;
                            if(!vp.TryMeasureCurrentLength(j,out m,out e))throw new Exception("Job"+j+": "+e);
                            Console.WriteLine("Job"+j+" "+m);
                        }
                    } finally {f.SetValue(vp,null);}
                }
                Console.WriteLine("VPP PASS "+file);
            }finally {jm.Shutdown();RuntimeLog.Shutdown(1500);}
            foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()) {
                if(asm.GetName().Name.StartsWith("Cognex"))Console.WriteLine("LOADED "+asm.FullName+" "+asm.Location);
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
