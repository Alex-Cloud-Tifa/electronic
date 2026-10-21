# 长度测量修正交付（2026-10-21）

源码修改、真实完整构建及独立运行包已完成。现场相机、模板/ROI、测量准确率和物理IO仍待用户验收。

## 使用入口

- 新运行包：`E:\VB_Det_PACK\20261021_LengthMeasure_RC01\03_Release\Launch.cmd`。该入口检查本批应用哈希，为软件进程设置CUDA12.8/cuDNN9.14环境。启动预检通过，未用它启动完整主程序。
- 可写工作副本：`E:\VB_Det_PACK\20261021_LengthMeasure_RC01\05_Workspace\LD.vpp`。初始内容与用户当前`D:\data\LD.vpp`一致，仅新副本去掉只读属性。
- 原`D:\data\LD.vpp`有只读属性，机器既有配置仍指向该文件。需要在软件路径设置中选择上述可写副本，才能保存本轮调好的参数；更换发布目录不会自动改机器配置。
- 公共bin、旧RC01/RC02/RC03、现场VPP和配置保持原样。不要再用公共bin旧exe验证本轮修改，也不要拆分替换新包内的DLL。

## 修改结果

1. 长度界面只保留边缘对入口。沿用两个SingleEdge卡尺工具，各找一侧，计算两侧X间距；隐藏原找线入口和SingleEdge模式不参与计算的第二极性控件。保留两个工具对象及既有长度阈值语义，没有自动猜测镜像、放宽PMA条件或重写VPP脚本。
2. 参数测试使用当前工位实际映射的已采集原图，更新输入、灰度转换、PMA、Fixture，再运行两侧测量。退出实时预览时，通过既有单帧入口取得该工位新原图。配置测试不进入生产计数或IO输出。
3. 获取参数读取当前选中边缘的设置，同时运行两侧测量，在状态日志显示两侧坐标、长度、阈值和OK/NG，并在图像上标识边缘1/2。定位边缘测试使用同一测量入口。无当前图像、PMA失败、缺边等均报告工位和原因。
4. 设置参数先写入内存并读回核对，再将工作VPP序列化到同目录临时文件，成功后替换并留`.bak`。成功、只读、磁盘/权限失败分别反馈；失败保留待保存标志。保存前检查任务状态，保存后通过finally恢复原有事件订阅。
5. 单次检测、参数测试共享本轮PMA/Fixture、两侧卡尺结果和长度输出一致性校验。Accept但结果为空不再记为有效NG/0，不提交有效尺寸IO/统计。生产图像显示长度或测量失败，成功日志包含两侧坐标；失败日志保留完整异常和jobIndex。
6. 本批主exe包含已有`dgvLog.AllowUserToAddRows=false`修正。公共bin旧exe确实不含该调用，未覆盖它；本批exe的构造函数IL已核对。

业务文件：`VisionApplication/FrmMainUI.cs`、`FrmMainUIExtention.cs`、`FrmMain_Laser.cs`；`VisionControl/VisionControl.cs`、`VisionControlExtention.cs`。未修改Designer、工程引用、相机SDK参数、采集线程或IO协议。

## 构建与程序集

- 实际解决方案：`VisionDection.sln`，Debug/x64，目标`PipeChanel;Build`，全部11项目真实编译；0错误、81项既有警告。
- CommonCls、VisionControl、VisionApplication分别Build通过。最终解决方案使用独立build-final/obj-final；编译器引用的CommonCls和xbVP_Control均来自本批，没有替换工程引用或用旧DLL代替源码。
- CommonCls=1.0.0.0，xbVP_Control=1.0.9790.21739，PipeChanel=1.0.0.0。主程序引用版本与本批实际程序集一致。

| 基础依赖 | 实际AssemblyVersion |
| --- | --- |
| System.Memory | 4.0.1.2 |
| System.Buffers | 4.0.3.0 |
| System.Numerics.Vectors | 4.1.4.0 |
| System.Runtime.CompilerServices.Unsafe | 6.0.0.0 |

公共bin及新构建的四项依赖、`电极帽缺陷检测.exe.config`重定向均一致。沙箱内首次完整Build停在既有BJJCZ资源宿主，已终止；最终在批准的沙箱外执行同一真实配置。中间曾修正显示控件基类不匹配，最终构建已通过。

## 验证证据

- `regression-results.txt`：42项通过。使用最终真实CommonCls/xbVP_Control及真实Cognex SDK、当前LD.vpp的独立内存/文件副本，验证两工位结果、缺边、恢复、无图拒绝、无效工位、忙状态隔离、反向图失败提示、参数读写、只读/写失败、保存重载、订阅恢复、连续真实CogJob结果和Stopped事件。
- 获取/设置按钮回归提取当前实际方法，配真实VP对象与WinForms控件，验证两侧坐标日志、保存成功提示、磁盘重载值、权限和编辑中拒绝；预览硬件操作未执行。
- `artifact-verification.json`：11项目实际编译引用、程序集版本、依赖/重定向、264项公共bin文件及315项受保护文件不变、新exe日志修正验证。
- `package-result.json`：新批次与入口；03_Release的92文件清单核验通过，核心托管文件/PDB来自本轮完整构建；其余依赖、模型及默认VPP来自原RC02完整运行包。
- `entry-check/launch_20261021_121130_439_24536.json`：最终入口应用哈希和CUDA12.8/cuDNN9.14预检通过。这是预检，不代表本轮真实GPU推理或整机验收。
- `solution-final.log`、三项目`*-build.log`：构建详情。`preserved-before.json`是保护基线。

## 现场验证

选择可写工作副本后，分别以A/B当前相机图像调整边缘1/2搜索区域和极性，定位测试/获取参数确认两侧落在真实端面，设置参数保存；随后执行单面、同步、回放与相机切换、重启后回读。故意移走物体或让一个区域无边缘，应明确报测量失败而非有效零长度；日志超过20条仍应刷新。

反向模板匹配的准确性、两侧端面是否选对及真实尺寸精度必须现场确认；软件回归不证明物理定位已校准。未启动完整主程序、未连接真实相机或串口、未做物理IO/5070/连续稳定性验收，未更新旧安装器。
