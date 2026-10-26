# 新模型更新与双向长度测量分析

日期：2026-10-26。已完整阅读 AGENTS.md、PROJECT_CONTEXT.md，核对当前源码、RC06 冻结交付、最新模型、项目实际配置及本机 10-26 日志。仅分析；未修改业务代码、配置、工程、模型、VPP、公共 bin 或冻结包。检查脚本和导出材料仅写本目录。

## 结论

1. 已安装 RC06 的新电脑只需增加一份独立模型目录、通过现有系统参数选择该目录并保存重启。无需重装 RC06、替换 EXE/DLL 或重装 CUDA/cuDNN。不要覆盖安装目录受哈希清单管理的模型。
2. 长度问题在 VPP 的 PMA 定位与固定卡尺区域链，和这次深度缺陷模型更新无关。项目及 RC06 的 A/B 两 Job 都只允许 PMA 搜索 −5°～+5°，不覆盖工件反向姿态；反向时既可能没有定位结果，也可能高分错配，带动卡尺越界或测到错误边缘。
3. 最小功能修正优先限定为一份新的工作 VPP：两 Job 开放实际需要的反向角度，保留 PMA→Fixture→两 SingleEdge 卡尺→X 间距的现有算法，并用本机/新机各自真实图像复核模板和 ROI。若保留左右两种来料方向，不能靠固定镜像一次解决。
4. 要同时防止错误长度被接受，应在这两 Job 的流程脚本中增加 PMA 无结果、工具失败、卡尺区域越界及缺边的明确失败分支。现有宿主会拒绝异常结果并取消组合 IO；不需要修改 IO 协议或降低长度阈值。

## 文件身份与模型更新

RC06 Setup 实际 464073376 字节，SHA256 为 `6FEA5E4681054D007D17C011981280F9634E65934D7A2A7F66D023B501077F50`，与冻结记录一致。本轮重新校验 Input 的 99 个受控文件全部通过，见 rc06-manifest-check.txt。

| VPP | 实际身份 |
| --- | --- |
| 项目 bin/VPP/LD.vpp | 167484823 字节；2026-10-26 10:32:30；SHA256 `8FD809CB23C8AF794B1C1895FBE813D7077753BBD869898FC3EF3DDAE7330A2D` |
| RC06 Input/App/VPP/LD.vpp | 161194033 字节；2026-10-22 21:31:41；SHA256 `ABF58B941443C87812DC8D32514957E4AA140C5FE8144C0233DA584D439DD5EB` |

两者不是同一 VPP。对应 Job 的脚本文本哈希相同，角度范围相同；项目 A 面卡尺区域与对比度等参数已改变，B 面嵌入输入图也不同。不能再把当前项目 VPP 等同于 RC06 发布时的 VPP。没有读取到新电脑的实际工作文件；截图中的 `C:\ProgramData\ElectrodeDet\Workspaces\Default\VPP\LD.vpp` 是否仍与种子相同，需要在目标机核对，安装保留/现场保存都可能造成差异。

新模型 `E:\VB_Det_PACK\inference_model` 共 7 文件：`.success`、`model.pdmodel`、`model.pdiparams`、`model.pdiparams.info`、`model.yml`、`pipeline.yml`、`predefined_classes.txt`。与 RC06 相比，pdmodel、pdiparams、model.yml、pipeline.yml 改变，另三文件相同；完整哈希见 model-comparison.json。不要混用新旧权重和网络文件。

新旧均为 PPYOLOv2/ResNet50_vd_dcn，640×640，预处理与四类顺序 `broken / sunhuai / true / usable` 相同。配置中的 bbox_map 从 99.1935 变为 100.0 只是导出元数据，不是现场准确率证明。CDL.InitDL 直接枚举网络/权重并选择 model.yml，将保存的 bUseGPU/gpuID 传给原生入口；pipeline.yml 的训练电脑 D 盘路径及 use_gpu:false 不控制此启动链。本机实际配置已选新模型，10:30:34.999 初始化成功、10:30:58.389 预热 ret=0。10:15 曾有缺少类别文件的错误，所以必须完整携带 predefined_classes.txt。

### 新电脑最小操作步骤

