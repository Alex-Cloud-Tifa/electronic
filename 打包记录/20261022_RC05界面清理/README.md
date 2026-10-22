# RC05 旧UI源码清理、完整安装包及RC04更新

已交付同一套构建生成的RC05完整Setup和RC04→RC05补丁，入口为 [RC05离线交付](E:/VB_Det_PACK/20261022_50Series_RC05_Installer/离线交付)。版本2026.10.22.5；旧RC01～RC04不覆盖，原工程公共bin未部署本轮程序。

## 修改范围与行为

- 真实Visual Studio WinForms设计器通过文档大纲选择控件、Edit.Delete和ProjectItem.Save，删除旧模板数字参数页、测量1、激光视觉标定、旧双边缘选项及专用子控件；清单120项，关联资源同步删除。未手改生成Designer文本，证据为designer-deletion-pass1.log和designer-typed.log。
- FrmMainUI.cs、FrmMain_Laser.cs、FrmMainUIExtention.cs移除77个旧页专用事件/辅助方法及旧找线UI分支。当前边缘对使用的共用处理方法保留；旧隐藏的第二极性取值改为缓存VPP读值，避免保存时覆盖已有极性。PMA两个工具槽、现用VPP工具、算法及配置兼容字段保留。
- 主窗体构造仅建当前界面和禁止自动加载VPP的显示空壳；授权/首次密码通过后才准备机器数据和加载参数/VPP/模型/设备。历史RTS不能覆盖本次验证得到的授权角色。
- 未授权、过期、首次密码取消、初始化失败时业务控件禁用，注册菜单可用。检测/取图/手动连接/IO触发等入口增加初始化权限门槛；无参数加载时退出和定时统计不写配置/RTS。初始化异常保持当前界面并显示失败，不回到旧页面。
- VisionControl.cs新增显示空壳入口，保留既有构造方式；AssemblyInfo仅更新文件/信息版本，程序集兼容版本仍为1.0.0.0。工程引用、授权算法、相机SDK参数/取帧、光源和外部IO协议未修改。

## 构建和软件验证

实际VisionDection.sln、Debug/x64，全部11项目完整构建0错误/81项既有警告，三主项目分别Build通过；文件版本更新后再次完整解决方案Build通过。11个真实csc输出与同批编译引用已核对。xbVP_Control=1.0.9791.22758，CommonCls/PipeChanel=1.0.0.0，主程序引用版本一致；原bin/隔离构建/交付App的四基础依赖及电极帽缺陷检测.exe.config重定向一致。

- 最终App的149项真实主窗体/权限检查通过，包括无授权/过期/首次密码取消/初始化失败的控件限制、入口拒绝、实际隔离期限验证、实际首次密码对话框取消及已配置密码、两个PMA槽和旧控件字段缺失。测试使用隔离授权夹具，未运行实际机器授权入口或删除现场授权；未授权界面图见RC05-unlicensed-ui.png。
- 最终App的35项真实VisionPro/VPP副本回归通过，覆盖A/B保存帧、单边测试、参数保存重载、第二极性保留、图像显示缩放和PMA训练图。只保存审计目录副本，未启用测试校准候选。
- 17项安装/更新验收通过：默认Program Files严格新装/修复、同入口独立GPU、卸载保留数据、正式RC04→RC05更新/回退、错误基线/损坏包拒绝、完整Setup覆盖升级、非空Removed删除及回退、后置失败自动回退和最终测试卸载。测试安装及产品注册项已清理。
- 273项公共bin运行文件集合和19项现场文件保护记录（共292项记录）哈希保持；RC04受控Input82项和冻结源码快照1350项保持，当前源码快照与本轮构建输入一致。

## 补丁删除清单

正式update-plan.json包含Removed，另附Removed.json/删除清单_Removed.json。正式补丁8个变化文件、Removed为0项：RC04旧UI位于主EXE的代码和嵌入资源，没有独立旧UI文件。新EXE不含已删除的控件/专用事件/资源，整文件替换后不再具备这些旧页面。未为凑非空清单删除生产SDK、模型、VPP或授权。

非空Removed机制用独立TEST_ONLY_ObsoleteUI.txt实际验证：删除成功，回退恢复原哈希；测试夹具已恢复正式RC05并卸载，不进入离线交付。备份仅用于更新回退，不作为启动入口；回退RC04会恢复RC04旧行为。

## 产物与边界

Setup：458827013字节；SHA256 `8F62CE0050B4516273E255AD60A1F5F7EA24599C52D9926CCB94A4D7B27DEF26`。

更新ZIP：1934217字节；SHA256 `76C35846452A9755BCD03035DE0D576E249AC3E54318B094B434B2DBA7D47CF5`。

校验交付.ps1已核对7个交付文件，另含清单和清单摘要；只向新机传离线交付中所需文件，不传源码快照/符号/审计测试文件。新机已有RC04，退出程序、校验ZIP、完整解压后运行Apply-Update.cmd；无需卸载或重装相同厂商环境。

本机中文审计目录安装时独立GPU诊断出现0xC0000374，同包同环境在默认Program Files通过；保留unicode-path-trial证据，发布使用默认路径，未认定或修复中文原生路径支持。初始沙箱x86资源宿主受阻后在沙箱外完成真实完整构建；VisionPro许可服务在沙箱内受限，最终软件回归在正常许可环境通过。审计脚本的PS5数组兼容问题已修正，未改生产更新工具规避检查。

待现场验收：新机实际快捷方式/进程路径及哈希、无VS的5070断网整机、真实不同普通账号、双相机新帧/尺寸精度、光源/物理IO/外部触发及长期稳定性。本轮没有连接真实相机或串口，不能以软件检查称现场故障修复。

完整索引：[verification.json](E:/jieyawenjian/VB_Det/打包记录/20261022_RC05界面清理/verification.json)、source-build-protection-verification.json、assembly-verification.json、installer-tests.json、startup-ui-checks.txt、Regression/checks-results.txt、runtime-evidence-index.json。
