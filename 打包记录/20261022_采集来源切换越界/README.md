# 长度测量切换采集来源越界修正

日期：2026-10-22。本轮修改两份业务源码，未部署公共 bin、制作安装器或改写工作 VPP。

## 原因与范围

用户堆栈直接定位 `SetFromCam → CogJobManager.Job(iJobIndex)`。同步选择为 -1，模式切换中的 InitVisionControl 会把主界面选择写入控件；旧方法仅判断视觉模式，未校验索引。真实 CogJobManager.Job(-1) 已复现 ArgumentOutOfRangeException。现场当时的索引与 JobCount 没有捕获，不能认定现场值必为 -1。

- `VisionControl/VisionControlExtention.cs`：SetFromCam 返回状态和完整错误；按全局数据源设置同步已启用 Job0/Job1，不依赖显示选择，不改工位选择。预检管理器、启用数组、实际 Job 数量、工具类型及已有端子类型，预检失败不写任何工位；写入失败尝试恢复原端子值，恢复失败另记完整异常。
- `VisionApplication/FrmMainUI.cs`：普通数据源按钮先计算目标值，成功后才提交配置内存、RTS、勾选、图标及原有回放初始化。自动模式锁定入口同样先同步相机来源，失败不改变锁定状态。

真实 bin/VPP/LD.vpp 的两面均无旧 bAcqFromCam 端子。SDK 原 SetScriptTerminalData 在端子缺失时返回 false，旧调用忽略该值。当前 RunOneTime 依据全局 bAcqFromCam 选择真实采集/文件读取，再由 SetVPPImage 提供 VPP 图像，因此保留无端子的现用工程：端子不存在时跳过旧端子同步；端子存在时检查 Boolean 类型、真实写入返回值。未新增端子或修改任何磁盘 VPP，`bAcqFromCam || !bAcqFromIDB` 原有含义保留。

## 构建与证据

- 实际 `VisionDection.sln`，Debug/x64，最终从空 Output 目录建立全部 11 项目，原项目引用保留；三个主项目分别 Build 后再完整 Build 解决方案。首次全量 80 个既有警告、0 错误；最终完整 Build 46 个既有警告、0 错误。
- 同批 xbVP_Control 为 1.0.9791.37243；主程序、CommonCls、PipeChanel 为 1.0.0.0。11 条真实编译器命令及本批引用路径见 `compiler-commands.txt`。
- 公共 bin 与本批四项依赖 AssemblyVersion 均为 Memory 4.0.1.2、Buffers 4.0.3.0、Vectors 4.1.4.0、Unsafe 6.0.0.0；两处电极帽缺陷检测.exe.config 重定向及同批程序集引用一致。
- 342 项受保护文件哈希及公共 bin 的 273 项文件集合保持，含现有公共运行文件、配置、模型、工作 VPP、Designer、工程及上下文。
- 沙箱内 BJJCZ x86 资源宿主停滞，已取消；最终构建及 VisionPro 回归在正常本机 SDK/许可环境通过。隔离产物在 `Build/Output/`，未覆盖公共 bin，未手工复制 DLL 解决引用。

完整记录：[verification.json](verification.json)、[完整构建日志](Build/solution-build.log)、[最终构建日志](Build/solution-final.log)、[回归输出](Checks/checks.txt)。原两份源码保存在 `Before/`，开发过程输出保留在 `Build-Development/`。

## 软件回归与边界

46 项检查使用本轮实际程序集、真实 Cognex 对象及实际 WinForms 按钮方法，通过以下关键场景：

- 原 Job(-1) 异常复现；现用无旧端子 VPP 正常切换。原保存帧 A=1112.62px、B=1199.81px，两面测量有效。
- 在 VPP 内存对象定义旧 Boolean 端子，验证 A/B/同步/预留选择下双向全局同步，选择不被改写；仅更新启用工位。
- 无工位、空/短启用数组、空管理器、缺少 Job、空工具对象等返回失败；预检失败时另一工位不被改写，保留索引、JobCount 和完整堆栈。
- 实际按钮在同步状态下取消/恢复来源；失败保留内存、RTS、勾选及图标；自动锁定失败保持旧状态，成功后才提交；自动模式禁止改来源、解锁及非 IDB 参数表达式保持；深度模式不访问 VPP。

测试窗体未 Show/Load，未执行生产启动；现有 parametersLoaded 保存门槛保持 false，测试目录均在本记录内。未启动相机、串口、GPU 或执行完整交互式模式切换。真实相机新帧、真实回放样本、外设及长期稳定性仍待现场验证；写端子途中故障及回滚失败未做强制故障注入，不把预检回归等同于该异常路径的实测。

## 重跑

使用 `Scripts/Build.ps1`、`Scripts/Run-Checks.ps1`、`Scripts/Verify-Final.ps1`。构建输出与检查目录从脚本父目录推导，仅原记录路径可用于保护基线比对。脚本保留 UTF-8 BOM 以兼容 Windows PowerShell 5.1。版本记录与编译器命令对应本次产物，后续重编译可能改变自动 AssemblyVersion，需按实际结果重新核对。
