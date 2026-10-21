using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Threading;
using Cognex.VisionPro;
using Cognex.VisionPro.PMAlign;
using Cognex.VisionPro.Caliper;
using Cognex.VisionPro.ToolGroup;
using Cognex.VisionPro.QuickBuild;
using Cognex.VisionPro.ImageProcessing;
using CommonCls;
using VC = VisionControl.VisionControl;

class CalibrationAndChecks
{
    static string audit, build;
    static int checks;
    static readonly BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object o, string n, object v) { o.GetType().GetField(n, F).SetValue(o, v); }
    static object Get(object o, string n) { return o.GetType().GetField(n, F).GetValue(o); }
    static void Check(bool ok, string name) { if (!ok) throw new Exception("FAIL " + name); checks++; Console.WriteLine("PASS " + name); }
    static CogToolGroup Group(CogJobManager jm, int j) { return (CogToolGroup)jm.Job(j).VisionTool; }
    static CogCaliperTool Edge(CogToolGroup g, int e) { return (CogCaliperTool)g.Tools["CogCaliperTool" + e]; }
    static void Region(CogCaliperTool c, double x, double y, double w, double h)
    {
        c.Region.SetCenterLengthsRotationSkew(x, y, w, h, 0, 0);
    }
    static void SaveCalibrationImage(CogToolGroup group, int job, CogImage24PlanarColor raw)
    {
        using(var bitmap=raw.ToBitmap())
        using(var graphics=Graphics.FromImage(bitmap))
        using(var pen=new Pen(Color.Lime,5))
        using(var font=new Font("Microsoft YaHei",28))
        {
            for(int edge=1;edge<=2;edge++) {
                var tool=Edge(group,edge);var r=tool.Region;var tf=tool.InputImage.GetTransform("#",r.SelectedSpaceName);
                double[,] corners={{r.CornerOriginX,r.CornerOriginY},{r.CornerXX,r.CornerXY},{r.CornerOppositeX,r.CornerOppositeY},{r.CornerYX,r.CornerYY}};
                var pts=new PointF[4];
                for(int i=0;i<4;i++){double x,y;tf.MapPoint(corners[i,0],corners[i,1],out x,out y);pts[i]=new PointF((float)x,(float)y);}
                graphics.DrawPolygon(pen,pts);
                double ex,ey;tf.MapPoint(tool.Results[0].Edge0.PositionX,tool.Results[0].Edge0.PositionY,out ex,out ey);
                graphics.DrawLine(pen,(float)ex-25,(float)ey,(float)ex+25,(float)ey);
                graphics.DrawLine(pen,(float)ex,(float)ey-25,(float)ex,(float)ey+25);
                graphics.DrawString("边缘"+edge,font,Brushes.Red,pts[0].X,pts[0].Y-50);
            }
            bitmap.Save(Path.Combine(audit,job==0?"A_现场帧校准检查.png":"B_现场帧校准检查.png"));
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        audit = args[0]; build = args.Length > 1 ? args[1] : Path.Combine(audit, "build");
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            string n = new AssemblyName(e.Name).Name + ".dll";
            string p = Path.Combine(build, n);
            if (!File.Exists(p)) p = Path.Combine(@"E:\jieyawenjian\VB_Det\bin", n);
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        try { Run(); Console.WriteLine("CHECKS=" + checks); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static void Run()
    {
        const string source = @"E:\VB_Det_PACK\20261021_LengthMeasure_RC01\05_Workspace\LD.vpp";
        var jm = (CogJobManager)CogSerializer.LoadObjectFromFile(source);
        var vp = new VC(); var cup = new CUserParam(); var acq = new ImgAcqFIFO();
        cup.p_VPPRTP.bVisionInfer = true; cup.p_VPPRTP.bDeepInfer = false; cup.p_VPPRTP.bAcqFromCam = false;
        cup.p_RTSP.bUpdateImage = false;
        vp._cup = cup; acq._cup = cup; vp.SetAcqFIFO(acq); Set(vp, "mJM", jm);
        Set(vp, "mMinimumGuiPeriodTimer", new Timer(o => {}, null, Timeout.Infinite, Timeout.Infinite));
        Set(vp, "mMaximumGuiPeriodTimer", new Timer(o => {}, null, Timeout.Infinite, Timeout.Infinite));
        try
        {
            for (int j = 0; j < 2; j++) {
                cup.p_CD.camInd[j] = j; cup.p_CD.bListProcess[j] = true; cup.p_Cam[j].iMonoType = 1;
                acq.ci24ColorAcq[j] = (CogImage24PlanarColor)((CogIPOneImageTool)Group(jm,j).Tools["CogIPOneImageToolInfo"]).InputImage;
                Check(acq.ci24ColorAcq[j].Width == 3072 && acq.ci24ColorAcq[j].Height == 2048, "saved actual camera dimensions Job" + j);
            }
            VC.LengthMeasurementResult m; string err;
            Check(!vp.TryMeasureCurrentLength(0, out m, out err) && err.Contains("CogCaliperTool2"), "original A frame reproduces caliper2 failure");
            Check(!vp.TryMeasureCurrentLength(1, out m, out err) && err.Contains("边缘1未找到"), "original B frame reproduces missing edge1");

            // 仅校准副本：A使用本轮原图像素坐标重新训练，保留真实像素朝向。
            var a = Group(jm,0); var p = (CogPMAlignTool)a.Tools["CogPMAlignTool1"];
            p.Pattern.TrainImage = p.InputImage;
            var train = new CogRectangleAffine();
            train.SetCenterLengthsRotationSkew(2180, 900, 1250, 1250, 0, 0);
            train.SelectedSpaceName = "@"; train.Interactive = true; train.GraphicDOFEnable = CogRectangleAffineDOFConstants.All;
            p.Pattern.TrainRegion = train;
            p.Pattern.Origin = new CogTransform2DLinear();
            p.Pattern.Origin.TranslationX = 2150; p.Pattern.Origin.TranslationY = 930;
            p.Pattern.Train();
            Region(Edge(a,1), -450, 0, 400, 150);
            Region(Edge(a,2), 700, -430, 350, 150);
            var b = Group(jm,1);
            Region(Edge(b,1), Edge(b,1).Region.CenterX, -380, Edge(b,1).Region.SideXLength, 150);
            for (int j=0;j<2;j++) {
                bool valid = vp.TryMeasureCurrentLength(j,out m,out err);
                Console.WriteLine("CALIBRATED Job"+j+" "+(valid?m.ToString():err));
                Check(valid,"calibrated recorded camera frame Job"+j);
                vp.ShowCurrentLengthMeasurement(j,m);
                Console.WriteLine(vp.GetLengthCalibrationDetails(j));
                SaveCalibrationImage(Group(jm,j),j,acq.ci24ColorAcq[j]);
            }
            string candidate = Path.Combine(audit,"LD_现场帧校准候选.vpp");
            CogSerializer.SaveObjectToFile(jm,candidate);
            Check(File.Exists(candidate), "independent candidate saved; source never saved");

            // 单边测试不得受另一边失败、长度阈值和未应用UI值影响。
            string detail;
            double threshold=Convert.ToDouble(a.GetScriptTerminalData("lenTh"));
            Edge(a,2).RunParams.ContrastThreshold=255;
            Edge(a,2).Run(); var otherResults=Edge(a,2).Results;
            Check(vp.TryTestCurrentLengthEdge(0,1,out detail,out err),"edge1 test succeeds while edge2 has no result");
            Check(ReferenceEquals(otherResults,Edge(a,2).Results),"edge1 test does not run edge2");
            Check(Convert.ToDouble(a.GetScriptTerminalData("lenTh"))==threshold,"edge test never writes length threshold");
            Check(!vp.TryTestCurrentLengthEdge(0,2,out detail,out err) && err.Contains("边缘2未找到"),"selected edge2 failure is reported");
            Check(detail.Contains("边缘2") && !detail.Contains("System."),"edge failure supplies short UI reason and full file exception");
            Edge(a,2).RunParams.ContrastThreshold=2;
            double oldX=Edge(a,2).Region.CenterX;
            Edge(a,2).Region.CenterX=10000;
            Check(!vp.TryTestCurrentLengthEdge(0,2,out detail,out err) && err.Contains("超出本帧3072×2048"),"out of image reports actual frame and bounds");
            Edge(a,2).Region.CenterX=oldX;
            Check(!vp.TryTestCurrentLengthEdge(-1,1,out detail,out err),"all job index rejected");
            Check(!vp.TryTestCurrentLengthEdge(0,3,out detail,out err),"reserved edge rejected");

            Set(vp,"mLoadedVppFilename",Path.Combine(audit,"ui-save-test.vpp"));
            File.Copy(candidate,vp.LoadedVppFilename,true);
            checks+=ParamUiChecks.Run(vp,cup);
            checks+=DisplayChecks.Run(vp,acq,cup);
            var pmaBefore=p.Results;
            vp.ExtraTrainImage(0,false,false);
            Check(ReferenceEquals(p.Pattern.TrainImage,p.InputImage),"color camera training uses the exact production PMA input");
            Check(ReferenceEquals(pmaBefore,p.Results),"extract training image does not require rerunning PMA");
            Check(p.Pattern.TrainImage.Width==3072 && p.Pattern.TrainImage.Height==2048,"training keeps original frame dimensions");
        }
        finally { jm.Shutdown(); vp.Dispose(); }
    }
}
