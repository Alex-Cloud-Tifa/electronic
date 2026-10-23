using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Cognex.VisionPro;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.ImageProcessing;
class RealFrameGpuProbe {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool SetDllDirectory(string p);
    [DllImport("model_infer.dll")]static extern void InitModel(string t,string m,string p,string c,bool gpu,int id,ref byte o);
    [DllImport("model_infer.dll")]static extern int Det_ModelPredict(byte[] b,int w,int h,int channels,IntPtr o,int[] count,ref byte label);
    [DllImport("model_infer.dll")]static extern void DestructModel();
    static int Main(string[] a){
        Directory.SetCurrentDirectory(a[0]);SetDllDirectory(a[0]);
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{var p=Path.Combine(a[0],new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
        try{return Run(a);}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static int Run(string[] a){
        var m=Path.Combine(a[0],"Assets","Models","Default","inference_model");var type=new byte[16];
        var output=Marshal.AllocHGlobal(24*10000);var labels=new byte[1024*1024];bool init=false;
        var jm=(CogJobManager)CogSerializer.LoadObjectFromFile(Path.Combine(a[0],"VPP","LD.vpp"));
        try{
            InitModel("paddlex",Path.Combine(m,"model.pdmodel"),Path.Combine(m,"model.pdiparams"),Path.Combine(m,"model.yml"),true,0,ref type[0]);init=true;
            for(int j=0;j<2;j++){
                var group=(CogToolGroup)jm.Job(j).VisionTool;
                var image=(CogImage24PlanarColor)((CogIPOneImageTool)group.Tools["CogIPOneImageToolInfo"]).InputImage;
                using(var source=image.ToBitmap())using(var bitmap=new Bitmap(source.Width,source.Height,PixelFormat.Format24bppRgb)){
                    using(var g=Graphics.FromImage(bitmap)){g.DrawImageUnscaled(source,0,0);}
                    var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
                    var bytes=new byte[bitmap.Width*bitmap.Height*3];
                    try{for(int row=0;row<bitmap.Height;row++)Marshal.Copy(IntPtr.Add(data.Scan0,row*data.Stride),bytes,row*bitmap.Width*3,bitmap.Width*3);}finally{bitmap.UnlockBits(data);}
                    for(int repeat=0;repeat<2;repeat++){
                        var count=new int[1];var watch=Stopwatch.StartNew();int ret=Det_ModelPredict(bytes,bitmap.Width,bitmap.Height,3,output,count,ref labels[0]);
                        Console.WriteLine("REAL_FRAME Job"+j+" repeat="+repeat+" size="+bitmap.Width+"x"+bitmap.Height+" ret="+ret+" boxes="+count[0]+" elapsedMs="+watch.ElapsedMilliseconds);
                        if(ret!=0)throw new Exception("Real frame inference failed");
                    }
                }
            }
            File.WriteAllLines(a[1],Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Select(x=>x.FileName).OrderBy(x=>x));return 0;
        }finally{jm.Shutdown();if(init)DestructModel();Marshal.FreeHGlobal(output);}
    }
}
