using System;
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
        public bool GrabOneFrameCogFormat(bool bRecord, bool bListProcess,int wsInd, int iCamIndex)
        {
            return GrabOneFrameCogFormat(bRecord, bListProcess, wsInd, iCamIndex, false);
        }
        public bool GrabOneFrameCogFormat(bool bRecord, bool bListProcess, int wsInd, int iCamIndex,
            bool requireFreshFrame)
        {
            if (!requireFreshFrame)
                return GrabOneFrameCogFormatCore(bRecord, bListProcess, wsInd, iCamIndex);

            if (iCamIndex < 0 || iCamIndex >= maxCameraNum || !bListProcess)
            {
                strErrInfo = $"Job{wsInd}, Cam{iCamIndex}: 工位未启用或相机索引无效";
                OnErrorOccurred(strErrInfo);
                return false;
            }
            lock (_cameraFrameLocks[iCamIndex])
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    for (int attempt = 1; attempt <= 4; attempt++)
                    {
                        if (!PrepareLightedFrame(wsInd, iCamIndex)) return false;
                        // 候选帧先校验；录制开启时仅保存最终采用帧。
                        if (!GrabOneFrameCogFormatCore(false, bListProcess, wsInd, iCamIndex)) return false;
                        MyCamera.MV_FRAME_OUT_INFO_EX frame = _lastAcquiredFrames[iCamIndex];
                        if (unchecked((int)(frame.nFrameNum - _lightedFrameBarriers[iCamIndex])) <= 0)
                            throw new InvalidOperationException("检测帧号未超过本轮过渡帧，拒绝旧帧");
                        double mean, brightFraction;
                        bool nearBlack = IsNearBlackLightedFrame(iCamIndex, out mean, out brightFraction);
                        ulong deviceTime = ((ulong)frame.nDevTimeStampHigh << 32) | frame.nDevTimeStampLow;
                        RuntimeLog.Camera(nearBlack ? "亮灯单次暗帧重取" : "亮灯单次采用帧", nearBlack ? 1 : 0,
                            $"Job{wsInd}, Cam{iCamIndex}, attempt={attempt}, frame={frame.nFrameNum}, " +
                            $"barrier={_lightedFrameBarriers[iCamIndex]}, deviceTimestamp={deviceTime}, hostTimestamp={frame.nHostTimeStamp}, " +
                            $"exposureUs={frame.fExposureTime:F1}, mean={mean:F3}, brightFraction={brightFraction:F5}, elapsedMs={elapsed.ElapsedMilliseconds}");
                        if (!nearBlack)
                        {
                            if (bRecord) SaveCogImage(wsInd, iCamIndex);
                            return true;
                        }
                        if (attempt == 4 || elapsed.ElapsedMilliseconds >= 1500) break;
                        Thread.Sleep(50);
                    }
                    throw new InvalidOperationException("开灯后连续取得近全黑图像，检查光源输出/通道及相机曝光；本轮不执行检测");
                }
                catch (Exception ex)
                {
                    strErrInfo = $"Job{wsInd}, Cam{iCamIndex}: 亮灯单次采集失败: {ex}";
                    OnErrorOccurred(strErrInfo);
                    return false;
                }
            }
        }
        private bool PrepareLightedFrame(int jobIndex, int cameraIndex)
        {
            try
            {
                MyCamera device = _cameras[cameraIndex];
                if (device == null || !IsCameraGrabbing(cameraIndex) || _previewOwners[cameraIndex] != 0)
                    throw new InvalidOperationException("相机未采集或仍被预览占用");

                MyCamera.MVCC_ENUMVALUE trigger = new MyCamera.MVCC_ENUMVALUE();
                int result = device.MV_CC_GetEnumValue_NET("TriggerMode", ref trigger);
                if (result != MyCamera.MV_OK || trigger.nCurValue != 0)
                    throw new InvalidOperationException($"亮灯单次要求连续采集，TriggerMode={trigger.nCurValue}, SDK=0x{unchecked((uint)result):X8}");

                // 上层已排空开灯命令并等待稳定；清旧缓冲后逐帧归还过渡帧。
                result = device.MV_CC_ClearImageBuffer_NET();
                if (result != MyCamera.MV_OK)
                    throw new InvalidOperationException($"ClearImageBuffer失败，SDK=0x{unchecked((uint)result):X8}");
                for (int i = 0; i < 2; i++)
                {
                    MyCamera.MV_FRAME_OUT discarded = new MyCamera.MV_FRAME_OUT();
                    result = device.MV_CC_GetImageBuffer_NET(ref discarded, 1000);
                    if (result != MyCamera.MV_OK)
                        throw new InvalidOperationException($"过渡帧{i + 1}取图失败，SDK=0x{unchecked((uint)result):X8}");
                    try
                    {
                        if (discarded.pBufAddr == IntPtr.Zero || discarded.stFrameInfo.nFrameLen == 0)
                            throw new InvalidOperationException($"过渡帧{i + 1}为空帧");
                        RuntimeLog.Camera("亮灯单次过渡帧", 0,
                            $"Job{jobIndex}, Cam{cameraIndex}, discarded={i + 1}, frame={discarded.stFrameInfo.nFrameNum}");
                        _lightedFrameBarriers[cameraIndex] = discarded.stFrameInfo.nFrameNum;
                    }
                    finally
                    {
                        int freeResult = device.MV_CC_FreeImageBuffer_NET(ref discarded);
                        if (freeResult != MyCamera.MV_OK)
                            throw new InvalidOperationException($"过渡帧归还失败，SDK=0x{unchecked((uint)freeResult):X8}");
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                strErrInfo = $"Job{jobIndex}, Cam{cameraIndex}: 亮灯后新帧准备失败: {ex}";
                OnErrorOccurred(strErrInfo);
                return false;
            }
        }
        private bool IsNearBlackLightedFrame(int cameraIndex, out double mean, out double brightFraction)
        {
            byte[] data = bImgSrcData[cameraIndex];
            int channels = cup.p_Cam[cameraIndex].iMonoType == 0 ? 1 : 3;
            if (data == null || data.Length < channels)
                throw new InvalidOperationException("本轮原始图像字节为空");
            int pixels = data.Length / channels;
            int step = Math.Max(1, pixels / 4096);
            int samples = 0, bright = 0;
            double sum = 0;
            for (int pixel = 0; pixel < pixels; pixel += step)
            {
                int offset = pixel * channels;
                int maximum = data[offset];
                for (int ch = 0; ch < channels; ch++)
                {
                    sum += data[offset + ch];
                    maximum = Math.Max(maximum, data[offset + ch]);
                }
                if (maximum > 16) bright++;
                samples++;
            }
            mean = sum / (samples * channels);
            brightFraction = (double)bright / samples;
            // 仅拦截接近全黑的采集，不以亮度判断工件OK/NG或执行PMA。
            return mean <= 1.0 && brightFraction < 0.001;
        }}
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
        public bool RunOneTime(int jobIndex, bool requireFreshFrame)
        {
            bool vppCompletionStarted = false;
            bool runStarted = false;
            long statisticsToken = 0;
            try
            {  
                if (jobIndex >= 0)
                {
                    if (cup.p_VPPRTP.bVisionInfer)
                    {
                        if (!TryBeginVppJobCompletion(jobIndex))
                        {
                            strErrInfo[jobIndex] = "当前工位视觉任务未结束";
                            return false;
                        }
                        vppCompletionStarted = true;
                    }
                    
                    if (cup.p_VPPRTP.bVisionInfer || cup.p_VPPRTP.bDeepInfer)
                        statisticsToken = detectionStatistics.Begin(jobIndex, !SkipImageUpdateForCurrentRun);

                    //2026年4月12日 修改了采集图像函数
                    if (cup.p_VPPRTP.bAcqFromCam && acqFIFO.GrabOneFrameCogFormat(bRecord, cup.p_CD.bListProcess[jobIndex], jobIndex, cup.p_CD.camInd[jobIndex], requireFreshFrame) ||
                        !cup.p_VPPRTP.bAcqFromCam && acqFIFO.GrabOneFrameCogFromFileWithSrcData(iFileIndex, cup.p_CD.bListProcess[jobIndex], jobIndex, cup.p_CD.camInd[jobIndex]) >=0)
                    {
                        ci8gAcq = acqFIFO._ci8gAcq;
                      //  ci8gFX = acqFIFO.ci8gAcqFX;

                        if (cup.p_VPPRTP.bDeepInfer)   //从GPU实时推理
                        {
                            if (cup.p_VPPRTP.bAcqFromCam)
                                DLInfer(jobIndex);
                            else
                                DLInferOffLine(jobIndex);
                            pmaRes[jobIndex].bLocated = true;
                            CompleteDetectionStatistics(jobIndex, statisticsToken, true, pmaRes[jobIndex].bOk);
                            SetJobBusy(jobIndex, false);
                            // ★★★ 关键：深度推理已完成，立即设置完成标志 ★★★
                            _bRunOneTimeFinished[jobIndex] = 2;
                        }
                        else if(cup.p_VPPRTP.bVisionInfer)
                        {
                            {
                                SetVPPImage(jobIndex);
                                Thread.Sleep(10);  //st** 20220804 
                                mJM.Job(jobIndex).Run();
                            }
                        }
                    }
                    else
                    {
                        strErrInfo[jobIndex] = "图像采集异常:"+ acqFIFO.strErrInfo;
                        // 采集失败也应当设置完成标志，避免死等
                        if (vppCompletionStarted)
                            AbortVppJobCompletion(jobIndex);
                        else
                            _bRunOneTimeFinished[jobIndex] = 2;
                        return false;
                    }
                }
                runStarted = true;
            }
            catch (Cognex.VisionPro.Exceptions.CogNotStoppedException ex)
            {
                // do nothing in this case - we're already running
                strErrInfo[jobIndex] = ResourceUtility.GetString("RtUnexpectedErrorQB") + ex.Message;
                if (vppCompletionStarted)
                    AbortVppJobCompletion(jobIndex);
                return false;
            }
            catch (Cognex.VisionPro.Exceptions.CogException ex)
            {
                if (mCurrentRunState != RunState.RunningContinuous)
                    mCurrentRunState = RunState.Stopped;
                strErrInfo[jobIndex] = ResourceUtility.GetString("RtUnexpectedErrorQB") + ex.Message;
                if (vppCompletionStarted)
                    AbortVppJobCompletion(jobIndex);
                return false;
            }
            catch (Exception ex)
            {
                strErrInfo[jobIndex] = ResourceUtility.GetString("RtUnexpectedErrorQB") + ex.Message;
                if (vppCompletionStarted)
                    AbortVppJobCompletion(jobIndex);
                return false;
            }
            finally
            {
                if (!runStarted && statisticsToken > 0)
                {
                    CompleteDetectionStatistics(jobIndex, statisticsToken, false, false);
                    if (!vppCompletionStarted) SetJobBusy(jobIndex, false);
                }
            }
            return true; 
        }}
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
        private sealed class SingleRunLight
        {
            public int JobIndex;
            public int ControllerSlot;
            public SerialPort Port;
            public int[] Values;
            public readonly HashSet<int> PendingJobs = new HashSet<int>();
            public bool CloseRequired;
            public bool Opened;
        }
        private bool RejectLightChangeDuringSingleRun()
        {
            if (System.Threading.Volatile.Read(ref manualSingleRunActive) == 0) return false;
            operLog.iEventStatus = -1;
            operLog.strOperEvent = "光源控制";
            operLog.strFailReason = "单次检测正在控制光源，请等待本轮结束";
            AddLog();
            return true;
        }
        private Dictionary<int, SingleRunLight> PrepareSingleRunLights(IList<int> jobs)
        {
            var lights = new Dictionary<int, SingleRunLight>();
            if (!cup.p_VPPRTP.bAcqFromCam) return lights;
            foreach (int job in jobs)
            {
                string reason;
                int slot = ResolveLightControllerSlot(job, out reason);
                if (slot < 0) throw new InvalidOperationException(reason);
                SerialPort port = GetLightPortForJob(job);
                if (port == null || !port.IsOpen)
                    throw new InvalidOperationException($"Job{job} 光源槽{slot + 1}串口未打开");
                SingleRunLight light = lights.Values.FirstOrDefault(item => ReferenceEquals(item.Port, port));
                if (light == null)
                {
                    int ch1, ch2, ch3, ch4;
                    if (!TryGetLightValuesForController(slot, out ch1, out ch2, out ch3, out ch4))
                        throw new InvalidOperationException($"Job{job} 光源槽{slot + 1}亮度参数无效");
                    int[] values = { ch1, ch2, ch3, ch4 };
                    if (values.Any(value => value < 0 || value > 255) || values.All(value => value == 0))
                        throw new InvalidOperationException($"Job{job} 光源槽{slot + 1}需要有效的非零预设亮度");
                    light = new SingleRunLight { JobIndex = job, ControllerSlot = slot, Port = port, Values = values };
                }
                light.PendingJobs.Add(job);
                lights.Add(job, light);
            }
            return lights;
        }
        private bool BeginSingleRunLight(int job, Dictionary<int, SingleRunLight> lights)
        {
            SingleRunLight light;
            if (!lights.TryGetValue(job, out light)) return true;
            if (light.CloseRequired) return light.Opened;
            // 写入抛错也可能已经发送部分字节，finally仍须尝试关闭。
            light.CloseRequired = true;
            int[] values = light.Values;
            if (!SendAllChannelsCommand(light.JobIndex, values[0], values[1], values[2], values[3], "SINGLE-ON"))
                return false;
            light.Opened = true;
            for (int ch = 0; ch < lightChannelCount; ch++)
                lightOnStates[light.ControllerSlot, ch] = values[ch] > 0;
            RefreshSingleRunLightUI();
            light.Opened = WaitSingleRunLightReady(light);
            return light.Opened;
        }
        private bool WaitSingleRunLightReady(SingleRunLight light)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // Write返回仅表示进入发送队列；先等待排空，再留出控制器响应时间。
                while (light.Port.BytesToWrite > 0)
                {
                    if (elapsed.ElapsedMilliseconds >= 500)
                        throw new TimeoutException("开灯命令发送队列500ms内未排空");
                    System.Threading.Thread.Sleep(5);
                }
                if (!light.Port.IsOpen) throw new InvalidOperationException("光源串口已关闭");
                System.Threading.Thread.Sleep(300);
                operLog.iEventStatus = 0;
                operLog.strOperEvent = "[Light]";
                operLog.strFailReason = $"job={light.JobIndex} controllerSlot={light.ControllerSlot + 1} port={light.Port.PortName} " +
                    $"channel=SINGLE-READY drainAndSettleMs={elapsed.ElapsedMilliseconds} settleMs=300";
                AddLog();
                return true;
            }
            catch (Exception ex)
            {
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "单次检测开灯准备失败";
                operLog.strFailReason = $"Job{light.JobIndex}, controllerSlot={light.ControllerSlot + 1}: {ex}";
                AddLog();
                return false;
            }
        }
        private void CompleteSingleRunLight(int job, Dictionary<int, SingleRunLight> lights)
        {
            SingleRunLight light;
            if (lights.TryGetValue(job, out light))
            {
                light.PendingJobs.Remove(job);
                if (light.PendingJobs.Count == 0) CloseSingleRunLight(light);
            }
        }
        private void CloseSingleRunLight(SingleRunLight light)
        {
            if (!light.CloseRequired) return;
            // 不允许串口重绑定后误关另一个控制器。
            if (!ReferenceEquals(light.Port, GetLightPortForJob(light.JobIndex)))
                throw new InvalidOperationException($"Job{light.JobIndex} 光源串口在检测中发生改变，关灯失败");
            if (!SendAllChannelsCommand(light.JobIndex, 0, 0, 0, 0, "SINGLE-OFF"))
                return;
            light.CloseRequired = false;
            light.Opened = false;
            for (int ch = 0; ch < lightChannelCount; ch++)
                lightOnStates[light.ControllerSlot, ch] = false;
            RefreshSingleRunLightUI();
        }
        private void CloseSingleRunLights(Dictionary<int, SingleRunLight> lights)
        {
            if (lights == null) return;
            foreach (SingleRunLight light in lights.Values.Distinct())
            {
                try { CloseSingleRunLight(light); }
                catch (Exception ex)
                {
                    operLog.iEventStatus = -1;
                    operLog.strOperEvent = "单次检测关灯失败";
                    operLog.strFailReason = $"Job{light.JobIndex}, controllerSlot={light.ControllerSlot + 1}: {ex}";
                    AddLog();
                }
            }
        }
        private void RefreshSingleRunLightUI()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            if (InvokeRequired)
                BeginInvoke(new Action(RefreshSelectedCameraLightUI));
            else
                RefreshSelectedCameraLightUI();
        }
        private int ResolveLightControllerSlot(int jobIndex, out string failureReason)
        {
            failureReason = "";
            if (jobIndex < 0 || cup.p_SD.bUsed == null)
            {
                failureReason = $"[Light] no valid light-controller slot for job={jobIndex}";
                return -1;
            }

            // 兼容旧配置：工位原来对应的前三个光源槽已启用时优先沿用。
            if (jobIndex < lightControllerSlotCount && jobIndex < cup.p_SD.bUsed.Length &&
                cup.p_SD.bUsed[jobIndex])
                return GetSharedLightControllerSlot(jobIndex);

            List<int> enabledSlots = new List<int>();
            int slotCount = Math.Min(lightControllerSlotCount, cup.p_SD.bUsed.Length);
            for (int slot = 0; slot < slotCount; slot++)
            {
                if (cup.p_SD.bUsed[slot])
                {
                    int controllerSlot = GetSharedLightControllerSlot(slot);
                    if (!enabledSlots.Contains(controllerSlot)) enabledSlots.Add(controllerSlot);
                }
            }

            if (enabledSlots.Count == 1)
                return GetSharedLightControllerSlot(enabledSlots[0]);

            if (enabledSlots.Count == 0)
            {
                failureReason = $"[Light] no valid light-controller slot for job={jobIndex}";
            }
            else
            {
                string slots = string.Join(",", enabledSlots.Select(slot => (slot + 1).ToString()));
                failureReason = $"[Light] ambiguous light-controller slots: {slots}, job={jobIndex}";
            }
            return -1;
        }
        private int GetSharedLightControllerSlot(int slot)
        {
            SerialPort port = sPortAll[slot];
            if (port != null)
                for (int other = 0; other < slot; other++)
                    if (cup.p_SD.bUsed[other] && ReferenceEquals(sPortAll[other], port))
                        return other;
            return slot;
        }
        private SerialPort GetLightPortForJob(int jobIndex)
        {
            string failureReason;
            int controllerSlot = ResolveLightControllerSlot(jobIndex, out failureReason);
            if (controllerSlot < 0 || sPortAll == null || controllerSlot >= sPortAll.Length)
                return null;
            return sPortAll[controllerSlot];
        }
        private int[] GetLightValuesStorage(int controllerSlot)
        {
            if (controllerSlot == 0)
                return cup.p_LS.indent;

            int subIndex = controllerSlot - 1;
            if (subIndex >= 0 && cup.p_LS2 != null && subIndex < cup.p_LS2.Length)
                return cup.p_LS2[subIndex].indent;

            return null;
        }
        private bool TryGetLightValuesForController(int controllerSlot, out int ch1, out int ch2, out int ch3, out int ch4)
        {
            ch1 = ch2 = ch3 = ch4 = 0;
            int[] indent = GetLightValuesStorage(controllerSlot);
            if (indent == null || indent.Length < 5)
                return false;

            ch1 = indent[1];
            ch2 = indent[2];
            ch3 = indent[3];
            ch4 = indent[4];
            return true;
        }
        private bool SendAllChannelsCommand(int jobIndex, int ch1, int ch2, int ch3, int ch4, string target)
        {
            // 限制亮度范围 0-255
            ch1 = Math.Max(0, Math.Min(255, ch1));
            ch2 = Math.Max(0, Math.Min(255, ch2));
            ch3 = Math.Max(0, Math.Min(255, ch3));
            ch4 = Math.Max(0, Math.Min(255, ch4));

            string failureReason;
            int controllerSlot = ResolveLightControllerSlot(jobIndex, out failureReason);
            if (controllerSlot < 0)
            {
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "[Light]";
                operLog.strFailReason = failureReason;
                AddLog();
                return false;
            }

            string command = $"S{ch1:D3}T{ch2:D3}T{ch3:D3}T{ch4:D3}TC#";
            SerialPort port = GetLightPortForJob(jobIndex);

            if (port == null || !port.IsOpen)
            {
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "[Light]";
                operLog.strFailReason = $"job={jobIndex} controllerSlot={controllerSlot + 1} port not-open";
                AddLog();
                return false;
            }

            try
            {
                port.Write(command);
                operLog.iEventStatus = 0;
                operLog.strOperEvent = "[Light]";
                operLog.strFailReason = $"job={jobIndex} controllerSlot={controllerSlot + 1} port={port.PortName} " +
                    $"channel={target} values=[{ch1},{ch2},{ch3},{ch4}]";
                AddLog();
                return true;
            }
            catch (Exception ex)
            {
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "[Light]";
                operLog.strFailReason = $"job={jobIndex} controllerSlot={controllerSlot + 1} port={port.PortName} " +
                    $"channel={target} write-failed: {ex.Message}";
                AddLog();
                return false;
            }
        }        private void RunOneTimeThread(bool syncMode)
        {
            if (!EnsureBusinessReady("运行检测"))
            {
                System.Threading.Interlocked.Exchange(ref manualSingleRunActive, 0);
                vpWin.bMainTaskFinished = true;
                return;
            }

            // 1. 确定需要执行的工位列表
            List<int> jobIndices = new List<int>();
            if (syncMode)
            {
                // 同步模式：遍历所有启用的工位
                for (int i = 0; i < maxCameraNum; i++)
                {
                    if (cup.p_CD.bListProcess[i])
                        jobIndices.Add(i);
                }
            }
            else
            {
                // 单工位模式：只执行当前选中的工位（必须启用）
                if (iJobIndex >= 0 && iJobIndex < maxCameraNum && cup.p_CD.bListProcess[iJobIndex])
                    jobIndices.Add(iJobIndex);
                else
                {
                    // 若当前工位未启用，则不执行任何操作（或可改为执行第一个启用工位）
                    operLog.iEventStatus = -1;
                    operLog.strOperEvent = "单次运行";
                    operLog.strFailReason = "当前工位未启用";
                    System.Threading.Interlocked.Exchange(ref manualSingleRunActive, 0);
                    vpWin.bMainTaskFinished = true;
                    AddLog();
                    return;
                }
            }

            if (jobIndices.Count == 0)
            {
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "单次运行";
                operLog.strFailReason = "没有启用的工位";
                System.Threading.Interlocked.Exchange(ref manualSingleRunActive, 0);
                vpWin.bMainTaskFinished = true;
                AddLog();
                return;
            }

            long activeIOCycleToken = 0;
            int activeIOJobIndex = -1;
            bool independentVisionJobs = syncMode && cup.p_VPPRTP.bVisionInfer;
            bool ioFeedbackCancelled = false;
            Dictionary<int, SingleRunLight> singleRunLights = null;
            try
            {
                rts.iIsRunning = 1;
                vpWin.bMainTaskFinished = false;

                singleRunLights = PrepareSingleRunLights(jobIndices);
                // 顺序执行每个工位（若需并行，可改为 Parallel.ForEach 或 Task 并行）
                foreach (int jobIndex in jobIndices)
                {
                    try
                    {
                    string ioFeedbackError;
                    if (!ioFeedbackCancelled && !TryBeginIOFeedbackRun(jobIndex, !syncMode,
                        out activeIOCycleToken, out ioFeedbackError))
                    {
                        WriteIOFeedbackLog(-1, "运行IO批次拒绝", ioFeedbackError);
                        if (!independentVisionJobs)
                            break;
                        ioFeedbackCancelled = true;
                        activeIOCycleToken = 0;
                    }
                    activeIOJobIndex = jobIndex;

                    if (!BeginSingleRunLight(jobIndex, singleRunLights))
                    {
                        AbortIOFeedbackCycle(jobIndex, activeIOCycleToken, "单次检测开灯失败");
                        ioFeedbackCancelled = true;
                        if (independentVisionJobs) continue;
                        break;
                    }

                    // VPP入口先检查/恢复该工位busy，再初始化完成标志。
                    if (!cup.p_VPPRTP.bVisionInfer)
                        vpWin._bRunOneTimeFinished[jobIndex] = 0;

                    // 执行该工位的检测
                    if (!vpWin.RunOneTime(jobIndex, singleRunLights.ContainsKey(jobIndex)))
                    {
                        // 启动失败，强制标记完成并记录错误
                        vpWin._bRunOneTimeFinished[jobIndex] = 2;
                        operLog.iEventStatus = -1;
                        operLog.strOperEvent = $"工位{jobIndex + 1}运行一次";
                        operLog.strFailReason = vpWin.strErrInfo?[jobIndex] ?? "启动失败";
                        AddLog();
                        AbortIOFeedbackCycle(jobIndex, activeIOCycleToken, "同步运行启动失败");
                        if (independentVisionJobs)
                            ioFeedbackCancelled = true;
                        if (syncMode && activeIOCycleToken > 0 && !independentVisionJobs)
                            break;
                        continue;
                    }

                    long statisticsRunToken = vpWin.GetDetectionRunToken(jobIndex);
                    // 等待该工位完成（轮询直到 _bRunOneTimeFinished 变为 2 或超时）
                    int count = 0;
                    int maxTimes = cup.p_RTSP.runTimeOut / 5; // 假设 runTimeOut 单位为毫秒
                    bool jobRunFailed = false;
                    while (vpWin._bRunOneTimeFinished[jobIndex] != 2 && count < maxTimes)
                    {
                        Thread.Sleep(5);
                        count++;
                    }

                    CompleteSingleRunLight(jobIndex, singleRunLights);
                    if (vpWin._bRunOneTimeFinished[jobIndex] != 2)
                    {
                        vpWin.FailDetectionStatistics(jobIndex, statisticsRunToken);
                        // 超时处理：强制结束并记录
                        vpWin._bRunOneTimeFinished[jobIndex] = 2;
                        operLog.iEventStatus = -1;
                        operLog.strOperEvent = $"工位{jobIndex + 1}运行一次";
                        operLog.strFailReason = "视觉检测超时";
                        AddLog();
                        AbortIOFeedbackCycle(jobIndex, activeIOCycleToken, "同步运行超时");
                        if (independentVisionJobs)
                            ioFeedbackCancelled = true;
                        jobRunFailed = true;
                    }
                    else
                    {
                        // 正常完成，获取结果（假设 pmaRes 数组存储每个工位的 PMA 结果）
                        pmaRes[jobIndex] = vpWin._PMARes[jobIndex];
                        if (cup.p_VPPRTP.bVisionInfer && !vpWin.IsVppJobResultValid(jobIndex))
                        {
                            AbortIOFeedbackCycle(jobIndex, activeIOCycleToken, "本轮长度测量结果无效");
                            ioFeedbackCancelled = true;
                            jobRunFailed = true;
                        }
                        else if (!ioFeedbackCancelled)
                            ExeIOOut(jobIndex, activeIOCycleToken);
                    }

                    // 超时没有本轮有效结果，不能记录完成或累加统计。
                    if (jobRunFailed && cup.p_VPPRTP.bVisionInfer)
                        continue;

                    // 更新该工位的 UI（必须在主线程执行）
                    if (this.InvokeRequired)
                        this.Invoke(new Action(() => UpdateUIExeForJob(jobIndex)));
                    else
                        UpdateUIExeForJob(jobIndex);

                    if (jobRunFailed && syncMode && activeIOCycleToken > 0)
                        break;
                    }
                    finally
                    {
                        CompleteSingleRunLight(jobIndex, singleRunLights);
                    }
                }

                rts.iIsRunning = 0;
            }
            catch (Exception ex)
            {
                AbortIOFeedbackCycle(activeIOJobIndex, activeIOCycleToken, "单次运行异常");
                rts.iIsRunning = -1;
                operLog.iEventStatus = -1;
                operLog.strOperEvent = "单次运行异常";
                operLog.strFailReason = ex.Message;
                AddLog();
            }
            finally
            {
                // 正常、启动失败、超时及异常都在释放单次占用前关闭本轮光源。
                CloseSingleRunLights(singleRunLights);
                vpWin.bMainTaskFinished = true;
                // 恢复按钮样式（在 UI 线程执行）
                System.Threading.Interlocked.Exchange(ref manualSingleRunActive, 0);
                if (btFunRunOneTime.InvokeRequired)
                    btFunRunOneTime.Invoke(new Action(() => btFunRunOneTime.FlatStyle = FlatStyle.Popup));
                else
                    btFunRunOneTime.FlatStyle = FlatStyle.Popup;
            }
        }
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
