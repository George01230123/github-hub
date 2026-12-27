# GitHub Hub：图片 15 项验收核对与补齐报告

版本：0.10.0，补跑时间：2026-12-26T12:33:09.4382302+00:00。本报告汇总初验与补跑：本次补跑便携升级/回滚 1 项，并重新执行 286 项本地回归；此前 6 项其他公网结果保留为历史记录，没有声称本次重新执行它们。

**结果：14 项已有对应实现及通过的验证证据；第 15 项已交付正式 MSI、完成本机安装卸载，但干净 Windows 的实际验收仍待执行。** “已有证据”限定下表支持范围，不保证所有项目、网络故障、厂商安装器或 Windows 配置均兼容。

用户已明确选择：没有干净虚拟机，先交付安装包和干净系统验收脚本。没有把本机结果写成干净系统通过。

## 逐项核对

| # | 图片中的标准 | 当前结果与证据 |
|---|---|---|
| 1 | 能够搜索真实 GitHub 仓库并打开详情 | 已实现；本轮 LiveDiscoveryCenterTests 真实搜索两页并读取 cli/cli 仓库详情，通过。 |
| 2 | 能够查看 README、文件目录和 Release | 已实现；本轮公网测试读取真实 README、目录、Release、Tags、Branches、Languages，通过。 |
| 3 | 能够同时添加至少 10 个下载任务 | 已实现并补验；LiveAcceptanceTests 一次加入 cli/cli 的 10 个真实文件，10 个均实际下载完成、大小与落盘字节一致、保存 SHA256。并发限制与队列任务数不同，不冒充同时运行10条网络传输。 |
| 4 | 下载任务支持暂停、取消和失败重试 | 已实现；下载生命周期/队列回归覆盖暂停、继续、取消、有限重试和历史记录，本轮通过。 |
| 5 | 支持 ZIP、Release、Git Clone | 已实现；本轮 LiveDownloadEngineTests 真实 GitHub ZIP、单文件、浅 Clone 均完成；LiveProjectUpdateTests 真实 Release Assets 下载也通过。 |
| 6 | 网络中断后能正确恢复或明确提示重新下载 | 已实现并补验；AcceptanceTransferTests 真实 TCP 响应中断，保留并校验检查点，第二次请求由服务端确认 ETag/If-Range/206/Content-Range 后续传，最终真实字节一致。原回归覆盖不可信检查点重新下载、服务器忽略/拒绝 Range 等分支。 |
| 7 | 能够识别常见项目类型 | 本轮补齐；本地项目库“识别源码项目类型”和环境管理集成实际标记识别，支持 .NET、Node、Python、Maven、Gradle、Go、Rust、CMake、Docker、静态 Web；多类型同时显示来源，未知、无效或超限不猜测。真实当前源码识别证据见 acceptance-project-types.json。 |
| 8 | 能够检测缺失的开发环境 | 已实现；真实版本探测和本地依赖元数据读取保留，本轮本机测试与全量回归通过。未找到只限支持的搜索位置，不伪造安装状态。 |
| 9 | 安装未知软件前必须进行安全确认 | 已实现；逐次显示来源、路径、摘要、签名状态并确认；未知可执行类型直接拒绝。ZIP 只解压，支持的 MSI/签名 EXE 仍须明确确认。安全拒绝、确认取消和受控执行端口测试通过。 |
| 10 | 本地项目库能够管理和重新定位项目 | 已实现；目录/文件身份、哈希、Git 远程身份、路径冲突与确认，以及登记/元数据/失效路径回归通过；不会移动或覆盖用户项目。 |
| 11 | 能够检查 Release 更新并安全升级 | 已实现支持范围；本轮真实 latest 比较、旧新资源下载、旧包与配置备份准备通过；真实 GitHub Fetch 保持工作区不变通过；本地便携 ZIP 升级/切回登记及 Git 干净快进回归通过。安装器退出不等于成功，不承诺通用系统事务回滚。原限流中断的真实公开便携升级/回滚已补跑通过：v10.5.1 → v10.5.2 → v10.5.1；旧包、配置和两版目录摘要保持，备份恢复到新目录并校验，SQLite 完整性及外键检查通过。仅为便携解压和登记切换，不是系统安装器事务回滚。 |
| 12 | 能够导入和导出项目合集 JSON | 已实现；本轮 LiveCollectionTests 真实 sharkdp/fd 导入/导出及订阅基线通过；异常结构、超限、重复、事务和取消回归通过。 |
| 13 | GitHub API 限流时不会持续无节制请求 | 已实现；统一 API 队列、资源限流状态、有限退避/重试与长时间限流直接提示。相关 403/429 回归通过；此前额外便携公网补验被真实限流并停止；本次在额度重置后补跑成功，第一次限流失败证据保留，没有刷请求绕过额度。 |
| 14 | 程序异常退出后数据库和任务状态保持一致 | 本轮补强；独立测试子进程用真实 HTTP 写入临时文件后被强制结束。重开实际 SQLite 并初始化生产下载引擎，任务保持 Paused、没有伪造成功历史，完整性/外键正确；继续后实际文件内容一致。既有回归保留原子移动恢复、历史/项目登记事务、Running 操作转 Interrupted 等覆盖。 |
| 15 | 能够在干净的 Windows 环境安装和卸载 | 正式 MSI 和自动验收脚本已交付。本机实际安装→启动窗口→核对随包运行时→正常关闭→卸载通过，程序目录、快捷方式、安装登记移除，用户数据保留。**干净 Windows 尚未执行，不勾选通过。** |

