# 开发说明

所有新服务通过构造函数注入，注册在各层 DependencyInjection 中。业务代码不得进入 View、CodeBehind。

## 迁移

    dotnet tool restore --tool-manifest dotnet-tools.json
    dotnet ef migrations add MigrationName --project src/GitHubHub.Infrastructure
    $env:GITHUBHUB_DATABASE = "D:/data/GitHubHub/hub.db"
    dotnet ef database update --project src/GitHubHub.Infrastructure

已有数据库先备份再迁移。不要以 EnsureCreated 替代迁移。设计期上下文工厂不依赖 WPF。运行时数据目录覆盖使用 GITHUBHUB_DATA_HOME，设计期文件覆盖使用 GITHUBHUB_DATABASE，两者用途不同。

## 后续业务开发

搜索、详情和 Release 已实现，见 github-api.md。扩展业务时先定义 Application 用例与端口，再实现外部适配器。下载已实现，见 downloads.md；安装已支持独立明确确认后的受控交互执行，不能默认执行下载文件；详见 installations.md。

数据库模型测试使用真实 SQLite 内存库而非 EF InMemory，验证迁移重复应用、外键和唯一约束。测试实体为测试进程内数据，不写入用户数据库。

部署配置不跟用户数据混放。不记录凭据或响应正文。环境变量覆盖供便携开发和自动验证使用。生产环境有业务数据后，应补充备份、数据库版本兼容和迁移失败恢复策略。

执行 dotnet format GitHubHub.sln whitespace --no-restore 可统一源码格式。

## 联网测试

设置 GITHUBHUB_LIVE_TESTS=1 后运行 dotnet test 可执行真实 API 联通验证；默认跳过五项公网测试，本地 HTTP 测试仅使用回环地址。测试不会写入用户仓库数据库。联网测试会在独立临时目录实际下载小型 Release、ZIP、单文件并执行 Git 克隆，并在结束后清理。


## Windows 测试与退出

Tests 引用 App，仅用于 STA 下的真实 WPF 控件布局回归。只读进度和历史绑定须明确为 OneWay。下载页面通过 IUiDispatcher 接收后台快照；不要在后台线程直接修改 WPF 集合。应用关闭必须先 await IDownloadQueue.StopAsync，再释放服务。下载文件与 SQLite 无法组成跨系统事务，相关恢复边界见 downloads.md。


## 第二阶段 API 配置

部署配置 GitHub 节提供 ApiVersion、MaxConcurrency、TimeoutSeconds、CacheSeconds、MaxRetries、SearchSpacingMilliseconds。Token 不属于配置字段，只能通过安全凭据端口保存。新 API 端点须复用 GitHubApiTransport，不能另写直连 HttpClient 绕过限流和缓存。

执行全部测试会真实访问 Search/Repository/Release/Tags/Branches/Contents/README/Languages，并记录 HTTP 200/304 与分页路径。调试时可用 --filter Category!=Live 运行本地测试，避免消耗公网额度。凭据单测使用随机的 GitHubHub.Tests/ 目标，并在 finally 中删除，不触碰应用真实 Token。

第三阶段本地测试也需要 Git for Windows；使用本地真实仓库测试完整/浅克隆、Tag、取消和日志。磁盘/权限故障使用测试专用 I/O 端口注入，不改变系统磁盘和 ACL。详见 stage3-test-report.md。

第四阶段新增安装管理、原生 MSI/签名检查和安全 ZIP。IInstallationConfirmation 必须在 App 注册实际确认 UI，测试适配器不能用于产品。安装器启动后不强杀，退出生命周期等待 IInstallationManager.WaitForIdleAsync。安装报告与已提取便携候选的记录不能统称“已安装”。


## 第五阶段验证

默认离线回归：dotnet test GitHubHub.sln -c Release --filter "Category!=Live"。真实第五阶段验证：设置 GITHUBHUB_LIVE_TESTS=1 后使用 --filter "FullyQualifiedName~LiveProjectUpdateTests"。联网测试会真实下载小型 GitHub Release 和克隆公开仓库，使用私有临时目录，不运行第三方软件。生产 Git 后端禁止本地协议，原生 Git 单测显式开启仅测试选项。数据库迁移必须增量应用，不删除既有库。

发布使用 scripts/Package-Stage5.py，先发布到 artifacts/publish-stage5；不包含实际运行数据库、下载、备份及用户日志。