1. 停止检测并退出软件，备份目标机 `C:\ProgramData\ElectrodeDet\UserData\serUserParam.json`，记下当前模型目录；保留旧模型。
2. 将上述新模型目录完整复制到目标机独立目录，例如 `C:\ProgramData\ElectrodeDet\Models\20261024\inference_model`。目标机不需要有 E 盘。按 model-comparison.json 的 NewSHA256 核对 7 文件；新目录直接放完整模型文件，旧模型保留在原目录，不在同层混放第二套网络/权重。加载器只枚举所选目录当前层。
3. 以管理员业务身份进入现有系统参数，在深度学习模型路径选择**直接含 model.pdmodel 等文件的 inference_model 目录**，保留原 GPU0/paddlex/阈值设置，确认保存。不要使用“加载工程”入口，该入口还会读取 PMA/标定/找边工具。
4. 退出并从原 RC06 快捷方式重新启动，使主程序重新加载模型及类别。参数页显示加载成功不能替代重启后的主检测链验证。
5. 检查 Model 日志的 modelPath/selectedCfg 指向新目录、InitDL=0、Warmup returnCode=0，再在缺陷检测模式对 A/B 的已知 OK、各类缺陷、边界样本和重复冷启动进行验证。失败则把模型路径改回原目录，保存重启。

RC06 Launch.ps1 每次先运行 Verify-Installed.ps1；受控清单包括 App/Assets 下的旧模型。直接覆盖安装目录模型会破坏清单校验；外置模型路径是现有功能，无需修改清单或制作完整安装器。本轮未在新电脑执行这些步骤，未完成新模型实物精度验收。

## VPP 流程与根因

实际启用链：

`CogIPOneImageToolInfo → CogImageConvertTool1 → CogPMAlignTool1 → CogFixtureTool1 → CogCaliperTool1 / CogCaliperTool2 → abs(Edge1.X − Edge2.X) → 与 lenTh 比较`

两 Job 的 tuneType=1、lenTh=950，卡尺为 SingleEdge；旧 FindLine 和 ToolBlock 分支禁用。B Job 的 NPoint 工具虽启用，但 PMA/Fixture 实际仍绑定 ImageConvert 输出，并非通过该工具改变方向。没有脚本按图像朝向切换模板、反转 ROI 或选择反向搜索。

还核对了前处理内部算子：两份VPP、两个Job虽然都保留“翻转/旋转”（OperationInPixelSpace=Flip）和“均衡”算子，但 Enabled 均为 False；算子名称存在不代表实际执行。本机相机配置的旋转和镜像也均为0。因此不能把流程里看到的 Flip 名称当成已做反向归一化。

PMA SearchRegion=null（全图搜索），AcceptThreshold=0.5，ApproximateNumberToFind=1，ZoneAngle=LowHigh/−5°～+5°。模板包含较多近似对称轮廓，反向时窄角度搜索可能把相似部位当成原姿态。Fixture 无条件绑定 `PMA.Results.Item[0].GetPose()`；卡尺输入绑定 Fixture.OutputImage，区域在定位坐标系 `.` 中，随后跟随姿态变换。

当前 A 面卡尺中心约 (−256.26,−16.87)、(650.00,−24.08)，B 面约 (−531.04,37.14)、(495.03,−39.70)。负坐标属于定位坐标系，不能仅凭负值判断越界，必须映射回本帧像素坐标。错误定位向右偏移后，原本位于模板右侧的卡尺2会被带到图像右边界外。

| 用户截图 | 可确认的含义 |
| --- | --- |
| 第1张，新电脑 | A 面有效约1183.68px；B 面 Fixture 从 PMA.Results[0] 取姿态失败。直接原因是 B 面本轮没有 PMA 定位结果，不是 Paddle 模型未加载，也不是长度不够。方向/模板不适配与本轮读取的 VPP 约束吻合，但未取得目标机实际 VPP 和原帧，不能排除目标机另有调参或绑定差异。 |
| 第2张，本机反向 A 面 | 日志确认完整工具名为 CogCaliperTool2，报区域在图像之外；B 面1244.30px成功。说明并非整个相机/所有工位失效。 |
| 第3张，本机同向 | A944.68px < 950，属有效NG；B1199.74px为有效OK，两面检测均已执行。对应日志还有组合位图0x06发送记录，不能据此宣称物理IO已验收。 |

### 内存方向对照

实际反序列化项目与 RC06 两份 VPP，各自两 Job 的内嵌3072×2048图像进行原向、旋转180°及镜像对照，共20条。仅改变内存输入/角度，不保存 VPP。以下是180°旋转的关键结果：