## 验证记录：本次补跑与前次初验分开

- 本次重新执行全量本地回归：**286 通过，0 失败，0 跳过**（acceptance-local.trx）。包含原 281 项和本轮 5 项本地/本机新增检查。
- 前次初验真实 GitHub 公网：**6 通过，0 失败**（acceptance-live.trx）：真实发现/浏览、10任务下载、ZIP/单文件/Clone、Release更新准备、Fetch、合集导入导出/订阅。
- 新增专项：类型识别和强制退出 3 项通过（acceptance-focused.trx），TCP断流 1 项通过（acceptance-network.trx）。已包含在 286 项内，不能重复相加。真实本机源码类型检查也包含在全量计数内。
- 本次真实公开便携升级/回滚补跑：**1 通过、0 失败**（acceptance-portable-live.trx），增强后再次通过。原来的限流失败保留为 acceptance-portable-live-rate-limited-first-attempt.log/.trx。累计已有 7 个不同公网用例通过的记录，但不是本轮一次性运行 7 项。
- Release 编译：**0 警告、0 错误**；五项目依赖方向正确、无循环。
- 七个迁移、17张业务表继续保留，没有新增数据库迁移。历史验证库与升级副本原字段保持、完整性 ok、无外键错误。
- 自包含 Windows x64 发布和 MSI 构建成功；不要求目标机器预装 .NET SDK/Windows Desktop Runtime。

没有执行下载的第三方 EXE/MSI。安装卸载实测执行的是本项目源码构建的 GitHub Hub MSI。断流和崩溃测试使用受控本地 HTTP 服务器和私有临时库，不是用伪造 GitHub 响应填充产品。

## 补齐实现

1. 新增 IProjectTypeInspector 与类型报告，Infrastructure 只读识别，拒绝链接、超限或无效标记。支持多语言项目；Visual Studio 解决方案不会仅凭 .sln 被冒充为某种 .NET 语言。
2. 本地项目库增加类型识别/取消及来源显示；环境检查快照和 JSON 包含识别结果。关闭时取消并等待识别结束。
3. 测试程序集增加受限子进程入口，用于真实强制结束下载进程；仍保留五项目解决方案，dotnet test 正常发现测试，测试入口不进入产品运行包。
4. 每用户 MSI、开始菜单入口、标准 Windows 卸载、稳定升级身份；安装目录与用户数据目录分离。
5. Test-CleanWindows.ps1 与 New-SandboxConfig.ps1 支持审阅后实际安装、窗口启动、随包 CoreCLR、卸载与用户数据保留核验。Sandbox 默认禁用网络/剪贴板/vGPU，包目录只读，证据目录单独可写。

