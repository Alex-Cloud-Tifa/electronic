using Cognex.VisionPro;
using Cognex.VisionPro.Blob;
using Cognex.VisionPro.CalibFix;
using Cognex.VisionPro.Caliper;


using Cognex.VisionPro.ImageFile;
using Cognex.VisionPro.ImageProcessing;
 
using Cognex.VisionPro.PMAlign;
using Cognex.VisionPro.QuickBuild;
 
using Cognex.VisionPro.ToolBlock;
using Cognex.VisionPro.ToolGroup;
using CommonCls;
using HalconDotNet;
using MvCamCtrl.NET;  // 海康相机
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Formatters.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;
//using gRPC_ClientAPP;
//using convertService;
//List<CogPolygon> gpgs

namespace VisionControl
{
 

    public partial class VisionControl : UserControl
    {

        //**20220416  开放单次运行接口
        #region  变量定义
        //   CDL_Predict cdl_Predict = new CDL_Predict();
        public int iReject = 0;
        const int maxCameraNum = 2;
        const int maxJobNum = 2;
        ImgAcqFIFO acqFIFO = new ImgAcqFIFO();
        Thread contThread = null;
        bool bContRun = false;
       // CogImage8Grey ci8g_record, ci8g_preview, cigAcq;
        CogImage8Grey[] ci8gAcq = new CogImage8Grey[maxCameraNum];
     //   CogImage8Grey[] ci8gFX = new CogImage8Grey[maxCameraNum];
      //  HObject[] hObjFX = new HObject[6];              //光度立体产生的图像


        HTuple WindowHandleSub1 = -1, WindowHandleSub2 = -1;
        bool hikCanGrab = false;
        uint cameraNum = 0;
        private delegate void UpdateUI();  // 声明委托
        Thread hikGrabThread = null;

        //  string strSigSavePath = "SigSave\\";    //单帧保存地址
        //  string strConSavePath = "contSave\\";    //连续帧保存地址
        string strSaveResPath = "";

        //  string strSigMain, strSigSub1, strSigSub2;
        //   string strConMain, strConSub1, strConSub2;
        string[] strSigSavePathS = new string[maxCameraNum];
        string[] strConSavePathS = new string[maxCameraNum];

        CogImageFile mImageFile = new CogImageFile();
        bool bRecord = false;
        int[] iEventStatus = new int[6];
        int[] bRunOneTimeFinished = new int[maxJobNum];
        bool[] jobBusy = new bool[maxJobNum];
        private readonly object vppJobCompletionLock = new object();
        private readonly bool[] vppJobResultProcessed = new bool[maxJobNum];
        private readonly bool[] vppJobStopped = new bool[maxJobNum];
        private readonly bool[] vppJobCompletionPending = new bool[maxJobNum];
        private readonly bool[] vppJobResultValid = new bool[maxJobNum];
        public bool IsVppJobResultValid(int jobIndex)
        {
            lock (vppJobCompletionLock)
                return jobIndex >= 0 && jobIndex < maxJobNum && vppJobResultValid[jobIndex];
        }
        private CUserParam cup = new CUserParam();

        public string[] strErrInfo = new string[maxJobNum];
        int iResCode, iDM0ResCode, iCM1ResCode, iCM2ResCode, iCM3ResCode, iCM4ResCode, xbType;
        public MyCamera.cbOutputExdelegate cbImage;
        //   private string[] strSubRecordsName;

        int iSubSlectIndex = 1;
        public bool bChkSubrecord = true;  //是否进行清单筛选
        int iTaskType = -1;
        bool[] bTaskFinish = new bool[maxCameraNum];

        public bool bMainTaskFinished = true;

        //深度学习相关
        public bool bDeepInfer = true; //是否启用深度推理  检测VP算法时可以关闭深度推理
        public CDL cdl = new CDL();
        List<CogRectangleAffine>[] AL_det_result = new List<CogRectangleAffine>[maxCameraNum];

        public DLResult[] DL_result = new DLResult[maxCameraNum];


        private PMARes[] pmaRes=new PMARes[maxCameraNum];
        public PMARes[] _PMARes
        {
            get { return pmaRes; }
            set { pmaRes = value; }
        }
        //DLResult[] DL_result=new DLResult[maxCameraNum];
        public int _iTaskType
        {
            get { return iTaskType; }
            set { iTaskType = value; }
        }
       

        public int _iResCode
        {
            get { return iResCode; }
        }
        string[] strSubRecordsName = new string[maxCameraNum];


        //识别结果存放
        public string _strSaveResPath
        {
            get { return strSaveResPath; }
            set { strSaveResPath = value; }
        }
        // 
        public string[] _strSigSavePathS
        {
            get { return strSigSavePathS; }
            set { strSigSavePathS = value; }
        }
        // 
        public string[] _strConSavePathS
        {
            get { return strConSavePathS; }
            set { strConSavePathS = value; }
        }


        public int mInitError = 0;
         
        public CUserParam _cup
        {
            get { return cup; }
            set { cup = value; }
        }
        public bool _bRecord
        {
            get { return bRecord; }
            set { bRecord = value; }
        }
        public int[] _bRunOneTimeFinished
        {
            get { return bRunOneTimeFinished; }
            set { bRunOneTimeFinished = value; }
        }

        private bool IsJobBusy(int jobIndex)
        {
            if (jobIndex < 0 || jobIndex >= maxCameraNum)
                return false;

            lock (vppJobCompletionLock)
            {
                // 上层原有超时路径会把完成标志强制置为2。若CogJob此时已经真正停止，
                // 允许清理“停止但无结果”的残留状态，避免该工位永久保持busy。
                if (jobBusy[jobIndex] &&
                    vppJobCompletionPending[jobIndex] &&
                    vppJobStopped[jobIndex] &&
                    bRunOneTimeFinished[jobIndex] == 2)
                {
                    vppJobResultProcessed[jobIndex] = false;
                    vppJobStopped[jobIndex] = false;
                    vppJobCompletionPending[jobIndex] = false;
                    jobBusy[jobIndex] = false;
                }

                return jobBusy[jobIndex];
            }
        }

        public void SetJobBusy(int jobIndex, bool busy)
        {
            if (jobIndex < 0 || jobIndex >= maxCameraNum)
                return;

            lock (vppJobCompletionLock)
            {
                // 上层超时退出不能释放尚未汇合结果/Stopped的真实VPP任务。
                if (!busy && cup.p_VPPRTP.bVisionInfer && vppJobCompletionPending[jobIndex])
                    return;
                jobBusy[jobIndex] = busy;
            }
        }

        private bool AnyJobBusy()
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                if (jobBusy[i])
                    return true;
            }

