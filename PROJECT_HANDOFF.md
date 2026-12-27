> 单文件版补充：0.10.1 增加内置默认配置、Windows x64 自包含单 EXE 发布配置和实际启动核验脚本。原 v0.10.0 MSI/目录版验证不冒充为本次新 EXE 验证；本次结果单独记录。构建与范围见 docs/single-file.md。

> GitHub 发布补充：本地项目已初始化 Git，主分支为 main；远端为 https://github.com/George01230123/github-hub（现为公开）。下文“当前没有 Git 元数据”属于旧阶段记录，不再代表现状。源码在仓库，正式交付文件见 v0.10.0 Release；用户数据库和运行数据不纳入 Git。

> 最新补齐版：0.10.0。已按用户15项截图核对，新增源码类型识别、真实断流/强制进程退出验收、每用户自包含 MSI 和干净 Windows/Sandbox 验收脚本。14项有实现与验证证据；第15项本机安装卸载通过，但干净系统待测。原限流中断的真实便携升级与回滚已于 2026-12-26T12:33:09.4382302+00:00 补跑通过，包含备份恢复与摘要检查；干净系统仍待测。准确结果见 docs/acceptance-report.md，安装说明见 docs/installer-and-acceptance.md。下方版本说明保留为历史记录。

> 第七阶段补充（0.9）：环境管理导航已接入真实 EXE 版本探测、本地依赖清单/安装元数据检查、取消及 JSON 导出。按需快照不新增数据库表，现有七个迁移继续保留。实现与支持范围见 docs/environment-management.md，实际编译测试及本机证据见 docs/stage7-test-report.md。下方第六/第五阶段记录为历史背景，旧“环境检测未实现”不代表当前状态。

> 2026-12-26 第六阶段补充：用户已明确恢复并授权开发“项目合集与订阅管理”，当前代码基线 0.8。已实现合集 CRUD、真实仓库成员、搜索排序、JSON 导入导出、Release 订阅与持久提醒；新增第七个迁移和第 17 张业务表。说明见 docs/collections-subscriptions.md，准确验证结果及公网限流边界见 docs/stage6-test-report.md。下文第五阶段交接作为历史记录保留，其中“第六阶段暂停”不再代表当前状态。

# GitHub Hub 项目交接文件

> 当前基线：0.7，第五阶段已交付。第六阶段“项目合集与订阅管理”已由用户明确暂停，本轮不继续开发。
> 本文件面向接手开发者和智能体：先理解产品目标和约束，再修改现有代码。不要重建项目。

## 1. 最关键的目标

GitHub Hub 是面向普通用户和开发者的 Windows 桌面 GitHub 工作台，让用户在同一个软件中完成：**发现真实项目 → 理解仓库和 Release → 从明确来源下载 → 审阅后安装或保留源码 → 管理本地项目 → 检查新版本并安全更新**。

核心价值是将 GitHub 仓库变成“来源清楚、位置清楚、版本证据清楚、操作可追踪”的本地资产。核心功能不依赖 AI。普通用户应理解当前状态，开发者应看到真实 Git 信息并保留自己的修改。

接手者必须维护以下原则：

1. **真实数据、真实状态**：API 数据来自实际 GitHub，进度来自实际传输字节。测试替身只在测试工程使用。不得把页面骨架、缓存快照、下载完成或安装器退出包装成业务成功。
2. **用户资产优先**：不能未经确认覆盖未提交修改、现有文件和配置。源码更新只做审阅后的干净工作区快进，不自动 reset、clean、stash 或合并。
3. **执行有边界**：下载不等于执行，未知文件不能自动执行；安装、源码应用、恢复和清理需要对应的明确确认。订阅提醒即使以后实现，也不得自动下载安装。
4. **结果可追踪**：保存操作意图、版本来源、路径、摘要和实际结果。失败、中断和等待核实必须如实表达；不能声称支持尚未实现的系统级安装事务回滚。
5. **增量演进**：保留五项目架构、接口、用户数据库和历史迁移，不另起工程，不复制第二套下载器/API 客户端，不删除数据库来解决迁移问题。
6. **桌面体验可靠**：网络异步、长操作可取消、不阻塞 UI；提供加载、空状态、错误及重试。Token 安全保存，日志不泄露凭据。

当前产品不是无人值守软件执行器。定时行为只检查更新，要求应用运行，不自动执行软件。

## 2. 所有东西在哪里

工作区绝对路径：

    D:\codex work\2026-12-25\windows-c-github-hub-windows-github

实际项目根目录（下文命令均在这里执行）：

    D:\codex work\2026-12-25\windows-c-github-hub-windows-github\outputs\GitHubHub

当前目录没有 Git 元数据，git status 提示不是仓库是已知情况。不要误以为源码丢失，也不要擅自覆盖现有目录。

| 相对工作区路径 | 内容与用途 |
|---|---|
| outputs/GitHubHub/ | 当前可编辑的完整项目，接手主入口 |
| outputs/GitHubHub/GitHubHub.sln | 五项目解决方案 |
| outputs/GitHubHub/PROJECT_HANDOFF.md | 本交接文件，文末有逐文件维护索引 |
| outputs/GitHubHub/README.md | 产品能力、启动及文档入口 |
| outputs/GitHubHub/src/ | 产品代码 |
| outputs/GitHubHub/tests/GitHubHub.Tests/ | 测试，不是产品演示数据 |
| outputs/GitHubHub/docs/ | 架构、开发、安全边界和阶段报告 |
| outputs/GitHubHub/scripts/ | 架构检查、只读数据库核验及打包 |
| outputs/GitHubHub/artifacts/ | 构建、测试、截图及历史证据 |
| outputs/GitHubHub-ProjectUpdateCenter-Source.zip | 第五阶段源码快照 |
| outputs/GitHubHub-ProjectUpdateCenter-Windows.zip | 第五阶段 Windows 运行包 |
| outputs/GitHubHub-InstallationManagement-Source.zip / -Windows.zip | 第四阶段历史交付 |
| outputs/GitHubHub-DownloadEngine-Source.zip / -Windows.zip | 第三阶段历史交付 |
| outputs/GitHubHub-Foundation.zip | 最初架构历史包 |
| outputs/GitHubHub-Discovery.zip、GitHubHub-DiscoveryCenter.zip、GitHubHub-Downloads.zip | 中间阶段历史快照 |