## 安装实测范围（沿用原 MSI 验证，本次未重复安装卸载）

最终 MSI 本机实测由 Windows 自带64位 Windows PowerShell 执行。结果：installExitCode=0、windowOpened=true、bundledCoreClr=true、uninstallExitCode=0、filesRemoved=true、shortcutRemoved=true、installerRegistryRemoved=true、userDataPreserved=true。

证据中 cleanMachineChecksRequested=false，不能改写为干净系统成功。原默认用户库没有删除，测试运行使用独立 GITHUBHUB_DATA_HOME。卸载保留实际测试数据库和用户标记，不清除用户下载、备份和凭据。

安装包未做 Authenticode 签名；manifest SHA256 只用于核对文件一致性，不认证发布者。MSI 构建采用固定 WiX 5.0.2，安装包运行不需要 WiX、Python 或开发 SDK。

## 仍待补验

- 在实际新建的 Windows 10/11 x64 VM 或 Windows Sandbox 中运行脚本，取得所有启动/卸载/数据保留条件满足的真实结果，才能最终勾选第15项。
- 便携 ZIP 升级/切回补验已完成，记录在 acceptance-portable-upgrade-result.json；未执行第三方程序，也没有扩展为系统安装器回滚验收。
- 不承诺所有厂商安装器、所有依赖语法、worktree、任意平台配置或系统级自动回滚。范围仍以各模块说明为准。

## 复现

```powershell
dotnet build GitHubHub.sln -c Release
dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
& ./scripts/Verify-Architecture.ps1
$env:GITHUBHUB_LIVE_TESTS = '1'
dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LiveAcceptanceTests|FullyQualifiedName~LiveDiscoveryCenterTests|FullyQualifiedName~LiveDownloadEngineTests|FullyQualifiedName~LiveProjectUpdateTests|FullyQualifiedName~LiveCollectionTests"
# 独立复现已经通过的公开便携升级补验（仍受实时 GitHub 额度限制）：
dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LivePortableUpgradeAcceptanceTests"
```

安装/干净系统脚本方法见 README-安装与验收.md。原始 TRX、日志、安装卸载结果和真实类型报告在 evidence；源码中对应 artifacts 与 tests。


## 本次便携补跑的实际证据

真实仓库：sharkdp/fd；时间：2026-12-26T12:33:09.4382302+00:00。本次没有发现需修改产品运行代码的问题；增强了集成测试断言并保存结构化实测结果。

| 内容 | 实际结果 |
|---|---|
| 旧版 | v10.5.1，1,564,314 字节 |
| 新版 | v10.5.2，1,564,536 字节 |
| 升级后登记 | v10.5.2，新目录包含真实 fd.exe；未运行该程序 |
| 回滚后登记 | v10.5.1，恢复旧路径、旧包、原下载任务关联及旧包摘要 |
| 配置和两版文件 | 配置 SHA256、旧目录 SHA256、新目录 SHA256 在对应操作后逐一核对一致 |
| 备份 | 旧包和配置从备份恢复至不存在的新目录，再逐一核对摘要通过 |
| 数据库 | integrity=ok，foreign_key_check 无错误 |
| 第三方程序执行 | 0；只下载、检查、解压和切换登记 |

旧包来源：https://github.com/sharkdp/fd/releases/download/v10.5.1/fd-v10.5.1-x86_64-pc-windows-msvc.zip

旧包 SHA256：`E52306A600E60B7BA92019C81DC753E6EA6665379D005867D38215FFD14CF5C2`

新包来源：https://github.com/sharkdp/fd/releases/download/v10.5.2/fd-v10.5.2-x86_64-pc-windows-msvc.zip

新包 SHA256：`7EDAC75EF96B7E9A01EBB251A21EE86EA365A09ADCFB865F1EC3346A906153B6`

这次更新测试、报告和打包验证元数据；运行二进制及 MSI 保持不变，既有 MSI 本机安装卸载证据仍适用。干净 Windows、厂商安装器事务回滚、第三方程序运行兼容性均未因此标为通过。
