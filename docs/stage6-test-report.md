# GitHub Hub 第六阶段测试报告

验收日期：2026-12-26。基线：0.8 / 项目合集与 Release 订阅。

## 实现范围

已在原项目五层架构内实现合集创建、编辑、确认删除；通过真实 GitHub API 添加成员，按 GitHub ID 去重、移除及持久排序；合集名称/描述搜索，名称/新建顺序/仓库数排序；有界且带 schemaVersion 的 JSON 导入导出；订阅设置、手动/应用内定时 Release 检查、持久化更新提醒和已读/忽略状态。界面入口为“项目合集”，分为“项目合集”和“订阅与更新提醒”两个标签页。

订阅模块不依赖下载队列或安装器，只读 GitHub 并保存基线/提醒。首次成功检查不推送历史版本。没有内置假仓库、假进度或演示业务记录。测试替身只存在于测试项目。

## 实际执行结果

| 检查 | 结果 | 证据 |
|---|---|---|
| Release 全解决方案编译 | 通过，0 警告、0 错误 | artifacts/stage6-build.log |
| 本地测试 Category!=Live | **244/244 通过，0 失败、0 跳过** | artifacts/test-results/stage6-local.trx、artifacts/stage6-local.log |
| 第六阶段公网测试 | **1/1 通过，0 失败、0 跳过** | artifacts/test-results/stage6-live.trx、artifacts/stage6-live.log |
| 五项目架构检查 | 通过，依赖方向正确、无循环 | artifacts/stage6-architecture.log |
| 历史库副本升级及逐字段对比 | 通过，7 迁移 / 17 业务表，完整性 ok，无外键错误 | artifacts/stage6-migration.log、artifacts/stage6-database-result.json |
| Windows 发布 | 通过，框架依赖运行包 | artifacts/stage6-publish.log |
| 打包及只读核验脚本语法 | Python py_compile 通过 | scripts/Package-Stage6.py、scripts/Verify-Stage6-Database.py |

本地 244 项包含原有 216 项和新增 28 项参数化测试实例；原 WPF 布局测试也已扩展到新页面的两个标签页，并检查 740×480 内容区域的布局。没有把其他七项历史可选公网测试计入本轮通过数。

## 新增回归覆盖

- 合集 CRUD、按名称/描述搜索与三种排序；重复成员、GitHub ID 重命名、顺序及边界移动；删除合集不删除仓库/订阅/本地文件。
- JSON 往返与顺序、同名导入新建；未知版本/字段、重复字段、重复仓库、非法地址、空名称、超出 1 MiB 或 200 项；网络失败/取消无部分写入；SQLite 身份冲突事务回滚。
- 从第五阶段实际旧结构增量升级；旧合集、成员顺序、订阅和默认值保留；外键和完整性验证。
- 首次成功基线、新 Release ID 提醒、重复扫描去重；已读/忽略重启持久化；预发布过滤、预发布转正式、撤回保留、草稿排除；开启预发布不补发旧事件。
- HTTP 404/403/429/401 错误保留上次成功时间，保存可重试的安全错误；重试恢复；分页溢出/取消不推进部分基线。
- 定时检查用户启用和间隔、并发串行化、后台取消与停止；检查后下载任务及安装记录仍为空。
- ViewModel 保存/编辑/成员/导入导出命令和删除确认；取消真实异步等待；关闭等待选中合集的列表查询，防止 SQLite 句柄遗留。

## 公网来源及限流记录

最终成功时间：**2026-12-26 07:11:00 UTC**。

通过既有匿名 GitHub 客户端，真实访问 `https://api.github.com/repos/sharkdp/fd` 及其 Releases 分页；实际 GitHub 仓库 ID 为 **90793418**，建立 **47** 条 Release 通道事件基线，最新观察标签为 **v10.5.2**，来源 `https://github.com/sharkdp/fd/releases/tag/v10.5.2`。完成实际合集导入和导出，再次检查没有历史提醒；数据库下载任务 **0**、安装记录 **0**。

第一次公网尝试因 GitHub 匿名额度耗尽而失败。按服务返回的重置时间等待后重试通过；首次失败原始记录保留为 `stage6-live-first-attempt.log/.trx`，没有删除或改写成成功。

公网测试没有创建远程 Release，也没有伪造新的发布事件。真实未来新版本到达这一时间跨度未现场等待验证；新增提醒、发布通道转换及已读持久化由隔离数据库自动化测试覆盖。

## 数据保留

原 `artifacts/runtime-data/hub.db` 未修改。用 SQLite backup 创建独立 `artifacts/runtime-data-stage6/hub.db`，再应用迁移 `20261226070131_CollectionsAndSubscriptions`。对原有 16 张业务表的全部原字段按主键逐行比较一致：3 条下载、3 条下载历史、3 个本地项目、1 条仓库、1 条收藏、1 条搜索历史、1 条操作审计保留，其他原空表仍为空。新增 ReleaseNotices 表为空，没有注入出厂数据。

迁移链和模型快照保留；应用启动仍通过 MigrateAsync 升级。原库、验证副本、数据库快照、Token、用户下载和备份不进入交付包。

## 使用限制与未验证边界

- 每个合集最多 200 个仓库，导入最大 1 MiB；导入全部成功才提交，允许同名新建，不做隐式覆盖或合并。
- 每次订阅检查最多 1000 条 Release，超过上限显式失败且不推进基线。既有 API 缓存和实际 GitHub 限流仍生效。
- 定时检查仅在应用运行且用户启用时执行；没有系统任务、Windows Toast 或无人值守执行。后台结果通过页面刷新查看。
- 本轮未手工操作真实系统文件选择器、覆盖确认和删除确认对话框；相应适配已编译，命令和确认拒绝路径有测试。
- WPF 自动化验证布局，不替代全部人工键盘、屏幕阅读器和不同 DPI 视觉验收。
- 本轮没有执行第三方安装器、自动下载、真实未来新 Release 发布或系统级回滚。

## 复现

在源码包 GitHubHub 目录，安装 .NET SDK 10.0.401 或允许补丁及 Windows Desktop Runtime 后执行：

```powershell
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore GitHubHub.sln
dotnet build GitHubHub.sln -c Release
dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
& ./scripts/Verify-Architecture.ps1
$env:GITHUBHUB_LIVE_TESTS = '1'
dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LiveCollectionTests"
```

公网测试消耗真实 GitHub 额度，可能因为环境网络或限流而失败。运行应用默认使用 `%LOCALAPPDATA%/GitHubHub`；可用 `GITHUBHUB_DATA_HOME` 指定新的隔离运行目录。运行包解压后启动 `GitHubHub.App.exe`，依赖 .NET 10 Windows Desktop Runtime。

功能语义与导入格式见 [合集与订阅说明](collections-subscriptions.md)。源码包包含本报告、原始 TRX、阶段日志和数据库保留摘要。