历史 ZIP 不是实时源码。本交接文件晚于第五阶段 ZIP 生成，旧 ZIP 不包含本文件；以当前目录为准。本轮不修改旧交付包。

生成物与运行数据：

- 各项目 bin/obj：可重建的编译输出与中间文件，不作为维护源码。
- artifacts/publish-stage5：第五阶段发布结果；publish、publish-stage4 是历史发布目录。
- artifacts/runtime-data：隔离验证数据库、实际下载和运行日志，**不是出厂演示数据，不可装入交付包**。
- artifacts/test-results：TRX 原始结果；artifacts/screenshots：实际窗口截图。
- artifacts 根目录其余日志、JSON、SQL：各阶段构建、数据库和 API 验证证据；历史 SQL 不保证等于当前模型，当前以迁移和模型快照为准。

## 3. 已实现什么，什么还没做

| 阶段 | 真实范围 |
|---|---|
| 第一阶段 | 五项目分层、MVVM/DI、WPF 主窗口和导航、SQLite/EF Core、日志、配置分离、迁移基础 |
| 第二阶段 | 真实 GitHub 搜索、筛选、分页、历史及收藏；仓库、README、目录、Release、Tags、Branches、Languages；缓存、条件请求、限流、Token 安全存储 |
| 第三阶段 | Release Assets、ZIP、Git Clone、单文件真实下载；队列、并发、暂停恢复/取消重试、优先级、实际进度速度、哈希、历史及重启恢复 |
| 第四阶段 | 已完成下载的包识别、安全 ZIP 解压、明确确认后的受控安装、安装记录与项目联动 |
| 第五阶段 | 本地项目管理、真实 Git 信息/Fetch/快进、Release 比较/忽略/可选定时检查、更新准备、配置备份、有限恢复、隔离清理及审计 |
| 第六阶段 | **暂停，未交付**。已有 Collection、CollectionItem、Subscription 基础实体和表，不代表 CRUD、导入导出或订阅提醒已实现 |
| 其他 | 环境管理等属于后续范围；导航 PlannedScope 是规划，不可当作已实现功能 |

## 4. 架构与关键入口

技术栈：C#、.NET 10、WPF、MVVM、CommunityToolkit.Mvvm、Microsoft.Extensions.DependencyInjection、SQLite、EF Core、HttpClient、Serilog。安全 Markdown 使用 Markdig 和原生 WPF 文档。

    Core               无项目依赖，实体和业务状态
    Application     -> Core，用例、端口、ViewModel 和导航
    Infrastructure  -> Application + Core，HTTP、SQLite、Git、磁盘、凭据
    App             -> Application + Infrastructure，组合根和 WPF 交互
    Tests           -> 上述项目，含 STA WPF 布局验证

不得让 Core 反向依赖 EF/WPF，不得在 View 或 CodeBehind 写业务流程。WPF 确认和桌面打开适配在 App；业务协调在 Application。

| 文件/目录（相对项目根目录） | 接手重点 |
|---|---|
| src/GitHubHub.App/App.xaml.cs | DI、启动恢复、调度及退出等待，不得跳过异步关闭清理 |
| src/GitHubHub.App/MainWindow.xaml | 主窗口、导航、页面模板 |
| src/GitHubHub.Application/DependencyInjection.cs | 用例与 ViewModel 注册 |
| src/GitHubHub.Infrastructure/Services.cs | 基础设施注册、路径与数据库初始化 |
| src/GitHubHub.Application/Navigation/NavigationService.cs | 导航定义，含规划入口 |
| src/GitHubHub.Infrastructure/Persistence/HubDbContext.cs | EF 映射、关系、约束及业务表 |
| src/GitHubHub.Infrastructure/Migrations/ | 既有迁移及当前模型快照，必须保留 |
| src/GitHubHub.Infrastructure/GitHub/ | 唯一 GitHub 客户端、传输管线、DTO、缓存及限流 |
| src/GitHubHub.Application/Downloads/ | 下载端口、来源解析和队列状态机 |
| src/GitHubHub.Infrastructure/Downloads/ | HTTP/Git 真正传输、持久化、文件和日志 |
| src/GitHubHub.Application/Installations/ | 安装端口与识别/确认/执行协调 |
| src/GitHubHub.Infrastructure/Installations/ | 包识别、信任检查、安全解压与执行适配 |
| src/GitHubHub.Application/Projects/ | 项目库、Git/Release 更新、比较和调度 |
| src/GitHubHub.Infrastructure/Projects/ | 项目存储、自动登记、真实 Git、备份与隔离 |
| src/GitHubHub.App/ProjectDesktopServices.cs | 项目操作确认、目录/终端/VS Code 打开 |
| src/GitHubHub.Application/ViewModels/ | 页面状态和命令，不直接依赖 EF/WPF |
| src/GitHubHub.App/Views/ | WPF 页面，CodeBehind 主要初始化 |

## 5. 数据库、配置和用户数据

- 部署配置：src/GitHubHub.App/appsettings.json，保存 API 版本、并发、超时、缓存与重试。阶段名称/User-Agent 仍有历史版本文字，后续可统一，不能据此判断实现阶段。
- SDK：global.json，当前 10.0.401，允许 latestPatch。
- 默认用户数据：%LOCALAPPDATA%/GitHubHub，包含 hub.db、日志、下载和备份。
- GITHUBHUB_DATA_HOME 覆盖运行数据根目录；GITHUBHUB_DATABASE 覆盖设计期 EF 数据库文件。两者不同。
- Token：当前用户 Windows Credential Manager，目标 GitHubHub/GitHubToken；不存数据库、JSON、导出包或日志。
- 当前验证库：artifacts/runtime-data/hub.db。不删除、不当成产品初始数据。

六个既有迁移：

1. 20261225101145_InitialCreate
2. 20261225104130_DownloadQueueState
3. 20261225132046_DiscoveryCenter
4. 20261225142752_CompleteDownloadEngine
5. 20261226050348_InstallationManagement
6. 20261226054852_LocalProjectsAndUpdates

16 张业务表：Repositories、Releases、ReleaseAssets、DownloadTasks、DownloadHistory、LocalProjects、ProjectVersions、Categories、Favorites、Collections、CollectionItems、Subscriptions、AppSettings、SearchHistory、Installations、ProjectOperations。

合集模型目前很薄：Collection 只有名称/描述；CollectionItem 有合集/仓库 ID 和排序；Subscription 有仓库 ID、是否包含预发布及最后检查时间。恢复第六阶段后需增量扩展，不要把存在表当成功能已经实现。