| VPP/Job | 原向、原角度 | 反向、仍±5° | 反向、改±180° |
| --- | --- | --- | --- |
| 项目 A | 932.69px | 687.70px，错配角约0.03°/得分0.829 | 933.22px，角约179.94° |
| 项目 B | 1199.74px | 942.88px，错误NG | 1199.84px，角约−177.98° |
| RC06 A | 932.62px | 750.28px，错配角约0.03°/得分0.829 | 933.25px，角约179.94° |
| RC06 B | 1196.47px | 945.47px，错误NG | 1196.56px，角约−178.53° |

窄角度反向测试的卡尺2像素边界超出3072宽度，例如 RC06 B 最大X约3365.8。这些受控帧中 SDK 仍返回 Accept/找到了边，说明**越界不总是直接抛异常，也可能输出错误长度**。本机截图实际帧则由SDK抛出区域异常，两者不矛盾。宿主 ReadLengthMeasurement 目前核对工具状态、边缘存在、数值有限、X间距与脚本输出一致，无法识别“定位与两条边一起找错”。严格 ROI 校验已有实现，但只在单边参数测试入口调用，生产完成链未调用。

扩角度使这四组旋转帧回到原长度附近，是方向配置错误的直接软件证据，不是实物准确率验证；镜像对照还有数像素差异，不能承诺所有镜像、任意方向或不同损坏形态精度一致。

## 最小修改范围与交付顺序

**先实施 VPP 修正，保留 RC06 主程序。** 从目标机实际工作 VPP 备份/副本开始，保留 Job0/A、Job1/B 及现场各自模板，不直接用今天项目版本覆盖新电脑。流程构建中两 Job 的 PMA 角度先设 −180°～+180°验证反向；模板对错误方向仍有歧义时，在该 Job 内重训稳定定位特征并重新核对两卡尺，不盲目降匹配分数、不把 ROI 无限放大。保留 Fixture 的坐标转换及现有 X 间距/950px 判定。

在两 Job 原有 GroupRun 顺序中，加上必要保护：本轮输出先置为无效；PMA完成后判断 Results.Count>0，再允许 Fixture 取姿态；Fixture成功后将两卡尺区域四角映射到输入图像像素坐标，越界则明确失败；两卡尺都成功且确有边缘才输出有效 Result/length。失败使用工具组错误状态和具体原因，交由现有宿主异常/统计/IO取消链处理，不能伪造OK/NG或沿用上一轮结果。保留两个 PMA 工具对象，不增加工位或新算法分支。

以上可限定在**一个工作 VPP 的两个 Job 参数/脚本**，无须改 Designer、相机SDK、IO协议或 Paddle。若选择把生产 ROI 防护统一放到 C#，最小额外点为 VisionControl.cs 的 ReadLengthMeasurement 调用现有 ValidateLengthSearchRegion；这只能拦截区域越界，不能替代正确方向定位。该路径涉及 C# 时须按 AGENTS.md执行真实 VisionDection.sln Debug/x64 全部11项目完整Build、三主项目及依赖/启动配置核对，不能只替换一份DLL。

另存新工作 VPP、重载确认保存成功，再在目标机现有VPP路径设置选择它；保留旧工作 VPP以便回切。后续如需打包，另建独立批次交付，不改已冻结RC06。模型更新与VPP修正分别验收、分别可回退。

验证至少覆盖 A/B 各自正常方向/反向、正常帽/短帽/损坏帽、视野边缘与无工件，核对 PMA姿态、两条实际测量边及长度稳定性；对无定位、缺边、越界应显示异常并禁止该组合IO输出。不能只看绿色长度或单次Accept。若产线每台相机方向始终固定，统一摆放到模板方向并重校可作为临时操作方案；双向随机来料仍需要上述方向修正。

## 证据与边界

- vpp-identities.json、model-comparison.json、rc06-manifest-check.txt：本轮文件身份与清单检查。
- vpp-details.txt、probe-details.txt、四份 *-script.txt：实际读取的工具、绑定、角度、脚本及保存帧运行结果。
- direction-results.json、direction-probe.txt：20条内存方向对照；*-input.png为导出的VPP嵌入原帧。
- active-paths.json、local-error-evidence.txt、new-model-log-evidence.txt：本机实际配置的必要字段和日志摘录，未归档密码/授权。
- inspect-vpp.ps1、probe-details.ps1、direction-probe.ps1：只读分析/内存运行脚本。沙箱曾阻断许可，正常SDK许可环境成功读取运行；这不证明新电脑存在同类许可问题。

本轮无业务源码修改、无解决方案Build、无新包/部署、无真实相机取帧/串口操作。软件对照通过不等于新电脑、现场精度、物理IO及长期稳定性通过。