            return false;
        }
        int iToolIndex = 0;
        public bool bActivateRun = false;
        int inactiveTime = 0;
        public int iFileIndex = 0;
        public uint _cameraNum
        {
            get { return cameraNum; }
            set { cameraNum = value; }
        }

        public int[] cost_milliseconds = new int[maxCameraNum];
        TimeSpan[] infer_start_time=new TimeSpan[maxCameraNum];
        TimeSpan[] infer_end_time = new TimeSpan[maxCameraNum];
        TimeSpan[] start2end_time = new TimeSpan[maxCameraNum];

 
        #endregion



        #region  VP执行运算
        // VisionControl.cs 或 VisionControlExtention.cs 中添加
        private int[] _aliveToolIndices = new int[maxCameraNum];   // 每个工位当前应执行的工具序号
        private readonly object _aliveLock = new object();
        private bool _isActivating = false;
        private System.Timers.Timer _aliveTimer;

        private void StartAliveTimer()
        {
            if (_aliveTimer == null)
            {
                _aliveTimer = new System.Timers.Timer(8000); // 间隔5秒
                _aliveTimer.Elapsed += OnAliveTimerElapsed;
                _aliveTimer.AutoReset = true;
                _aliveTimer.Start();
            }
        }

        private void StopAliveTimer()
        {
            if (_aliveTimer != null)
            {
                _aliveTimer.Stop();
                _aliveTimer.Dispose();
                _aliveTimer = null;
            }
        }
        public bool bEnableActivate = true;
        private void OnAliveTimerElapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            //2026年6月26日
           // return;
            // ★ 如果正在执行 ActivateRun，直接跳过本次定时触发（不向 UI 线程排队）
            if (_isActivating) return;

            if (!bEnableActivate || cup == null || !cup.p_RTSP.bAutoRunVPP)
                return;
            if (this.InvokeRequired)
                this.BeginInvoke(new Action(() => ActivateRun()));
            else
            {
                ActivateRun();
            }
               
        }
        // 防假死定时器
        //防假死激活运行
        public void ActivateRun()
        {
          //  return;
            // 防止重入
            if(_isActivating) return;
            lock (_aliveLock)
            {
                if (_isActivating) return;
                _isActivating = true;
            }
            // 2. ★★★ 执行前：停止防假死定时器，防止任务堆积 ★★★
            //2026年6月26日
            _aliveTimer?.Stop();

            try
            {
                if (mJM == null) return;

                // 只在完全空闲（无任务运行）时执行，避免干扰正常检测
                if (mJM.JobsRunningState != CogJobsRunningStateConstants.None) return;
                if (mCurrentRunState != RunState.Stopped) return;

                // 获取所有启用的工位索引（根据 cup.p_CD.bListProcess）
                List<int> enabledJobs = new List<int>();
                for (int i = 0; i < maxCameraNum; i++)
                {
                    if (cup != null && cup.p_CD.bListProcess != null && cup.p_CD.bListProcess.Length > i)
                        enabledJobs.Add(i);
                }
                if (enabledJobs.Count == 0) return;

                // 轮流选择一个工位执行（轮询方式，保证每个工位都有机会）
                // 使用静态索引轮询，避免长时间停留在同一个工位
                const int totalTicks = 10000;
                int tick = Environment.TickCount;
                int jobIndex = (tick / 5000) % enabledJobs.Count;   // 每5秒切换一次工位
                int actualJob = enabledJobs[jobIndex];

                // 获取该工位的工具组
                var toolGroup = mJM.Job(actualJob).VisionTool as CogToolGroup;
                if (toolGroup == null) return;

                int toolCount = toolGroup.Tools.Count;
                if (toolCount == 0) return;

                // 轮流执行该工位下的工具
                int toolIdx = _aliveToolIndices[actualJob] % toolCount;
                var tool = toolGroup.Tools[toolIdx];

                try
                {
                    bActivateRun = true;
                    tool.Run();
                    /*if (tool.Name != "CogPMAlignTool1") { 
                   
                    
                    }   */   // 执行工具（同步，但通常很快）
                }
                catch (Exception ex)
                {
                    // 记录错误但不中断，避免日志风暴
                    System.Diagnostics.Debug.WriteLine($"ActivateRun Job{actualJob} Tool{toolIdx} 执行失败: {ex.Message}");
                }
                finally
                {
                    bActivateRun = false;
                }

                // 移动到该工位的下一个工具
                _aliveToolIndices[actualJob] = (toolIdx + 1) % toolCount;
            }
            finally
            {
                lock (_aliveLock) { _isActivating = false; }
               
                //2026年6月26日
                // 只有在自动运行开启且定时器存在的情况下才重启
                if (cup != null && cup.p_RTSP.bAutoRunVPP && _aliveTimer != null)
                {
                    _aliveTimer.Start();
                }
            }
        }
       
        bool[] bSureCheck = new bool[6];
        //VP执行一次运算
        private void AddGrapOkNg(CogRecordDisplay cogDisp, bool bOk)
        {
            //创建文本
            CogGraphicLabel ResultLabel = new CogGraphicLabel();//创建标签对象
            ResultLabel.X = 300;
            ResultLabel.Y = 100;
            if(bOk)
            {
                ResultLabel.Text = "OK";
                ResultLabel.Color = CogColorConstants.Green;
                ResultLabel.Font = new Font("arial", 30);
            }
            else
            {
                ResultLabel.Text = "NG";
                ResultLabel.Color = CogColorConstants.Red;
                ResultLabel.Font = new Font("arial", 30);
            }
            cogDisp.InteractiveGraphics.Add(ResultLabel, "", false);
        }
        private void AddGrapOkNg(CogRecordsDisplay cogDisp, bool bOk)
        {
            //创建文本
            CogGraphicLabel ResultLabel = new CogGraphicLabel();//创建标签对象
            ResultLabel.X = 300;
            ResultLabel.Y = 100;
            if (bOk)
            {
                ResultLabel.Text = "OK";
                ResultLabel.Color = CogColorConstants.Green;
                ResultLabel.Font = new Font("arial", 30);
            }
            else
            {
                ResultLabel.Text = "NG";
                ResultLabel.Color = CogColorConstants.Red;
                ResultLabel.Font = new Font("arial", 30);
            }
            cogDisp.Display.InteractiveGraphics.Add(ResultLabel, "", false);
        }
        private void AddGrap(CogRecordDisplay cogDisp, DLResult dlRes)
        {
            string strGroupName = "";
            cogDisp.InteractiveGraphics.Clear();

            
            //创建文本
            CogGraphicLabel ResultLabel = new CogGraphicLabel();//创建标签对象

            //     ResultLabel.Text = "Label Test,添加文本测试";

            for (int i = 0; i < dlRes.AL_Rect.Count; i++)
            {
                if (dlRes.AL_Type[i] == 1)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Red;
                    /*strGroupName = "liewen";
                    ResultLabel.Color = CogColorConstants.Red;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 2)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Green;
                    /* strGroupName = "posz";
                     ResultLabel.Color = CogColorConstants.Green;
                     ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 3)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Blue;
                    /*strGroupName = "liewenWP";
                    ResultLabel.Color = CogColorConstants.Green;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 4)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Cyan;
                    /* strGroupName = "poszWP";
                     ResultLabel.Color = CogColorConstants.Green;
                     ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 5)  //容易误判类别，屏蔽处理
                {
                    /* dlRes.AL_Rect[i].Color = CogColorConstants.Green;
                     strGroupName = "flaking";
                     ResultLabel.Color = CogColorConstants.Green;
                     ResultLabel.Font = new Font("arial", 10);*/
                }
                //    dlRes.AL_Rect[i].TipText = dlRes.AL_score[i].ToString();
                ResultLabel.X = dlRes.AL_Rect[i].CornerYX;
                ResultLabel.Y = dlRes.AL_Rect[i].CornerXY;
                ResultLabel.Text = strGroupName + ":" + Math.Round(dlRes.AL_score[i], 2).ToString();
                strGroupName += i;
                cogDisp.InteractiveGraphics.Add(dlRes.AL_Rect[i], strGroupName, false);
               // cogDisp.InteractiveGraphics.Add(ResultLabel, strGroupName, false);
              //  ResultLabel = new CogGraphicLabel();
            }
        }
        private void AddGrap(CogRecordsDisplay cogDisp, DLResult dlRes)
        {
            string strGroupName = "";
            cogDisp.Display.InteractiveGraphics.Clear();
             
            //创建文本
            CogGraphicLabel ResultLabel = new CogGraphicLabel();//创建标签对象

            //     ResultLabel.Text = "Label Test,添加文本测试";

            for (int i = 0; i < dlRes.AL_Rect.Count; i++)
            {
                if (dlRes.AL_Type[i] == 1)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Red;
                    /*strGroupName = "liewen";
                    ResultLabel.Color = CogColorConstants.Red;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 2)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Green;
                   /* strGroupName = "posz";
                    ResultLabel.Color = CogColorConstants.Green;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 3)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Blue;
                    /*strGroupName = "liewenWP";
                    ResultLabel.Color = CogColorConstants.Green;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 4)
                {
                    dlRes.AL_Rect[i].Color = CogColorConstants.Cyan;
                   /* strGroupName = "poszWP";
                    ResultLabel.Color = CogColorConstants.Green;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                else if (dlRes.AL_Type[i] == 5)  //容易误判类别，屏蔽处理
                {
                   /* dlRes.AL_Rect[i].Color = CogColorConstants.Green;
                    strGroupName = "flaking";
                    ResultLabel.Color = CogColorConstants.Green;
                    ResultLabel.Font = new Font("arial", 10);*/
                }
                //    dlRes.AL_Rect[i].TipText = dlRes.AL_score[i].ToString();
                ResultLabel.X = dlRes.AL_Rect[i].CornerYX;
                ResultLabel.Y = dlRes.AL_Rect[i].CornerXY;
                ResultLabel.Text = strGroupName + ":" + Math.Round(dlRes.AL_score[i], 2).ToString();
                strGroupName += i;
                cogDisp.Display.InteractiveGraphics.Add(dlRes.AL_Rect[i], strGroupName, false);
              //  cogDisp.Display.InteractiveGraphics.Add(ResultLabel, strGroupName, false);
              //  ResultLabel = new CogGraphicLabel();
            }
        }

        private void DLInfer(int jobIndex)
        {
            int cameraIndex = cup.p_CD.camInd[jobIndex];
            bool inferenceSucceeded = false;
            DL_result[jobIndex].AL_Rect.Clear();
            DL_result[jobIndex].AL_score.Clear();
            DL_result[jobIndex].AL_Type.Clear();
            DL_result[jobIndex].Al_bDiff.Clear();

            // bSureCheck[jobIndex] = cdl.det_infer_img_En(acqFIFO.hObjFXA[0, 0], ci8gAcq[jobIndex].Width, ci8gAcq[jobIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);
            if(cup.p_Cam[cameraIndex].iMonoType==0 && acqFIFO.bImgSrcData[cameraIndex]!=null)  //灰度图推理
                bSureCheck[jobIndex] = cdl.det_infer_img_ByteGray(acqFIFO.bImgSrcData[cameraIndex], acqFIFO.ci8gAcq[cameraIndex].Width, acqFIFO.ci8gAcq[cameraIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);
            else if(acqFIFO.bImgSrcData[cameraIndex] != null) //彩色图推理
                bSureCheck[jobIndex] = cdl.det_infer_img_ByteColor(acqFIFO.bImgSrcData[cameraIndex], acqFIFO.ci24ColorAcq[cameraIndex].Width, acqFIFO.ci24ColorAcq[cameraIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);

            if (!inferenceSucceeded)
                throw new InvalidOperationException($"Job{jobIndex}本轮深度推理失败，详见Model日志");

            if (DL_result[jobIndex].AL_Rect.Count > 0)
            {
                pmaRes[jobIndex].bOk = false;
            }
            else
            {
                pmaRes[jobIndex].bOk = true;
            }
            //连续运行只更新NG图像和信号
            //  if ( iTaskType!=3 || !pmaRes.bOk)
            {
                DirectShowImage(jobIndex);

            }
                
        }
        //离线文件推理
        private void DLInferOffLine(int jobIndex)
        {
            int cameraIndex = cup.p_CD.camInd[jobIndex];
            bool inferenceSucceeded = false;
            DL_result[jobIndex].AL_Rect.Clear();
            DL_result[jobIndex].AL_score.Clear();
            DL_result[jobIndex].AL_Type.Clear();
            DL_result[jobIndex].Al_bDiff.Clear();

            // bSureCheck[jobIndex] = cdl.det_infer_img_En(acqFIFO.hObjFXA[0, 0], ci8gAcq[jobIndex].Width, ci8gAcq[jobIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);
            if (cup.p_Cam[cameraIndex].iMonoType == 0 && acqFIFO.bImgSrcData[cameraIndex] != null)
                bSureCheck[jobIndex] = cdl.det_infer_img_ByteGray(acqFIFO.bImgSrcData[cameraIndex], acqFIFO.ci8gAcq[cameraIndex].Width, acqFIFO.ci8gAcq[cameraIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);
            else if (acqFIFO.bImgSrcData[cameraIndex] != null)
                bSureCheck[jobIndex] = cdl.det_infer_img_ByteColor(acqFIFO.bImgSrcData[cameraIndex], acqFIFO.ci24ColorAcq[cameraIndex].Width, acqFIFO.ci24ColorAcq[cameraIndex].Height, cup.p_DL.fThreshold, cup.p_DL.fThreshold, ref DL_result[jobIndex], out inferenceSucceeded);

            if (!inferenceSucceeded)
                throw new InvalidOperationException($"Job{jobIndex}本轮深度推理失败，详见Model日志");

            if (DL_result[jobIndex].AL_Rect.Count > 0)
            {
                pmaRes[jobIndex].bOk = false;
            }
            else
            {
                pmaRes[jobIndex].bOk = true;
            }
            //连续运行只更新NG图像和信号
            //  if ( iTaskType!=3 || !pmaRes.bOk)
            {
                DirectShowImage(jobIndex);

            }

        }


        // 新增事件，参数为 Job 索引
        public event Action<int> JobResultReady;

        // 新增获取方法
        public PMARes GetJobResult(int jobIndex)
        {
            if (jobIndex < 0 || jobIndex >= maxCameraNum)
                return new PMARes();
            return pmaRes[jobIndex];
        }


        // 1. 声明事件：参数 (工位索引, 错误描述)
        public event Action<int, string> VisionErrorOccurred;

        // 实时预览诊断事件：状态 0=首帧显示成功，-1=失败，2=线程已启动/等待首帧。
        public event Action<int, int, int, string> PreviewStatusChanged;

        // 2. 封装的触发方法（统一入口，方便后续加日志过滤）
        private void OnVisionError(int jobIndex, string errorMessage)
        {
            // 如果错误信息为空，给个默认值
            if (string.IsNullOrEmpty(errorMessage))
                errorMessage = "未知视觉错误";

            // 仍然保留旧的 strErrInfo 赋值，防止现有代码依赖它
            if (jobIndex >= 0 && jobIndex < strErrInfo.Length)
                strErrInfo[jobIndex] = errorMessage;

            // 触发事件（如果有订阅者）
            VisionErrorOccurred?.Invoke(jobIndex, errorMessage);
        }

        private void OnPreviewStatus(int jobIndex, int cameraIndex, int status, string message)
        {
            PreviewStatusChanged?.Invoke(jobIndex, cameraIndex, status, message);
        }

        private readonly DetectionStatistics detectionStatistics = new DetectionStatistics();
        public event Action<int> DetectionStatisticsChanged;
        public DetStat[] GetDetectionStatistics() => detectionStatistics.Snapshot();
        public long GetDetectionRunToken(int jobIndex) => detectionStatistics.Token(jobIndex);
        public bool ResetDetectionStatistics(int jobIndex)
        {
            for (int job = 0; job < maxJobNum; job++)
                if (IsJobBusy(job)) return false;
            return detectionStatistics.Reset(jobIndex);
        }
        public void FailDetectionStatistics(int jobIndex, long token)
        {
            CompleteDetectionStatistics(jobIndex, token, false, false);
        }
        private void CompleteDetectionStatistics(int jobIndex, long token, bool valid, bool ok)
        {
            if (!detectionStatistics.Finish(jobIndex, token, valid, ok)) return;
            // Statistics and logging listeners may never turn a completed detection into a failure.
            try { DetectionStatisticsChanged?.Invoke(jobIndex); }
            catch { }
        }
      //  public string strErrReson = "";

        //每通道独立执行运行
        public bool RunOneTimeSplite(int jobIndex)
        {            
            if (jobIndex < 0 || jobIndex >= maxCameraNum)
            {
                OnVisionError(jobIndex, $"运行失败: 任务序号超出范围");
                return false;
            }

            if (IsJobBusy(jobIndex))
            {
                strErrInfo[jobIndex] = "当前工位视觉任务未结束";
                OnVisionError(jobIndex, strErrInfo[jobIndex]); // ✅ 添加
                return false;
            }

            if (mCurrentRunState != RunState.RunningContinuous)
                mCurrentRunState = RunState.RunningOnce;

            int iCount = 0;
            int maxTimes = cup.p_RTSP.runTimeOut / 5;
            while (bActivateRun && iCount < maxTimes)
            {
                Thread.Sleep(5);
                iCount++;
            }

            inactiveTime = 0;       //只要运行了，就将不活跃次数置零
            if (!cup.p_VPPRTP.bVisionInfer)
            {
                bRunOneTimeFinished[jobIndex] = 0;
                SetJobBusy(jobIndex, true);
            }

            //2026年6月20日
       

            //2026年4月12日 设置线程运行  
            if (!RunOneTime(jobIndex))
            {
                SetJobBusy(jobIndex, false);
                bRunOneTimeFinished[jobIndex] = 2;
                OnVisionError(jobIndex, strErrInfo[jobIndex]); // ✅ 添加此处
                return false;
            }
            

            return true;
        }

        public bool RunOneTime(int jobIndex)
        {
            return RunOneTime(jobIndex, false);
        }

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
        }

        /// <summary>
        /// 执行所有启用的工位（同步模式）
        /// </summary>
        public bool RunOneTimeSpliteAll()
        {
            // 先检查所有工位是否都空闲（可选）
            for (int i = 0; i < maxCameraNum; i++)
            {
                if (cup.p_CD.bListProcess[i] && IsJobBusy(i))
                {
                    strErrInfo[i] = "工位正在执行中";
                    return false;
                }
            }

            bool allSuccess = true;
            // 遍历所有工位
            for (int jobIndex = 0; jobIndex < maxCameraNum; jobIndex++)
            {
                if (!cup.p_CD.bListProcess[jobIndex]) continue;

                // 执行单个工位（同步等待）
                if (!RunOneTime(jobIndex))
                {
                    allSuccess = false;
                    strErrInfo[jobIndex] = "执行失败";
                    continue;
                }

                // 等待该工位完成
                int count = 0;
                int maxTimes = cup.p_RTSP.runTimeOut / 5;
                while (bRunOneTimeFinished[jobIndex] != 2 && count < maxTimes)
                {
                    Thread.Sleep(5);
                    count++;
                }
                if (bRunOneTimeFinished[jobIndex] != 2)
                {
                    bRunOneTimeFinished[jobIndex] = 2; // 强制结束
                    allSuccess = false;
                    strErrInfo[jobIndex] = "超时";
                }
            }

            return allSuccess;
        }
        //VP执行一次运算
        public bool RunOneTime()
        {
            infer_start_time[iJobIndex] = new TimeSpan(DateTime.Now.Ticks); //计时开始


            if (mJM.JobsRunningState != CogJobsRunningStateConstants.None)
                return false;

            if (mCurrentRunState != RunState.RunningContinuous)
                mCurrentRunState = RunState.RunningOnce;

            while (bActivateRun)
            {
                Thread.Sleep(5);
            }
            try
            { 
                //st***20220812
                //   SetNextImageIndex(ImageInd); 
                inactiveTime = 0;       //只要运行了，就将不活跃次数置零

                //采集图像或者读取图像， 
                if (cup.p_VPPRTP.bAcqFromCam && acqFIFO.GrabOneFrameCogWithObj(bRecord, cup.p_CD.bListProcess,iJobIndex,cup.p_CD.camInd[iJobIndex]) ||
                    !cup.p_VPPRTP.bAcqFromCam && acqFIFO.GrabOneFrameCogWithObjFromFile(iFileIndex, cup.p_CD.bListProcess, cup.p_VPPRTP.iXBType))
                { 
                    ci8gAcq = acqFIFO._ci8gAcq;
               //     ci8gFX = acqFIFO.ci8gAcqFX; 
                    { 
                        SetVPPImage();

                        bRunOneTimeFinished[iJobIndex] = 0;
                        Thread.Sleep(10);  //st** 20220804
                        iJobIndex = 0;
                        mJM.Job(0).Run(); 
                    } 
                }
                else
                {
                    return false;
                } 
            }
            catch (Cognex.VisionPro.Exceptions.CogNotStoppedException)
            {
                // do nothing in this case - we're already running
                return false;
            }
            catch (Cognex.VisionPro.Exceptions.CogException ex)
            {
                if (mCurrentRunState != RunState.RunningContinuous)
                    mCurrentRunState = RunState.Stopped;
                strErrInfo[iJobIndex] = ResourceUtility.GetString("RtUnexpectedErrorQB") + ex.Message;
                return false;
            } 

            return true;

        }

        //设置VP的输入图像
        public void SetVPPImage(int jobIndex)
        {
            ConfigureLengthEdgePair(mJM.Job(jobIndex).VisionTool as CogToolGroup);
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            if (iCamIndex < 0 || iCamIndex >= cup.p_Cam.Length)
                throw new InvalidOperationException($"jobIndex={jobIndex} 相机映射无效：{iCamIndex}");
            ICogImage image = cup.p_Cam[iCamIndex].iMonoType == 0
                ? (ICogImage)acqFIFO.ci8gAcq[iCamIndex] : acqFIFO.ci24ColorAcq[iCamIndex];
            if (image == null || image.Width <= 0 || image.Height <= 0)
                throw new InvalidOperationException($"jobIndex={jobIndex} 没有当前图像，请先采集图像或回放");
            if (cup.p_Cam[iCamIndex].iMonoType==0 && acqFIFO.ci8gAcq[iCamIndex] !=null)
                ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogIPOneImageToolInfo"] as CogIPOneImageTool).InputImage = acqFIFO.ci8gAcq[iCamIndex];
            else
                ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogIPOneImageToolInfo"] as CogIPOneImageTool).InputImage = acqFIFO.ci24ColorAcq[iCamIndex];
        }


        //设置VP的输入图像
        public void SetVPPImage()
        {

            ((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogIPOneImageToolInfo"] as CogIPOneImageTool).InputImage =acqFIFO.ci8gAcq[cup.p_CD.camInd[iJobIndex]];

        }
     
       //VP执行连续运算
        public bool RunCont()
        {
            if (bContRun)
            {
                // Stop continuous
                mJM.Stop();
                mCurrentRunState = RunState.Stopped;
                bContRun = false;
                // note that mJM_Stopped will be called when job manager has completed this stop

                return false;
            }
            else
            {
                // update control state here to prevent an error from a quick button doubleclick
                //  mCurrentRunState = RunState.RunningContinuous;
                bContRun = true;
                mCurrentRunState = RunState.RunningContinuous;

                try
                {
                    mJM.RunContinuous();
                }
                catch (Cognex.VisionPro.Exceptions.CogNotStoppedException)
                {
                    // do nothing in this case - we're already running
                }
                catch (Cognex.VisionPro.Exceptions.CogException ex)
                {
                    mCurrentRunState = RunState.Stopped;
                    strErrInfo[iJobIndex] = ResourceUtility.GetString("RtUnexpectedErrorQB") + ex.Message;
                }
                return true;
            }
        }

       
        public bool _bContRun
        {
            set { bContRun = value; }
            get { return bContRun; }
        }
        #endregion


        #region  初始化以及VP设置相关
        //变量初始化，空间加载后_Load 事件中调用
        private void initVar()
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                ci8gAcq[i] = new CogImage8Grey();
            }
          /*  for (int i = 0; i < maxCameraNum; i++)
            {
                ci8gFX[i] = new CogImage8Grey();
            }*/
           /* for (int i = 0; i < 6; i++)
            {
                hObjFX[i] = new HObject();
            }*/
            acqFIFO._ci8gAcq = ci8gAcq;
            
        
            InitPreviewLocks();   // 初始化预览锁数组
            vpRes.iResCode = new int[maxCameraNum];
            //vpRes.TF = new CogTransform2DLinear[maxCameraNum];

            // 初始化 DL_result 数组每个元素
            for (int i = 0; i < maxCameraNum; i++)
            {
               // if (DL_result[i] == null)
                    DL_result[i] = new DLResult();
                // 确保内部 List 不为 null（如果 DLResult 构造函数未初始化）
                if (DL_result[i].AL_Rect == null)
                    DL_result[i].AL_Rect = new List<CogRectangleAffine>();
                if (DL_result[i].AL_score == null)
                    DL_result[i].AL_score = new List<float>();
                if (DL_result[i].AL_Type == null)
                    DL_result[i].AL_Type = new List<int>();
                if (DL_result[i].Al_bDiff == null)
                    DL_result[i].Al_bDiff = new List<bool>();
            }

            // 如果也有 pmaRes 数组，同样初始化
            for (int i = 0; i < maxCameraNum; i++)
            {
             //   if (pmaRes[i] == null)
                    pmaRes[i] = new PMARes();
            }

        }
      
      
        //侧面是否使用光度立体法
        public void SetUseFX(bool bUseFX)
        {

            (mJM.Job(0).VisionTool as CogToolGroup).SetScriptTerminalData("bInputFX", bUseFX);

        }
        //是否使用相机数据
        public void SetFromCam(bool bAcqFromCam)
        {
            string error;
            if (!SetFromCam(bAcqFromCam, out error))
                OnVisionError(-1, error);
        }

        public bool SetFromCam(bool bAcqFromCam, out string error)
        {
            error = null;
            int jobIndex = -1;
            int jobCount = -1;
            var groups = new CogToolGroup[maxJobNum];
            var previous = new bool[maxJobNum];
            int lastAttemptedJob = -1;
            try
            {
                if (cup == null)
                    throw new InvalidOperationException("用户参数未初始化");
                if (!cup.p_VPPRTP.bVisionInfer)
                    return true;
                if (mJM == null)
                    throw new InvalidOperationException("视觉工程未初始化");
                jobCount = mJM.JobCount;
                if (cup.p_CD.bListProcess == null || cup.p_CD.bListProcess.Length < maxJobNum)
                    throw new InvalidOperationException("工位启用状态数组无效");

                // 数据源为全局设置，先校验全部启用工位，不使用显示选择中的 -1/预留索引。
                bool hasEnabledJob = false;
                for (jobIndex = 0; jobIndex < maxJobNum; jobIndex++)
                {
                    if (!cup.p_CD.bListProcess[jobIndex]) continue;
                    hasEnabledJob = true;
                    if (jobIndex >= jobCount)
                        throw new InvalidOperationException("视觉工程缺少已启用工位的Job");
                    groups[jobIndex] = mJM.Job(jobIndex).VisionTool as CogToolGroup;
                    if (groups[jobIndex] == null)
                        throw new InvalidOperationException("Job的VisionTool不是CogToolGroup");
                    object value = null;
                    if (!groups[jobIndex].GetScriptTerminalData("bAcqFromCam", ref value))
                    {
                        // 当前长度VPP由外部SetVPPImage提供图像，兼容不含旧数据源端子的工程。
                        groups[jobIndex] = null;
                        continue;
                    }
                    if (!(value is bool))
                        throw new InvalidOperationException("bAcqFromCam端子不是Boolean类型");
                    previous[jobIndex] = (bool)value;
                }
                if (!hasEnabledJob)
                    throw new InvalidOperationException("没有已启用的Job0/Job1");

                for (jobIndex = 0; jobIndex < maxJobNum; jobIndex++)
                {
                    if (groups[jobIndex] == null) continue;
                    lastAttemptedJob = jobIndex;
                    if (!groups[jobIndex].SetScriptTerminalData("bAcqFromCam", bAcqFromCam))
                        throw new InvalidOperationException("写入bAcqFromCam端子失败");
                }
                return true;
            }
            catch (Exception ex)
            {
                error = $"修改数据源失败：jobIndex={jobIndex}, jobCount={jobCount}, selectedJobIndex={iJobIndex}, {ex}";
                for (int rollbackJob = 0; rollbackJob <= lastAttemptedJob; rollbackJob++)
                {
                    if (groups[rollbackJob] == null) continue;
                    try
                    {
                        if (!groups[rollbackJob].SetScriptTerminalData("bAcqFromCam", previous[rollbackJob]))
                            throw new InvalidOperationException("恢复bAcqFromCam端子失败");
                    }
                    catch (Exception rollbackError)
                    {
                        error += $"\n恢复数据源失败：jobIndex={rollbackJob}, {rollbackError}";
                    }
                }
                return false;
            }
        }
        public int iModelRole = -1;
     

        //主窗体InitVisionControl()中调用
        public void SetAcqFIFO(ImgAcqFIFO _acqFIFO)
        {
            acqFIFO = _acqFIFO;
        }


        //2024年8月27日  根据设定的匣钵类型对多模板匹配搜索集进行设置
        //   CogPMAlignMultiTool pmaMTGrey;

        //设置推理模式
        //设置推理模式
        public void SetVPInferModel(bool bVisionInfer, bool bDeepInfer)
        {

            cup.p_VPPRTP.bVisionInfer = bVisionInfer;
            cup.p_VPPRTP.bDeepInfer = bDeepInfer;
            
        }
        public void UnloadVisionInfer()
        {
            if (mJM != null)
            {
                AttachToJobManager(false);
                mJM.Shutdown();
                mJM = null;
                mStarted = false;
            }
            mInitError = -1;  // 标记未初始化

            // 注意：不要关闭 cogRDMain 等显示控件，只释放推理引擎
        }
        public void SetVPInferModel(int iType)
        {
         }
 

        #endregion

        #region  VP工具相关设置

      
        public CogPMAlignTool _pmaMT
        {           
            //  set { ((mJM.Job(0).VisionTool as CogToolGroup).Tools["CogPMAlignMultiTool1"] as CogPMAlignMultiTool) = value; }
            get { return ((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool); }

        }

        public CogBlobTool _blobCalib
        {
            //  set { ((mJM.Job(0).VisionTool as CogToolGroup).Tools["CogPMAlignMultiTool1"] as CogPMAlignMultiTool) = value; }
            get { return (((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogToolBlock1"] as CogToolBlock).Tools["CogBlobTool1"] as CogBlobTool); }

        }
        
        public CogCalibNPointToNPointTool _NpointCalibTool
        {
            get {                // 假设 9 点标定工具位于 Job 0 的 CogToolBlock 中
                  return ((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool); 

            }
        }
        public bool setNpointCalibTool(CogCalibNPointToNPointTool NPointTool, int jobIndex)
        {

            try
            {
                CogCalibNPointToNPointTool current = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool;
                if (object.ReferenceEquals(current, NPointTool))
                    return true;
                //     var clonedTool = CogSerializer.(NPointTool) as CogCalibNPointToNPointTool;
                (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] = NPointTool;
                return true;
            }
            catch(Exception ex)
            {
                OnVisionError(jobIndex, $"9点标定失败: {ex.Message}");
                return false;
            }
        }
        public bool setBlob(CogBlobTool blobT,int jobIndex)
        {
            try
            {
                (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogBlobTool1"] = blobT;
                return true;
            }
            catch
            {
                return false;
            }
        }


        #region PMA 相关设置与操作
        public bool SkipImageUpdateForCurrentRun { get; set; } = false;
        public bool setPMA(CogPMAlignTool pma,int jobIndex)
        {
            try
            {
                CogToolGroup toolGroup = mJM.Job(jobIndex).VisionTool as CogToolGroup;
                if (toolGroup == null)
                {
                    if (jobIndex >= 0 && jobIndex < strErrInfo.Length)
                    {
                        strErrInfo[jobIndex] = "PMA写回失败: 当前Job不是CogToolGroup";
                        OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                    }
                    return false;
                }
                if (pma == null)
                {
                    if (jobIndex >= 0 && jobIndex < strErrInfo.Length)
                    {
                        strErrInfo[jobIndex] = "PMA写回失败: CogPMAlignTool为空";
                        OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                    }
                        return false;
                }

                CogPMAlignTool current = toolGroup.Tools["CogPMAlignTool1"] as CogPMAlignTool;
                
               
                if (object.ReferenceEquals(current, pma))
                    return true;

                toolGroup.Tools["CogPMAlignTool1"] = pma;
                return true;
            }
            catch (Exception ex)
            {
                if (jobIndex >= 0 && jobIndex < strErrInfo.Length) { 
                    strErrInfo[jobIndex] = "PMA写回异常: " + ex.Message;
                    OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                }
                return false;
            }
        }

        //设置PMA训练参数
        private void SetPMAErrInfo(int jobIndex, string message)
        {
            if (jobIndex >= 0 && jobIndex < strErrInfo.Length)
            {
                strErrInfo[jobIndex] = message;
            }
               
        }

        CogPMAlignTool[] pma = new CogPMAlignTool[2];

        private bool TryGetJobToolGroup(int jobIndex, string operation,
            out CogToolGroup toolGroup, out string error)
        {
            toolGroup = null;
            error = null;
            if (jobIndex < 0 || jobIndex >= maxJobNum)
            {
                error = $"{operation}拒绝：jobIndex={jobIndex} 不在有效工位范围[0,{maxJobNum - 1}]";
                return false;
            }

            if (mJM == null)
            {
                error = $"{operation}失败：视觉工程未初始化，jobIndex={jobIndex}";
                return false;
            }

            try
            {
                toolGroup = mJM.Job(jobIndex).VisionTool as CogToolGroup;
                if (toolGroup == null)
                {
                    error = $"{operation}失败：jobIndex={jobIndex} 的 VisionTool 不是 CogToolGroup";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = $"{operation}失败：jobIndex={jobIndex} 的 Job 未初始化，exception={ex}";
                return false;
            }
        }

        private bool TryGetPMAToolForJob(int jobIndex, string operation,
            out CogPMAlignTool pmaTool, out string error)
        {
            pmaTool = null;
            error = null;
            if (pma == null || jobIndex < 0 || jobIndex >= pma.Length)
            {
                error = $"{operation}失败：PMA数组索引无效，jobIndex={jobIndex}, " +
                    $"pmaLength={(pma == null ? 0 : pma.Length)}, maxJobNum={maxJobNum}";
                return false;
            }

            CogToolGroup toolGroup;
            if (!TryGetJobToolGroup(jobIndex, operation, out toolGroup, out error))
                return false;

            try
            {
                pmaTool = toolGroup.Tools["CogPMAlignTool1"] as CogPMAlignTool;
                if (pmaTool == null)
                {
                    error = $"{operation}失败：jobIndex={jobIndex} 未找到 CogPMAlignTool1，" +
                        $"pmaLength={pma.Length}";
                    return false;
                }
                pma[jobIndex] = pmaTool;
                return true;
            }
            catch (Exception ex)
            {
                error = $"{operation}失败：jobIndex={jobIndex} 获取 CogPMAlignTool1 异常，" +
                    $"pmaLength={pma.Length}, exception={ex}";
                return false;
            }
        }

        private void ReportPMAValidationError(int jobIndex, string error)
        {
            OnVisionError(jobIndex, error ?? "PMA操作失败：未知校验错误");
        }

        private CogPMAlignTool GetPMATool(int jobIndex)
        {
            try
            {
                if (jobIndex < 0 || jobIndex >= maxCameraNum)
                {
                    SetPMAErrInfo(jobIndex, "PMA job index is invalid");
                    return null;
                }

                CogToolGroup toolGroup = mJM.Job(jobIndex).VisionTool as CogToolGroup;
                if (toolGroup == null)
                {
                    SetPMAErrInfo(jobIndex, "Current Job is not CogToolGroup, cannot check PMA");
                    return null;
                }

                pma[jobIndex] = toolGroup.Tools["CogPMAlignTool1"] as CogPMAlignTool;
                if (pma[jobIndex] == null)
                {
                    SetPMAErrInfo(jobIndex, "CogPMAlignTool1 not found, cannot check PMA");
                    return null;
                }

                return pma[jobIndex];
            }
            catch (Exception ex)
            {
                SetPMAErrInfo(jobIndex, "PMA train state check exception: " + ex);
                return null;
            }
        }

        private bool IsPMARunAlgorithmMatched(CogPMAlignTool pma, int jobIndex)
        {
            CogPMAlignTrainAlgorithmConstants trainAlg = pma.Pattern.TrainAlgorithm;
            CogPMAlignRunAlgorithmConstants runAlg = pma.RunParams.RunAlgorithm;

            if (runAlg == CogPMAlignRunAlgorithmConstants.PatMax &&
                trainAlg == CogPMAlignTrainAlgorithmConstants.PatQuick)
            {
                SetPMAErrInfo(jobIndex, "PMA was not trained for PatMax. Set TrainAlg to PatMaxAndPatQuick, retrain and save VPP");
                OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                return false;
            }

            if (runAlg == CogPMAlignRunAlgorithmConstants.PatQuick &&
                trainAlg == CogPMAlignTrainAlgorithmConstants.PatMax)
            {
                SetPMAErrInfo(jobIndex, "PMA was not trained for PatQuick. Set TrainAlg to PatMaxAndPatQuick, retrain and save VPP");
                OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                return false;
            }

            return true;
        }

        private bool IsPMATrained(int jobIndex)
        {
            CogPMAlignTool pma = GetPMATool(jobIndex);
            if (pma == null)
            {
                OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                return false; 
            }

            if (pma.Pattern == null)
            {
                SetPMAErrInfo(jobIndex, "PMA Pattern is null, cannot run");
                OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                return false;
            }

            if (!pma.Pattern.Trained)
            {
                SetPMAErrInfo(jobIndex, "PMA pattern is not trained. Retrain and save VPP");
                OnVisionError(jobIndex, $"{strErrInfo[jobIndex]}");
                return false;
            }

            return IsPMARunAlgorithmMatched(pma, jobIndex);
        }

        public bool CheckPMATrained(int jobIndex)
        {
            return IsPMATrained(jobIndex);
        }

        public void SetPMATrainParam(PMAlignParam pmaParam, int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "设置PMA训练参数", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                //设置训练参数
                pma[jobIndex].Pattern.GrainLimitAutoSelect = pmaParam.TrainAutoGrun;
                pma[jobIndex].Pattern.GrainLimitCoarse = pmaParam.TrainCoarse;
                pma[jobIndex].Pattern.GrainLimitFine = pmaParam.TrainFine;
                pma[jobIndex].Pattern.EdgeThreshold = pmaParam.TrainEdgeThre;
                pma[jobIndex].Pattern.AutoEdgeThresholdEnabled = pmaParam.TrainAutoEdgeThre;
                pma[jobIndex].Pattern.IgnorePolarity = pmaParam.TrainPolarity;
                switch (pmaParam.TrainAlg)
                {
                    case 0:
                        pma[jobIndex].Pattern.TrainAlgorithm = CogPMAlignTrainAlgorithmConstants.PatMax;
                        break;
                    case 1:
                        pma[jobIndex].Pattern.TrainAlgorithm = CogPMAlignTrainAlgorithmConstants.PatQuick;
                        break;
                    case 2:
                        pma[jobIndex].Pattern.TrainAlgorithm = CogPMAlignTrainAlgorithmConstants.PatMaxAndPatQuick;
                        break;
                } 
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex,
                    $"设置PMA训练参数失败：jobIndex={jobIndex}, pmaLength={pma.Length}, exception={ex}");
            //    MessageBox.Show(ex.Message.ToString());
            }
        }

        //设置PMA训练参数
        public void SetPMARunParam(PMAlignParam pmaParam, int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "设置PMA运行参数", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                //设置运行参数

                switch (pmaParam.RunAlg)
                {
                    case 0:
                        pma[jobIndex].RunParams.RunAlgorithm = CogPMAlignRunAlgorithmConstants.PatMax;
                        break;
                    case 1:
                        pma[jobIndex].RunParams.RunAlgorithm = CogPMAlignRunAlgorithmConstants.PatQuick;
                        break;
                    case 2:
                        pma[jobIndex].RunParams.RunAlgorithm = CogPMAlignRunAlgorithmConstants.BestTrained;
                        break;
                }
                pma[jobIndex].RunParams.AutoEdgeThresholdEnabled = pmaParam.RunAutoEdgeThre;
                pma[jobIndex].RunParams.ScoreUsingClutter = pmaParam.RunArt;
                pma[jobIndex].RunParams.EdgeThreshold = pmaParam.RunEdgeThre;
                pma[jobIndex].RunParams.ContrastThreshold = pmaParam.RunConstractThre;
                pma[jobIndex].RunParams.ApproximateNumberToFind = pmaParam.RunSearchNum;
                if(pmaParam.RunScoreThre>0.6)
                    pma[jobIndex].RunParams.AcceptThreshold = pmaParam.RunScoreThre-0.3;
                else
                    pma[jobIndex].RunParams.AcceptThreshold = pmaParam.RunScoreThre;
                if (pmaParam.RunEnableAngle)
                {
                    pma[jobIndex].RunParams.ZoneAngle.Configuration = CogPMAlignZoneConstants.LowHigh;
                }
                else
                {
                    pma[jobIndex].RunParams.ZoneAngle.Configuration = CogPMAlignZoneConstants.Nominal;
                }
                pma[jobIndex].RunParams.ZoneAngle.Low = pmaParam.RunAngleD * Math.PI / 180;
                pma[jobIndex].RunParams.ZoneAngle.High = pmaParam.RunAngleU * Math.PI / 180;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex,
                    $"PMA操作失败: jobIndex={jobIndex}, pmaLength={(pma == null ? 0 : pma.Length)}, " +
                    $"maxJobNum={maxJobNum}, exception={ex}");
            //    MessageBox.Show(ex.Message.ToString());
            }
        }

        public void SetPMAParam(PMAlignParam pmaParam, int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "设置PMA参数", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            SetPMATrainParam(pmaParam, jobIndex);
            SetPMARunParam(pmaParam, jobIndex);

        }

        //2026年6月19日 更新九点标定坐标系后重新模式训练
        public bool ReTrainPMAWithUpdateCS(int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "更新坐标系后训练PMA", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return false;
            }

            try
            {
                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
                nPointTool[jobIndex] = ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool);
                nPointTool[jobIndex].InputImage = PreViewOnePMATrainImageFromFile(jobIndex); //读取PMA原训练图像
                nPointTool[jobIndex].Run();
                pma[jobIndex].Pattern.TrainImage = nPointTool[jobIndex].OutputImage;
                pma[jobIndex].Pattern.Train();
               //  mJM.Job(jobIndex).Run();
                return true;
            }
            catch(Exception ex)
            {
                OnVisionError(jobIndex, $"模板训练失败：jobIndex={jobIndex}, exception={ex}");
                return false;
            }
        }
      //  CogPMAlignTool[] pma = new CogPMAlignTool[maxCameraNum];
        public void ReTrainPMA(int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "训练PMA模板", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
                pma[jobIndex].Pattern.Train();
               //  mJM.Job(jobIndex).Run();
                SaveTrainImage(jobIndex, pma[jobIndex]);
                ShowPMATrainImage(pma[jobIndex], jobIndex);
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"模板训练失败：jobIndex={jobIndex}, exception={ex}");
              //  MessageBox.Show(ex.Message);
            }
        }

        CogCalibNPointToNPointTool[] nPointTool = new CogCalibNPointToNPointTool[2];

        public void ExtraTrainImage(int jobIndex,bool bFrmCam,bool bLock)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "提取PMA训练图像", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                // 新训练图必须与生产检测使用相同的彩色/灰度输入和前处理链。
                // 不运行PMA即可取训练图，避免“未训练所以无法重新训练”。
                if (bFrmCam || !bLock)
                {
                    if (bFrmCam && !PreViewOneImage(jobIndex)) return;
                    bool reserved = false;
                    try
                    {
                        BeginLengthParameterOperation();
                        reserved = true;
                        RefreshCurrentLengthInput(jobIndex, false);
                        pma[jobIndex] = pmaTool;
                        pmaTool.Pattern.TrainImage = pmaTool.InputImage;
                        ShowPMATrainImage(pmaTool, jobIndex);
                    }
                    finally { if (reserved) EndLengthParameterOperation(); }
                    return;
                }
                nPointTool[jobIndex] = ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool);

                //实采图像
                if (bFrmCam)
                {
                    //重新采集一帧图像，不管是否Lock都重新抓取
                    bool ret = PreViewOneImage(jobIndex);
                    if (bLock)
                    {
                       
                    }
                    else
                    {

                    }
                    nPointTool[jobIndex].InputImage = acqFIFO.ci8gAcq[cup.p_CD.camInd[jobIndex]];
                }
                else
                {
                    if (bLock)
                    {
                        nPointTool[jobIndex].InputImage = PreViewOnePMATrainImageFromFile(jobIndex);
                    }
                    else
                    {
                        nPointTool[jobIndex].InputImage = acqFIFO.ci8gAcq[cup.p_CD.camInd[jobIndex]];
                    }
                    
                }


                nPointTool[jobIndex].Run();

                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
                //pma[jobIndex].InputImage= nPointTool[jobIndex].OutputImage;
                pma[jobIndex].Pattern.TrainImage = nPointTool[jobIndex].OutputImage;
                //pma.InputImage = nPointTool.OutputImage;
                ShowPMAInputImage(pma[jobIndex], jobIndex);
            }
            catch(Exception ex)
            {
                OnVisionError(jobIndex, $"提取定位训练图像：jobIndex={jobIndex}, exception={ex}");
            }
        }
        private void ShowPMAInputImage(CogPMAlignTool pma, int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = pma.CreateCurrentRecord().SubRecords["InputImage"];
                        cogRDMainUser.BackColor= Color.Black;
                        cogRDMainUser.Fit(false);
                    }
                    break;
                case 1:
                    cogRDSub1.Record = pma.CreateCurrentRecord().SubRecords["InputImage"];
                    //  cogRDSub1.Image = ci8gAcq[iCamIndex];
                    cogRDSub1.Fit(false);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        private void ShowPMATrainImage(CogPMAlignTool pma,int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0: 
                    {                       
                        cogRDMainUser.Record = pma.CreateCurrentRecord().SubRecords["TrainImage"]; ;
                        cogRDMainUser.Fit(false);
                    }
                    break;
                case 1:
                    cogRDSub1.Record = pma.CreateCurrentRecord().SubRecords["TrainImage"]; 
                    //  cogRDSub1.Image = ci8gAcq[iCamIndex];
                    cogRDSub1.Fit(false);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        public void SaveTrainImage(int jobIndex, CogPMAlignTool pma)
        {
          //  if (bRecord)
            {
                string strFile = cup.p_Paf.strResSavePath + "\\PMATrain_" + jobIndex.ToString() + ".jpg";
                if (cup.p_CD.bListProcess[jobIndex] && pma.Pattern.TrainImage != null)
                {
                    mImageFile.Open(strFile, CogImageFileModeConstants.Write);                   
                    mImageFile.Append(acqFIFO.CogFlipRotateIm(pma.Pattern.TrainImage,jobIndex));
                    mImageFile.Close();
                }
            }
        }

        public void SaveTrainImageFiles(string folderPath)
        {
            for (int jobIndex = 0; jobIndex < maxCameraNum; jobIndex++)
            {
                if (!cup.p_CD.bListProcess[jobIndex]) continue;
                try
                {
                    pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
                    if (pma == null || pma[jobIndex].Pattern == null || pma[jobIndex].Pattern.TrainImage == null)
                        continue;

                    string fileName = $"Job{jobIndex}_Train.jpg";
                    string fullPath = Path.Combine(folderPath, fileName);
                    using (CogImageFile imgFile = new CogImageFile())
                    {
                        imgFile.Open(fullPath, CogImageFileModeConstants.Write);
                        // 保存时可选旋转/翻转，这里直接保存原图
                        imgFile.Append(pma[jobIndex].Pattern.TrainImage);
                        imgFile.Close();
                    }
                }
                catch (Exception ex)
                {
                    OnVisionError(jobIndex, $"保存训练图像失败: {ex.Message}");
                }
            }
        }

        public void SaveBGTrainImageFiles(string folderPath)
        {
            for (int jobIndex = 0; jobIndex < maxCameraNum; jobIndex++)
            {
                //此处编号有问题

                if (!cup.p_CD.bListProcess[jobIndex]) continue;
                try
                {
                    CogToolBlock ctb = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogToolBlock2"] as CogToolBlock;
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).DisabledTools.Remove(ctb);

                    CogAffineTransformTool cogTrans = ctb.Tools["CogAffineTransformTool1"] as CogAffineTransformTool;
                     
                    ctb.Run();
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).DisabledTools.Add(ctb);
                    CogImage8Grey cogIm = (ctb.Tools[1] as CogIPOneImageTool).OutputImage as CogImage8Grey; 
                    string strImageFile =Path.Combine( folderPath ,((jobIndex == 0) ? "sourceBGImgA.jpg" : "sourceBGImgB.jpg"));
                    mImageFile.Open(strImageFile, CogImageFileModeConstants.Write);
                    mImageFile.Append(acqFIFO.CogFlipRotateIm(cogIm, iJobIndex));
                    mImageFile.Close();
                }
                catch (Exception ex)
                {
                    OnVisionError(iJobIndex, $"获取模板区域失败{ex.Message}"); 
                }
            }

        }

        public bool ReRunPMA(int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "重新运行PMA", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return false;
            }

            pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
            if (!IsPMATrained(jobIndex))
                return false;
            pma[jobIndex].Run();
            if (pma[jobIndex].Results.Count > 0)
            {
                pmaRes[jobIndex].bLocated = true;
                pmaRes[jobIndex].dPMAScore = pma[jobIndex].Results[0].Score;
                pmaRes[jobIndex].dTX = pma[jobIndex].Results[0].GetPose().TranslationX;
                pmaRes[jobIndex].dTY = pma[jobIndex].Results[0].GetPose().TranslationY;
                pmaRes[jobIndex].dTR = pma[jobIndex].Results[0].GetPose().Rotation;
                if (pmaRes[jobIndex].dPMAScore < pma[jobIndex].RunParams.AcceptThreshold+0.3)
                {   pmaRes[jobIndex].bLocated = false;
                    pmaRes[jobIndex].dPMAScore -= 0.3;
                }
                    
            } 

            ShowPMARunImage(pma[jobIndex], jobIndex);
           return pmaRes[jobIndex].bLocated;
        }

        public void SetPMASearchRegion(int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "提取PMA测试图像", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                nPointTool[jobIndex] = ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool);


                nPointTool[jobIndex].InputImage = acqFIFO.ci8gAcq[cup.p_CD.camInd[jobIndex]];


                nPointTool[jobIndex].Run();

                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;

                ShowPMACurrentInputImage(pma[jobIndex], jobIndex);
            }
            catch(Exception ex)
            { OnVisionError(jobIndex, $"提取定位测试图像失败: {ex.Message}"); }
        }
        #endregion

        #region  精定位相关设置
        private void ShowPMARunImage(CogPMAlignTool pma, int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = pma.CreateLastRunRecord().SubRecords["InputImage"];
                        cogRDMainUser.BackColor = Color.Black;
                        cogRDMainUser.Fit(true);
                    }
                    break;
                case 1:
                    cogRDSub1.Record = pma.CreateLastRunRecord().SubRecords["InputImage"];
                    cogRDSub1.BackColor = Color.Black;
                    cogRDSub1.Fit(true);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }
        private void ShowPMACurrentInputImage(CogPMAlignTool pma, int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = pma.CreateCurrentRecord().SubRecords["InputImage"];
                        cogRDMainUser.BackColor = Color.Black;
                        cogRDMainUser.Fit(true);
                    }
                    break;
                case 1:
                    cogRDSub1.Record = pma.CreateCurrentRecord().SubRecords["InputImage"];
                    cogRDSub1.BackColor = Color.Black;
                    cogRDSub1.Fit(true);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        //显示边缘定位工具的输入图像，可编辑边缘搜索区域
        private void BeginLengthParameterOperation()
        {
            lock (vppJobCompletionLock)
            {
                if (mJM == null || !cup.p_VPPRTP.bVisionInfer)
                    throw new InvalidOperationException("长度测量工程未就绪");
                if (AnyJobBusy() || mJM.JobsRunningState != CogJobsRunningStateConstants.None)
                    throw new InvalidOperationException("当前检测或参数操作未结束");
                for (int i = 0; i < maxJobNum; i++) jobBusy[i] = true;
            }
        }

        private void EndLengthParameterOperation()
        {
            lock (vppJobCompletionLock)
                for (int i = 0; i < maxJobNum; i++) jobBusy[i] = false;
        }

        private CogToolGroup RefreshCurrentLengthInput(int jobIndex, bool locate = true)
        {
            if (jobIndex >= 0 && jobIndex < maxJobNum) lengthCalibrationInputReady[jobIndex] = false;
            CogToolGroup group;
            string error;
            if (!TryGetJobToolGroup(jobIndex, "更新长度测量图像", out group, out error))
                throw new InvalidOperationException(error);
            SetVPPImage(jobIndex);
            foreach (string name in new[] { "CogIPOneImageToolInfo", "CogImageConvertTool1", "CogPMAlignTool1", "CogFixtureTool1" })
            {
                if (!locate && name == "CogPMAlignTool1") return group;
                ICogTool tool = group.Tools[name];
                if (tool == null || group.DisabledTools.Contains(tool))
                    throw new InvalidOperationException($"测量前置工具{name}不存在或已禁用");
                tool.Run();
                if (tool.RunStatus.Result != CogToolResultConstants.Accept)
                    throw new InvalidOperationException($"{name}运行失败：{tool.RunStatus.Message}", tool.RunStatus.Exception);
                if (tool is CogPMAlignTool pmaTool && (pmaTool.Results == null || pmaTool.Results.Count == 0))
                    throw new InvalidOperationException("PMA未找到定位模板，请检查图像方向、模板和搜索区域");
            }
            lengthCalibrationInputReady[jobIndex] = true;
            return group;
        }

        public bool TryMeasureCurrentLength(int jobIndex, out LengthMeasurementResult measurement, out string error)
        {
            measurement = null;
            error = null;
            bool reserved = false;
            try
            {
                BeginLengthParameterOperation();
                reserved = true;
                var group = RefreshCurrentLengthInput(jobIndex);
                group.Run();
                measurement = ReadLengthMeasurement(jobIndex);
                lengthFailureReasons[jobIndex] = null;
                return true;
            }
            catch (Exception ex)
            {
                SetLengthFailure(jobIndex, ex);
                error = $"jobIndex={jobIndex} 当前图像测量失败：{ex}";
                return false;
            }
            finally { if (reserved) EndLengthParameterOperation(); }
        }

        public void ShowCurrentLengthMeasurement(int jobIndex, LengthMeasurementResult measurement)
        {
            var display = jobIndex == 0 ? (iModelRole == 10 ? cogRDMain.Display : cogRDMainUser) : cogRDSub1;
            var group = (CogToolGroup)mJM.Job(jobIndex).VisionTool;
            if (lengthCalibrationInputReady[jobIndex])
                display.Image = ((CogFixtureTool)group.Tools["CogFixtureTool1"]).OutputImage;
            display.StaticGraphics.Clear();
            display.InteractiveGraphics.Clear();
            if (lengthCalibrationInputReady[jobIndex])
            {
                for (int edge = 1; edge <= 2; edge++)
                {
                    var tool = (CogCaliperTool)group.Tools["CogCaliperTool" + edge];
                    var region = (CogRectangleAffine)tool.Region.CopyBase(CogCopyShapeConstants.All);
                    region.Color = tool.Results != null && tool.Results.Count > 0 ? CogColorConstants.Green : CogColorConstants.Red;
                    display.StaticGraphics.Add(region, "LengthRegions");
                    var name = new CogGraphicLabel();
                    name.SelectedSpaceName = region.SelectedSpaceName;
                    name.SetXYText(region.CenterX, region.CenterY - region.SideYLength / 2 - 30,
                        $"边缘{edge} {tool.RunParams.Edge0Polarity}");
                    name.Color = region.Color;
                    display.StaticGraphics.Add(name, "LengthRegions");
                }
                var pmaTool = (CogPMAlignTool)group.Tools["CogPMAlignTool1"];
                var pose = pmaTool.Results[0].GetPose();
                var origin = new CogPointMarker();
                origin.SelectedSpaceName = "@";
                origin.SetCenterRotationSize(pose.TranslationX, pose.TranslationY, pose.Rotation, 30);
                origin.Color = CogColorConstants.Green;
                display.StaticGraphics.Add(origin, "LengthPMA");
                var pmaLabel = new CogGraphicLabel();
                pmaLabel.SelectedSpaceName = "@";
                pmaLabel.SetXYText(pose.TranslationX + 30, pose.TranslationY - 30,
                    $"PMA {pmaTool.Results[0].Score:F3} / {pose.Rotation * 180 / Math.PI:F1}°");
                pmaLabel.Color = CogColorConstants.Green;
                display.StaticGraphics.Add(pmaLabel, "LengthPMA");
            }
            var status = new CogGraphicLabel();
            status.SelectedSpaceName = "#";
            status.SetXYText(20, 50, measurement == null ? GetLengthFailureSummary(jobIndex) : measurement.ToString());
            status.Color = measurement != null && measurement.IsOk ? CogColorConstants.Green : CogColorConstants.Red;
            status.Font = new Font("Microsoft YaHei", 18);
            display.StaticGraphics.Add(status, "LengthResult");
            if (!lengthCalibrationInputReady[jobIndex]) { display.Fit(false); return; }
            for (int edge = 0; edge < 2; edge++)
            {
                var tool = (CogCaliperTool)group.Tools["CogCaliperTool" + (edge + 1)];
                if (tool.Results == null || tool.Results.Count == 0 || tool.Results[0].Edge0 == null) continue;
                double x = tool.Results[0].Edge0.PositionX;
                double y = tool.Results[0].Edge0.PositionY;
                var line = new CogLineSegment();
                line.SelectedSpaceName = tool.Region.SelectedSpaceName;
                line.SetStartEnd(x, y - 80, x, y + 80);
                line.Color = CogColorConstants.Green;
                display.StaticGraphics.Add(line, "LengthEdges");
                var label = new CogGraphicLabel();
                label.SelectedSpaceName = line.SelectedSpaceName;
                label.SetXYText(x, y - 110, $"边缘{edge + 1}");
                label.Color = CogColorConstants.Green;
                display.StaticGraphics.Add(label, "LengthEdges");
            }
            display.Fit(false);
        }

        public bool SetFindLineSearchRegion(int jobIndex, int iLineIndex,int iTuneType)
        {
            bool reserved = false;
            try
            {
                BeginLengthParameterOperation();
                reserved = true;
                if (iLineIndex < 1 || iLineIndex > 2)
                    throw new ArgumentOutOfRangeException(nameof(iLineIndex), "请选择边缘1或边缘2");
                RefreshCurrentLengthInput(jobIndex);
                if (iTuneType == 0)
                {
                    CogFindLineTool cfl = ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool" + iLineIndex.ToString()] as CogFindLineTool);
                    ShowCFLCurrentInputImage(cfl, jobIndex);
                }
                else if (iTuneType == 1)
                {
                    CogCaliperTool cc = ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool" + iLineIndex.ToString()] as CogCaliperTool);
                    ShowCCCurrentInputImage(cc, jobIndex);
                }
                else throw new ArgumentOutOfRangeException(nameof(iTuneType));
                return true;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"定位边缘设置失败：jobIndex={jobIndex}, {ex}");
                return false;
            }
            finally { if (reserved) EndLengthParameterOperation(); }
        }

        // 测试只运行所选卡尺，不写参数、不运行另一侧、不结算长度/统计/IO。
        public bool TryTestCurrentLengthEdge(int jobIndex, int edge, out string detail, out string error)
        {
            detail = null;
            error = null;
            bool reserved = false;
            CogCaliperTool tool = null;
            try
            {
                BeginLengthParameterOperation();
                reserved = true;
                if (edge < 1 || edge > 2) throw new ArgumentOutOfRangeException(nameof(edge));
                var group = RefreshCurrentLengthInput(jobIndex);
                tool = (CogCaliperTool)group.Tools["CogCaliperTool" + edge];
                ValidateLengthSearchRegion(tool, edge);
                tool.Run();
                if (tool.RunStatus.Result != CogToolResultConstants.Accept)
                    throw new InvalidOperationException($"边缘{edge}运行失败：{tool.RunStatus.Message}", tool.RunStatus.Exception);
                if (tool.Results == null || tool.Results.Count == 0 || tool.Results[0].Edge0 == null)
                    throw new InvalidOperationException($"边缘{edge}未找到，结果数={tool.Results?.Count ?? 0}；请检查搜索区域、对比度阈值与极性");
                var found = tool.Results[0].Edge0;
                detail = $"找到边缘，坐标=({found.PositionX:F2},{found.PositionY:F2})，极性={tool.RunParams.Edge0Polarity}，对比度阈值={tool.RunParams.ContrastThreshold:F2}；参数修改请使用设置参数，完整长度请使用单次运行";
                ShowLengthEdge(tool, jobIndex, edge, false, $"边缘{edge} 找到边缘", true);
                return true;
            }
            catch (Exception ex)
            {
                error = $"jobIndex={jobIndex} {ex}";
                detail = $"边缘{edge} 测试失败：{ex.GetBaseException().Message}";
                if (tool != null) ShowLengthEdge(tool, jobIndex, edge, false, detail, false);
                return false;
            }
            finally { if (reserved) EndLengthParameterOperation(); }
        }

        private void ValidateLengthSearchRegion(CogCaliperTool tool, int edge)
        {
            var image = tool.InputImage;
            if (image == null) throw new InvalidOperationException($"边缘{edge}没有本轮输入图像");
            var region = tool.Region;
            var pixelFromRegion = image.GetTransform("#", region.SelectedSpaceName);
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            double[,] corners = { { region.CornerOriginX, region.CornerOriginY }, { region.CornerXX, region.CornerXY },
                { region.CornerYX, region.CornerYY }, { region.CornerOppositeX, region.CornerOppositeY } };
            for (int i = 0; i < 4; i++)
            {
                double x, y;
                pixelFromRegion.MapPoint(corners[i, 0], corners[i, 1], out x, out y);
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            if (double.IsNaN(minX) || double.IsNaN(minY) || double.IsInfinity(maxX) || double.IsInfinity(maxY) ||
                minX < 0 || minY < 0 || maxX > image.Width || maxY > image.Height)
                throw new InvalidOperationException($"边缘{edge}搜索区域超出本帧{image.Width}×{image.Height}原图：X={minX:F1}～{maxX:F1}，Y={minY:F1}～{maxY:F1}；请先核对定位，再用定位边缘设置调整区域");
        }

        private void ShowLengthEdge(CogCaliperTool tool, int jobIndex, int edge, bool editing, string status, bool found)
        {
            var display = jobIndex == 0 ? (iModelRole == 10 ? cogRDMain.Display : cogRDMainUser) : cogRDSub1;
            ClearRawImageDisplayGraphicsByJobIndex(jobIndex);
            if (display is CogRecordDisplay recordDisplay) recordDisplay.Record = null;
            display.Image = tool.InputImage;
            if (editing)
            {
                display.InteractiveGraphics.Add(tool.Region, "LengthSearchRegion", false);
            }
            else
            {
                var region = (CogRectangleAffine)tool.Region.CopyBase(CogCopyShapeConstants.All);
                region.Interactive = false;
                region.Color = found ? CogColorConstants.Green : CogColorConstants.Red;
                display.StaticGraphics.Add(region, "LengthSearchRegion");
                if (found)
                {
                    double x, y;
                    tool.InputImage.GetTransform("#", tool.Region.SelectedSpaceName).MapPoint(
                        tool.Results[0].Edge0.PositionX, tool.Results[0].Edge0.PositionY, out x, out y);
                    var mark = new CogPointMarker();
                    mark.SelectedSpaceName = "#";
                    mark.SetCenterRotationSize(x, y, 0, 30);
                    mark.Color = CogColorConstants.Green;
                    display.StaticGraphics.Add(mark, "LengthEdge");
                }
            }
            var label = new CogGraphicLabel();
            label.SelectedSpaceName = "#";
            label.SetXYText(20, 50, status);
            label.Color = editing || found ? CogColorConstants.Green : CogColorConstants.Red;
            display.StaticGraphics.Add(label, "LengthEdgeStatus");
            bRecordWithInteractiveGraphics[jobIndex] = editing;
            display.Fit(false);
        }

        //显示边缘定位工具的输入图像，可编辑边缘搜索区域
        private void ShowCFLCurrentInputImage(CogFindLineTool cfl, int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = cfl.CreateCurrentRecord().SubRecords["InputImage"];
                        cogRDMainUser.BackColor = Color.Black;
                        cogRDMainUser.Fit(true);
                    }
                    break;
                case 1:
                    cogRDSub1.Record = cfl.CreateCurrentRecord().SubRecords["InputImage"];
                    cogRDSub1.BackColor = Color.Black;
                    cogRDSub1.Fit(true);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        private void ShowCCCurrentInputImage(CogCaliperTool cc, int jobIndex)
        {
            int edge = ReferenceEquals(cc, ((CogToolGroup)mJM.Job(jobIndex).VisionTool).Tools["CogCaliperTool1"]) ? 1 : 2;
            ShowLengthEdge(cc, jobIndex, edge, true, $"边缘{edge} 区域设置：拖动搜索框，完成后使用设置参数保存", false);
        }
        //显示边缘定位工具的输出图像
        public void GetFindLineSearchRes(int jobIndex, int iLineIndex,int iTuneType)
        {
            string detail, error;
            if (!TryTestCurrentLengthEdge(jobIndex, iLineIndex, out detail, out error))
                OnVisionError(jobIndex, error);
        }

        //  显示边缘定位工具的输出图像 
        private void ShowCFLCurrentOutputImage(CogFindLineTool cfl, int jobIndex)
        {
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = cfl.CreateLastRunRecord().SubRecords["InputImage"];
                        cogRDMainUser.Fit(true);
                        cogRDMainUser.BackColor = Color.Black;
                    }
                    break;
                case 1:
                    cogRDSub1.Record = cfl.CreateLastRunRecord().SubRecords["InputImage"];
                    cogRDSub1.BackColor = Color.Black;
                    cogRDSub1.Fit(true);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        //  显示边缘定位工具的输出图像 
        private void ShowCCCurrentOutputImage(CogCaliperTool cc, int jobIndex)
        {
            
            switch (jobIndex)
            {
                case 0:
                    {
                        cogRDMainUser.Record = cc.CreateLastRunRecord().SubRecords["InputImage"];
                        cogRDMainUser.Fit(true);
                        cogRDMainUser.BackColor = Color.Black;
                    }
                    break;
                case 1:
                    cogRDSub1.Record = cc.CreateLastRunRecord().SubRecords["InputImage"];
                    cogRDSub1.BackColor = Color.Black;
                    cogRDSub1.Fit(true);
                    break;
            }
            bRecordWithInteractiveGraphics[jobIndex] = true;
        }

        //  从VP中获取边缘定位工具
        public CogFindLineTool getCLP(int jobIndex, bool bLeft)
        {
            try
            {
                if (bLeft)
                    return ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool1"]) as CogFindLineTool;
                else
                    return ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool2"]) as CogFindLineTool;

            }
            catch
            {
                return null;
            }
        }

        public CogCaliperTool getCC(int jobIndex, bool bLeft)
        {
            try
            {
                if (bLeft)
                    return ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"]) as CogCaliperTool;
                else
                    return ((mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"]) as CogCaliperTool;

            }
            catch
            {
                return null;
            }
        }

        //将界面上设置的边缘定位参数写回到VP中
        public bool setCLP(CogFindLineTool cfl, int jobIndex, bool bLeft)
        {

            try
            {
                if (bLeft)
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool1"] = cfl;
                else
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool2"] = cfl;
                return true;
            }
            catch
            {
                return false;
            }
        }


        public bool setCC(CogCaliperTool cc, int jobIndex, bool bLeft)
        {
            try
            {
                if (bLeft)
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"] = cc;
                else
                    (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"] = cc;
                return true;
            }
            catch
            {
                return false;
            }
        }


        //  获取边缘定位参数
        public bool GetCLPParam(ref calipFindLineParam cflParam, int jobIndex, int iTuneType,bool bLeft)
        {
            CogToolGroup group;
            string error;
            if (!TryGetJobToolGroup(jobIndex, "获取边缘定位参数", out group, out error))
            {
                OnVisionError(jobIndex, error);
                return false;
            }
            //获取训练参数
            try
            {
                if (iTuneType == 0)
                {
                    string calipName = bLeft ? "CogFindLineTool1" : "CogFindLineTool2";
                    CogFindLineTool cfl = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogFindLineTool;
                 //   cflParam.bUseTuneLocation = (bool)(mJM.Job(jobIndex).VisionTool as CogToolGroup).GetScriptTerminalData("bUseTuneLocation");

                    cflParam.bPolarity = (int)cfl.RunParams.CaliperRunParams.Edge0Polarity - 1;
                    cflParam.dThre = cfl.RunParams.CaliperRunParams.ContrastThreshold;
                    cflParam.iRadius = cfl.RunParams.CaliperRunParams.FilterHalfSizeInPixels;
                    cflParam.iRemovePoint = cfl.RunParams.NumToIgnore;
                    cflParam.iCaliperNum = cfl.RunParams.NumCalipers;
                }
                else if (iTuneType == 1)
                {
                    string calipName = bLeft ? "CogCaliperTool1" : "CogCaliperTool2";
                    CogCaliperTool ccT= (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogCaliperTool;
                //    cflParam.bUseTuneLocation = (bool)(mJM.Job(jobIndex).VisionTool as CogToolGroup).GetScriptTerminalData("bUseTuneLocation");

                    cflParam.bPolarity = (int)ccT.RunParams.Edge0Polarity - 1;
                    cflParam.iCaliperNum = (int)ccT.RunParams.Edge1Polarity - 1; //边缘对右边缘
                    cflParam.dThre = ccT.RunParams.ContrastThreshold;
                    cflParam.iRadius = ccT.RunParams.FilterHalfSizeInPixels;

                }
                else
                    throw new ArgumentOutOfRangeException(nameof(iTuneType));
                cflParam.dRes1 = Convert.ToDouble(group.GetScriptTerminalData("lenTh"));
                if (double.IsNaN(cflParam.dRes1) || double.IsInfinity(cflParam.dRes1) || cflParam.dRes1 <= 0)
                    throw new InvalidOperationException("lenTh不是有效的正数");
                return true;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取定位参数失败: jobIndex={jobIndex}, {ex}");
                return false;
               // MessageBox.Show(ex.Message.ToString());
            }
        }
        //  设置边缘定位参数

        public bool SetCLPParam(calipFindLineParam clpParam, int jobIndex,int iTuneType, bool bLeft)
        {
            CogToolGroup group;
            string error;
            if (!TryGetJobToolGroup(jobIndex, "设置边缘定位参数", out group, out error))
            {
                OnVisionError(jobIndex, error);
                return false;
            }
            //获取训练参数
            try
            {
                if (IsJobBusy(jobIndex))
                    throw new InvalidOperationException("当前工位正在检测，不能修改测量参数");
                if (double.IsNaN(clpParam.dRes1) || double.IsInfinity(clpParam.dRes1) || clpParam.dRes1 <= 0)
                    throw new InvalidOperationException("lenTh不是有效的正数");
                if (iTuneType == 0)
                {
                    string calipName = bLeft ? "CogFindLineTool1" : "CogFindLineTool2";
                    CogFindLineTool cfl = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogFindLineTool;

                  //  (mJM.Job(jobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("bUseTuneLocation", clpParam.bUseTuneLocation);
                    cfl.RunParams.CaliperRunParams.Edge0Polarity = (CogCaliperPolarityConstants)(clpParam.bPolarity + 1);
                    cfl.RunParams.CaliperRunParams.ContrastThreshold = clpParam.dThre;
                    cfl.RunParams.CaliperRunParams.FilterHalfSizeInPixels = clpParam.iRadius;
                    cfl.RunParams.NumToIgnore = clpParam.iRemovePoint;
                    cfl.RunParams.NumCalipers = clpParam.iCaliperNum;
                }
                else if (iTuneType == 1)
                {
                    string calipName = bLeft ? "CogCaliperTool1" : "CogCaliperTool2";
                    CogCaliperTool cfl = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogCaliperTool;

                  //  (mJM.Job(jobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("bUseTuneLocation", clpParam.bUseTuneLocation);
                    cfl.RunParams.Edge0Polarity = (CogCaliperPolarityConstants)(clpParam.bPolarity + 1);
                    cfl.RunParams.Edge1Polarity= (CogCaliperPolarityConstants)(clpParam.iCaliperNum +1);
                    cfl.RunParams.ContrastThreshold = clpParam.dThre;
                    cfl.RunParams.FilterHalfSizeInPixels = clpParam.iRadius;
                    
                }
                else
                    throw new ArgumentOutOfRangeException(nameof(iTuneType));
                group.SetScriptTerminalData("lenTh", clpParam.dRes1);
                calipFindLineParam readBack = new calipFindLineParam();
                if (!GetCLPParam(ref readBack, jobIndex, iTuneType, bLeft))
                    return false;
                if (readBack.bPolarity != clpParam.bPolarity || readBack.dThre != clpParam.dThre ||
                    readBack.iRadius != clpParam.iRadius || readBack.iCaliperNum != clpParam.iCaliperNum ||
                    readBack.dRes1 != clpParam.dRes1 ||
                    (iTuneType == 0 && readBack.iRemovePoint != clpParam.iRemovePoint))
                    throw new InvalidOperationException("测量参数写入后的读回值不一致");
                return true;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"设置定位参数失败: jobIndex={jobIndex}, {ex}");
                return false;
              //  MessageBox.Show(ex.Message.ToString());
            }
        }

        //  提取边缘定位基准
        public void ExtractLocateBase(int jobIndex,int iTuneType)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "提取精定位基准", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            try
            {
                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
                double dX=0, dY=0, dR=0;
                switch(iTuneType)
                {
                    case 0:
                        CogFindLineTool cflLeft = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool1"] as CogFindLineTool;
                        cflLeft.InputImage = pma[jobIndex].Pattern.TrainImage as CogImage8Grey;
                        cflLeft.Run();
                        CogFindLineTool cflRight = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool2"] as CogFindLineTool;
                        cflRight.InputImage = pma[jobIndex].Pattern.TrainImage as CogImage8Grey;
                        cflRight.Run();
                        dR = (cflLeft.Results.GetLine().Rotation + cflRight.Results.GetLine().Rotation) / 2;
                        dX = (cflLeft.Results.GetLine().X + cflRight.Results.GetLine().X) / 2;
                        dY = (cflLeft.Results.GetLine().Y + cflRight.Results.GetLine().Y) / 2;
                        break;

                    case 1:
                        CogCaliperTool cctUp = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"] as CogCaliperTool;
                        cctUp.InputImage = pma[jobIndex].Pattern.TrainImage as CogImage8Grey;
                        cctUp.Run();
                        CogCaliperTool cctDown = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"] as CogCaliperTool;
                        cctDown.InputImage = pma[jobIndex].Pattern.TrainImage as CogImage8Grey;
                        cctDown.Run();
                        double dX1 = cctUp.Results[0].PositionX;
                        double dY1 = cctUp.Results[0].PositionY;
                        double dX2 = cctDown.Results[0].PositionX;
                        double dY2 = cctDown.Results[0].PositionY;
                        dX = (dX1 + dX2) / 2;
                        dY = (dY1 + dY2) / 2;
                        dR = Math.Atan2(dX1-dX2, dY1-dY2); 

                        break;
                }
                //  string calipName = bLeft ? "CogFindLineTool1" : "CogFindLineTool2";
               


                (mJM.Job(jobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("dRBase", dR);
                (mJM.Job(jobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("dXBase", dX);
                (mJM.Job(jobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("dYBase", dY);
           
            //    CogFixtureTool cft= (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFixtureTool1"] as CogFixtureTool;

            //    cflLeft.InputImage = cft.OutputImage as CogImage8Grey;
            //    cflRight.InputImage = cft.OutputImage as CogImage8Grey;

            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"提取定位基准: {ex.Message}");
            }  
        }
        // 2026年6月19日  设置是否使用精定位
        public void SetUseTuneLocation(int jobIndex, bool bUseTureLocation, int iTuneType)
        {
            CogToolGroup group;
            string error;
            if (!TryGetJobToolGroup(jobIndex, "设置边缘对", out group, out error))
            {
                OnVisionError(jobIndex, error);
                return;
            }
            try { ConfigureLengthEdgePair(group); }
            catch (Exception ex) { OnVisionError(jobIndex, $"设置边缘对失败：jobIndex={jobIndex}, {ex}"); }
        }

        public void GetCLPParam(ref calipParam clpParam, int iJobIndex, bool bLeft)
        {
            //获取训练参数
            try
            {
                string calipName = bLeft ? "CogCaliperTool2" : "CogCaliperTool1";
                CogCaliperTool clp = (mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogCaliperTool;
                clpParam.bPolarity = (int)clp.RunParams.Edge0Polarity - 1;
                clpParam.dThre = clp.RunParams.ContrastThreshold;
                clpParam.iRadius = clp.RunParams.FilterHalfSizeInPixels;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message.ToString());
            }
        }

        public void SetCLPParam(calipParam clpParam, int iJobIndex, bool bLeft)
        {
            //获取训练参数
            try
            {
                string calipName = bLeft ? "CogCaliperTool2" : "CogCaliperTool1";
                CogCaliperTool clp = (mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools[calipName] as CogCaliperTool;
                clp.RunParams.Edge0Polarity = (CogCaliperPolarityConstants)(clpParam.bPolarity + 1);
                clp.RunParams.ContrastThreshold = clpParam.dThre;
                clp.RunParams.FilterHalfSizeInPixels = clpParam.iRadius;
                (mJM.Job(iJobIndex).VisionTool as CogToolGroup).SetScriptTerminalData("lenTh", clpParam.iRes1);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message.ToString());
            }
        }

        public CogCaliperTool getCLPEdge(int iJobIndex, bool bLeft)
        {
            try
            {
                if (bLeft)
                    return ((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"]) as CogCaliperTool;
                else
                    return ((mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"]) as CogCaliperTool;

            }
            catch
            {
                return null;
            }
        }
        public bool setCLPEdge(CogCaliperTool clp, int iJobIndex, bool bLeft)
        {
            try
            {
                if (bLeft)
                    (mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogCaliperToo12"] = clp;
                else
                    (mJM.Job(iJobIndex).VisionTool as CogToolGroup).Tools["CogCaliperToo11"] = clp;
                return true;
            }
            catch
            {
                return false;
            }
        }
        #endregion


        #region  //机种（工程操作）
        /// <summary>
        /// 保存指定 Job 中的 PMAlign 工具为 .vpp 文件
        /// </summary>
        /// <param name="iJobIndex">任务编号（0 或 1）</param>
        /// <param name="filePath">完整保存路径</param>

        #region PMA 工具
        public void SaveAllPMAlignTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                SavePMAlignTool(i, filePath);
            }
        }
        private void SavePMAlignTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            CogJob job = null;
            try
            {
                job = mJM.Job(jobIndex);
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取Job失败: {ex.Message}");
                return;
            }

            if (job == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 不存在");
                return;
            }

            // 按名称获取工具（请确保名称一致）
          //  CogPMAlignTool tool = null;
            try
            {
                pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
              //  tool = job.Tools["CogPMAlignTool1"] as CogPMAlignTool;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取工具失败: {ex.Message}");
                return;
            }

            if (pma[jobIndex] == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 中未找到 CogPMAlignTool1");
                return;
            }

            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"PMA{jobIndex}.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                CogSerializer.SaveObjectToFile(pma[jobIndex], fullPath);
                // 保存成功可以记录日志（可选）
                // Console.WriteLine($"工具已保存至：{filePath}");
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"保存工具失败: {ex.Message}");
            }
        }

        public void LoadAllPMAlignTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                LoadPMAlignTool(i, filePath);
            }
        }
        private void LoadPMAlignTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            // 1. 从文件加载工具
            CogPMAlignTool loadedTool = null;
            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"PMA{jobIndex}.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                loadedTool = CogSerializer.LoadObjectFromFile(fullPath) as CogPMAlignTool;

                CogPMAlignTool existingTool = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;

                // 复制训练特征数据（包含模板、特征等）
                existingTool.Pattern = loadedTool.Pattern;
                // 复制运行参数（搜索区域、分数阈值等）
                existingTool.RunParams = loadedTool.RunParams;
                // 复制其他配置（可选）
                //   existingTool.Params = loadedTool.Params;            // 一般和Pattern关联
                //   existingTool.Enabled = loadedTool.Enabled;
                //   existingTool.Region = loadedTool.Region;
                // 不要复制 Results、LastRun 等运行时结果


            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"加载文件失败: {ex.Message}");
                return;
            }

        }
        #endregion PMA 工具


        #region  9点标定工具
        public void SaveAllCalibTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                SaveCalibTool(i, filePath);
            }
        }
        private void SaveCalibTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            CogJob job = null;
            try
            {
                job = mJM.Job(jobIndex);
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取Job失败: {ex.Message}");
                return;
            }

            if (job == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 不存在");
                return;
            }

            // 按名称获取工具（请确保名称一致）
            //  CogPMAlignTool tool = null;
            try
            {
                nPointTool[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool;
               
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取工具失败: {ex.Message}");
                return;
            }

            if (pma[jobIndex] == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 中未找到 CogPMAlignTool1");
                return;
            }

            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"CalibNPoint{jobIndex}.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                CogSerializer.SaveObjectToFile(nPointTool[jobIndex], fullPath);
                // 保存成功可以记录日志（可选）
                // Console.WriteLine($"工具已保存至：{filePath}");
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"保存工具失败: {ex.Message}");
            }
        }
        public void LoadAllCalibTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                LoadCalibTool(i, filePath);
            }
        }
        private void LoadCalibTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            // 1. 从文件加载工具
            CogCalibNPointToNPointTool loadedTool = null;
            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"CalibNPoint{jobIndex}.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                loadedTool = CogSerializer.LoadObjectFromFile(fullPath) as CogCalibNPointToNPointTool;

                CogCalibNPointToNPointTool existingTool = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCalibNPointToNPointTool1"] as CogCalibNPointToNPointTool;

                // 复制训练特征数据（包含模板、特征等）
                //  existingTool.Pattern = loadedTool.Pattern;
                // 复制运行参数（搜索区域、分数阈值等）
                existingTool.Calibration = loadedTool.Calibration;
                existingTool.RunParams = loadedTool.RunParams;
                // 复制其他配置（可选）
                //   existingTool.Params = loadedTool.Params;            // 一般和Pattern关联
                //   existingTool.Enabled = loadedTool.Enabled;
                //   existingTool.Region = loadedTool.Region;
                // 不要复制 Results、LastRun 等运行时结果


            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"加载文件失败: {ex.Message}");
                return;
            }

        }
        #endregion  9点标定工具

        #region 精定位工具
        public void SaveAllFindLineTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                SaveCaliperFindLineTool(i, filePath);
            }
        }
        /// <summary>
        /// 保存指定 Job 中的CogFindLine 工具为 .vpp 文件
        /// </summary>
        /// <param name="iJobIndex">任务编号（0 或 1）</param>
        /// <param name="filePath">完整保存路径</param>
        private void SaveCaliperFindLineTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            CogJob job = null;
            try
            {
                job = mJM.Job(jobIndex);
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取Job失败: {ex.Message}");
                return;
            }

            if (job == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 不存在");
                return;
            }

            // 按名称获取工具（请确保名称一致）
            CogFindLineTool tool1 = null;
            CogFindLineTool tool2 = null;
            CogCaliperTool tool3 = null;
            CogCaliperTool tool4 = null;
            try
            {
                tool1 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool1"] as CogFindLineTool;
                tool2 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool2"] as CogFindLineTool;

                tool3 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"] as CogCaliperTool;
                tool4 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"] as CogCaliperTool;
                
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"获取工具失败: {ex.Message}");
                return;
            }

            if (tool1 == null || tool2 == null)
            {
                OnVisionError(jobIndex, $"Job {jobIndex} 中未找到 CogFindLineTool");
                return;
            }

            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"CFL{jobIndex}_1.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                CogSerializer.SaveObjectToFile(tool1, fullPath);

                fileName = $"CFL{jobIndex}_2.vpp";
                fullPath = Path.Combine(filePath, fileName);
                CogSerializer.SaveObjectToFile(tool2, fullPath);

                fileName = $"CC{jobIndex}_1.vpp";
                fullPath = Path.Combine(filePath, fileName);
                CogSerializer.SaveObjectToFile(tool3, fullPath);

                fileName = $"CC{jobIndex}_2.vpp";
                fullPath = Path.Combine(filePath, fileName);
                CogSerializer.SaveObjectToFile(tool4, fullPath);

                // 保存成功可以记录日志（可选）
                // Console.WriteLine($"工具已保存至：{filePath}");
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"保存边缘定位工具失败: {ex.Message}");
            }
        }
        /// <summary>
        /// 从 .vpp 文件加载 PMAlign 工具，并替换指定 Job 中的同名工具
        /// </summary>
        /// <param name="iJobIndex">任务编号（0 或 1）</param>
        /// <param name="filePath">要加载的 .vpp 文件路径</param>
        public void LoadAllFindLineTools(string filePath)
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                LoadCaliperFindLineTool(i, filePath);
            }
        }
        private void LoadCaliperFindLineTool(int jobIndex, string filePath)
        {
            if (mJM == null)
            {
                OnVisionError(jobIndex, "工程未加载");
                return;
            }

            // 1. 从文件加载工具
            CogFindLineTool loadedTool1 = null;
            CogFindLineTool loadedTool2 = null;

            CogCaliperTool loadedTool3 = null;
            CogCaliperTool loadedTool4 = null;

            try
            {
                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
             /*   string fileName = $"CFL{jobIndex}_1.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                CogSerializer.SaveObjectToFile(tool1, fullPath);

                fileName = $"CFL{jobIndex}_2.vpp";
                fullPath = Path.Combine(filePath, fileName);
                CogSerializer.SaveObjectToFile(tool2, fullPath);*/


                // 根据任务编号生成文件名 PMA0.vpp / PMA1.vpp
                string fileName = $"CFL{jobIndex}_1.vpp";
                string fullPath = Path.Combine(filePath, fileName);

                loadedTool1 = CogSerializer.LoadObjectFromFile(fullPath) as CogFindLineTool;

                fileName = $"CFL{jobIndex}_2.vpp";
                fullPath = Path.Combine(filePath, fileName);
                loadedTool2 = CogSerializer.LoadObjectFromFile(fullPath) as CogFindLineTool;

                fileName = $"CC{jobIndex}_1.vpp";
                fullPath = Path.Combine(filePath, fileName);
                loadedTool3 = CogSerializer.LoadObjectFromFile(fullPath) as CogCaliperTool;
                fileName = $"CC{jobIndex}_2.vpp";
                fullPath = Path.Combine(filePath, fileName);
                loadedTool4 = CogSerializer.LoadObjectFromFile(fullPath) as CogCaliperTool;



                CogFindLineTool existingTool1 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool1"] as CogFindLineTool;
                CogFindLineTool existingTool2 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogFindLineTool2"] as CogFindLineTool;

                // 复制训练特征数据（包含模板、特征等）
           
                existingTool1.RunParams = loadedTool1.RunParams;
                existingTool1.InputImage= loadedTool1.InputImage;
                existingTool1.Run();

                existingTool2.RunParams = loadedTool2.RunParams;
                existingTool2.InputImage = loadedTool2.InputImage;
                existingTool2.Run();



                CogCaliperTool existingTool3 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool1"] as CogCaliperTool;
                CogCaliperTool existingTool4 = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogCaliperTool2"] as CogCaliperTool;

                // 复制训练特征数据（包含模板、特征等）

                existingTool3.RunParams = loadedTool3.RunParams;
                existingTool3.InputImage = loadedTool3.InputImage;
                existingTool3.Run();

                existingTool4.RunParams = loadedTool4.RunParams;
                existingTool4.InputImage = loadedTool4.InputImage;
                existingTool4.Run();


                // 复制其他配置（可选）
                //   existingTool.Params = loadedTool.Params;            // 一般和Pattern关联
                //   existingTool.Enabled = loadedTool.Enabled;
                //   existingTool.Region = loadedTool.Region;
                // 不要复制 Results、LastRun 等运行时结果


            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex, $"加载边缘定位失败: {ex.Message}");
                return;
            }

        }
       
        #endregion 精定位工具




        #endregion

        //功能尚未实现，2026年6月19日
        public void SetPMAMaskRegion(int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "设置PMA掩膜区域", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            pma[jobIndex] = (mJM.Job(jobIndex).VisionTool as CogToolGroup).Tools["CogPMAlignTool1"] as CogPMAlignTool;
            //  pma.Pattern.GetTrainedPatternImageMask
        //    CogPMAlignEditV2

            ShowPMACurrentInputImage(pma[jobIndex], jobIndex);
        }
        public void GetPMAParam(ref PMAlignParam pmaParam, int jobIndex)
        {
            CogPMAlignTool pmaTool;
            string validationError;
            if (!TryGetPMAToolForJob(jobIndex, "获取PMA参数", out pmaTool, out validationError))
            {
                ReportPMAValidationError(jobIndex, validationError);
                return;
            }

            //获取训练参数
            try
            {
                pmaParam.TrainAutoGrun = pma[jobIndex].Pattern.GrainLimitAutoSelect;
                pmaParam.TrainCoarse = pma[jobIndex].Pattern.GrainLimitCoarse;
                pmaParam.TrainFine = pma[jobIndex].Pattern.GrainLimitFine;
                pmaParam.TrainEdgeThre = pma[jobIndex].Pattern.EdgeThreshold;
                pmaParam.TrainAutoEdgeThre = pma[jobIndex].Pattern.AutoEdgeThresholdEnabled;
                pmaParam.TrainPolarity = pma[jobIndex].Pattern.IgnorePolarity;
                pmaParam.TrainAlg = (int)pma[jobIndex].Pattern.TrainAlgorithm;
                if (pmaParam.TrainAlg > 2 || pmaParam.TrainAlg < 0)
                    pmaParam.TrainAlg = 2;

                //获取运行参数
                pmaParam.RunAlg = (int)pma[jobIndex].RunParams.RunAlgorithm;
                if (pmaParam.RunAlg > 2 || pmaParam.RunAlg < 0)
                    pmaParam.RunAlg = 2;

                pmaParam.RunAutoEdgeThre = pma[jobIndex].RunParams.AutoEdgeThresholdEnabled;
                pmaParam.RunArt = pma[jobIndex].RunParams.ScoreUsingClutter;
                pmaParam.RunEdgeThre = pma[jobIndex].RunParams.EdgeThreshold;
                pmaParam.RunConstractThre = pma[jobIndex].RunParams.ContrastThreshold;
                pmaParam.RunSearchNum = pma[jobIndex].RunParams.ApproximateNumberToFind;
                pmaParam.RunScoreThre = pma[jobIndex].RunParams.AcceptThreshold;

                if (pma[jobIndex].RunParams.ZoneAngle.Configuration == CogPMAlignZoneConstants.LowHigh)
                    pmaParam.RunEnableAngle = true;
                else
                    pmaParam.RunEnableAngle = false;
                pmaParam.RunAngleD = pma[jobIndex].RunParams.ZoneAngle.Low * 180 / Math.PI;
                pmaParam.RunAngleU = pma[jobIndex].RunParams.ZoneAngle.High * 180 / Math.PI;
            }
            catch (Exception ex)
            {
                OnVisionError(jobIndex,
                    $"PMA操作失败: jobIndex={jobIndex}, pmaLength={(pma == null ? 0 : pma.Length)}, " +
                    $"maxJobNum={maxJobNum}, exception={ex}");
            //    MessageBox.Show(ex.Message.ToString());
            }
        }

        //清楚记录显示
        bool[] bRecordWithInteractiveGraphics = new bool[maxCameraNum];
        public void ClearRDRecord(int jobIndex)
        {
            if(bRecordWithInteractiveGraphics[jobIndex])
            {
                switch (jobIndex)
                {
                    case 0:
                        {
                            cogRDMainUser.InteractiveGraphics.Clear();
                        //    cogRDMainUser.Fit(true);
                        }
                        break;
                    case 1:
                        cogRDSub1.InteractiveGraphics.Clear();
                        //  cogRDSub1.Image = ci8gAcq[iCamIndex];
                       // cogRDSub1.Fit(true);
                        break;
                }
                bRecordWithInteractiveGraphics[jobIndex] = false;
            }
        }
        
        #endregion

        #region  相机触发采集，以及由触发采集执行运算
        public bool InitAcqCB()  //注册触发采集回调
        {
            int iCamInd = cup.p_CD.camInd[cup.p_CD.triggleCam];
            cbImage = new MyCamera.cbOutputExdelegate(ImageCallBackCont);
            acqFIFO._HikCam[iCamInd].MV_CC_RegisterImageCallBackEx_NET(cbImage, (IntPtr)iCamInd);
            bool bSucc = SetTrigger(cup.p_CD.bTriggle, cup.p_CD.triggleMode, iCamInd);
            return bSucc;
        }

        //设置触发模式
        public bool SetTrigger(bool bTrigger, int iMode, int iCamInd)
        {
            if (acqFIFO._HikCam == null || acqFIFO._HikCam[iCamInd] == null)
                return false;
            if (bTrigger)
            {
                //  acqFIFO._HikCam[iCamInd].MV_CC_SetEnumValue_NET("TriggerMode", (uint)MyCamera.MV_CAM_TRIGGER_MODE.MV_TRIGGER_MODE_ON);


                if (iMode == 4)
                {
                    acqFIFO._HikCam[iCamInd].MV_CC_SetEnumValue_NET("TriggerSource", (uint)MyCamera.MV_CAM_TRIGGER_SOURCE.MV_TRIGGER_SOURCE_SOFTWARE);
                    //  (uint)MyCamera.MV_CAM_TRIGGER_MODE.MV_TRIGGER_MODE_OFF
                }
                else
                {
                    acqFIFO._HikCam[iCamInd].MV_CC_SetEnumValue_NET("TriggerSource", (uint)MyCamera.MV_CAM_TRIGGER_SOURCE.MV_TRIGGER_SOURCE_LINE0);
                }
            }
            // ch:触发源选择:0 - Line0; | en:Trigger source select:0 - Line0;
            //           1 - Line1;
            //           2 - Line2;
            //           3 - Line3;
            //           4 - Counter;
            //           7 - Software;           

            return true;
        }

        [DllImport("kernel32.dll")]
        public static extern void CopyMemory(IntPtr dest, IntPtr src, uint count);

        public void ImageCallBackCont(IntPtr pData, ref MyCamera.MV_FRAME_OUT_INFO_EX pFrameInfo, IntPtr pUser)
        {
            int iCamInd = (int)pUser;
            if (iTaskType == -1)        //没有采集任务
                return;
            if (iTaskType == 0 || iTaskType == 2)
            {
                if (bTaskFinish[iCamInd])
                    return;
            }
            bTaskFinish[iCamInd] = true;

            // CogImage8Grey cogImage8Grey = new CogImage8Grey();
            try
            {

                CopyMemory(acqFIFO.m_BufForDriverS[iCamInd], pData, pFrameInfo.nFrameLen);

                CogImage8Root cogImage8Root = new CogImage8Root();
                cogImage8Root.Initialize((Int32)pFrameInfo.nWidth, (Int32)pFrameInfo.nHeight, acqFIFO.m_BufForDriverS[iCamInd], (Int32)pFrameInfo.nWidth, null);

                ci8gAcq[iCamInd].SetRoot(cogImage8Root);


                /*  for (int i = 0; i < cameraNum; i++)
                  {
                      if (i != iCamInd)
                      {
                          if(i==cup.p_CD.camInd[0])   //上顶面
                          {

                          }
                      }
                  }
               //   cogImage8Grey.SetRoot(cogImage8Root);
               cup.p_CD.camInd
               switch(iCamInd)
                  {
                      case 0:
                          break;
                  }
                  //st 可以不作显示
                if(cup.p_CD.triggleCam== 0)
                  {
                      cogRDMain.Display.Image = ci8gAcq[iCamInd];
                  }
                 else if (cup.p_CD.triggleCam ==1)
                  { 
                      cogRDSub1.Image= ci8gAcq[iCamInd];
                  }
                  else if (cup.p_CD.triggleCam ==2)
                  {
                      cogRDSub2.Image = ci8gAcq[iCamInd];
                  }*/

                CallbackProcOneTime();

            }
            catch
            {
                return;
            }
            // ch:抓取的帧数 | en:Aquired Frame Number
            // ++m_nFrames[nIndex];

        }

        public bool CallbackProcOneTime()
        {
            return false;  //暂时没采用触发采集模式 
        }
        #endregion


        #region  运算后处理
       
        CogJob j;
        public string[] RetStatisticsForJob(int i)
        {
            bool runningLive = mCurrentRunState == RunState.RunningLive;
            if (runningLive)
                return null;
            string[] strStatus = new string[12];
            DetStat current = detectionStatistics.Snapshot()[i];
            strStatus[0] = current.iTotal.ToString();
            strStatus[1] = current.iOKNum.ToString();
            strStatus[2] = current.iOKPer.ToString("0.0");
            strStatus[3] = current.iNGNum.ToString();
            strStatus[4] = current.iWarningNum.ToString();
            strStatus[5] = current.iErrNum.ToString();
            for (int field = 6; field < strStatus.Length; field++) strStatus[field] = "0";
            if (cup.p_VPPRTP.bVisionInfer)
            {
                j = mJM.Job(i);
                strStatus[6] = j.TotalAcquisitions.ToString();
                strStatus[7] = j.TotalAcquisitionErrors.ToString();
                strStatus[8] = j.TotalAcquisitionOverruns.ToString();

                if (j.TotalJobThroughputMax != 0)
                {
                    strStatus[9] = j.TotalJobThroughput.ToString("0.000");
                    strStatus[10] = j.TotalJobThroughputMin.ToString("0.000");
                    strStatus[11] = j.TotalJobThroughputMax.ToString("0.000");
                }
                else
                {
                    string waiting = ResourceUtility.GetString("RtStatsWaiting");
                    strStatus[9] = waiting;
                    strStatus[10] = waiting;
                    strStatus[11] = waiting;
                }
            }

            return strStatus;
        }
        #endregion

       

        #region  图像采集相关

        // 在类内部添加： 
        private readonly object _previewLifecycleSync = new object();
        private int[] _previewCameraIndices = { -1, -1 };
        private const int PreviewJoinTimeoutMs = 2000;
        private Thread[] _previewThreads = new Thread[maxCameraNum];
        private bool[] _previewRunning = new bool[maxCameraNum];
        private IntPtr[] _previewBuffers = new IntPtr[maxCameraNum];
        private uint[] _previewBufferSizes = new uint[maxCameraNum];
        private MyCamera.MV_FRAME_OUT_INFO_EX[] _lastFrameInfos = new MyCamera.MV_FRAME_OUT_INFO_EX[maxCameraNum];
        private object[] _previewLocks = new object[maxCameraNum];
        private IntPtr[] _previewHwnds = new IntPtr[maxCameraNum];
        private const int PreviewUiIntervalMs = 100;
        private int[] _previewUiPending = new int[maxCameraNum];
        private int[] _previewLastUiTick = new int[maxCameraNum];
        private bool[] _previewThreadStarted = new bool[maxCameraNum];
        private bool[] _previewFirstFrameReceived = new bool[maxCameraNum];
        private bool[] _previewGetBufferFailureLogged = new bool[maxCameraNum];
        private bool[] _previewDisplayFailureLogged = new bool[maxCameraNum];
        private int[] _previewLastGetBufferError = new int[maxCameraNum];
        private void InitPreviewLocks()
        {
            for (int i = 0; i < maxCameraNum; i++)
                _previewLocks[i] = new object();
        }
       
        // 启动/停止单路预览
        public bool StopPreviewForCamera(int cameraIndex)
        {
            lock (_previewLifecycleSync)
            {
                bool stopped = true;
                for (int job = 0; job < maxCameraNum; job++)
                    if (_previewCameraIndices[job] == cameraIndex)
                        stopped &= previewOnlive(false, job);
                return stopped;
            }
        }

        public bool previewOnlive(bool bOpen, int wsInd)
        {
            if (wsInd < 0 || wsInd >= maxCameraNum) return false;
            lock (_previewLifecycleSync)
            {
                int iCamIdx = bOpen ? cup.p_CD.camInd[wsInd] : _previewCameraIndices[wsInd];
                Thread previous = _previewThreads[wsInd];
                if (!bOpen)
                {
                    System.Threading.Volatile.Write(ref _previewRunning[wsInd], false);
                    if (previous != null && previous.IsAlive && !previous.Join(PreviewJoinTimeoutMs))
                    {
                        OnPreviewStatus(wsInd, iCamIdx, -1,
                            $"Job{wsInd}, Cam{iCamIdx}: 预览停止超时，ThreadId={previous.ManagedThreadId}，保留线程引用和缓冲区，拒绝重启/重连");
                        return false;
                    }
                    _previewThreads[wsInd] = null;
                    _previewThreadStarted[wsInd] = false;
                    _previewCameraIndices[wsInd] = -1;
                    _previewUiPending[wsInd] = 0;
                    if (iCamIdx >= 0) acqFIFO.ReleasePreview(iCamIdx, wsInd);
                    if (_flipBuffers[wsInd] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(_flipBuffers[wsInd]);
                        _flipBuffers[wsInd] = IntPtr.Zero;
                        _flipBufferSizes[wsInd] = 0;
                    }
                    if (_previewBuffers[wsInd] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(_previewBuffers[wsInd]);
                        _previewBuffers[wsInd] = IntPtr.Zero;
                        _previewBufferSizes[wsInd] = 0;
                    }
                    Control displayControl = GetPreviewControl(wsInd);
                    if (displayControl is PictureBox pb)
                    {
                        Image oldImage = pb.Image;
                        pb.Image = null;
                        oldImage?.Dispose();
                    }
                    else if (displayControl is CogRecordDisplay cogDisp) cogDisp.Image = null;
                    return true;
                }

                if (previous != null && previous.IsAlive)
                {
                    if (System.Threading.Volatile.Read(ref _previewRunning[wsInd]) && _previewCameraIndices[wsInd] == iCamIdx)
                        return true;
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}: 旧预览线程尚未退出，拒绝创建第二个线程");
                    return false;
                }
                if (iCamIdx < 0 || acqFIFO._HikCam == null || iCamIdx >= acqFIFO._HikCam.Length ||
                    cup.p_Cam == null || iCamIdx >= cup.p_Cam.Length)
                {
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}: 相机索引无效");
                    return false;
                }
                MyCamera camera = acqFIFO._HikCam[iCamIdx];
                string serial = cup.p_Cam[iCamIdx].strCamName;
                if (camera == null || !acqFIFO.IsCameraGrabbing(iCamIdx))
                {
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: 采集未就绪或设备已断开，未启动预览取帧");
                    return false;
                }
                for (int job = 0; job < maxCameraNum; job++)
                    if (job != wsInd && _previewCameraIndices[job] == iCamIdx &&
                        _previewThreads[job] != null && _previewThreads[job].IsAlive)
                    {
                        OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}: 相机已有Job{job}预览线程，拒绝重复取帧");
                        return false;
                    }
                // 根据配置设置镜像（在开始预览前）
                int flipType = cup.p_Cam[iCamIdx].iFlipType;
                if (flipType != 0)
                {
                    uint payloadSize = acqFIFO.GetPayloadSize(iCamIdx);
                    if (_flipBuffers[wsInd] == IntPtr.Zero || _flipBufferSizes[wsInd] < payloadSize)
                    {
                        if (_flipBuffers[wsInd] != IntPtr.Zero)
                            Marshal.FreeHGlobal(_flipBuffers[wsInd]);
                        _flipBuffers[wsInd] = Marshal.AllocHGlobal((int)payloadSize);
                        _flipBufferSizes[wsInd] = payloadSize;
                    }
                }

                switch (wsInd)
                {
                    case 0:
                        AdjustPictureBoxSize(cogRDMainUser, (int)cup.p_Cam[iCamIdx].iWidth, (int)cup.p_Cam[iCamIdx].iHeight, wsInd);
                        break;
                    case 1:
                        AdjustPictureBoxSize(cogRDSub1, (int)cup.p_Cam[iCamIdx].iWidth, (int)cup.p_Cam[iCamIdx].iHeight, wsInd);
                        break;
                }

                Control targetControl = GetPreviewControl(wsInd);
                if (targetControl == null || !targetControl.IsHandleCreated)
                    targetControl?.CreateControl();
                _previewHwnds[wsInd] = targetControl?.Handle ?? IntPtr.Zero;
                if (_previewHwnds[wsInd] == IntPtr.Zero)
                {
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: 显示窗口句柄无效");
                    return false;
                }


                if (!acqFIFO.TryReservePreview(iCamIdx, wsInd))
                {
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}: 相机取帧已被其他预览占用");
                    return false;
                }
                try
                {
                    _previewUiPending[wsInd] = 0;
                    _previewLastUiTick[wsInd] = 0;
                    _previewFirstFrameReceived[wsInd] = false;
                    _previewGetBufferFailureLogged[wsInd] = false;
                    _previewDisplayFailureLogged[wsInd] = false;
                    _previewLastGetBufferError[wsInd] = MyCamera.MV_OK;
                    _previewCameraIndices[wsInd] = iCamIdx;
                    _previewFlipTypes[wsInd] = cup.p_Cam[iCamIdx].iFlipType;
                    System.Threading.Volatile.Write(ref _previewRunning[wsInd], true);
                    _previewThreads[wsInd] = new Thread(() => PreviewThreadProc(camera, wsInd, iCamIdx, serial));
                    _previewThreads[wsInd].IsBackground = true;
                    _previewThreads[wsInd].Start();
                    _previewThreadStarted[wsInd] = true;
                }
                catch (Exception ex)
                {
                    System.Threading.Volatile.Write(ref _previewRunning[wsInd], false);
                    acqFIFO.ReleasePreview(iCamIdx, wsInd);
                    OnPreviewStatus(wsInd, iCamIdx, -1, $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: 预览启动异常: {ex}");
                    return false;
                }
                OnPreviewStatus(wsInd, iCamIdx, 2, $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: Preview线程已启动，ThreadId={_previewThreads[wsInd].ManagedThreadId}，等待首帧");
                return true;
            }
        }

        private void AdjustPictureBoxSize(Control pic, int imgW, int imgH,int jobIndex)
        {
            if (pic == null || pic.Parent == null) return;

            double aspect = (double)imgW / imgH;
            Control parent = pic.Parent;
            int parentW = parent.ClientSize.Width/2-1;
            int parentH = parent.ClientSize.Height;

            // 计算保持比例的显示尺寸
            int newW, newH;
            if ((double)parentW / parentH > aspect)
            {
                newH = parentH;
                newW = (int)(newH * aspect);
            }
            else
            {
                newW = parentW;
                newH = (int)(newW / aspect);
            }

            // 确保最小尺寸（防止过小）
            newW = Math.Max(newW, 1);
            newH = Math.Max(newH, 1);

            // 居中放置
            pic.SuspendLayout();
            pic.Width = newW;
            pic.Height = newH;

            pic.Left = (parentW - newW) / 2;
            pic.Top = (parentH - newH) / 2;
            pic.ResumeLayout();
            if (jobIndex == 1)
                pic.Left += parentW ;
        }
        public void previewOnliveAll(bool bOpen)
        {
            for (int job = 0; job < maxCameraNum; job++)
                if (!bOpen || cup.p_CD.bListProcess[job]) previewOnlive(bOpen, job);
        }

        // 用于软件翻转/旋转的缓冲区（每个工位独立）
        private IntPtr[] _flipBuffers = new IntPtr[maxCameraNum];
        private uint[] _flipBufferSizes = new uint[maxCameraNum];
        private int[] _previewFlipTypes = new int[maxCameraNum];

        public void SetPreviewFlipType(int cameraIndex, int flipType)
        {
            if (cameraIndex < 0 || cup.p_Cam == null || cameraIndex >= cup.p_Cam.Length)
                return;

            cup.p_Cam[cameraIndex].iFlipType = flipType;
            for (int wsInd = 0; wsInd < maxCameraNum; wsInd++)
            {
                if (cup.p_CD.camInd != null && wsInd < cup.p_CD.camInd.Length && cup.p_CD.camInd[wsInd] == cameraIndex)
                    _previewFlipTypes[wsInd] = flipType;
            }
        }

        // 预览线程函数
        private string ReadPreviewAcquisitionState(MyCamera camera)
        {
            List<string> values = new List<string>();
            foreach (string node in new[] { "AcquisitionMode", "TriggerMode", "TriggerSource" })
            {
                MyCamera.MVCC_ENUMVALUE value = new MyCamera.MVCC_ENUMVALUE();
                int ret = camera.MV_CC_GetEnumValue_NET(node, ref value);
                values.Add(ret == MyCamera.MV_OK ? $"{node}={value.nCurValue}" : $"{node}=读取失败(0x{unchecked((uint)ret):X8})");
            }
            return string.Join(", ", values);
        }

        private void PreviewThreadProc(MyCamera camera, int wsInd, int iCamIdx, string serial)
        {
            MyCamera.MV_FRAME_OUT stFrameInfo = new MyCamera.MV_FRAME_OUT();
            MyCamera.MV_DISPLAY_FRAME_INFO stDisplayInfo = new MyCamera.MV_DISPLAY_FRAME_INFO();
            long successfulFrames = 0, displayedFrames = 0, consecutiveNoData = 0, totalNoData = 0;
            DateTime? firstFrameTime = null, lastFrameTime = null, lastDisplayTime = null;
            DateTime lastReport = DateTime.Now;
            string exitReason = "停止请求";
            string identity = $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}, ThreadId={Thread.CurrentThread.ManagedThreadId}";
            try
            {
                OnPreviewStatus(wsInd, iCamIdx, 2, $"{identity}: 预览采集状态; {ReadPreviewAcquisitionState(camera)}");
                while (System.Threading.Volatile.Read(ref _previewRunning[wsInd]))
                {
                    bool stopForFreeFailure = false;
                    lock (acqFIFO.GetCameraFrameLock(iCamIdx))
                    {
                        if (!System.Threading.Volatile.Read(ref _previewRunning[wsInd])) break;
                        int nRet = camera.MV_CC_GetImageBuffer_NET(ref stFrameInfo, 1000);
                        if (nRet == MyCamera.MV_OK)
                        {
                            // 一旦 Get 成功，即使翻转、显示或日志回调异常，也必须归还该帧。
                            try
                            {
                                successfulFrames++;
                                consecutiveNoData = 0;
                                lastFrameTime = DateTime.Now;
                                if (!firstFrameTime.HasValue)
                                {
                                    firstFrameTime = lastFrameTime;
                                    OnPreviewStatus(wsInd, iCamIdx, 2, $"{identity}: 预览首帧取帧成功时间={firstFrameTime:yyyy-MM-dd HH:mm:ss.fff}");
                                }
                                uint frameLen = stFrameInfo.stFrameInfo.nFrameLen;
                                IntPtr displayPtr = stFrameInfo.pBufAddr;
                                uint displayLen = frameLen;
                                int flipType = _previewFlipTypes[wsInd];

                                if ((flipType == 1 || flipType == 2) && frameLen > 0)
                                {
                                    if (_flipBuffers[wsInd] == IntPtr.Zero || _flipBufferSizes[wsInd] < frameLen)
                                    {
                                        if (_flipBuffers[wsInd] != IntPtr.Zero)
                                            Marshal.FreeHGlobal(_flipBuffers[wsInd]);
                                        _flipBuffers[wsInd] = Marshal.AllocHGlobal((int)frameLen);
                                        _flipBufferSizes[wsInd] = frameLen;
                                    }

                                    MyCamera.MV_CC_FLIP_IMAGE_PARAM flipParam = new MyCamera.MV_CC_FLIP_IMAGE_PARAM();
                                    flipParam.enPixelType = stFrameInfo.stFrameInfo.enPixelType;
                                    flipParam.nWidth = stFrameInfo.stFrameInfo.nWidth;
                                    flipParam.nHeight = stFrameInfo.stFrameInfo.nHeight;
                                    flipParam.pSrcData = stFrameInfo.pBufAddr;
                                    flipParam.nSrcDataLen = frameLen;
                                    flipParam.pDstBuf = _flipBuffers[wsInd];
                                    flipParam.nDstBufLen = frameLen;
                                    flipParam.nDstBufSize = frameLen;
                                    flipParam.enFlipType = flipType == 1
                                        ? MyCamera.MV_IMG_FLIP_TYPE.MV_FLIP_HORIZONTAL
                                        : MyCamera.MV_IMG_FLIP_TYPE.MV_FLIP_VERTICAL;
                                    flipParam.nRes = new uint[8];

                                    if (camera.MV_CC_FlipImage_NET(ref flipParam) == MyCamera.MV_OK)
                                    {
                                        displayPtr = _flipBuffers[wsInd];
                                        if (flipParam.nDstBufLen > 0)
                                            displayLen = flipParam.nDstBufLen;
                                    }
                                }

                                if (_previewHwnds[wsInd] != IntPtr.Zero)
                                {
                                    // 显示
                                    stDisplayInfo.hWnd = _previewHwnds[wsInd];
                                    stDisplayInfo.pData = displayPtr;
                                    stDisplayInfo.nDataLen = displayLen;
                                    stDisplayInfo.nWidth = stFrameInfo.stFrameInfo.nWidth;
                                    stDisplayInfo.nHeight = stFrameInfo.stFrameInfo.nHeight;
                                    stDisplayInfo.enPixelType = stFrameInfo.stFrameInfo.enPixelType;
                                    int displayRet = camera.MV_CC_DisplayOneFrame_NET(ref stDisplayInfo);
                                    if (displayRet == MyCamera.MV_OK)
                                    {
                                        displayedFrames++;
                                        lastDisplayTime = DateTime.Now;
                                        if (!_previewFirstFrameReceived[wsInd])
                                        {
                                            _previewFirstFrameReceived[wsInd] = true;
                                            OnPreviewStatus(wsInd, iCamIdx, 0,
                                                $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: 已收到并显示首帧，PixelFormat={stFrameInfo.stFrameInfo.enPixelType}");
                                        }
                                    }
                                    else if (!_previewDisplayFailureLogged[wsInd])
                                    {
                                        _previewDisplayFailureLogged[wsInd] = true;
                                        OnPreviewStatus(wsInd, iCamIdx, -1,
                                            $"Job{wsInd}, Cam{iCamIdx}, Serial={serial}: DisplayOneFrame失败，SDK=0x{unchecked((uint)displayRet):X8}");
                                    }
                                }


                            }
                            finally
                            {
                                int freeRet = camera.MV_CC_FreeImageBuffer_NET(ref stFrameInfo);
                                if (freeRet != MyCamera.MV_OK)
                                {
                                    exitReason = $"FreeImageBuffer失败，SDK=0x{unchecked((uint)freeRet):X8}";
                                    stopForFreeFailure = true;
                                    OnPreviewStatus(wsInd, iCamIdx, -1, $"{identity}: {exitReason}");
                                }
                            }
                        }
                        else
                        {
                            if (nRet == MyCamera.MV_E_NODATA) { consecutiveNoData++; totalNoData++; }
                            else consecutiveNoData = 0;
                            if (!camera.MV_CC_IsDeviceConnected_NET())
                            {
                                exitReason = $"设备已断开，GetImageBuffer SDK=0x{unchecked((uint)nRet):X8}";
                                break;
                            }
                            if (!_previewGetBufferFailureLogged[wsInd] || _previewLastGetBufferError[wsInd] != nRet)
                            {
                                _previewGetBufferFailureLogged[wsInd] = true;
                                _previewLastGetBufferError[wsInd] = nRet;
                                OnPreviewStatus(wsInd, iCamIdx, -1,
                                    $"{identity}: GetImageBuffer失败，SDK=0x{unchecked((uint)nRet):X8}, timeoutMs=1000, 线程仍在运行; {ReadPreviewAcquisitionState(camera)}");
                            }
                            if (nRet != MyCamera.MV_E_NODATA)
                            {
                                exitReason = $"GetImageBuffer错误，SDK=0x{unchecked((uint)nRet):X8}，停止预览，未重试";
                                break;
                            }
                            Thread.Sleep(5);
                        }
                    }
                    if (stopForFreeFailure) break;
                    if ((DateTime.Now - lastReport).TotalSeconds >= 10)
                    {
                        lastReport = DateTime.Now;
                        OnPreviewStatus(wsInd, iCamIdx, 2,
                            $"{identity}: 预览统计 running=True, firstFrame={firstFrameTime:yyyy-MM-dd HH:mm:ss.fff}, successfulFrames={successfulFrames}, subsequentFrames={Math.Max(0, successfulFrames - 1)}, displayedFrames={displayedFrames}, consecutiveNoData={consecutiveNoData}, totalNoData={totalNoData}, lastFrame={lastFrameTime:yyyy-MM-dd HH:mm:ss.fff}, lastDisplay={lastDisplayTime:yyyy-MM-dd HH:mm:ss.fff}");
                    }
                }
            }
            catch (Exception ex)
            {
                exitReason = $"预览线程异常: {ex}";
            }
            finally
            {
                System.Threading.Volatile.Write(ref _previewRunning[wsInd], false);
                acqFIFO.ReleasePreview(iCamIdx, wsInd);
                OnPreviewStatus(wsInd, iCamIdx, exitReason == "停止请求" ? 2 : -1,
                    $"{identity}: 预览线程退出 reason={exitReason}, firstFrame={firstFrameTime:yyyy-MM-dd HH:mm:ss.fff}, successfulFrames={successfulFrames}, subsequentFrames={Math.Max(0, successfulFrames - 1)}, displayedFrames={displayedFrames}, consecutiveNoData={consecutiveNoData}, totalNoData={totalNoData}, lastFrame={lastFrameTime:yyyy-MM-dd HH:mm:ss.fff}, lastDisplay={lastDisplayTime:yyyy-MM-dd HH:mm:ss.fff}");
            }
        }

        private Bitmap CreatePreviewBitmap(IntPtr pData, ref MyCamera.MV_FRAME_OUT_INFO_EX frameInfo, int flipType)
        {
            if (frameInfo.enPixelType != MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8)
                return null;

            int width = (int)frameInfo.nWidth;
            int height = (int)frameInfo.nHeight;
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format8bppIndexed);
            ColorPalette palette = bitmap.Palette;
            for (int i = 0; i < 256; i++)
                palette.Entries[i] = Color.FromArgb(i, i, i);
            bitmap.Palette = palette;

            BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
            try
            {
                int stride = bitmapData.Stride;
                if (stride == width)
                {
                    CopyMemory(bitmapData.Scan0, pData, (uint)(width * height));
                }
                else
                {
                    for (int y = 0; y < height; y++)
                    {
                        IntPtr src = IntPtr.Add(pData, y * width);
                        IntPtr dst = IntPtr.Add(bitmapData.Scan0, y * stride);
                        CopyMemory(dst, src, (uint)width);
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(bitmapData);
            }

            if (flipType == 1)
                bitmap.RotateFlip(RotateFlipType.RotateNoneFlipX);
            else if (flipType == 2)
                bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY);

            return bitmap;
        }
       

        // 根据工位返回对应的显示控件（可根据布局调整）
        private Control GetPreviewControl(int wsInd)
        {
            switch (wsInd)
            {
               // case 0: return picSub1;    // A面
             //   case 1: return picSub2;    // B面
                //2026年6月23日
                case 0: return iModelRole == 10 ? (Control)cogRDMain.Display : cogRDMainUser;    // A面
                case 1: return cogRDSub1;    // B面
                default: return null;
            }
        }
      

        // 停止所有预览（关闭时调用）
        public void StopAllPreview()
        {
            for (int wsInd = 0; wsInd < maxCameraNum; wsInd++)
            {
                previewOnlive(false, wsInd);
            }
        }

        private Control GetDisplayControlForJob(int jobIndex)
        {
            switch (jobIndex)
            {
                case 0:  // A面
                    return iModelRole == 10 ? (Control)cogRDMain : cogRDMainUser;
                case 1:  // B面
                    return cogRDSub1;
                // 如有更多工位，继续添加
                default:
                    return null;
            }
        }
        private ICogImage ConvertFrameToCogImage(IntPtr pData, ref MyCamera.MV_FRAME_OUT_INFO_EX frameInfo)
        {
            // 仅处理 Mono8 格式（彩色可扩展）
            if (IsMonoData(frameInfo.enPixelType))
            {
                CogImage8Root root = new CogImage8Root();
                root.Initialize((int)frameInfo.nWidth, (int)frameInfo.nHeight, pData, (int)frameInfo.nWidth, null);
                CogImage8Grey grey = new CogImage8Grey();
                grey.SetRoot(root);
                return grey;
            }
            else if (IsColorData(frameInfo.enPixelType))
            {
                // 彩色图像转换（参考您现有的 GrabOneFrameCogColor 逻辑）
                // 此处简化，可调用 acqFIFO 中的方法或强制 Mono8
                return null;
            }
            else
            {
                return null;
            }
        }

        private bool IsMonoData(MyCamera.MvGvspPixelType enPixelType)
        {
            switch (enPixelType)
            {
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono12_Packed:
                    return true;
                default:
                    return false;
            }
        }

        private bool IsColorData(MyCamera.MvGvspPixelType enPixelType)
        {
            // 参照 BasicDemo 中的实现
            switch (enPixelType)
            {
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_RGB8_Packed:
                    return true;
                default:
                    return false;
            }
        }
       

        public bool PreViewOneImageFromFile(int iFileInd, bool bSingle, int wsInd)
        {
            try
            {
                int iCamInd = cup.p_CD.camInd[wsInd];
                int iImageType= acqFIFO.GrabOneFrameCogFromFile(iFileInd, cup.p_CD.bListProcess, wsInd, iCamInd);
                ICogImage ci=null;
                if (iImageType==0)
                {
                    ci = acqFIFO.ci8gAcq[iCamInd];
                }
                else if (iImageType == 1)
                {
                    ci = acqFIFO.ci24ColorAcq[iCamInd];
                }

                if (ci != null)
                    ClearRawImageDisplayGraphicsByJobIndex(wsInd);

                switch (wsInd)
                {
                    case 0:
                        if (iModelRole == 10)
                        {
                            if (cogRDMain.Visible == false)
                            {
                                cogRDMain.Visible = true;
                                cogRDMainUser.Visible = false;
                            }
                            cogRDMain.Display.Image = ci;
                            if (bLoadVPRes)
                            {

                            }
                        }
                        else
                        {
                            if (cogRDMainUser.Visible == false)
                            {
                                cogRDMainUser.Visible = true;
                                cogRDMain.Visible = false;
                            }
                            cogRDMainUser.Image = ci;
                        }
                        break;
                    case 1:
                        cogRDSub1.Image = ci;
                        break;
                    case 2:
                        cogRDSub2.Image = ci;
                        break;
                   /* case 3:
                        cogRDSub3.Image = ci;
                        break;
                    case 4:
                        cogRDSub4.Image = ci;
                        break;*/
                }
                
                /*   {
                                 ci8gAcq = acqFIFO._ci8gAcq;
                                 ci8gFX = acqFIFO.ci8gAcqFX;

                                 if (cup.p_CD.bListProcess[wsInd] && ci8gFX[wsInd] != null)
                                 {
                                  //   ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as Cog
                                     ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as CogToolBlock).Inputs["InputImageFX"].Value = ci8gFX[0];
                                     ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as CogToolBlock).Inputs["InputImageGrey"].Value = ci8gAcq[0];

                                 }
                                 for (int i = 1; i < maxCameraNum; i++)
                                 {
                                     if (cup.p_CD.bListProcess[i] && ci8gAcq[i] != null)
                                     {
                                         ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面" + i.ToString() + "定位"] as CogToolBlock).Inputs["InputImageGrey"].Value = ci8gAcq[i];
                                         ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面" + i.ToString() + "定位"] as CogToolBlock).Inputs["InputImageFX"].Value = ci8gFX[i];
                                     }
                                 }

                             }*/
                /*     if(bLoadVPRes)
                     {
                         ReadVPResult();
                         ShowVPResult();
                     }*/

            }
            catch
            {
                return false;
            }
            return true;
        }
 

        string[] SaveImagePrefix = { "Main_", "Sub1_", "Sub2_", "Sub3_", "Sub4_" };


        public bool PreViewOneImage(int wsInd)
        {
            string strTime = DateTime.Now.ToString("yyyyMMddHHmmss");
            string[] strImageFileS = new string[maxCameraNum];
            try
            {
                if (wsInd < 0 || wsInd >= maxCameraNum || !cup.p_CD.bListProcess[wsInd])
                    return false;

                int iCamIndex = cup.p_CD.camInd[wsInd];
                if (iCamIndex < 0 || cup.p_Cam == null || iCamIndex >= cup.p_Cam.Length)
                {
                    OnVisionError(wsInd, $"采集图像失败: Job{wsInd} 的物理相机索引 {iCamIndex} 无效");
                    return false;
                }

                ICogImage acquiredImage;
                if (cup.p_Cam[iCamIndex].iMonoType == 0)
                    acquiredImage = acqFIFO.GrabOneFrameCog(wsInd, iCamIndex);
                else
                    acquiredImage = acqFIFO.GrabOneFrameCogColor(wsInd, iCamIndex);

                if (acquiredImage == null)
                {
                    OnVisionError(wsInd, $"采集图像失败: Job{wsInd}, Cam{iCamIndex} 本轮取图返回空图像");
                    return false;
                }

                // “采集图像”只显示本工位对应物理相机的原图，不进入 Paddle/VPP。
                ClearRawImageDisplayGraphicsByJobIndex(wsInd);
                DisplayImageByJobIndex(wsInd, acquiredImage);

                //存储
                if (bRecord)
                {
                    //  cup.p_LI.strPrefix[i]
                    //  for (int i=0;i<maxCameraNum;i++)
                    {
                        strImageFileS[wsInd] = strSigSavePathS[wsInd] + "\\" + cup.p_LI.strPrefix[wsInd] + strTime + ".jpg";
                    }

                    //   for (int i = 0; i < maxCameraNum; i++)
                    {
                        if (cup.p_CD.bListProcess[wsInd] )
                        {
                            mImageFile.Open(strImageFileS[wsInd], CogImageFileModeConstants.Write);
                            // 保存时也必须按实际相机索引取图，避免工位索引和相机索引不一致时写错槽位。
                            if (cup.p_Cam[iCamIndex].iMonoType == 0 && acqFIFO.ci8gAcq[iCamIndex] != null)
                                mImageFile.Append(acqFIFO.CogFlipRotateIm(acqFIFO.ci8gAcq[iCamIndex],wsInd)); 
                            else if (acqFIFO.ci24ColorAcq[iCamIndex] != null)
                                mImageFile.Append(acqFIFO.CogFlipRotateIm(acqFIFO.ci24ColorAcq[iCamIndex], wsInd));

                            mImageFile.Close();
                        }
                    }
                }


            }
            catch(Exception ex)
            {
                OnVisionError(wsInd, $"采集图像失败: {ex.Message}");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 清理“采集图像”切换到原图显示时遗留的图形覆盖层，不修改检测结果数据。
        /// </summary>
        private void ClearRawImageDisplayGraphicsByJobIndex(int jobIndex)
        {
            switch (jobIndex)
            {
                case 0:
                    cogRDMain.Display.StaticGraphics.Clear();
                    cogRDMain.Display.InteractiveGraphics.Clear();
                    cogRDMainUser.StaticGraphics.Clear();
                    cogRDMainUser.InteractiveGraphics.Clear();
                    break;
                case 1:
                    cogRDSub1.StaticGraphics.Clear();
                    cogRDSub1.InteractiveGraphics.Clear();
                    break;
            }
        }

        private void ClearDisplayImageByJobIndex(int jobIndex)
        {
            Control displayControl = GetDisplayControlForJob(jobIndex);
            if (displayControl is CogRecordDisplay cogDisplay)
            {
                cogDisplay.Image = null;
                cogDisplay.StaticGraphics.Clear();
                cogDisplay.InteractiveGraphics.Clear();
            }
            else if (displayControl is PictureBox pictureBox)
            {
                pictureBox.Image = null;
            }
        }
      

        /// <summary>
        /// 根据工位索引显示图像到对应的控件
        /// </summary>
        /// <param name="jobIndex">工位索引（0=A面，1=B面）</param>
        /// <param name="image">要显示的图像</param>
        private void DisplayImageByJobIndex(int jobIndex, ICogImage image)
        {
            if (image == null) return;

            switch (jobIndex)
            {
                case 0:  // A面 - 主显示区
                    if (iModelRole == 10)
                    {
                        cogRDMain.Display.Image = image;
                        cogRDMain.Display.Fit(false);
                    }
                    else
                    {
                        cogRDMainUser.Record = null;
                        cogRDMainUser.Image = image;
                        cogRDMainUser.Fit(false);
                    }
                    break;

                case 1:  // B面 - 子显示区1
                    cogRDSub1.Record = null;
                    cogRDSub1.Image = image;
                    cogRDSub1.Fit(false);
                    break;

                case 2:  // 其他 - 子显示区2
                    cogRDSub2.Image = image;
                    cogRDSub2.Fit(false);
                    break;

                    // 如果需要更多工位，取消注释
                    // case 3:
                    //     cogRDSub3.Image = image;
                    //     cogRDSub3.Fit(false);
                    //     break;
                    // case 4:
                    //     cogRDSub4.Image = image;
                    //     cogRDSub4.Fit(false);
                    //     break;
            }
        }
        public bool bEqualDisr = false;

        /// <summary>
        /// 根据主界面的工位模式切换显示：0=A面，1=B面，-1=A/B同步。
        /// 仅调整显示控件的位置和可见性，不清理现有图像或检测图形。
        /// </summary>
        public void SetWorkstationDisplayMode(int jobIndex)
        {
            int viewWidth = Math.Max(1, Width - 2);
            int viewHeight = Math.Max(1, Height - 2);
            bool showA = jobIndex == 0 || jobIndex == -1;
            bool showB = jobIndex == 1 || jobIndex == -1;
            bool showAdminA = showA && iModelRole == 10;

            picSub1.Visible = false;
            picSub2.Visible = false;
            cogRDSub2.Visible = false;

            if (!showA && !showB)
            {
                ViewLayout(1);
                return;
            }

            int aWidth = showA && showB ? viewWidth / 2 : viewWidth;
            int bLeft = showA && showB ? aWidth + 1 : 1;
            int bWidth = showA && showB ? viewWidth - aWidth - 1 : viewWidth;

            cogRDMain.Left = 1;
            cogRDMain.Top = 1;
            cogRDMain.Width = aWidth;
            cogRDMain.Height = viewHeight;

            cogRDMainUser.Left = 1;
            cogRDMainUser.Top = 1;
            cogRDMainUser.Width = aWidth;
            cogRDMainUser.Height = viewHeight;

            cogRDSub1.Left = bLeft;
            cogRDSub1.Top = 1;
            cogRDSub1.Width = bWidth;
            cogRDSub1.Height = viewHeight;

            cogRDMain.Visible = showAdminA;
            cogRDMainUser.Visible = showA && !showAdminA;
            cogRDSub1.Visible = showB;
        }

        public void ViewLayout(int winNum)
        {
            int mainWindWidth = this.Width - 3;
            int mainWindHeight = this.Height - 3;
            cogRDMain.Left = 1;
            cogRDMain.Top = 1;

            picSub1.Visible = false;
            if (!bEqualDisr)
            {
                switch (winNum)
                {
                    case 1:

                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;

                        cogRDMain.Width = mainWindWidth;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Visible = false;
                        cogRDSub2.Visible = false;
                        /*cogRDSub3.Visible = false;
                        cogRDSub4.Visible = false;*/
                        break;
                    case 3:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;
                        cogRDMain.Width = mainWindWidth * 2 / 3;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = cogRDMain.Top;
                        cogRDSub1.Width = mainWindWidth / 3;
                        cogRDSub1.Height = mainWindHeight / 2;


                        cogRDSub2.Left = cogRDMain.Right + 1;
                        cogRDSub2.Top = cogRDMain.Top + mainWindHeight / 2 + 1;
                        cogRDSub2.Width = mainWindWidth / 3;
                        cogRDSub2.Height = mainWindHeight / 2;

                        cogRDSub1.Visible = true;
                        cogRDSub2.Visible = true;

                        /*cogRDSub3.Visible = false;
                        cogRDSub4.Visible = false;*/
                        break;
                    case 2:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;
                        // 左右各半
                        cogRDMain.Left = 1;
                        cogRDMain.Top = 1;
                        cogRDMain.Width = mainWindWidth / 2;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = cogRDMain.Top;
                        cogRDSub1.Width = mainWindWidth / 2;
                        cogRDSub1.Height = mainWindHeight;

                        cogRDSub1.Visible = true;
                       // cogRDSub2.Visible = false;
                        // cogRDSub3.Visible = false;  // 隐藏多余窗口
                        // cogRDSub4.Visible = false;
                        break;

                    case 4:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;
                        // 左侧主窗口占2/3，右侧三个子窗口垂直等分
                        cogRDMain.Left = 1;
                        cogRDMain.Top = 0;
                        cogRDMain.Width = mainWindWidth * 2 / 3;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = cogRDMain.Top;
                        cogRDSub1.Width = mainWindWidth / 3;
                        cogRDSub1.Height = mainWindHeight / 3;

                        picSub1.Left = cogRDMain.Right + 1;
                        picSub1.Top = cogRDMain.Top + mainWindHeight / 3 + 1;
                        picSub1.Width = mainWindWidth / 3;
                        picSub1.Height = mainWindHeight / 3;
                        
                        picSub2.Left = cogRDMain.Right + 1;
                        picSub2.Top = cogRDMain.Top + 2 * mainWindHeight / 3 + 2;
                        picSub2.Width = mainWindWidth / 3;
                        picSub2.Height = mainWindHeight / 3;

                        cogRDSub1.Visible = true;
                        picSub1.Visible = true;
                        picSub2.Visible = true;
                        // cogRDSub4.Visible = false;
                        break;
                        /*case 5:

                            mainWindWidth = this.Width - 3;
                            mainWindHeight = this.Height - 3;


                            cogRDMain.Width = mainWindWidth * 2 / 3;
                            cogRDMain.Height = mainWindHeight * 2 / 3;


                            cogRDSub1.Left = cogRDMain.Right+1;
                            cogRDSub1.Top = cogRDMain.Top;
                            cogRDSub1.Width = mainWindWidth / 3;
                            cogRDSub1.Height = mainWindHeight / 3;


                            cogRDSub2.Left = cogRDMain.Right+1;
                            cogRDSub2.Top = cogRDMain.Top + mainWindHeight / 3+1;
                            cogRDSub2.Width = mainWindWidth / 3;
                            cogRDSub2.Height = mainWindHeight / 3;


                            cogRDSub3.Left = cogRDMain.Left;
                            cogRDSub3.Top = cogRDMain.Bottom+1;
                            cogRDSub3.Width = mainWindWidth / 3;
                            cogRDSub3.Height = mainWindHeight / 3;
                            cogRDSub3.BackColor = Color.Black;

                            cogRDSub4.Left = cogRDSub3.Right+1;
                            cogRDSub4.Top = cogRDMain.Bottom+1;
                            cogRDSub4.Width = mainWindWidth / 3;
                            cogRDSub4.Height = mainWindHeight / 3;
                            cogRDSub4.BackColor = Color.Black;
                            cogRDSub1.Visible = true;
                            cogRDSub2.Visible = true;
                            cogRDSub3.Visible = true;
                            cogRDSub4.Visible = true;


                            picSub1.Visible = true;

                            picSub1.Top = cogRDMain.Bottom+2;
                            picSub1.Width = mainWindWidth / 3;
                            picSub1.Height = mainWindHeight / 3;
                            picSub1.Left = cogRDSub4.Right+1;

                            break;*/

                }

            }
            else
            {
                switch (winNum)
                {
                    case 1:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;

                        cogRDMain.Left = 1;
                        cogRDMain.Top = 1;
                        cogRDMain.Width = mainWindWidth;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Visible = false;
                        cogRDSub2.Visible = false;
                        /*cogRDSub3.Visible = false;
                        cogRDSub4.Visible = false;*/
                        break;
                    case 3:

                        mainWindWidth = this.Width - 3;
                        mainWindHeight = this.Height - 3;

                        cogRDMain.Left = 1;
                        cogRDMain.Top = 1;

                        cogRDMain.Width = mainWindWidth / 2;
                        cogRDMain.Height = mainWindHeight / 2;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = cogRDMain.Top;
                        cogRDSub1.Width = mainWindWidth / 2;
                        cogRDSub1.Height = mainWindHeight / 2;


                        cogRDSub2.Left = cogRDMain.Left;
                        cogRDSub2.Top = cogRDMain.Bottom + 1;
                        cogRDSub2.Width = mainWindWidth / 2;
                        cogRDSub2.Height = mainWindHeight / 2;

                        cogRDSub1.Visible = true;
                        cogRDSub2.Visible = true;
                        /*cogRDSub3.Visible = false;
                        cogRDSub4.Visible = false;*/


                        picSub1.Visible = true;
                        picSub1.Top = cogRDMain.Bottom + 1;
                        picSub1.Width = mainWindWidth / 2;
                        picSub1.Height = mainWindHeight / 2;
                        picSub1.Left = cogRDSub2.Right + 1;

                        break;
                    case 2:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;

                        cogRDMain.Left = 1;
                        cogRDMain.Top = 1;
                        cogRDMain.Width = mainWindWidth / 2;
                        cogRDMain.Height = mainWindHeight;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = 1;
                        cogRDSub1.Width = mainWindWidth / 2;
                        cogRDSub1.Height = mainWindHeight;

                        cogRDSub1.Visible = true;
                      //  cogRDSub2.Visible = false;
                        // cogRDSub3.Visible = false;
                        break;

                    case 4:
                        mainWindWidth = this.Width - 2;
                        mainWindHeight = this.Height - 2;

                        cogRDMain.Left = 1;
                        cogRDMain.Top = 1;
                        cogRDMain.Width = mainWindWidth / 2;
                        cogRDMain.Height = mainWindHeight / 2;

                        cogRDSub1.Left = cogRDMain.Right + 1;
                        cogRDSub1.Top = cogRDMain.Top;
                        cogRDSub1.Width = mainWindWidth / 2;
                        cogRDSub1.Height = mainWindHeight / 2;

                        picSub1.Left = cogRDMain.Left;
                        picSub1.Top = cogRDMain.Bottom + 1;
                        picSub1.Width = mainWindWidth / 2;
                        picSub1.Height = mainWindHeight / 2;

                        picSub2.Left = cogRDMain.Right + 1;
                        picSub2.Top = cogRDMain.Bottom + 1;
                        picSub2.Width = mainWindWidth / 2;
                        picSub2.Height = mainWindHeight / 2;

                        cogRDSub1.Visible = true;
                        picSub1.Visible = true;
                        picSub2.Visible = true;
                        // cogRDSub4.Visible = false;
                        break;
                        /*case 5:
                            mainWindWidth = this.Width - 4;
                            mainWindHeight = this.Height - 3;

                            cogRDMain.Left = 1;
                            cogRDMain.Top = 1;

                            cogRDMain.Width = mainWindWidth  / 3;
                            cogRDMain.Height = mainWindHeight / 2;


                            cogRDSub1.Left = cogRDMain.Right+1;
                            cogRDSub1.Top = cogRDMain.Top;
                            cogRDSub1.Width = mainWindWidth / 3;
                            cogRDSub1.Height = mainWindHeight / 2;


                            cogRDSub2.Left = cogRDSub1.Right+1;
                            cogRDSub2.Top = cogRDMain.Top ;
                            cogRDSub2.Width = mainWindWidth / 3;
                            cogRDSub2.Height = mainWindHeight / 2;


                            cogRDSub3.Left = cogRDMain.Left;
                            cogRDSub3.Top = cogRDMain.Bottom+1;
                            cogRDSub3.Width = mainWindWidth / 3;
                            cogRDSub3.Height = mainWindHeight / 2;

                            cogRDSub3.BackColor = Color.Black;

                            cogRDSub4.Left = cogRDSub3.Right+1;
                            cogRDSub4.Top = cogRDMain.Bottom+1;
                            cogRDSub4.Width = mainWindWidth / 3;
                            cogRDSub4.Height = mainWindHeight / 2;
                            cogRDSub4.BackColor = Color.Black;
                            cogRDSub1.Visible = true;
                            cogRDSub2.Visible = true;
                            cogRDSub3.Visible = true;
                            cogRDSub4.Visible = true;


                            picSub1.Visible = true;
                            picSub1.Top = cogRDMain.Bottom+1;
                            picSub1.Width = mainWindWidth / 3;
                            picSub1.Height = mainWindHeight /2;
                            picSub1.Left = cogRDSub4.Right+1;



                            break;*/

                }

            }

            cogRDMainUser.Left = cogRDMain.Left;
            cogRDMainUser.Top = cogRDMain.Top;
            cogRDMainUser.Width = cogRDMain.Width;
            cogRDMainUser.Height = cogRDMain.Height;

           /* if (iModelRole == 10)
            {
                cogRDMainUser.Visible = false;
                cogRDMain.Visible = true;
            }
            else*/
            {
                cogRDMainUser.Visible = true;
                cogRDMain.Visible = false;
            }
        }
        public void ViewLayout()
        {
            int mainWindWidth = this.Width;
            int mainWindHeight = this.Height;

            cogRDMain.Width = mainWindWidth * 2 / 3;
            cogRDMain.Height = mainWindHeight;
            //**   hWindowControl1.Width = mainWindWidth * 2 / 3;
            //**   hWindowControl1.Height = mainWindHeight;
            //**20220409  主窗口大小调整
            //   cogRDMain.Top

            picSub1.Left = cogRDMain.Right;
            picSub1.Top = cogRDMain.Top;
            picSub1.Width = mainWindWidth / 3;
            picSub1.Height = mainWindHeight / 2;


            cogRDSub1.Left = cogRDMain.Right;
            cogRDSub1.Top = cogRDMain.Top;
            cogRDSub1.Width = mainWindWidth / 3;
            cogRDSub1.Height = mainWindHeight / 2;




            picSub2.Left = cogRDMain.Right;
            picSub2.Top = cogRDMain.Top + mainWindHeight / 2;
            picSub2.Width = mainWindWidth / 3;
            picSub2.Height = mainWindHeight / 2;

            cogRDSub2.Left = cogRDMain.Right;
            cogRDSub2.Top = cogRDMain.Top + mainWindHeight / 2;
            cogRDSub2.Width = mainWindWidth / 3;
            cogRDSub2.Height = mainWindHeight / 2;


        }


        CogImageFileTool cogIFT;  //st**20220811
        public int GetCurImageIndex()
        {
            //  NextImageIndex
            cogIFT = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as CogToolBlock).Tools["CogImageFileToolFX"] as CogImageFileTool;
            return cogIFT.CurrentImageIndex;
        }
        public int GetNextImageIndex()
        {
            //  NextImageIndex
            cogIFT = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as CogToolBlock).Tools["CogImageFileToolFX"] as CogImageFileTool;
            return cogIFT.NextImageIndex;
        }

        
        public int SetPreviewImage()
        { 
            return 0; //cogIFT.NextImageIndex;
        }

      
      
        //单步测试
        public void StepTest(int stepInd, bool bAcq)
        {
            switch (stepInd)
            {
                case 0:

                case 1:

                case 2:

                case 3:

                case 4:

                case 5:
                    acqFIFO.csd.ExeProcessAll(stepInd);
                    break;
            }

            if (!bAcq)
                return;
            PreViewOneImage(cup.p_VPPRTP.iXBType);

        }
      
        #endregion

        #region  保存相关
        Thread SaveImageResultThread;   //保存图像结果线程，UpdateGuiIfNeeded()中调用
        public string LastVppSaveError { get; private set; }

        public int SaveVPP()
        {
            LastVppSaveError = null;
            bool reserved = false;
            bool wasAttached = false;
            string temporary = null;
            int status = 2;
            try
            {
                BeginLengthParameterOperation();
                reserved = true;
                wasAttached = mAttached;
                string vpp = mLoadedVppFilename;
                if (string.IsNullOrWhiteSpace(vpp) || !File.Exists(vpp))
                    throw new IOException("当前工作VPP路径不存在");
                if ((File.GetAttributes(vpp) & FileAttributes.ReadOnly) != 0)
                    throw new IOException($"工作VPP是只读文件，未保存：{vpp}。请在路径设置中选择可写工作副本");
                if (wasAttached) AttachToJobManager(false);
                temporary = Path.Combine(Path.GetDirectoryName(vpp),
                    Path.GetFileNameWithoutExtension(vpp) + ".saving-" + Guid.NewGuid().ToString("N") + ".vpp");
                CogSerializer.SaveObjectToFile(mJM, temporary);
                string backup = vpp + ".bak";
                File.Replace(temporary, vpp, backup);
                status = 0;
            }
            catch (Exception ex) { LastVppSaveError = ex.ToString(); }
            finally
            {
                try { if (wasAttached && !mAttached) AttachToJobManager(true); }
                catch (Exception ex) { status = 2; LastVppSaveError = (LastVppSaveError ?? "VPP已写入，但恢复订阅失败") + "\n" + ex; }
                try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { /* 保留临时文件，不覆盖真实保存/订阅状态。 */ }
                if (reserved) EndLengthParameterOperation();
            }
            return status;
        }
        //保存图片结果
        public void SaveImageReult()
        {
            string strTime = acqFIFO.strTime.ToString();
            string pathMain = strSaveResPath + strTime + "_Main_" + j.TotalJobIterations.ToString() + ".png";
            if (iModelRole == 10)
                SaveScreenImage(cogRDMain, pathMain);
            else
                SaveScreenImage(cogRDMainUser, pathMain);
            string pathSub1 = strSaveResPath + strTime + "_Sub1_" + j.TotalJobIterations.ToString() + ".png";
            SaveScreenImage(cogRDSub1, pathSub1);
            string pathSub2 = strSaveResPath + strTime + "_Sub2_" + j.TotalJobIterations.ToString() + ".png";
            SaveScreenImage(cogRDSub2, pathSub2);
            /*string pathSub3 = strSaveResPath + strTime + "_Sub3_" + j.TotalJobIterations.ToString() + ".png";
            SaveScreenImage(cogRDSub3, pathSub1);
            string pathSub4 = strSaveResPath + strTime + "_Sub4_" + j.TotalJobIterations.ToString() + ".png";
            SaveScreenImage(cogRDSub4, pathSub2); */
        }
        //保存识别结果
        public void SaveVPResult()
        {
            //     j.TotalJobIterations.ToString();
            try
            {
                // string strTime= DateTime.Now.ToString("HHmmssff");
                string strTime = acqFIFO.strTime.ToString();

                {
                    if (cup.p_CD.bListProcess[0])
                    {
                        vpRes.gpgsMain = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面检测"] as CogToolBlock).Outputs["gpgs"].Value as List<CogPolygon>;
                        vpRes.TF[0] = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["底面定位"] as CogToolBlock).Outputs["Transform2DLinear"].Value as CogTransform2DLinear;

                    }

                    if (cup.p_CD.bListProcess[1])
                    {
                        vpRes.gpgsSub1 = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面1检测"] as CogToolBlock).Outputs["gpgs"].Value as List<CogPolygon>;
                        vpRes.TF[1] = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面1定位"] as CogToolBlock).Outputs["Transform2DLinear"].Value as CogTransform2DLinear;

                    }
                    if (cup.p_CD.bListProcess[2])
                    {
                        vpRes.gpgsSub2 = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面2检测"] as CogToolBlock).Outputs["gpgs"].Value as List<CogPolygon>;
                        vpRes.TF[2] = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面2定位"] as CogToolBlock).Outputs["Transform2DLinear"].Value as CogTransform2DLinear;
                    }
                    if (cup.p_CD.bListProcess[3])
                    {
                        vpRes.gpgsSub3 = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面3检测"] as CogToolBlock).Outputs["gpgs"].Value as List<CogPolygon>;
                        vpRes.TF[3] = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面3定位"] as CogToolBlock).Outputs["Transform2DLinear"].Value as CogTransform2DLinear;
                    }
                    if (cup.p_CD.bListProcess[4])
                    {
                        vpRes.gpgsSub4 = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面4检测"] as CogToolBlock).Outputs["gpgs"].Value as List<CogPolygon>;
                        vpRes.TF[4] = ((mJM.Job(0).VisionTool as CogToolGroup).Tools["侧面4定位"] as CogToolBlock).Outputs["Transform2DLinear"].Value as CogTransform2DLinear;
                    }
                }
                string strFile = cup.p_Paf.strResSavePath + "\\" + cup.p_LI.strLineName + acqFIFO.strTime.ToString();
                using (FileStream stream = new FileStream(strFile, FileMode.Create))
                {
                    BinaryFormatter formatter = new BinaryFormatter();
                    formatter.Serialize(stream, vpRes);
                }

            }
            catch
            {

            }

            //  return true;
        }
        //保存主图像窗口图片
        private void SaveScreenImage(CogRecordsDisplay display, string fullpath) //保存界面截图jpeg
        {
            try
            {
                string path = Path.GetDirectoryName(fullpath);
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }

                Bitmap bmp = cogRDMain.Display.CreateContentBitmap(Cognex.VisionPro.Display.CogDisplayContentBitmapConstants.Image) as Bitmap;

                bmp.Save(fullpath, System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception ex)
            {
                //  Log.WriteTxt("保存处理图像出现错误，信息为" + ex.Message);
            }
        }
        //保存辅图像窗口图片
        private void SaveScreenImage(CogRecordDisplay display, string fullpath) //保存界面截图jpeg
        {
            try
            {
                string path = Path.GetDirectoryName(fullpath);
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
                Bitmap bmp = display.CreateContentBitmap(Cognex.VisionPro.Display.CogDisplayContentBitmapConstants.Image) as Bitmap;

                bmp.Save(fullpath, System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception ex)
            {
                //  Log.WriteTxt("保存处理图像出现错误，信息为" + ex.Message);
            }
        }

        #endregion

        #region  界面显示相关
        Thread cogRDThread;             //界面显示线程，  UpdateGuiIfNeeded()中调用

        public void InitBG()
        {
            cogRDMain.Display.BackColor = Color.Black;
            cogRDMain.Display.VerticalScrollBar = false;
            cogRDMain.Display.HorizontalScrollBar = false;

            cogRDMainUser.BackColor = Color.Black;
            cogRDMainUser.VerticalScrollBar = false;
            cogRDMainUser.HorizontalScrollBar = false;


            if (cup.p_VPPRTP.iLayoutType > 1)
            {
                cogRDSub1.VerticalScrollBar = false;
                cogRDSub1.HorizontalScrollBar = false;
                cogRDSub1.BackColor = Color.Black;
            }
            if (cup.p_VPPRTP.iLayoutType > 1)
            {
                cogRDSub2.VerticalScrollBar = false;
                cogRDSub2.HorizontalScrollBar = false;
                cogRDSub2.BackColor = Color.Black;
            }
            /*if (cup.p_VPPRTP.iLayoutType > 1)
            {
                cogRDSub3.VerticalScrollBar = false;
                cogRDSub3.HorizontalScrollBar = false;
                cogRDSub3.BackColor = Color.Black;
            }
            if (cup.p_VPPRTP.iLayoutType > 1)
            {
                cogRDSub4.VerticalScrollBar = false;
                cogRDSub4.HorizontalScrollBar = false;
                cogRDSub4.BackColor = Color.Black;
            }*/
        }
        public void SiftRDMain()
        {
          
            {
                cogRDMain.Visible = false;
                cogRDMainUser.Visible = true;
                cogRDMainUser.Image = cogRDMain.Display.Image;
            }
        }
        private void cogRecordsDisplay()
        {
            //待修改，如果定位失败，要更新主界面图像
            if (!pmaRes[iJobIndex].bLocated)
            {
                DirectShowImage();

            }
            else
            {
                try
                {
                    if (cup.p_CD.bListProcess[0] && strSubRecordsName[0] != null && iModelRole == 10)
                    {
                        //    cogRDMain.Display.Image = null;
                        cogRDMain.SelectedRecordKey = "LastRun." + strSubRecordsName[0];
                        cogRDMain.Display.BackColor = Color.Black;
                        /*
                        cogRDMain.Display.Fit(true);*/
                    }
                    else if (cup.p_CD.bListProcess[0] && strSubRecordsName[0] != null)
                    {
                        cogRDMainUser.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[0]];
                        cogRDMainUser.BackColor = Color.Black;
                        /* 
                         cogRDMainUser.Fit(true);*/
                    }
                    if (cup.p_CD.bListProcess[1] && strSubRecordsName[1] != null)
                    {
                        cogRDSub1.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[1]];//"侧面1检测多模板.CogFixtureTool1.OutputImage"
                        cogRDSub1.BackColor = Color.Black;
                        /*
                        cogRDSub1.Fit(true);*/
                    }
                    if (cup.p_CD.bListProcess[2] && strSubRecordsName[2] != null)
                    {
                        cogRDSub2.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[2]];//"侧面1检测多模板.CogFixtureTool1.OutputImage"
                                                                                              //  cogRDSub1.Image = ci8gAcq[cup.p_CD.camInd[1]];
                        /*cogRDSub2.BackColor = Color.Black;
                        cogRDSub2.Fit(true);*/
                    }
                    /*if (cup.p_CD.bListProcess[3] && strSubRecordsName[3] != null)
                    {
                        cogRDSub3.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[3]];//"侧面1检测多模板.CogFixtureTool1.OutputImage"
                                                                                              //  cogRDSub1.Image = ci8gAcq[cup.p_CD.camInd[1]];
                        cogRDSub3.BackColor = Color.Black;
                        cogRDSub3.Fit(true);
                    }
                    if (cup.p_CD.bListProcess[4] && strSubRecordsName[4] != null)
                    {
                        cogRDSub4.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[4]];//"侧面1检测多模板.CogFixtureTool1.OutputImage"
                                                                                              //  cogRDSub1.Image = ci8gAcq[cup.p_CD.camInd[1]];
                        cogRDSub4.BackColor = Color.Black;
                        cogRDSub4.Fit(true);
                    }*/
                    /*AnaInferRes(2);
                    picSub1.Invalidate();*/
                }
                catch
                { };
            }
            UpdateGui(null, null);
        }

        private void picSub1_Paint(object sender, PaintEventArgs e)
        {
            if (iModelRole == 10 && bShowDiagInfo)
                DrawDLRes(e.Graphics);
        }

        public bool bShowDiagInfo = false;
        private void picSub1_DoubleClick(object sender, EventArgs e)
        {
            bShowDiagInfo = !bShowDiagInfo;
            picSub1.Invalidate();
        }

        //读取识别结果
        public void ReadVPResult()
        {
            string strTime = acqFIFO.strTime.ToString();

            string strFile = cup.p_Paf.strResSavePath + "\\" + cup.p_LI.strLineName + acqFIFO.strTime.ToString();
            if (File.Exists(strFile))
            {
                try
                {
                    using (FileStream stream = new FileStream(strFile, FileMode.Open))
                    {
                        BinaryFormatter formatter = new BinaryFormatter();
                        vpRes = (VPRes)formatter.Deserialize(stream);
                    }
                }
                catch
                {

                }
            }
            else
            {
                vpRes.bDefect = false;
                for (int i = 0; i < maxCameraNum; i++)
                    vpRes.iResCode[i] = 0;
                vpRes.xbType = 1;
                if (vpRes.gpgsMain != null)
                    vpRes.gpgsMain.Clear();
                if (vpRes.gpgsSub1 != null)
                    vpRes.gpgsSub1.Clear();
                if (vpRes.gpgsSub2 != null)
                    vpRes.gpgsSub2.Clear();
                if (vpRes.gpgsSub3 != null)
                    vpRes.gpgsSub3.Clear();
                if (vpRes.gpgsSub4 != null)
                    vpRes.gpgsSub4.Clear();

            }

            /**/
        }

        
        private string[,] strInferRes = new string[maxCameraNum, 6];

 
        private void DrawDLRes(Graphics g)
        {
            Pen pen = new Pen(Color.White);
            pen.Width = 2;
            Font ft = new Font("宋体", 12, FontStyle.Regular);


            for (int i = 0; i < maxCameraNum; i++)
            {
                string strInfo = SaveImagePrefix[i].Replace('_', ':') + "  ";
                /*for (int j=0;j< DL_result[i].AL_Type.Count;j++)
                {
                    strInfo += DL_result[i].AL_Type[j].ToString() + "- " + DL_result[i].AL_score[j].ToString("0.00") + "  ";
                }*/
                for (int j = 0; j < 3; j++)
                {
                    strInfo += strInferRes[i, j] + "    ;";
                }
                strInfo += strInferRes[i, 3];
                //        if(DL_result[i].AL_Type.Count>0)
                {
                    g.DrawString(strInfo, ft, Brushes.White, 20, 40 + i * 30);
                    g.DrawString("深度推理结果：", ft, Brushes.White, 20, 10);
                }
            }

            //  g.DrawString(.strHeadInfo, ft, brCoor[index], m_RectArea[index].Left + m_nLeftRemain[index] + 25/**/, m_RectArea[index].Top + m_nTopRemain[index] - 30 + sizeTxt.Height * index);
        }

        private void AddLengthStatus(Cognex.VisionPro.Display.CogDisplay display, int jobIndex)
        {
            var label = new CogGraphicLabel();
            bool valid = IsVppJobResultValid(jobIndex);
            label.SetXYText(300, 190, valid
                ? $"{(pmaRes[jobIndex].bOk ? "OK" : "NG")} 长度={pmaRes[jobIndex].dPMAScore:F2}px"
                : GetLengthFailureSummary(jobIndex));
            label.Color = valid && pmaRes[jobIndex].bOk ? CogColorConstants.Green : CogColorConstants.Red;
            label.Font = new Font("Microsoft YaHei", 18);
            display.InteractiveGraphics.Add(label, "LengthResult", false);
        }

        public void DirectShowImage(int jobIndex)
        {
            ICogImage cogImg=null;
            int iCamIndex = cup.p_CD.camInd[jobIndex];
            if (cup.p_Cam[iCamIndex].iMonoType == 0 && acqFIFO.ci8gAcq[iCamIndex] != null)
                cogImg = acqFIFO.ci8gAcq[iCamIndex];
            else if(acqFIFO.ci24ColorAcq[iCamIndex] != null)
                cogImg = acqFIFO.ci24ColorAcq[iCamIndex];

            if (cogImg == null) return;
            {
                 
                if (cup.p_CD.bListProcess[jobIndex] )  //启用的检测面才做采集
                {
                    switch (jobIndex)
                    {
                        case 0:
                            if (iModelRole == 10)
                            {
                                cogRDMain.Display.Image = cogImg;
                                if (cup.p_VPPRTP.bDeepInfer) AddGrap(cogRDMain, DL_result[jobIndex]);
                                if (cup.p_VPPRTP.bVisionInfer) AddLengthStatus(cogRDMain.Display, jobIndex);
                                else AddGrapOkNg(cogRDMain, pmaRes[jobIndex].bOk);

                                cogRDMain.Display.Fit(false);
                            }
                            else
                            {
                                cogRDMainUser.Record = null;
                                cogRDMainUser.Image = cogImg;
                                if (cup.p_VPPRTP.bDeepInfer) AddGrap(cogRDMainUser, DL_result[jobIndex]);
                               if (cup.p_VPPRTP.bVisionInfer) AddLengthStatus(cogRDMainUser, jobIndex);
                                else AddGrapOkNg(cogRDMainUser, pmaRes[jobIndex].bOk);
                                cogRDMainUser.Fit(false);
                            }
                            break;
                        case 1:
                            cogRDSub1.Record = null;
                            cogRDSub1.Image = cogImg;
                            if (cup.p_VPPRTP.bDeepInfer) AddGrap(cogRDSub1, DL_result[jobIndex]);
                            if (cup.p_VPPRTP.bVisionInfer) AddLengthStatus(cogRDSub1, jobIndex);
                                else AddGrapOkNg(cogRDSub1, pmaRes[jobIndex].bOk);
                            cogRDSub1.Fit(false);
                            break;
                        case 2:
                            cogRDSub2.Image = cogImg;
                            if (cup.p_VPPRTP.bDeepInfer) AddGrap(cogRDSub2, DL_result[jobIndex]);
                            if (cup.p_VPPRTP.bVisionInfer) AddLengthStatus(cogRDSub2, jobIndex);
                                else AddGrapOkNg(cogRDSub2, pmaRes[jobIndex].bOk);
                            cogRDSub2.Fit(false);
                            break;
                            /* case 3:
                                 cogRDSub3.Image = cogImg;
                                 cogRDSub3.Fit(false);
                                 break;
                             case 4:
                                 cogRDSub4.Image = cogImg;
                                 cogRDSub4.Fit(false);
                                 break;*/
                    }
                }

            }

        }
        public void DirectShowImage()
        {
            for (int jobIndex = 0; jobIndex < maxJobNum; jobIndex++)
            {
                int iCamIndex = cup.p_CD.camInd[jobIndex];
                if (cup.p_CD.bListProcess[iCamIndex] && ci8gAcq[iCamIndex] != null)  //启用的检测面才做采集
                {
                    switch (jobIndex)
                    {
                        case 0:
                            if (iModelRole == 10)
                            {
                                cogRDMain.Display.Image = ci8gAcq[iCamIndex];
                                cogRDMain.Display.Fit(false);
                            }
                            else
                            {
                                cogRDMainUser.Image = ci8gAcq[iCamIndex];
                                cogRDMainUser.Fit(false);
                            }
                            break;
                        case 1:
                            cogRDSub1.Image = ci8gAcq[iCamIndex];
                            cogRDSub1.Fit(false);
                            break;
                       /*  case 2:
                            cogRDSub2.Image = ci8gAcq[iCamIndex];
                            cogRDSub2.Fit(false);
                            break;
                            case 3:
                                 cogRDSub3.Image = ci8gAcq[i];
                                 cogRDSub3.Fit(false);
                                 break;
                             case 4:
                                 cogRDSub4.Image = ci8gAcq[i];
                                 cogRDSub4.Fit(false);
                                 break;*/
                    }
                }

            }
        }

        public void SetGUIShow(int iType)
        {
            // cogRDMain.SelectedRecordKey
            try
            {
                switch (iType)
                {
                    case 0:
                        strSubRecordsName = cup.p_SRN.strDefaultGUIName;

                        break;
                    case 1:
                        strSubRecordsName = cup.p_SRN.strGreyGUIName;

                        break;
                    case 2:
                        strSubRecordsName = cup.p_SRN.strFXGUIName;

                        break;
                    case 3:
                        strSubRecordsName = cup.p_SRN.strPMAGUIName;

                        break;
                }
                if (cogRDMain.Subject == null)
                    return;
                if (strSubRecordsName[0] != null)
                {
                    if (iModelRole == 10)
                        cogRDMain.SelectedRecordKey = "LastRun." + strSubRecordsName[0];
                    else
                        cogRDMainUser.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[0]];

                }
                if (strSubRecordsName[1] != null)
                    cogRDSub1.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[1]];
                if (strSubRecordsName[2] != null)
                    cogRDSub2.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[2]];
                /*if (strSubRecordsName[3] != null)
                    cogRDSub3.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[3]];
                if (strSubRecordsName[4] != null)
                    cogRDSub4.Record = cogRDMain.Subject.SubRecords[strSubRecordsName[4]];*/
            }
            catch
            {

            }
            cogRDMain.Display.BackColor = Color.Black;
            cogRDMainUser.BackColor = Color.Black;
            cogRDSub1.BackColor = Color.Black;
            cogRDSub2.BackColor = Color.Black;
            /*cogRDSub3.BackColor = Color.Black;
            cogRDSub4.BackColor = Color.Black;*/
        }

 

        private void contMenuSubRecord_Click(object sender, EventArgs e)
        {
            foreach (ToolStripItem items in contMenuSubRecord.Items)
            {
                if (items.Selected == true)
                {
                    switch (iSubSlectIndex)
                    {
                        case 1:
                            cogRDSub1.Record = cogRDMain.Subject.SubRecords[items.ToString()];

                            break;

                        case 2:
                            cogRDSub2.Record = cogRDMain.Subject.SubRecords[items.ToString()];

                            break;
                    }

                }
            }
        }

        private void cogRDSub1_DoubleClick(object sender, EventArgs e)
        {
            /*iSubSlectIndex = 1;
            ICogImage imgTmp;//=new ICogImage();
            if (iModelRole == 10)
            {
                imgTmp = cogRDMain.Display.Image;
                cogRDMain.Display.Image = cogRDSub1.Image;
            }
            else
            {
                imgTmp = cogRDMainUser.Image;
                cogRDMainUser.Image = cogRDSub1.Image;
            }
            cogRDSub1.Image = imgTmp;*/

            //    LoadMenuSubRecord();
            //  contMenuSubRecord.Show();
        }
        /*private void cogRDSub3_DoubleClick(object sender, EventArgs e)
        {
            iSubSlectIndex = 3;
            ICogImage imgTmp;//=new ICogImage();
            if (iModelRole == 10)
            {
                imgTmp = cogRDMain.Display.Image;
                cogRDMain.Display.Image = cogRDSub3.Image;
            }
            else
            {
                imgTmp = cogRDMainUser.Image;
                cogRDMainUser.Image = cogRDSub3.Image;
            }
            cogRDSub3.Image = imgTmp;
        }
        private void cogRDSub4_DoubleClick(object sender, EventArgs e)
        {
            iSubSlectIndex = 4;
            ICogImage imgTmp;//=new ICogImage();
            if (iModelRole == 10)
            {
                imgTmp = cogRDMain.Display.Image;
                cogRDMain.Display.Image = cogRDSub4.Image;
            }
            else
            {
                imgTmp = cogRDMainUser.Image;
                cogRDMainUser.Image = cogRDSub4.Image;
            }
            cogRDSub4.Image = imgTmp;
        }*/
        private void cogRDSub2_DoubleClick(object sender, EventArgs e)
        {
            iSubSlectIndex = 2;
            ICogImage imgTmp;//=new ICogImage();
            if (iModelRole == 10)
            {
                imgTmp = cogRDMain.Display.Image;
                cogRDMain.Display.Image = cogRDSub2.Image;
            }
            else
            {
                imgTmp = cogRDMainUser.Image;
                cogRDMainUser.Image = cogRDSub2.Image;
            }
            cogRDSub2.Image = imgTmp;
        }

        public void FitAllWin()
        {
            for (int i = 0; i < maxCameraNum; i++)
            {
                if (cup.p_CD.bListProcess[i] && ci8gAcq[i] != null)  //启用的检测面才做采集
                {
                    switch (i)
                    {
                        case 0:
                            if (iModelRole == 10)
                                cogRDMain.Display.Fit(true);
                            else
                                cogRDMainUser.Fit(true);
                            break;
                        case 1:
                            cogRDSub1.Fit(true);
                            break;
                        case 2:
                            cogRDSub2.Fit(true);
                            break;
                            /*case 3:                           
                                cogRDSub3.Fit(true);
                                break;
                            case 4:                          
                                cogRDSub4.Fit(true);
                                break;*/
                    }
                }

            }
        }
        #endregion


        #region  深度学习推理相关
        //是否对结果进行标注
        public void SetRemark(bool bRemarkArea, bool bRemarkResult)
        {
            (mJM.Job(0).VisionTool as CogToolGroup).SetScriptTerminalData("bRemarkArea", bRemarkArea);
            (mJM.Job(0).VisionTool as CogToolGroup).SetScriptTerminalData("bRemarkResult", bRemarkResult);
        }

        /* public void MainPredict(string model_type, ref byte[] byteArray, bool one_img_flag)
         {

             //byte[] bytes=null;
             if (model_type == "YOLOv3" && one_img_flag)
             {

                 AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
                 HttpClientHandler insecureHCH = new HttpClientHandler();
                 insecureHCH.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;

                 GrpcChannel grpcChannel = GrpcChannel.ForAddress("http://10.29.6.128:8086", new GrpcChannelOptions { HttpHandler = insecureHCH });
                 ConvertService.ConvertServiceClient client = new ConvertService.ConvertServiceClient(grpcChannel);

                 //  Image image = Image.FromFile(filename);
                 MemoryStream ms = new MemoryStream();

                 //   image.Save(ms, image.RawFormat);
                 //   byte[] byteArray = ms.ToArray();
                 var fs = Convert.ToBase64String(byteArray);

                 image req = new image { Inputimage = fs };
                 cls_result reply = client.classification(req);//发送图片，等待返回结果
                 string result = reply.ClsImg;
                 byteArray = Convert.FromBase64String(result);

                 //   MemoryStream memStream = new MemoryStream(bytes);

                 //    mImage = Image.FromStream(memStream);   //预测的结果
                 //Bitmap bp = new Bitmap(mImage);//转换结果格式

             }
             else if (model_type == "PPYOLOv2" && one_img_flag)
             {

                 AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
                 HttpClientHandler insecureHCH = new HttpClientHandler();
                 insecureHCH.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;

                 GrpcChannel grpcChannel = GrpcChannel.ForAddress("http://10.29.6.128:8086", new GrpcChannelOptions { HttpHandler = insecureHCH });
                 ConvertService.ConvertServiceClient client = new ConvertService.ConvertServiceClient(grpcChannel);
                 //  Image image = Image.FromFile(filename);
                 MemoryStream ms = new MemoryStream();

                 //   image.Save(ms, image.RawFormat);
                 //   byte[] byteArray = ms.ToArray();
                 var fs = Convert.ToBase64String(byteArray);

                 image req = new image { Inputimage = fs };
                 det_result reply = client.detection(req);//发送图片，等待返回结果
                 string result = reply.DetImg;
                 byteArray = Convert.FromBase64String(result);

                 // MemoryStream memStream = new MemoryStream(bytes);

                 //  mImage = Image.FromStream(memStream);

             }
             // return bytes;
         }

         public void SetThreshold(float det_threshold)
         {
             // det_threshold = float.Parse(comboBox2.SelectedItem.ToString());
             AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
             HttpClientHandler insecureHCH = new HttpClientHandler();
             insecureHCH.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;

             GrpcChannel grpcChannel = GrpcChannel.ForAddress("http://10.29.6.128:8086", new GrpcChannelOptions { HttpHandler = insecureHCH });
             ConvertService.ConvertServiceClient client = new ConvertService.ConvertServiceClient(grpcChannel);

             set inputThreshold = new set { Threshold = det_threshold };
             client.
        inputThreshold);
         }*/
        public static List<FileInfo> getFile(string path, string extName, List<FileInfo> lst)
        {
            try
            {
                DirectoryInfo fdir = new DirectoryInfo(path);
                FileInfo[] file = fdir.GetFiles();
                //FileInfo[] file = Directory.GetFiles(path);
                if (file.Length != 0)
                {
                    foreach (FileInfo f in file)
                    {
                        if (extName.ToLower().IndexOf(f.Extension.ToLower()) >= 0)
                        {
                            lst.Add(f);
                        }
                    }
                }
                return lst;
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }


        // CDL_Predict cdl_Predict = new CDL_Predict();
        /* public void Predict(CogImage8Grey cogImage, string strMethod)
         {
             //"PPYOLOv2"   YOLOv3
             int nSize = cogImage.Width * cogImage.Height;
             byte[] byteImage = new byte[nSize];

             // 获取CogImage8Grey的像素数据指针
             IntPtr Image8GreyIntPtr = cogImage.Get8GreyPixelMemory(CogImageDataModeConstants.Read, 0, 0, cogImage.Width, cogImage.Height).Scan0;

             // 拷贝Buffer数据到CogImage8Grey的像素数据区
             //   Marshal.Copy(PixelDataBuffer, 0, Image8GreyIntPtr, PixelDataBuffer.Length);

             Marshal.Copy(Image8GreyIntPtr, byteImage, 0, (int)nSize);

             cdl_Predict.SetThreshold(0.5f);
             cdl_Predict.MainPredict(strMethod, ref byteImage, true);

         }*/


        public void PredictInt(int indWin)
        {
            //  cogRDSub1.Image
            /* Predict((CogImage8Grey)cogRDSub1.Image, "PPYOLOv2");
            // cogRDMain.
           // cogRDMain.Subject.SubRecords[strSubRecordsName[1]].
         */
        }

        #endregion
       

        
    }
 
}