最新验证库快照：6 迁移、16 表，完整性 ok，无外键错误；3 下载及 3 历史均保留，自动登记 3 个真实项目，1 条真实 Release 检查审计；安装及安装版本记录为 0。以后运行可能变化。

## 6. 不能破坏的实现边界

### API 与显示

新请求必须走统一客户端和管线，沿用 API 版本、User-Agent、分页、取消、缓存隔离及限流。匿名模式必须可用。“近七天新仓库 · Star 排序”是 REST 搜索，不是官方 Trending。README 不执行 HTML/脚本，图片默认阻止，外链仅允许 HTTPS 且确认。

### 下载与安装

续传只有服务器确认 Range、资源标识和临时文件匹配后才允许。完成后校验并原子移动，不覆盖已有文件；失败有限退避。Git 暂停结束进程，继续重新克隆，不伪造 HTTP 断点语义。没有官方摘要时，本地 SHA256 只说明内容指纹，不认证发布者。

ZIP 提取不执行文件；未知类型不运行。安装器退出不等于成功，必须区分已下载、便携候选、系统核实、用户确认和等待核实。已有第五阶段验证未执行第三方安装器，后续不得补写为已验证。

### Git、更新、备份与清理

生产 Fetch 限 GitHub HTTPS，本地协议只为测试显式开启。当前支持普通 .git 目录仓库，worktree/gitdir 文件及危险仓库配置保守拒绝。修改、未跟踪文件和隐藏状态标记会阻止应用；只做确认后的快进。

Release 用官方 latest 正式版本，无法理解的标签或 SHA 不猜测大小。定时检查是应用内 1..168 小时间隔、每分钟扫描，不是系统服务。

下载新资源前保留并备份旧包及指定配置；备份缺失/失败阻止入队。没有选择配置就明确说明。当前备份上限 5000 文件/512 MiB，拒绝链接、逃逸和 .git；是文件快照，不是系统或应用一致性快照。

恢复备份和导出旧提交只写不存在的新目录，不覆盖当前文件。便携回滚核对旧目录指纹后切换登记，两个版本保留。没有通用系统级自动撤销。

删除登记和清理文件分开，两次确认，第二次输入名称。清理移动到原父目录/.githubhub-trash/GUID，保存 restore-info.json；不是 Windows 回收站，没有永久删除或自动清空后备路径。已安装软件禁止直接清理文件，应系统卸载。中断操作记 Interrupted，不伪造完成。

## 7. 构建、运行与验证

前提：Windows 10/11、.NET SDK 10.0.401 或允许补丁、相应 Windows Desktop Runtime。Git 功能及部分本地测试需要 Git for Windows；已验证环境有 Git 2.55。核验脚本还需 Python/PowerShell。

在项目根目录执行：

```powershell
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore GitHubHub.sln
dotnet build GitHubHub.sln -c Release
dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
& ./scripts/Verify-Architecture.ps1
```

隔离启动示例：

```powershell
$env:GITHUBHUB_DATA_HOME = Join-Path $PWD 'artifacts/runtime-data'
dotnet run --project src/GitHubHub.App
```

上述目录已有验证数据。需要全新隔离验证时，选择另一个明确命名的空目录，不删除旧库。

可选真实联网验证，会消耗额度和传输真实文件：

```powershell
$env:GITHUBHUB_LIVE_TESTS = '1'
dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LiveProjectUpdateTests"
```

迁移示例，先备份目标库，不用 EnsureCreated 替代升级：

```powershell
dotnet ef migrations add MeaningfulMigrationName --project src/GitHubHub.Infrastructure
$env:GITHUBHUB_DATABASE = 'D:/your-isolated-data/hub.db'
dotnet ef database update --project src/GitHubHub.Infrastructure
```

不要照抄占位路径。迁移后检查数据保留、外键、唯一约束、默认值与模型快照。

第五阶段发布方法：

```powershell
dotnet publish src/GitHubHub.App/GitHubHub.App.csproj -c Release -o artifacts/publish-stage5
python scripts/Package-Stage5.py
```

这些命令会更新第五阶段 ZIP，后续阶段应使用新脚本和新名称，不覆盖历史交付。打包排除运行库、下载、备份、用户日志及 bin/obj；保留报告与截图。运行包依赖 Desktop Runtime，不是系统安装器。

## 8. 已有验证证据

第五阶段历史结果：216 项本地通过、2 项本阶段公网通过、编译 0 警告/0 错误、五项目依赖无循环。共定义 216 本地 + 7 可选公网，不能写成“223 项本轮全部通过”。本轮交接只核对文档及文件，没有重跑全部测试。

| 文件 | 用途 |
|---|---|
| docs/stage5-test-report.md | 最新报告和验证边界 |
| artifacts/test-results/stage5-local.trx | 216 项本地结果 |
| artifacts/test-results/stage5-live.trx | 2 项真实公网结果和来源/摘要 |
| artifacts/stage5-build.log | 编译证据 |
| artifacts/stage5-architecture.log | 五层引用与无环证据 |
| artifacts/stage5-database-result.json | 只读数据库核验 |
| artifacts/stage5-publish.log | 发布证据 |
| artifacts/screenshots/stage5-library-live.png | 真实下载登记界面 |
| artifacts/screenshots/stage5-updates-live.png | 真实 Release 检查界面 |
| docs/projects-updates.md | 本地、Git、更新和恢复的详细边界 |
| docs/installations.md、downloads.md、github-api.md | 安装、下载、API 设计 |
| docs/architecture.md、development.md | 架构与开发；旧数量以最新报告/实际结果为准 |
| docs/stage4-test-report.md、stage3-test-report.md、verification.md | 历史报告，不代替最新验收 |
| docs/directory-tree.txt | 第五阶段打包时目录快照；本文件末尾为本轮维护文件索引 |

真实公网第五阶段下载 sharkdp/fd v10.5.1 与 v10.5.2，最终 ReadyToInstall，未执行安装器；真实 Fetch octocat/Hello-World 并保持工作区不变。WPF 检查 PowerShell 真实 v7.7.1，对比已下载 v7.6.11 提醒可更新，不冒充已安装。

## 9. 第六阶段暂停后的需求交接

用户明确暂停。以下只保存需求和建议，不代表当前继续开发授权，也不代表已经实现。

