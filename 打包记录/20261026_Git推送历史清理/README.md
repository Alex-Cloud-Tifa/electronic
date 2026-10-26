# Git推送历史清理（2026-10-26）

用户授权仅清理尚未推送的七次提交，完成后由用户自行推送。本轮不执行远端推送。

原分支VB_Det从662cf0810e0010cff555f2ea3a893633a40d5628到e9da5d85a0152b4878d5a0f8aeebc892d72f90c8有七次线性提交。32个精确路径对应17个超过100MiB的普通Git对象，均为打包记录中的测试/备份VPP、测试DLL和模型；远端基线均未包含这些路径。

在LocalOnly/rewrite.git独立对象目录中重建七次提交，仅替换树和父提交；每一笔非目标文件的模式及对象ID、作者、提交者、日期和说明逐项核对。工作目录中的32个文件全部保留，不修改业务源码、Designer、工程、公共bin、配置、模型或冻结发布批次。另加一笔维护提交，仅纳入精确.gitignore规则和本轮小型审计说明；已有暂存.gitattributes单独保留，不混入维护提交。

- removed-paths.json：32个精确退出版本管理的路径；本地文件不删除。
- commit-map.json：原七次提交与重写后提交的映射。
- preflight-verification.json：提交树对比、大文件检查和备份摘要。
- LocalOnly/final-verification.json：完成后的本地文件及暂存区核对结果。
- LocalOnly/original-VB_Det.bundle：原分支完整独立备份，不提交、不推送。
- LocalOnly/original-index、staged.patch、原文件副本和保护清单：未提交状态及回退依据，均不提交。

维护提交将32个文件路径和本轮LocalOnly备份目录加入精确忽略，不对DLL/VPP进行全局忽略，不忽略整个打包记录。原始大文件对象仍可能存在本地Git对象库及备份中，但不再由待推送分支的新历史引用。

用户推送目标仍为mygithub/VB_Det。远端仍停留在上述基线时，可普通推送，无需强制推送；不要推送备份或改用其他远端。此次不改C#，未执行Build、程序集版本复验或现场功能测试；文件/提交内容保持不变的验证不代替真实设备验收。

需要回退时先保全后续新增改动，再用bundle建立独立恢复副本核对；原索引和原.gitignore/.gitattributes/打包记录入口副本均在LocalOnly内。不要执行reset --hard、clean或删除.git。本轮未进行垃圾回收，保留原对象以便恢复。
