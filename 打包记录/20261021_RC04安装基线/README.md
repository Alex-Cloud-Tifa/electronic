# RC04 软件安装基线与文件级更新

本批收录当前源码，生成原生x64完整Setup，并建立后续文件级更新、备份和回退机制。发布目录为[E:/VB_Det_PACK/20261021_50Series_RC04_Installer/离线交付](E:/VB_Det_PACK/20261021_50Series_RC04_Installer/离线交付)。RC01、RC02、RC03冻结保留。

最终交付已冻结：Setup 459059199字节（约437.8MiB），SHA256 `0568E978E61C27AA3389CF53D12F25027AC66E42B87A1EBFA23FB842BD0157A4`。完整离线交付117项受检文件、7195372569字节（约6.70GiB），全部校验通过；另含清单和清单摘要两文件。测试安装已卸载、注册项及快捷方式已清理。

新机还未安装主程序，首次直接安装RC04；之后小改动可从完整构建结果制作仅含变化文件的更新ZIP。厂商驱动/SDK环境单独管理，无需每次重传全部离线介质。新机已安装的较新MVS先保留，不盲目降级。

## 修正范围

- 未修改C#业务源码、工程、Designer或共享bin。当前源码独立快照1350项，真实VisionDection.sln Debug/x64全部11项目完整Build，CommonCls/VisionControl/VisionApplication分别Build，再完整解决方案Build。0错误、81项既有警告；xbVP_Control=1.0.9790.39931，主程序实际引用及四基础依赖/重定向一致。
- MVS运行库从显式选择、已有配置、进程/机器/用户环境及厂家公共目录发现，不再仅查PATH和严格等于4.8.0.3。x64 4.8.x必须通过厂家签名、原生加载和当前.NET封装198个导出检查；保留应用封装3.4.0.1，不替换为新命名空间。安装生成实际目录/版本/哈希，启动再次核对，并只对本进程前置MVS路径。其它SDK大版本拒绝并要求专项验证；新版4.8.x不能以接口检查替代双相机现场测试。
- 当前MVS/Cognex/OpenCV/Paddle/VPP主流程不要求HALCON12原生运行库，安装不再因此阻断。保留引用的官方halcondotnet.dll；项目内签名HashMismatch的halcon.dll不进入交付。HALCON旧功能仍须官方匹配运行版与合法授权。
- App67项使用当前构建/受控运行资源。模型来自当前配置D:/data/inference_model；唯一初始VPP来自当前实际选用E:/VB_Det_PACK/20261021_LengthMeasure_RC01/05_Workspace/LD.vpp，SHA256为3DCA97BC8B1FA2EC8161E6CA3013AF6829BAA3D610D7E15D8C25BEE7F1A4A518。未自动启用独立校准候选，不带旧机参数/密码/授权/日志。
- 默认Program Files安装，桌面/开始菜单均经Launch.cmd；实际CUDA12.8/cuDNN9.14 CUDA12按版本/哈希锁定。启动日志写ProgramData/Logs/Launcher；升级/卸载保留既有外部配置、工作VPP和授权。

## 验证证据

| 检查 | 结果与证据 |
| --- | --- |
| 实际完整构建、同批引用及版本 | [build-verification.json](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/build-verification.json)、[project-assembly-versions.json](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/project-assembly-versions.json)、Build内完整日志与真实csc调用 |
| 四基础依赖/启动配置 | 原bin、隔离构建、交付App三处一致，[assembly-versions.json](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/assembly-versions.json) |
| 实际无HALCON原生DLL的App | 真实VisionPro测量/UI/保存/显示34项通过，[Regression/checks-current-payload.txt](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/Regression/checks-current-payload.txt)；当前VPP保存帧两面基线均有效，历史“必须复现失败”断言已改为记录当前基线，无现场VPP写入 |
| 本机MVS | SDK4.8.0.3、签名Valid、加载和198导出通过；没有枚举/连接/采集设备 |
| 默认严格安装/覆盖升级 | 均退出0，未启用AllowMissingDependencies；实际GPU/MVS路径自动生成，[installer-tests.json](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/installer-tests.json) |
| 普通权限边界 | 受限令牌中等完整性下程序文件可读、安装目录拒写、ProgramData日志可写；真实不同账号启动未执行 |
| GPU | 安装后的同一Launch入口独立内存图推理返回0；实际CUDA12.8/cuDNN9.14路径一致，无版本不匹配警告；没有启动生产主程序 |
| 文件级更新 | 错误基线/损坏文件写入前拒绝，成功更新、显式回退、更新后运行库检查失败的自动回退通过。成功测试包仅变化2文件/7384字节，明确TEST_ONLY，不属于客户发布 |
| 卸载 | 退出0，清理原Setup和更新新增的受控软件文件、备份、注册项和快捷方式；19项现场数据保留 |
| 原文件保护 | 原bin275项哈希及文件集合、1350快照输入保持；358原保护记录中仅按要求更新两份协作文档，356业务/输入项保持；19项既有配置/模型/现用VPP/授权相关文件保持 |
| 旧包与厂商介质 | RC01/RC02/RC03冻结79/88/110清单通过；106项厂家介质逐文件复制哈希相同 |

制作中曾发现并修正两项安装器问题：从PowerShell7继承模块路径导致PS5签名模块加载失败（显式导入当前引擎系统模块）；Python清单重复CR导致PS5列名解析异常（固定CSV写入换行）。失败诊断日志保留，最终测试针对修正后实际Setup完成。

## 后续使用

客户见[安装说明及校验清单](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/安装说明及校验清单.md)。打包电脑更新工具与步骤见[更新工具说明](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/更新工具说明.md)，源码位于批次Installer，未来更新从新独立批次完整构建制作，不直接改冻结RC04。

最终Setup大小/哈希和交付清单见[verification.json](E:/jieyawenjian/VB_Det/打包记录/20261021_RC04安装基线/verification.json)。Setup没有发布者代码签名，须核对SHA256。新机可复用原RC03中哈希相同的厂商介质，只传RC04软件单包及新版说明即可，不必重复传全部介质。

尚未完成：无VS的5070断网整机、真实不同普通账号、双相机真实新帧与尺寸精度、物理输出/外部触发及长期稳定性。商业SDK许可和机器注册仍走正常流程。本机软件验证通过支持部署试运行，不能保证未测试目标机与所有外设无问题。