原需求：创建/编辑/删除合集、添加/移除真实仓库、合集搜索/排序、导入导出、订阅 Release 更新及提醒；不得自动下载安装；完成迁移、编译测试及报告。

恢复开发时建议：

1. 阅读现有三种合集/订阅实体、HubDbContext、DiscoveryLibrary、IGitHubClient、UpdateScheduler 和导航。区分本地项目更新检查与远程仓库订阅提醒。
2. 先定义 Application 端口与用例，再做 SQLite 适配和增量迁移。设计 GitHub ID 身份、合集内去重、排序、删除关系、事务和索引。
3. 添加仓库走统一真实 API；私有、删除、离线或不可访问应真实提示，已有快照标明时间。
4. 导入导出采用带 schemaVersion 的有界 JSON，仅包含必要合集/公开仓库标识；不能导入执行命令、Token、任意路径或请求地址。明确重名、重复、非法结构、数量大小上限及部分失败策略。
5. 订阅检查走已有请求管线，持久化成功检查时间、已见 Release ID、提醒已读/忽略及错误。明确首次订阅基线、预发布、撤回 Release、重复提醒与匿名限流；不能只按版本字符串猜事件身份。
6. 后台只检查并保存提醒，永远不调用下载队列或安装器。处理启动/停止和重复扫描，完善加载、空状态、错误及重试。
7. 测试 CRUD/去重/排序、旧库迁移保留、导入异常/超限/事务、404/403/429、取消、提醒去重/重启/已读持久化、预发布及“检查绝不触发下载安装”。最后真实 API 验证，独立报告及新交付包。

## 10. 后面还能改进什么

- 正确性优先：CI 构建、依赖检查、真实 SQLite 升级与离线回归；公网测试按需运行并记录限流。
- 统一版本文字：README/开发文档旧测试数量、配置阶段名称和 User-Agent；不能只升级标识就声称功能升级。
- 数据维护：用户库备份、失败升级恢复、版本兼容；大型列表与导入增加取消、资源上限、事务和索引。
- Git 兼容：充分设计与测试后再支持 worktree 或其他远程认证；不能为兼容任意配置而放开 hooks、过滤器和外部协议执行。
- 恢复质量：加强备份清单大小边界、重复路径选择处理、容量预估；保留哈希和恢复不覆盖约束。
- 可用性：无障碍、键盘操作、缩放/小窗口布局、错误分类和长列表性能，增加实际 WPF 回归。
- 后续范围：用户重新授权后再做第六阶段；环境管理、系统卸载等另行设计。当前不承诺系统安装事务回滚。
- 工程治理：当前没有 Git 仓库，可在用户安排下建立版本管理、发布标签和 CI；保留历史包和真实证据。

## 11. 给下一位接手者

先读本文件、README、最新测试报告和对应模块说明。修改前确认实际代码，文档和导航规划不代替证据。只做用户当前授权范围，第六阶段现在暂停。

完成报告应说明变更、实际执行的构建测试、联网来源、数据库保留情况和未验证边界。没有运行的检查直接注明，不补造截图或成功状态。

下面索引覆盖本轮扫描到的全部维护源码、配置、文档、脚本和测试文件。bin/obj、发布目录及隔离运行数据按前文集中说明，不把生成的依赖二进制当业务源码。


## 12. 完整维护文件索引（本轮扫描）

共 185 个维护文件；所有路径相对项目根目录，可点击打开。

