> 最新补齐版：0.10.0。已按用户15项截图核对，新增源码类型识别、真实断流/强制进程退出验收、每用户自包含 MSI 和干净 Windows/Sandbox 验收脚本。14项有实现与验证证据；第15项本机安装卸载通过，但干净系统待测。原限流中断的真实便携升级与回滚已于 2026-12-26T12:33:09.4382302+00:00 补跑通过，包含备份恢复与摘要检查；干净系统仍待测。准确结果见 docs/acceptance-report.md，安装说明见 docs/installer-and-acceptance.md。下方版本说明保留为历史记录。

> 最新阶段：0.9 / 第七阶段“环境管理”已实现真实本机版本探测、本地项目依赖元数据检查与 JSON 快照导出。入口为“环境管理”，不会自动安装或运行项目脚本。详见 [功能说明](docs/environment-management.md) 和 [测试报告](docs/stage7-test-report.md)。下方旧阶段说明保留为历史背景。

> 最新阶段：0.8 / 第六阶段项目合集与 Release 订阅已实现。入口为“项目合集”，包含合集和订阅提醒两个标签页。订阅不自动下载或安装。详见 [功能说明](docs/collections-subscriptions.md) 与 [第六阶段测试报告](docs/stage6-test-report.md)。下方第五阶段介绍保留为历史背景。

# GitHub Hub — 0.7 本地项目与版本更新中心

接手开发请先读 [项目交接文件](PROJECT_HANDOFF.md)：项目目标、关键约束、完整文件索引和暂停中的第六阶段需求。

在原有五项目 WPF/MVVM 架构上增量开发，保留已有持久化批量下载功能。核心功能不依赖 AI。

## 构建和运行

需要 Windows 10/11、.NET SDK 10.0.401 或兼容补丁，以及 Windows Desktop Runtime。

    dotnet tool restore --tool-manifest dotnet-tools.json
    dotnet restore GitHubHub.sln
    dotnet build GitHubHub.sln -c Release
    dotnet test GitHubHub.sln -c Release
    dotnet run --project src/GitHubHub.App

当前共 216 项本地测试和 7 项可选公网测试。默认运行本地测试，未开启公网时跳过 7 项。包含 STA 下的实际 WPF 控件布局测试，以及本地回环 HTTP 文件传输测试。开启真实公网测试：

    $env:GITHUBHUB_LIVE_TESTS = "1"
    dotnet test GitHubHub.sln -c Release

第五阶段本地 216 项通过；本轮新增 2 项真实公网测试通过，验证官方 Release 更新准备和 GitHub Fetch。未执行第三方安装器。详见 [第五阶段测试报告](docs/stage5-test-report.md)。历史阶段报告保留。Git 操作需要 Git for Windows。

## 项目发现

在顶部输入关键词或 GitHub 搜索语法，页面可设置语言、最低/最高 Star、最近推送日期、许可证和仓库类型，并选择最佳匹配、Star 或最近更新排序。日期筛选按 GitHub 支持的 pushed: 语义执行；仓库元数据更新时间另外展示。

支持分页（搜索最多前 1000 条）、最近 50 条搜索历史、收藏及取消收藏。历史重新执行真实 API 搜索；收藏明确标注为本地保存快照，打开时重新获取详情，不冒充实时结果。

“近七天新仓库 · Star 排序”是 GitHub REST 搜索，不是官方 Trending，不抓取网页或伪造实时榜单。

## 仓库浏览

点击搜索结果，或在仓库浏览器输入 owner/repo。展示作者、描述、Stars/Forks、语言、许可证、创建/更新时间、默认分支、README、文件目录、Release、Tags、Branches 和 Languages 统计。可切换引用、浏览目录、返回上级，并预览不超过 100 KiB 的 UTF-8 文件。Tags、Branches、Release 支持分页。

README 使用 Markdig 解析后渲染为原生 WPF 文档，不使用 WebView，不执行 HTML 或脚本。图片默认阻止加载；链接仅允许 HTTPS，打开前显示完整地址和域名并确认。复杂或超限文档进行有界纯文本预览/截断并提示。

## API 与可选 Token

统一 GitHubApiClient 支持 Search、Repository、Release、Tags、Branches、Contents、README、Languages。API 版本在部署配置 appsettings.json 中明确设置，当前为 2026-03-10；请求使用 GitHubHub/0.4 User-Agent。

