from pathlib import Path

audit = Path(__file__).resolve().parent.parent
root = audit.parent.parent

def extract(path, signature):
    source = (root / path).read_text(encoding="utf-8-sig")
    start = source.index("        " + signature)
    end = source.index("\n        }", start) + len("\n        }")
    return source[start:end]

ext = "VisionApplication/FrmMainUIExtention.cs"
ui = "VisionApplication/FrmMainUI.cs"
acq = "CommonCls/AcqFIFO.cs"
vision = "VisionControl/VisionControlExtention.cs"
host_methods = [
    "private sealed class SingleRunLight", "private bool RejectLightChangeDuringSingleRun()",
    "private Dictionary<int, SingleRunLight> PrepareSingleRunLights(IList<int> jobs)",
    "private bool BeginSingleRunLight(int job, Dictionary<int, SingleRunLight> lights)",
    "private bool WaitSingleRunLightReady(SingleRunLight light)",
    "private void CompleteSingleRunLight(int job, Dictionary<int, SingleRunLight> lights)",
    "private void CloseSingleRunLight(SingleRunLight light)",
    "private void CloseSingleRunLights(Dictionary<int, SingleRunLight> lights)",
    "private void RefreshSingleRunLightUI()", "private int ResolveLightControllerSlot(int jobIndex, out string failureReason)",
    "private int GetSharedLightControllerSlot(int slot)", "private SerialPort GetLightPortForJob(int jobIndex)",
    "private int[] GetLightValuesStorage(int controllerSlot)",
    "private bool TryGetLightValuesForController(int controllerSlot, out int ch1, out int ch2, out int ch3, out int ch4)",
    "private bool SendAllChannelsCommand(int jobIndex, int ch1, int ch2, int ch3, int ch4, string target)",
]