| 文件 | 用途 |
|---|---|
| [.gitignore](.gitignore) | 生成物与用户数据忽略规则 |
| [Directory.Build.props](Directory.Build.props) | 所有项目共享构建属性 |
| [GitHubHub.sln](GitHubHub.sln) | 五项目解决方案 |
| [PROJECT_HANDOFF.md](PROJECT_HANDOFF.md) | 本交接文件：目标、状态、接手方法及完整维护索引 |
| [README.md](README.md) | 产品能力、构建运行及文档入口 |
| [docs/architecture.md](docs/architecture.md) | 专题设计/开发或阶段验收文档：architecture.md |
| [docs/development.md](docs/development.md) | 专题设计/开发或阶段验收文档：development.md |
| [docs/directory-tree.txt](docs/directory-tree.txt) | 专题设计/开发或阶段验收文档：directory-tree.txt |
| [docs/downloads.md](docs/downloads.md) | 专题设计/开发或阶段验收文档：downloads.md |
| [docs/github-api.md](docs/github-api.md) | 专题设计/开发或阶段验收文档：github-api.md |
| [docs/installations.md](docs/installations.md) | 专题设计/开发或阶段验收文档：installations.md |
| [docs/projects-updates.md](docs/projects-updates.md) | 专题设计/开发或阶段验收文档：projects-updates.md |
| [docs/stage3-test-report.md](docs/stage3-test-report.md) | 专题设计/开发或阶段验收文档：stage3-test-report.md |
| [docs/stage4-test-report.md](docs/stage4-test-report.md) | 专题设计/开发或阶段验收文档：stage4-test-report.md |
| [docs/stage5-test-report.md](docs/stage5-test-report.md) | 专题设计/开发或阶段验收文档：stage5-test-report.md |
| [docs/verification.md](docs/verification.md) | 专题设计/开发或阶段验收文档：verification.md |
| [dotnet-tools.json](dotnet-tools.json) | 本地 dotnet 工具版本清单（包括 EF） |
| [global.json](global.json) | .NET SDK 版本和补丁滚动策略 |
| [scripts/Inspect-InstallationDatabase.py](scripts/Inspect-InstallationDatabase.py) | 只读检查对应阶段隔离数据库并输出证据 |
| [scripts/Inspect-ProjectDatabase.py](scripts/Inspect-ProjectDatabase.py) | 只读检查对应阶段隔离数据库并输出证据 |
| [scripts/Inspect-VerificationDatabase.py](scripts/Inspect-VerificationDatabase.py) | 只读检查对应阶段隔离数据库并输出证据 |
| [scripts/Package-Stage3.py](scripts/Package-Stage3.py) | 对应阶段打包与目录快照，排除运行数据 |
| [scripts/Package-Stage4.py](scripts/Package-Stage4.py) | 对应阶段打包与目录快照，排除运行数据 |
| [scripts/Package-Stage5.py](scripts/Package-Stage5.py) | 对应阶段打包与目录快照，排除运行数据 |
| [scripts/Verify-Architecture.ps1](scripts/Verify-Architecture.ps1) | 五项目依赖方向及循环引用检查 |
| [src/GitHubHub.App/App.xaml](src/GitHubHub.App/App.xaml) | WPF App 视图布局、资源与绑定 |
| [src/GitHubHub.App/App.xaml.cs](src/GitHubHub.App/App.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Controls/SafeMarkdownViewer.cs](src/GitHubHub.App/Controls/SafeMarkdownViewer.cs) | WPF SafeMarkdownViewer 专用控件或绑定适配 |
| [src/GitHubHub.App/Controls/SecurePasswordBinding.cs](src/GitHubHub.App/Controls/SecurePasswordBinding.cs) | WPF SecurePasswordBinding 专用控件或绑定适配 |
| [src/GitHubHub.App/Controls/SpeedChart.cs](src/GitHubHub.App/Controls/SpeedChart.cs) | WPF SpeedChart 专用控件或绑定适配 |
| [src/GitHubHub.App/DownloadLocationService.cs](src/GitHubHub.App/DownloadLocationService.cs) | 桌面/基础服务适配：DownloadLocationService.cs |
| [src/GitHubHub.App/ExternalLinkService.cs](src/GitHubHub.App/ExternalLinkService.cs) | 桌面/基础服务适配：ExternalLinkService.cs |
| [src/GitHubHub.App/GitHubHub.App.csproj](src/GitHubHub.App/GitHubHub.App.csproj) | 项目目标框架、NuGet 与项目依赖配置 |
| [src/GitHubHub.App/InstallationConfirmationService.cs](src/GitHubHub.App/InstallationConfirmationService.cs) | 桌面/基础服务适配：InstallationConfirmationService.cs |
| [src/GitHubHub.App/MainWindow.xaml](src/GitHubHub.App/MainWindow.xaml) | WPF MainWindow 视图布局、资源与绑定 |
| [src/GitHubHub.App/MainWindow.xaml.cs](src/GitHubHub.App/MainWindow.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/ProjectDesktopServices.cs](src/GitHubHub.App/ProjectDesktopServices.cs) | 桌面/基础服务适配：ProjectDesktopServices.cs |
| [src/GitHubHub.App/Views/ApiSettingsView.xaml](src/GitHubHub.App/Views/ApiSettingsView.xaml) | WPF ApiSettingsView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/ApiSettingsView.xaml.cs](src/GitHubHub.App/Views/ApiSettingsView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/DiscoveryView.xaml](src/GitHubHub.App/Views/DiscoveryView.xaml) | WPF DiscoveryView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/DiscoveryView.xaml.cs](src/GitHubHub.App/Views/DiscoveryView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/DownloadQueueView.xaml](src/GitHubHub.App/Views/DownloadQueueView.xaml) | WPF DownloadQueueView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/DownloadQueueView.xaml.cs](src/GitHubHub.App/Views/DownloadQueueView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/InstallationView.xaml](src/GitHubHub.App/Views/InstallationView.xaml) | WPF InstallationView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/InstallationView.xaml.cs](src/GitHubHub.App/Views/InstallationView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/LocalLibraryView.xaml](src/GitHubHub.App/Views/LocalLibraryView.xaml) | WPF LocalLibraryView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/LocalLibraryView.xaml.cs](src/GitHubHub.App/Views/LocalLibraryView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/RepositoryBrowserView.xaml](src/GitHubHub.App/Views/RepositoryBrowserView.xaml) | WPF RepositoryBrowserView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/RepositoryBrowserView.xaml.cs](src/GitHubHub.App/Views/RepositoryBrowserView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/RepositoryExplorerView.xaml](src/GitHubHub.App/Views/RepositoryExplorerView.xaml) | WPF RepositoryExplorerView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/RepositoryExplorerView.xaml.cs](src/GitHubHub.App/Views/RepositoryExplorerView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/UpdateCenterView.xaml](src/GitHubHub.App/Views/UpdateCenterView.xaml) | WPF UpdateCenterView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/UpdateCenterView.xaml.cs](src/GitHubHub.App/Views/UpdateCenterView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/Views/WorkspaceView.xaml](src/GitHubHub.App/Views/WorkspaceView.xaml) | WPF WorkspaceView 视图布局、资源与绑定 |
| [src/GitHubHub.App/Views/WorkspaceView.xaml.cs](src/GitHubHub.App/Views/WorkspaceView.xaml.cs) | 对应 WPF 视图初始化/界面事件入口，禁止放业务逻辑 |
| [src/GitHubHub.App/WpfUiDispatcher.cs](src/GitHubHub.App/WpfUiDispatcher.cs) | 桌面/基础服务适配：WpfUiDispatcher.cs |
| [src/GitHubHub.App/appsettings.json](src/GitHubHub.App/appsettings.json) | 部署配置：API 参数，不存用户 Token |
| [src/GitHubHub.Application/Abstractions/ApiServices.cs](src/GitHubHub.Application/Abstractions/ApiServices.cs) | 应用层外部依赖端口/服务契约 |
| [src/GitHubHub.Application/Abstractions/IGitHubClient.cs](src/GitHubHub.Application/Abstractions/IGitHubClient.cs) | 应用层外部依赖端口/服务契约 |
| [src/GitHubHub.Application/Abstractions/Services.cs](src/GitHubHub.Application/Abstractions/Services.cs) | 应用层外部依赖端口/服务契约 |
| [src/GitHubHub.Application/Catalog/CatalogModels.cs](src/GitHubHub.Application/Catalog/CatalogModels.cs) | 搜索、仓库浏览的数据模型或查询构造 |
| [src/GitHubHub.Application/Catalog/ExplorerModels.cs](src/GitHubHub.Application/Catalog/ExplorerModels.cs) | 搜索、仓库浏览的数据模型或查询构造 |
| [src/GitHubHub.Application/Catalog/SearchQueryBuilder.cs](src/GitHubHub.Application/Catalog/SearchQueryBuilder.cs) | 搜索、仓库浏览的数据模型或查询构造 |
| [src/GitHubHub.Application/DependencyInjection.cs](src/GitHubHub.Application/DependencyInjection.cs) | 应用服务和 ViewModel 的 DI 注册 |
| [src/GitHubHub.Application/Downloads/DownloadContracts.cs](src/GitHubHub.Application/Downloads/DownloadContracts.cs) | 模块接口、请求/结果、状态与交互契约 |
| [src/GitHubHub.Application/Downloads/DownloadQueueService.cs](src/GitHubHub.Application/Downloads/DownloadQueueService.cs) | 下载模块：DownloadQueueService（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Application/Downloads/DownloadSources.cs](src/GitHubHub.Application/Downloads/DownloadSources.cs) | 下载模块：DownloadSources（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Application/GitHubHub.Application.csproj](src/GitHubHub.Application/GitHubHub.Application.csproj) | 项目目标框架、NuGet 与项目依赖配置 |
| [src/GitHubHub.Application/Installations/InstallationContracts.cs](src/GitHubHub.Application/Installations/InstallationContracts.cs) | 模块接口、请求/结果、状态与交互契约 |
| [src/GitHubHub.Application/Installations/InstallationManager.cs](src/GitHubHub.Application/Installations/InstallationManager.cs) | 安装模块：InstallationManager（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Application/Navigation/NavigationService.cs](src/GitHubHub.Application/Navigation/NavigationService.cs) | 导航定义与当前页面状态，PlannedScope 含未实现规划 |
| [src/GitHubHub.Application/Projects/ProjectContracts.cs](src/GitHubHub.Application/Projects/ProjectContracts.cs) | 模块接口、请求/结果、状态与交互契约 |
| [src/GitHubHub.Application/Projects/ProjectLibrary.cs](src/GitHubHub.Application/Projects/ProjectLibrary.cs) | 本地项目/更新模块：ProjectLibrary（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Application/Projects/ProjectUpdates.cs](src/GitHubHub.Application/Projects/ProjectUpdates.cs) | 本地项目/更新模块：ProjectUpdates（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Application/Projects/ReleaseVersionComparer.cs](src/GitHubHub.Application/Projects/ReleaseVersionComparer.cs) | 本地项目/更新模块：ReleaseVersionComparer（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Application/Projects/UpdateScheduler.cs](src/GitHubHub.Application/Projects/UpdateScheduler.cs) | 本地项目/更新模块：UpdateScheduler（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Application/ViewModels/ApiSettingsViewModel.cs](src/GitHubHub.Application/ViewModels/ApiSettingsViewModel.cs) | ApiSettingsViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/DiscoveryViewModel.cs](src/GitHubHub.Application/ViewModels/DiscoveryViewModel.cs) | DiscoveryViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/DownloadQueueViewModel.cs](src/GitHubHub.Application/ViewModels/DownloadQueueViewModel.cs) | DownloadQueueViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/InstallationViewModel.cs](src/GitHubHub.Application/ViewModels/InstallationViewModel.cs) | InstallationViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/LocalLibraryViewModel.cs](src/GitHubHub.Application/ViewModels/LocalLibraryViewModel.cs) | LocalLibraryViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/ReleaseSelectionViewModel.cs](src/GitHubHub.Application/ViewModels/ReleaseSelectionViewModel.cs) | ReleaseSelectionViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/RepositoryBrowserViewModel.cs](src/GitHubHub.Application/ViewModels/RepositoryBrowserViewModel.cs) | RepositoryBrowserViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/RepositoryExplorerViewModel.cs](src/GitHubHub.Application/ViewModels/RepositoryExplorerViewModel.cs) | RepositoryExplorerViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/RequestViewModel.cs](src/GitHubHub.Application/ViewModels/RequestViewModel.cs) | RequestViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/ShellViewModel.cs](src/GitHubHub.Application/ViewModels/ShellViewModel.cs) | ShellViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Application/ViewModels/UpdateCenterViewModel.cs](src/GitHubHub.Application/ViewModels/UpdateCenterViewModel.cs) | UpdateCenterViewModel 页面状态、命令及用例调用 |
| [src/GitHubHub.Core/Entities/AppSetting.cs](src/GitHubHub.Core/Entities/AppSetting.cs) | AppSetting 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Category.cs](src/GitHubHub.Core/Entities/Category.cs) | Category 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Collection.cs](src/GitHubHub.Core/Entities/Collection.cs) | Collection 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/CollectionItem.cs](src/GitHubHub.Core/Entities/CollectionItem.cs) | CollectionItem 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/DownloadHistory.cs](src/GitHubHub.Core/Entities/DownloadHistory.cs) | DownloadHistory 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/DownloadTask.cs](src/GitHubHub.Core/Entities/DownloadTask.cs) | DownloadTask 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Entity.cs](src/GitHubHub.Core/Entities/Entity.cs) | Entity 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Favorite.cs](src/GitHubHub.Core/Entities/Favorite.cs) | Favorite 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Installation.cs](src/GitHubHub.Core/Entities/Installation.cs) | Installation 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/LocalProject.cs](src/GitHubHub.Core/Entities/LocalProject.cs) | LocalProject 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/ProjectOperation.cs](src/GitHubHub.Core/Entities/ProjectOperation.cs) | ProjectOperation 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/ProjectVersion.cs](src/GitHubHub.Core/Entities/ProjectVersion.cs) | ProjectVersion 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Release.cs](src/GitHubHub.Core/Entities/Release.cs) | Release 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/ReleaseAsset.cs](src/GitHubHub.Core/Entities/ReleaseAsset.cs) | ReleaseAsset 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Repository.cs](src/GitHubHub.Core/Entities/Repository.cs) | Repository 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/SearchHistory.cs](src/GitHubHub.Core/Entities/SearchHistory.cs) | SearchHistory 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/Entities/Subscription.cs](src/GitHubHub.Core/Entities/Subscription.cs) | Subscription 领域实体/状态与持久化字段 |
| [src/GitHubHub.Core/GitHubHub.Core.csproj](src/GitHubHub.Core/GitHubHub.Core.csproj) | 项目目标框架、NuGet 与项目依赖配置 |
| [src/GitHubHub.Infrastructure/Downloads/DownloadFileSystem.cs](src/GitHubHub.Infrastructure/Downloads/DownloadFileSystem.cs) | 下载模块：DownloadFileSystem（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/Downloads/DownloadLogReader.cs](src/GitHubHub.Infrastructure/Downloads/DownloadLogReader.cs) | 下载模块：DownloadLogReader（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/Downloads/DownloadStorage.cs](src/GitHubHub.Infrastructure/Downloads/DownloadStorage.cs) | 下载模块：DownloadStorage（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/Downloads/GitCloneTransfer.cs](src/GitHubHub.Infrastructure/Downloads/GitCloneTransfer.cs) | 下载模块：GitCloneTransfer（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/Downloads/HttpDownloadTransfer.cs](src/GitHubHub.Infrastructure/Downloads/HttpDownloadTransfer.cs) | 下载模块：HttpDownloadTransfer（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/Downloads/SqliteDownloadStore.cs](src/GitHubHub.Infrastructure/Downloads/SqliteDownloadStore.cs) | 下载模块：SqliteDownloadStore（端口/队列/来源或实际传输与存储） |
| [src/GitHubHub.Infrastructure/GitHub/ApiRequestInfrastructure.cs](src/GitHubHub.Infrastructure/GitHub/ApiRequestInfrastructure.cs) | 统一 GitHub API：ApiRequestInfrastructure |
| [src/GitHubHub.Infrastructure/GitHub/GitHubApiClient.cs](src/GitHubHub.Infrastructure/GitHub/GitHubApiClient.cs) | 统一 GitHub API：GitHubApiClient |
| [src/GitHubHub.Infrastructure/GitHub/GitHubApiTransport.cs](src/GitHubHub.Infrastructure/GitHub/GitHubApiTransport.cs) | 统一 GitHub API：GitHubApiTransport |
| [src/GitHubHub.Infrastructure/GitHub/GitHubDtos.cs](src/GitHubHub.Infrastructure/GitHub/GitHubDtos.cs) | 统一 GitHub API：GitHubDtos |
| [src/GitHubHub.Infrastructure/GitHubHub.Infrastructure.csproj](src/GitHubHub.Infrastructure/GitHubHub.Infrastructure.csproj) | 项目目标框架、NuGet 与项目依赖配置 |
| [src/GitHubHub.Infrastructure/Installations/InstallFileSafety.cs](src/GitHubHub.Infrastructure/Installations/InstallFileSafety.cs) | 安装模块：InstallFileSafety（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/InstallationWorkspace.cs](src/GitHubHub.Infrastructure/Installations/InstallationWorkspace.cs) | 安装模块：InstallationWorkspace（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/InstallerExecutor.cs](src/GitHubHub.Infrastructure/Installations/InstallerExecutor.cs) | 安装模块：InstallerExecutor（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/PackageInspector.cs](src/GitHubHub.Infrastructure/Installations/PackageInspector.cs) | 安装模块：PackageInspector（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/SafeZipExtractor.cs](src/GitHubHub.Infrastructure/Installations/SafeZipExtractor.cs) | 安装模块：SafeZipExtractor（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/SqliteInstallationStore.cs](src/GitHubHub.Infrastructure/Installations/SqliteInstallationStore.cs) | 安装模块：SqliteInstallationStore（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/WindowsPackageTrust.cs](src/GitHubHub.Infrastructure/Installations/WindowsPackageTrust.cs) | 安装模块：WindowsPackageTrust（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Installations/ZipCrc32.cs](src/GitHubHub.Infrastructure/Installations/ZipCrc32.cs) | 安装模块：ZipCrc32（识别、信任、解压、执行或存储） |
| [src/GitHubHub.Infrastructure/Markdown/SafeMarkdownService.cs](src/GitHubHub.Infrastructure/Markdown/SafeMarkdownService.cs) | 安全 Markdown 解析与内容限制 |
| [src/GitHubHub.Infrastructure/Migrations/20261225101145_InitialCreate.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261225101145_InitialCreate.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261225101145_InitialCreate.cs](src/GitHubHub.Infrastructure/Migrations/20261225101145_InitialCreate.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/20261225104130_DownloadQueueState.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261225104130_DownloadQueueState.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261225104130_DownloadQueueState.cs](src/GitHubHub.Infrastructure/Migrations/20261225104130_DownloadQueueState.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/20261225132046_DiscoveryCenter.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261225132046_DiscoveryCenter.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261225132046_DiscoveryCenter.cs](src/GitHubHub.Infrastructure/Migrations/20261225132046_DiscoveryCenter.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/20261225142752_CompleteDownloadEngine.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261225142752_CompleteDownloadEngine.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261225142752_CompleteDownloadEngine.cs](src/GitHubHub.Infrastructure/Migrations/20261225142752_CompleteDownloadEngine.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/20261226050348_InstallationManagement.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261226050348_InstallationManagement.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261226050348_InstallationManagement.cs](src/GitHubHub.Infrastructure/Migrations/20261226050348_InstallationManagement.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/20261226054852_LocalProjectsAndUpdates.Designer.cs](src/GitHubHub.Infrastructure/Migrations/20261226054852_LocalProjectsAndUpdates.Designer.cs) | 对应迁移的生成模型元数据 |
| [src/GitHubHub.Infrastructure/Migrations/20261226054852_LocalProjectsAndUpdates.cs](src/GitHubHub.Infrastructure/Migrations/20261226054852_LocalProjectsAndUpdates.cs) | 增量数据库迁移，保留历史升级链 |
| [src/GitHubHub.Infrastructure/Migrations/HubDbContextModelSnapshot.cs](src/GitHubHub.Infrastructure/Migrations/HubDbContextModelSnapshot.cs) | EF 当前模型快照，用于增量迁移比对 |
| [src/GitHubHub.Infrastructure/Persistence/DiscoveryLibrary.cs](src/GitHubHub.Infrastructure/Persistence/DiscoveryLibrary.cs) | EF 数据库映射、设计期工厂或发现收藏存储 |
| [src/GitHubHub.Infrastructure/Persistence/HubDbContext.cs](src/GitHubHub.Infrastructure/Persistence/HubDbContext.cs) | EF 数据库映射、设计期工厂或发现收藏存储 |
| [src/GitHubHub.Infrastructure/Persistence/HubDbContextFactory.cs](src/GitHubHub.Infrastructure/Persistence/HubDbContextFactory.cs) | EF 数据库映射、设计期工厂或发现收藏存储 |
| [src/GitHubHub.Infrastructure/Projects/LocalGitService.cs](src/GitHubHub.Infrastructure/Projects/LocalGitService.cs) | 本地项目/更新模块：LocalGitService（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Infrastructure/Projects/ProjectFileSystem.cs](src/GitHubHub.Infrastructure/Projects/ProjectFileSystem.cs) | 本地项目/更新模块：ProjectFileSystem（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Infrastructure/Projects/ProjectRegistration.cs](src/GitHubHub.Infrastructure/Projects/ProjectRegistration.cs) | 本地项目/更新模块：ProjectRegistration（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Infrastructure/Projects/SqliteProjectStore.cs](src/GitHubHub.Infrastructure/Projects/SqliteProjectStore.cs) | 本地项目/更新模块：SqliteProjectStore（协调、Git、磁盘、比较、调度或持久化） |
| [src/GitHubHub.Infrastructure/Security/WindowsCredentialTokenStore.cs](src/GitHubHub.Infrastructure/Security/WindowsCredentialTokenStore.cs) | Windows 安全凭据实现，不明文持久化 Token |
| [src/GitHubHub.Infrastructure/Services.cs](src/GitHubHub.Infrastructure/Services.cs) | 桌面/基础服务适配：Services.cs |
| [tests/GitHubHub.Tests/ApiPipelineTests.cs](tests/GitHubHub.Tests/ApiPipelineTests.cs) | ApiPipelineTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/CatalogFailureTests.cs](tests/GitHubHub.Tests/CatalogFailureTests.cs) | CatalogFailureTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/CatalogTestDoubles.cs](tests/GitHubHub.Tests/CatalogTestDoubles.cs) | 测试专用夹具、隔离目录或替身，不进入产品业务 |
| [tests/GitHubHub.Tests/CatalogViewModelTests.cs](tests/GitHubHub.Tests/CatalogViewModelTests.cs) | CatalogViewModelTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DiscoveryCenterTests.cs](tests/GitHubHub.Tests/DiscoveryCenterTests.cs) | DiscoveryCenterTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadEngineReliabilityTests.cs](tests/GitHubHub.Tests/DownloadEngineReliabilityTests.cs) | DownloadEngineReliabilityTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadLifecycleTests.cs](tests/GitHubHub.Tests/DownloadLifecycleTests.cs) | DownloadLifecycleTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadQueueTests.cs](tests/GitHubHub.Tests/DownloadQueueTests.cs) | DownloadQueueTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadSchedulingTests.cs](tests/GitHubHub.Tests/DownloadSchedulingTests.cs) | DownloadSchedulingTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadSourceTests.cs](tests/GitHubHub.Tests/DownloadSourceTests.cs) | DownloadSourceTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadStorageTests.cs](tests/GitHubHub.Tests/DownloadStorageTests.cs) | DownloadStorageTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/DownloadTestSupport.cs](tests/GitHubHub.Tests/DownloadTestSupport.cs) | 测试专用夹具、隔离目录或替身，不进入产品业务 |
| [tests/GitHubHub.Tests/DownloadViewTests.cs](tests/GitHubHub.Tests/DownloadViewTests.cs) | DownloadViewTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/ExplorerApiTests.cs](tests/GitHubHub.Tests/ExplorerApiTests.cs) | ExplorerApiTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/FoundationTests.cs](tests/GitHubHub.Tests/FoundationTests.cs) | FoundationTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/GitCloneTransferTests.cs](tests/GitHubHub.Tests/GitCloneTransferTests.cs) | GitCloneTransferTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/GitHubClientTests.cs](tests/GitHubHub.Tests/GitHubClientTests.cs) | GitHubClientTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/GitHubHub.Tests.csproj](tests/GitHubHub.Tests/GitHubHub.Tests.csproj) | 项目目标框架、NuGet 与项目依赖配置 |
| [tests/GitHubHub.Tests/GlobalUsings.cs](tests/GitHubHub.Tests/GlobalUsings.cs) | 测试公共命名空间 |
| [tests/GitHubHub.Tests/HttpDownloadTransferTests.cs](tests/GitHubHub.Tests/HttpDownloadTransferTests.cs) | HttpDownloadTransferTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/InstallationManagementTests.cs](tests/GitHubHub.Tests/InstallationManagementTests.cs) | InstallationManagementTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/InstallationTestSupport.cs](tests/GitHubHub.Tests/InstallationTestSupport.cs) | 测试专用夹具、隔离目录或替身，不进入产品业务 |
| [tests/GitHubHub.Tests/InstallerExecutionBoundaryTests.cs](tests/GitHubHub.Tests/InstallerExecutionBoundaryTests.cs) | InstallerExecutionBoundaryTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LatestReleaseClientTests.cs](tests/GitHubHub.Tests/LatestReleaseClientTests.cs) | LatestReleaseClientTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveDiscoveryCenterTests.cs](tests/GitHubHub.Tests/LiveDiscoveryCenterTests.cs) | LiveDiscoveryCenterTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveDownloadEngineTests.cs](tests/GitHubHub.Tests/LiveDownloadEngineTests.cs) | LiveDownloadEngineTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveDownloadTests.cs](tests/GitHubHub.Tests/LiveDownloadTests.cs) | LiveDownloadTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveGitHubTests.cs](tests/GitHubHub.Tests/LiveGitHubTests.cs) | LiveGitHubTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveInstallationTests.cs](tests/GitHubHub.Tests/LiveInstallationTests.cs) | LiveInstallationTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LiveProjectUpdateTests.cs](tests/GitHubHub.Tests/LiveProjectUpdateTests.cs) | LiveProjectUpdateTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/LocalGitProjectTests.cs](tests/GitHubHub.Tests/LocalGitProjectTests.cs) | LocalGitProjectTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/PackageInspectionTests.cs](tests/GitHubHub.Tests/PackageInspectionTests.cs) | PackageInspectionTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/ProjectLibraryTests.cs](tests/GitHubHub.Tests/ProjectLibraryTests.cs) | ProjectLibraryTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/ProjectTestSupport.cs](tests/GitHubHub.Tests/ProjectTestSupport.cs) | 测试专用夹具、隔离目录或替身，不进入产品业务 |
| [tests/GitHubHub.Tests/ProjectUpdateTests.cs](tests/GitHubHub.Tests/ProjectUpdateTests.cs) | ProjectUpdateTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/ReleaseVersionTests.cs](tests/GitHubHub.Tests/ReleaseVersionTests.cs) | ReleaseVersionTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/SafeArchiveTests.cs](tests/GitHubHub.Tests/SafeArchiveTests.cs) | SafeArchiveTests 测试与回归验证；Live 开头为可选真实联网验证 |
| [tests/GitHubHub.Tests/ShellViewModelTests.cs](tests/GitHubHub.Tests/ShellViewModelTests.cs) | ShellViewModelTests 测试与回归验证；Live 开头为可选真实联网验证 |