API 请求经 FIFO 队列，默认最多 3 路并发，搜索请求保守间隔 6.5 秒。支持取消、30 秒每次请求超时、有界指数退避和 403/429 限流处理。超过短时自动等待上限的限流显示恢复时间，不持续轮询。页面底部和设置页展示服务器返回的剩余额度、重置时间、排队/请求数及缓存来源。

API 缓存只在内存中，按身份修订、API 版本、完整请求参数隔离；过期使用 ETag / Last-Modified 条件请求。搜索最长新鲜缓存 30 秒，其他请求默认 60 秒，可手动清空缓存/刷新。

未登录可正常访问公开仓库。设置页可选保存 Token，使用 Windows Credential Manager，目标为当前用户的 GitHubHub/GitHubToken；不会明文保存到 SQLite、配置、日志或显示到界面。删除后恢复匿名模式。Token 变更会隔离旧缓存。

## 批量下载引擎

在 Release 勾选真实资源；也可在批量下载页输入 owner/repo（每行一个），选择 ZIP、Clone 或单文件，填写分支/Tag、相对路径或 Clone 深度。引用留空使用默认分支；ZIP/文件固定提交，Clone 校验 HEAD。默认先加入暂停队列，也可勾选立即启动。

支持优先级、1..8 路并发、实际字节进度/速度/ETA、速度曲线、批量启动/暂停/取消/删除、有限指数重试、SHA256 和历史。只有本地哈希检查点及服务器 Range/资源标识都确认后才续传；完成复读校验后原子移动，不覆盖已有文件。Git 暂停终止进程，恢复重新克隆；其速度明确标注为对象落盘，未知总长不虚构 ETA。详见 [下载引擎说明](docs/downloads.md)。

## 软件安装与本地项目库

从“软件安装”页选择已经完成的真实 Release 下载。先识别、检查实际文件，再逐次审阅来源、摘要、发布者和动作并确认。支持 MSI、通过 Windows 签名验证的 Inno/NSIS EXE、ZIP 便携候选。未知文件和其他格式禁止执行。

ZIP 安全解压到新目录，不运行其中任何程序，PE 候选登记到本地项目库；普通 ZIP 不冒充软件。MSI/EXE 打开交互安装器，不静默安装、不自动提权或重启。退出码不直接冒充安装成功；MSI 查询实际产品状态，未系统确认的结果须由用户明确核实目录后登记。

显示安装/解压历史、摘要、错误、日志路径及本地项目版本。新表、记录和版本联动采用增量迁移及 SQLite 事务。详见 [安装行为与边界](docs/installations.md) 和 [测试报告](docs/stage4-test-report.md)。

## 本地项目与版本更新

已完成的真实下载自动登记；支持搜索、分类、标签、收藏、状态、备注、排序、缺失路径筛选和重新定位。可打开目录、终端或 VS Code，导入实际 Git 仓库并查看分支、SHA、远程、提交和工作区变化。Fetch 不修改工作区；应用更新仅允许审阅确认后的干净工作区快进。

版本中心读取官方 latest Release，显示日期、说明、资产及摘要，支持精确忽略和可选定时检查。下载更新前备份旧资源与指定配置；安装继续使用第四阶段的逐次确认。失败后可恢复备份到新目录、导出旧提交或切回已校验的旧便携目录。删除记录和文件清理分开，文件清理经过两次确认后移入同卷隔离目录，不永久删除。详见 [操作边界](docs/projects-updates.md)。

## 数据与交付

部署配置与用户数据分离。数据库、日志和默认下载目录位于 %LOCALAPPDATA%/GitHubHub；GITHUBHUB_DATA_HOME 可覆盖运行数据根目录。设计期迁移文件路径使用 GITHUBHUB_DATABASE。

新增 LocalProjectsAndUpdates 第六个增量迁移，当前 6 个迁移、16 张业务表，保留已有下载记录。源码包不包含验证运行数据库、下载文件和用户日志。截图和报告中的数据来自本次真实验证，不作为产品演示数据。

文档：[第五阶段报告](docs/stage5-test-report.md) · [本地管理与更新说明](docs/projects-updates.md) · [第四阶段报告](docs/stage4-test-report.md) · [安装说明](docs/installations.md) · [第三阶段报告](docs/stage3-test-report.md) · [第二阶段历史验收](docs/verification.md) · [API 与安全实现](docs/github-api.md) · [架构](docs/architecture.md) · [开发](docs/development.md) · [下载](docs/downloads.md) · [目录树](docs/directory-tree.txt)。

后续范围：系统卸载、系统级安装事务回滚等。合集编辑和环境检测已分别在第六、第七阶段实现；当前定时检查要求应用运行，且只检查，不自动安装。