prefix = r'''using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Reflection;
static class Trace { public static List<string> Items = new List<string>(); }
class SerialPort {
    public bool IsOpen=true; public string PortName; public bool FailOn,FailOff;
    public bool QueueStuck, QueueThrows; public int QueuePolls, DrainPolls;
    public int BytesToWrite { get { QueuePolls++; if(QueueThrows)throw new Exception("queue query failure"); if(QueueStuck)return 10; return QueuePolls<=DrainPolls?10:0; } }
    public void Write(string command) {
        bool off=command=="S000T000T000T000TC#";
        Trace.Items.Add(PortName+":"+(off?"OFF":"ON"));
        if(off?FailOff:FailOn) throw new InvalidOperationException("simulated write failure");
    }
}
class Params {
    public class Cam { public int iMonoType=1; }
    public Cam[] p_Cam={new Cam(),new Cam()};
    public class SD { public bool[] bUsed={true,true,false,false}; }
    public class LS { public int[] indent={255,173,173,173,173,255}; }
    public class CD { public bool[] bListProcess={true,true}; public int[] camInd={0,1}; }
    public class VP { public bool bAcqFromCam=true,bVisionInfer,bDeepInfer=true; }
    public class RT { public int runTimeOut=30; }
    public SD p_SD=new SD(); public LS p_LS=new LS(); public LS[] p_LS2={new LS(),new LS()};
    public CD p_CD=new CD(); public VP p_VPPRTP=new VP(); public RT p_RTSP=new RT();
}
class Result { public bool bLocated,bOk=true; }
class Oper { public int iEventStatus; public string strOperEvent,strFailReason; }
enum FlatStyle { Popup }
class Button { public bool InvokeRequired=false; public FlatStyle FlatStyle; public void Invoke(Action a){a();} }
static class RuntimeLog { public static void Camera(string op,int status,string detail){Trace.Items.Add(op+":"+detail);} }
class MyCamera {
    public const int MV_OK=0;
    public struct MVCC_ENUMVALUE { public uint nCurValue; }
    public struct MV_FRAME_OUT_INFO_EX { public uint nFrameLen,nFrameNum,nDevTimeStampHigh,nDevTimeStampLow; public long nHostTimeStamp; public float fExposureTime; }
    public struct MV_FRAME_OUT { public IntPtr pBufAddr; public MV_FRAME_OUT_INFO_EX stFrameInfo; }
    public int ClearResult,GetFailureAt,FreeFailureAt,EnumResult; public uint TriggerMode;
    public int Gets,Frees; public bool Empty;
    public int MV_CC_GetEnumValue_NET(string key,ref MVCC_ENUMVALUE value){value.nCurValue=TriggerMode;return EnumResult;}
    public int MV_CC_ClearImageBuffer_NET(){Trace.Items.Add("CLEAR");return ClearResult;}
    public int MV_CC_GetImageBuffer_NET(ref MV_FRAME_OUT frame,int timeout){Gets++;Trace.Items.Add("GET"+Gets);if(GetFailureAt==Gets)return -1;frame.pBufAddr=Empty?IntPtr.Zero:new IntPtr(1);frame.stFrameInfo.nFrameLen=10;frame.stFrameInfo.nFrameNum=(uint)Gets;return 0;}
    public int MV_CC_FreeImageBuffer_NET(ref MV_FRAME_OUT frame){Frees++;Trace.Items.Add("FREE"+Frees);return FreeFailureAt==Frees?-1:0;}
}
class Acquisition {
    public Params cup=new Params();
    public byte[][] bImgSrcData={Enumerable.Repeat((byte)90,12000).ToArray(),Enumerable.Repeat((byte)90,12000).ToArray()};
    readonly MyCamera.MV_FRAME_OUT_INFO_EX[] _lastAcquiredFrames=new MyCamera.MV_FRAME_OUT_INFO_EX[2];
    readonly uint[] _lightedFrameBarriers=new uint[2];
    public int DarkCandidates,CoreCalls,SaveCalls; public bool AlwaysDark,StaleCandidate;
    public MyCamera[] _cameras={new MyCamera(),new MyCamera()};
    const int maxCameraNum=2;
    readonly object[] _cameraFrameLocks={new object(),new object()};
    public int[] _previewOwners=new int[2]; public bool Grabbing=true,FailCore; public string strErrInfo; public object _ci8gAcq;
    bool IsCameraGrabbing(int index){return Grabbing;}
    void OnErrorOccurred(string error){Trace.Items.Add("ACQ-ERROR:"+error);}
    bool GrabOneFrameCogFormatCore(bool record,bool enabled,int job,int camera){
        CoreCalls++;Trace.Items.Add("ACCEPT:"+job);
        bImgSrcData[camera]=Enumerable.Repeat((byte)(AlwaysDark||CoreCalls<=DarkCandidates?0:90),12000).ToArray();
        _lastAcquiredFrames[camera].nFrameNum=StaleCandidate?_lightedFrameBarriers[camera]:_lightedFrameBarriers[camera]+1;
        if(record)SaveCogImage(job,camera);return !FailCore;
    }
    void SaveCogImage(int job,int camera){SaveCalls++;}
    public bool DarkTest(byte[] data,int channels){bImgSrcData[0]=data;cup.p_Cam[0].iMonoType=channels==1?0:1;double mean,lit;return IsNearBlackLightedFrame(0,out mean,out lit);}
    public int GrabOneFrameCogFromFileWithSrcData(int file,bool enabled,int job,int camera){Trace.Items.Add("FILE:"+job);return 0;}
'''
acq_methods = [
    "public bool GrabOneFrameCogFormat(bool bRecord, bool bListProcess,int wsInd, int iCamIndex)",
    "public bool GrabOneFrameCogFormat(bool bRecord, bool bListProcess, int wsInd, int iCamIndex,",
    "private bool PrepareLightedFrame(int jobIndex, int cameraIndex)",
    "private bool IsNearBlackLightedFrame(int cameraIndex, out double mean, out double brightFraction)",
]
runner = r'''}
namespace Cognex.VisionPro.Exceptions {
class CogNotStoppedException:Exception {}
class CogException:Exception {}
}
enum RunState { RunningContinuous,Stopped }
static class ResourceUtility { public static string GetString(string key){return key;} }
class Statistics { long next; public long Begin(int job,bool count){return ++next;} }
class Manager {
    Runner owner; public Manager(Runner r){owner=r;} public Manager Job(int job){current=job;return this;} int current;
    public void Run(){int job=current; Trace.Items.Add("VPP-START:"+job);
        if(owner.TimeoutJob==job)return;
        ThreadPool.QueueUserWorkItem(_=>{Thread.Sleep(8);Trace.Items.Add("VPP-END:"+job);owner._bRunOneTimeFinished[job]=2;});
    }
}
class Runner {
    public Params cup; public Acquisition acqFIFO=new Acquisition(); public bool bMainTaskFinished;
    public int[] _bRunOneTimeFinished=new int[2]; public Result[] _PMARes={new Result(),new Result()};
    public string[] strErrInfo=new string[2]; public int TimeoutJob=-1; public bool ThrowDeep;
    bool bRecord,SkipImageUpdateForCurrentRun; int iFileIndex; object ci8gAcq;
    Statistics detectionStatistics=new Statistics(); Manager mJM; RunState mCurrentRunState;
    Result[] pmaRes; public Runner(Params p){cup=p;pmaRes=_PMARes;mJM=new Manager(this);}
    bool TryBeginVppJobCompletion(int job){_bRunOneTimeFinished[job]=0;return true;}
    void AbortVppJobCompletion(int job){_bRunOneTimeFinished[job]=2;}
    void SetJobBusy(int job,bool busy){}
    void CompleteDetectionStatistics(int job,long token,bool success,bool ok){}
    public long GetDetectionRunToken(int job){return 1;}
    public void FailDetectionStatistics(int job,long token){Trace.Items.Add("TIMEOUT:"+job);}
    public bool IsVppJobResultValid(int job){return true;}
    void SetVPPImage(int job){}
    void DLInfer(int job){Trace.Items.Add("DEEP:"+job);if(ThrowDeep)throw new Exception("infer failure");}
    void DLInferOffLine(int job){Trace.Items.Add("DEEP-FILE:"+job);}
'''
host = r'''}
class Host {
    public Params cup=new Params(); public Runner vpWin; const int maxCameraNum=2,lightControllerSlotCount=3,lightChannelCount=4;
    public SerialPort[] sPortAll=new SerialPort[4]; public bool[,] lightOnStates=new bool[3,4];
    public int manualSingleRunActive=1,iJobIndex; public bool RejectIO,ThrowIO,Ready=true;
    public List<string> Logs=new List<string>(); Oper operLog=new Oper();
    class RTS { public int iIsRunning; } RTS rts=new RTS();
    Result[] pmaRes=new Result[2]; Button btFunRunOneTime=new Button();
    bool IsDisposed=false,Disposing=false,IsHandleCreated=true,InvokeRequired=false;
    void BeginInvoke(Action a){a();} void Invoke(Action a){a();}
    void RefreshSelectedCameraLightUI(){}
    void AddLog(){Logs.Add(operLog.strOperEvent+":"+operLog.strFailReason);if(operLog.strFailReason!=null&&operLog.strFailReason.Contains("SINGLE-READY"))Trace.Items.Add("READY");}
    bool EnsureBusinessReady(string text){return Ready;}
    bool TryBeginIOFeedbackRun(int job,bool single,out long token,out string reason){token=1;reason="rejected";return !RejectIO;}
    void WriteIOFeedbackLog(int status,string op,string text){}
    void AbortIOFeedbackCycle(int job,long token,string reason){Trace.Items.Add("ABORT:"+job);}
    void ExeIOOut(int job,long token){Trace.Items.Add("IO:"+job);if(ThrowIO)throw new Exception("IO failure");}
    void UpdateUIExeForJob(int job){}
    public Host(bool shared=true,bool vpp=false){
        var a=new SerialPort{PortName="A"};sPortAll[0]=a;sPortAll[1]=shared?a:new SerialPort{PortName="B"};
        cup.p_VPPRTP.bVisionInfer=vpp;cup.p_VPPRTP.bDeepInfer=!vpp;vpWin=new Runner(cup);
    }
    public void Run(bool sync){RunOneTimeThread(sync);}
    public bool RejectEdit(){return RejectLightChangeDuringSingleRun();}
'''
checks = r'''
}
static class Checks {
    static int count;
    static void Assert(bool condition,string name){if(!condition)throw new Exception("FAIL "+name+"\n"+string.Join(" | ",Trace.Items));count++;Console.WriteLine("PASS "+name);}
    static int At(string text){return Trace.Items.IndexOf(text);}
    static int Times(string text){return Trace.Items.Count(x=>x==text);}
    static void Reset(){Trace.Items.Clear();}
    public static void Main(){
        foreach(bool vpp in new[]{false,true})foreach(bool shared in new[]{false,true})foreach(int job in new[]{0,1,-1}){
            Reset();var h=new Host(shared,vpp);h.iJobIndex=job;h.Run(job<0);
            string name=(vpp?"VPP":"DEEP")+"/"+(shared?"SHARED":"SEPARATE")+"/"+job;
            int jobs=job<0?2:1;Assert(Times("CLEAR")==jobs,name+" fresh frames per selected job");
            Assert(Times("FREE2")==jobs,name+" transition buffers returned");
            Assert((job==1||Times("ACCEPT:0")==1)&&(job==0||Times("ACCEPT:1")==1),name+" selected jobs");
            Assert(h.manualSingleRunActive==0&&h.vpWin.bMainTaskFinished,name+" task released");
            string port=shared||job!=1?"A":"B";Assert(At(port+":ON")>=0&&At(port+":OFF")>At(port+":ON"),name+" ON before OFF");
            if(job<0&&shared)Assert(Times("A:ON")==1&&Times("A:OFF")==1&&At("A:OFF")>At(vpp?"VPP-END:1":"DEEP:1"),name+" shared stays on through both jobs");
            Assert(At("READY")>At(port+":ON")&&At("READY")<At("CLEAR"),name+" readiness before buffer clear and capture");
            if(job<0&&shared)Assert(Times("READY")==1,name+" shared controller settles once");
            if(job<0&&!shared)Assert(At("A:OFF")<At("B:ON"),name+" separate closes before next job");
            Assert(h.cup.p_LS.indent[1]==173&&h.cup.p_LS2[0].indent[1]==173,name+" presets preserved");
        }
        Reset();var playback=new Host();playback.cup.p_VPPRTP.bAcqFromCam=false;playback.sPortAll[0].IsOpen=false;playback.Run(true);
        Assert(Times("CLEAR")==0&&Times("A:ON")==0&&Times("FILE:0")==1&&Times("FILE:1")==1,"playback never touches light or camera");
        Reset();var closed=new Host();closed.sPortAll[0].IsOpen=false;closed.Run(true);Assert(Times("ACCEPT:0")==0&&closed.Logs.Any(x=>x.Contains("串口未打开")),"closed port prevents detection");
        Reset();var off=new Host();Array.Clear(off.cup.p_LS.indent,0,6);off.Run(false);Assert(Times("A:ON")==0&&off.Logs.Any(x=>x.Contains("非零预设亮度")),"zero presets rejected");
        Reset();var onFail=new Host();onFail.sPortAll[0].FailOn=true;onFail.Run(true);Assert(Times("ACCEPT:0")==0&&Times("A:OFF")>=1,"partial ON failure still closes");
        Reset();var vppOnFail=new Host(true,true);vppOnFail.sPortAll[0].FailOn=true;vppOnFail.Run(true);Assert(Times("ACCEPT:1")==0&&Times("A:ON")==1&&Times("A:OFF")>=1,"shared failed ON cannot masquerade as opened for B");
        Reset();var isolated=new Host(false,true);isolated.sPortAll[0].FailOn=true;isolated.Run(true);Assert(Times("ACCEPT:0")==0&&Times("ACCEPT:1")==1&&Times("B:OFF")==1,"VPP independent B survives A light failure");
        Reset();var offFail=new Host();offFail.sPortAll[0].FailOff=true;offFail.Run(false);Assert(offFail.lightOnStates[0,0]&&offFail.Logs.Any(x=>x.Contains("write-failed")),"OFF failure not reported as off state");
        Reset();var grabFail=new Host();grabFail.vpWin.acqFIFO.FailCore=true;grabFail.Run(false);Assert(Times("A:OFF")==1&&Times("DEEP:0")==0,"capture failure closes without inference");
        Reset();var inferFail=new Host();inferFail.vpWin.ThrowDeep=true;inferFail.Run(false);Assert(Times("A:OFF")==1,"inference exception closes");
        Reset();var timeout=new Host(true,true);timeout.vpWin.TimeoutJob=0;timeout.Run(true);Assert(Times("TIMEOUT:0")==1&&Times("A:OFF")==1&&Times("ACCEPT:1")==1,"VPP timeout closes shared light after B");
        Reset();var ioFail=new Host();ioFail.ThrowIO=true;ioFail.Run(false);Assert(Times("A:OFF")==1&&ioFail.manualSingleRunActive==0,"IO exception cleanup");
        Reset();var rejected=new Host();rejected.RejectIO=true;rejected.Run(false);Assert(Times("A:ON")==0,"run rejected before light ON");
        var edits=new Host();Assert(edits.RejectEdit(),"manual edits blocked during detection");edits.manualSingleRunActive=0;Assert(!edits.RejectEdit(),"manual edits restored after detection");
        Reset();var drain=new Host();drain.sPortAll[0].DrainPolls=3;var watch=System.Diagnostics.Stopwatch.StartNew();drain.Run(false);
        Assert(watch.ElapsedMilliseconds>=315&&drain.sPortAll[0].QueuePolls>=4&&At("READY")<At("CLEAR"),"queued bytes drain before 300ms settle and capture");
        Reset();var stuck=new Host();stuck.sPortAll[0].QueueStuck=true;stuck.Run(false);Assert(Times("CLEAR")==0&&Times("A:OFF")>=1&&stuck.Logs.Any(x=>x.Contains("500ms")),"stuck transmit queue prevents camera and cleans light");
        Reset();var queryFail=new Host();queryFail.sPortAll[0].QueueThrows=true;queryFail.Run(false);Assert(Times("CLEAR")==0&&Times("A:OFF")>=1,"queue query exception prevents camera and cleans light");
        Reset();var dark=new Host();dark.vpWin.acqFIFO.AlwaysDark=true;dark.Run(false);
        Assert(dark.vpWin.acqFIFO.CoreCalls==4&&Times("DEEP:0")==0&&Times("IO:0")==0&&Times("A:OFF")==1,"persistent black frame never inferred or submitted to IO and closes");
        Reset();var delayed=new Host();delayed.vpWin.acqFIFO.DarkCandidates=2;delayed.Run(false);
        Assert(delayed.vpWin.acqFIFO.CoreCalls==3&&Times("DEEP:0")==1&&At("A:OFF")>At("DEEP:0"),"delayed bright frame retried under same light then inferred");
        Reset();var stale=new Host();stale.vpWin.acqFIFO.StaleCandidate=true;stale.Run(false);Assert(Times("DEEP:0")==0&&Times("A:OFF")==1,"frame at barrier rejected before inference");
        Reset();var record=new Acquisition();record.DarkCandidates=2;Assert(record.GrabOneFrameCogFormat(true,true,0,0,true)&&record.SaveCalls==1,"record only accepted bright candidate once");
        var brightness=new Acquisition();
        Assert(brightness.DarkTest(new byte[12000],3),"black color frame rejected");
        Assert(brightness.DarkTest(new byte[4096],1),"black mono frame rejected");
        Assert(!brightness.DarkTest(Enumerable.Repeat((byte)2,4096).ToArray(),1),"dim nonblack image not treated as fully black");
        var red=new byte[12000];for(int i=2;i<red.Length;i+=3)red[i]=64;
        Assert(!brightness.DarkTest(red,3),"colored illumination accepted without requiring blue channel");
        var speck=new byte[4096];speck[0]=255;Assert(brightness.DarkTest(speck,1),"isolated hot pixel does not validate black image");
        var objectFrame=new byte[4096];for(int i=0;i<40;i++)objectFrame[i]=64;
        Assert(!brightness.DarkTest(objectFrame,1),"small bright object on black background retained");
        foreach(int stage in new[]{0,1,2,3,4,5,6,7}){
            Reset();var a=new Acquisition();var d=a._cameras[0];
            if(stage==0)d.ClearResult=-1;if(stage==1)d.GetFailureAt=1;if(stage==2)d.GetFailureAt=2;
            if(stage==3)d.FreeFailureAt=1;if(stage==4)d.Empty=true;if(stage==5)d.TriggerMode=1;
            if(stage==6)d.EnumResult=-1;if(stage==7)a._previewOwners[0]=1;
            bool result=a.GrabOneFrameCogFormat(false,true,0,0,true);
            Assert(!result&&Times("ACCEPT:0")==0,"fresh-frame rejection stage "+stage);
            Assert(d.Frees==d.Gets-(d.GetFailureAt>0?1:0),"all acquired buffers freed stage "+stage);
        }
        Reset();var legacy=new Acquisition();Assert(legacy.GrabOneFrameCogFormat(false,true,0,0)&&Times("CLEAR")==0,"legacy acquisition signature retains old behavior");
        Console.WriteLine("TOTAL "+count+" PASS; extracted production methods with simulated SDK/serial/algorithm boundaries; no physical hardware exercised");
    }
}
'''
generated = (prefix + "\n".join(extract(acq, s) for s in acq_methods) + runner
    + extract(vision, "public bool RunOneTime(int jobIndex, bool requireFreshFrame)") + host
    + "\n".join(extract(ext, s) for s in host_methods)
    + extract(ui, "private void RunOneTimeThread(bool syncMode)") + checks)
(audit / "Checks.cs").write_text(generated, encoding="utf-8-sig")
print("Generated Checks.cs from current production methods")
