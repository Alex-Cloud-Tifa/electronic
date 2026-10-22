using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Cognex.VisionPro;
using Cognex.VisionPro.Display;
using CommonCls;
using VC=VisionControl.VisionControl;
class DisplayChecks
{
    static int checks;
    static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string s){if(!ok)throw new Exception("FAIL display "+s);checks++;Console.WriteLine("PASS display "+s);}
    static CogDisplay Disp(VC vp,string name){return (CogDisplay)vp.GetType().GetField(name,F).GetValue(vp);}
    public static int Run(VC vp,ImgAcqFIFO acq,CUserParam cp)
    {
        using(var host=new Form{ShowInTaskbar=false,Opacity=0,Size=new Size(1280,900)})
        {
            vp.Dock=DockStyle.Fill;host.Controls.Add(vp);host.Show();Application.DoEvents();
            for(int j=0;j<2;j++)
            {
                vp.SetWorkstationDisplayMode(j);Application.DoEvents();
                var d=Disp(vp,j==0?"cogRDMainUser":"cogRDSub1");
                var im=acq.ci24ColorAcq[j];
                vp.GetType().GetMethod("DisplayImageByJobIndex",F).Invoke(vp,new object[]{j,im});
                d.StaticGraphics.Clear();d.InteractiveGraphics.Clear();d.Fit(false);
                double expected=d.Zoom;
                var far=new CogRectangleAffine();far.SelectedSpaceName="@";far.SetCenterLengthsRotationSkew(12000,190,1000,300,0,0);
                d.StaticGraphics.Add(far,"regression");Application.DoEvents();d.Fit(true);Application.DoEvents();
                Console.WriteLine("DISPLAY Job"+j+" native="+d.Image.Width+"x"+d.Image.Height+" control="+d.Size+" visible="+d.Visible+" handle="+d.IsHandleCreated+" expected="+expected+" withGraphics="+d.Zoom);
                Check(d.Zoom<expected,"old Fit(true) reproduces image shrink Job"+j);
                cp.p_VPPRTP.bDeepInfer=false;cp.p_VPPRTP.bVisionInfer=true;vp.DirectShowImage(j);
                Check(Math.Abs(d.Zoom-expected)<0.000001,"length detection fits only raw image Job"+j);
                cp.p_VPPRTP.bVisionInfer=false;vp.DirectShowImage(j);
                Check(Math.Abs(d.Zoom-expected)<0.000001,"defect and length mode keep same image zoom Job"+j);
                Check(d.Image.Width==3072 && d.Image.Height==2048,"display keeps native pixel dimensions Job"+j);
                cp.p_VPPRTP.bVisionInfer=true;
            }
            host.Hide();host.Controls.Remove(vp);
        }
        return checks;
    }
}
