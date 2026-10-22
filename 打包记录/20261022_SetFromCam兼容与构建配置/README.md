# SetFromCam 旧接口兼容与主程序构建配置

日期：2026-10-22。已按用户确认的最小方案完成修改，并通过完整解决方案构建统一更新原工程公共 bin；未制作安装器。

## 根因与本轮修改

本轮开始时公共 bin 主程序仍为 2026-10-21 19:56 的 EXE，引用 xbVP_Control 1.0.9790.35909；实际 DLL 已为 1.0.9791.37533，只保留 bool SetFromCam(bool, out string)。旧 EXE 普通数据源按钮及自动模式锁定入口仍调用 void SetFromCam(bool)，上一轮只改签名而未保留旧入口，形成 MissingMethodException。

截图所用 Debug/Any CPU 配置中，VisionControl 有 Build.0，VisionApplication 只有 ActiveCfg、没有 Build.0；共享根目录 bin 时，解决方案构建可能只更新依赖而继续启动旧主程序。

本轮仅修改以下两份业务/工程文件：

- `VisionControl/VisionControlExtention.cs`：增加 void SetFromCam(bool) 兼容重载，转调上一轮安全实现；失败通过既有 VisionErrorOccurred 记录全局操作错误及完整堆栈。保留 bool/out 新接口、Job0/Job1 全局同步、现用无旧端子 VPP 兼容及失败返回行为。
- `VisionDection.sln`：补一条 VisionApplication Debug/Any CPU.Build.0 = Debug/x64，保持已有工程引用与其他配置。

上一轮 FrmMainUI.cs 修改逐字节保留；未改相机 SDK、取帧、光源、IO、模型、磁盘 VPP、Designer 或 csproj。

## 构建与部署

- 实际 VisionDection.sln：隔离 Debug/x64 全部 11 项目、三主项目分别 Build、最终完整解决方案 Build 通过；另从空目录完成 Debug/Any CPU 构建并确认主程序已生成。
- 按用户确认的运行目录统一步骤，实际解决方案 Debug/x64 全部 11 项目及三主项目分别 Build 直接更新公共 bin，最终完整 Build 通过；未手工复制 DLL。隔离与公共输出均有各 11 条首次真实编译器命令和同批引用证据。
- 公共部署首次完整 Build 为 80 个既有警告、0 错误；最终完整 Build 为 1 个既有 BJJCZ x86/PipeChanel AMD64 警告、0 错误。隔离首次 80 警告/0 错误，隔离最终 46 警告/0 错误。
- 公共 bin 的 xbVP_Control = **1.0.9791.38123**，主程序引用版本一致；CommonCls/PipeChanel 为 1.0.0.0。四项基础依赖版本分别为 Memory 4.0.1.2、Buffers 4.0.3.0、Vectors 4.1.4.0、Unsafe 6.0.0.0；公共/隔离/Any CPU 三处主程序配置重定向与引用核对通过。
- 公共 bin 原 273 项文件集合保持，25 项编译产物更新；全部原配置、模型、VPP、非构建文件哈希保持。另有 69 项工程/Designer/现场参数及原 FrmMainUI.cs 保护检查通过。Before/bin 留存 106 项构建前托管产物、符号和配置，bin-before.json 记录全部 273 项原始哈希。

实际运行入口：`E:\jieyawenjian\VB_Det\bin\电极帽缺陷检测.exe`。本轮没有启动生产主程序或连接外设，测试进程只创建受控窗体与内存 VPP，parametersLoaded=false，现场参数保存关闭；测试目录均在本记录内。

## 验证

- 隔离程序集 **51 项**、实际公共 bin **51 项**软件检查均通过。
- 使用旧版真实 xbVP_Control 1.0.9791.34133 编译 LegacyCaller.dll，再由本轮真实 DLL 执行旧签名：同步模式两面切换成功；失败走既有全局错误事件并保留完整堆栈；深度模式不访问 VPP。
- 另直接解析构建前旧主程序的真实 IL：普通来源按钮与自动锁定入口现在都能解析到本轮 void SetFromCam(bool)；当前新主程序两入口解析到 bool SetFromCam(bool, out string)。见 interfaces-legacy.json、interfaces-public.json。
- 真实 VPP 的原保存帧 A=1112.62px、B=1199.81px，两面测量有效；覆盖现用无旧端子工程、内存旧端子、A/B/同步/预留选择、数组/Job/工具失败以及实际按钮状态保持、自动锁定与解锁。

真实相机新帧、实际测量精度、完整生产启动/功能切换、串口/GPU/IO及长期稳定性未做现场验收；旧 EXE 的验证为方法解析及旧接口调用兼容验证，不启动旧 EXE 操作现场数据。端子写入中途及回滚失败没有强制故障注入。

完整结果：[verification.json](verification.json)、[公共 bin 回归](Checks-PublicBin/checks.txt)、[部署最终构建日志](Deploy/solution-final.log)、[Any CPU 构建日志](AnyCPU/solution-build.log)。Scripts 保存构建、回归、程序集/接口与文件保护验证脚本；Windows PowerShell 5.1 脚本保留 UTF-8 BOM。重新构建会改变自动版本，版本说明按本次交付填写。
