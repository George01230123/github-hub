# 技术架构

依赖箭头表示项目引用：

    App → Application → Core
    App → Infrastructure → Application / Core
    Tests → App / Application / Infrastructure / Core

五个项目保留，生产依赖无循环。Tests 现为 net10.0-windows，引用 App 以执行真实 WPF 控件布局测试；此测试依赖不进入生产程序集。

Core 为无框架依赖的实体层。Application 定义端口、只读 API 模型、导航、用例和 ViewModel。Infrastructure 实现 SQLite、EF Core、用户路径、HttpClient、流式下载和会话文件锁。App 是组合根、XAML 资源、Dispatcher 与生命周期。View CodeBehind 仅执行 InitializeComponent 和 DataContext 注入。

INavigationService 管理十个路由。项目发现、仓库浏览、批量下载和 API 设置分别使用独立 ViewModel 与 UserControl，通过 DataTemplate 映射。剩余页面保留骨架。

GitHub API DTO 不进入 Application；页面读取 Catalog 记录。下载在 Application 的 DownloadQueueService 中调度，外部 I/O 通过专用接口隔离。IErrorReporter 隔离 Serilog。工作线程事件由 IUiDispatcher 转回 WPF Dispatcher；进度绑定为单向，只读快照不接收 View 回写。

IDatabaseInitializer 使用 DbContextFactory 创建短生命周期上下文；迁移与 SQLite 原生 I/O 在工作线程执行。数据库含 15 张业务表，EF 维护迁移历史与锁表。InitialCreate、DownloadQueueState、DiscoveryCenter、CompleteDownloadEngine 与 InstallationManagement 五个增量迁移共同描述当前模型。

部署配置与用户数据分离。运行数据默认位于 %LOCALAPPDATA%/GitHubHub，日志每日滚动保留 14 天。未处理 UI 异常只报告一次并退出；正常窗口关闭先暂停下载、保存状态，再退出。

详见 github-api.md 与 downloads.md。后续本地项目和安装业务应继续通过窄接口扩展，不向 Application 暴露 DbContext。

发现中心新增统一 GitHubApiClient 请求管线、受限 Markdown 模型、Windows 安全凭据端口和 DiscoveryLibrary。生产依赖方向保持不变；既有下载调度与文件传输实现保留。

第三阶段通过 DownloadTransferRouter 将 HTTP 与 Git Clone 分开执行，共享优先级队列。新增来源工厂、文件检查点与完成收据、本地 SHA256 复读、Windows Job Object 进程管理和有界日志。详见 downloads.md 与 stage3-test-report.md。

第四阶段新增 InstallationManager 和安装/本地库 ViewModel，通过 IInstallationConfirmation 隔离 WPF 确认，IPackageInspector/IArchiveExtractor/IInstallerExecutor/IInstallationStore/IInstallationWorkspace 隔离外部行为。Windows 原生签名/MSI、文件快照、实际进程和 SQLite 实现位于 Infrastructure。确认后的每次操作独立授权；View CodeBehind 无业务逻辑。详见 installations.md。


## 第五阶段增量

新增本地项目、版本证据与操作审计模型；Application 通过项目存储、Git、磁盘、桌面打开及确认接口协调业务，Infrastructure 执行实际 SQLite/Git/文件操作。调度器只检查 Release；源码应用、下载更新、安装、恢复与清理各有独立审计及确认。下载完成自动登记复用原事务，安装联动合并同项目记录。详细端口与安全边界见 [本地管理与更新](projects-updates.md)。
