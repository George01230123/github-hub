# 第四阶段：软件安装管理（0.6）

## 使用流程

1. 在仓库 Release 中选择资源并完成真实下载。安装页仅列出 DownloadTasks 中已完成、类型为 ReleaseAsset 的 GitHub Release 文件；源码 ZIP、Clone、单文件下载不冒充软件安装包。
2. 打开“软件安装”，刷新资源并选择文件，点击“识别并检查包”。校验真实文件 SHA256，存在下载完成时摘要时必须匹配；不使用扩展名直接认定可执行。
3. ZIP 显示文件数量、声明展开大小和便携候选信息。选择尚不存在的新目标目录，父目录必须存在。默认 applications 父目录位于用户数据根目录，启动时创建。
4. 点击“审阅并请求本次操作”。确认窗口展示完整来源、文件路径、SHA256、发布者/声明厂商、签名状态和实际动作。必须主动勾选确认并点击确认按钮，每次操作单独授权；关闭、取消、不勾选都不会执行。
5. ZIP 安全解压，不运行其中任何程序。MSI 或受支持签名 EXE 打开其交互安装界面，不使用静默参数或自动 runas，不替用户处理系统 UAC。
6. 查看安装/解压历史和本地项目库。MSI 的产品安装状态经 Windows Installer 查询；其他安装器退出 0 不等于已安装。必要时用户在系统中确认后，输入真实目录并明确登记，记录标注为用户确认。

## 支持的识别范围

- MSI：通过 Windows Installer 只读数据库 API 提取 ProductName、ProductVersion、Manufacturer、ProductCode。未签名 MSI 会明确提示；MSI 可包含任意自定义操作，仍须逐次确认。Manufacturer 是声明属性，不是已认证身份。
- EXE：验证 PE 结构，并在 PE 数据之外查找 Inno Setup / NSIS 安装器标记；还必须通过 Windows Authenticode 验证。不能识别的 EXE、签名无效或吊销状态未知的 EXE 禁止执行，不提供强行绕过入口。识别标记和有效签名都不表示软件无恶意行为。
- ZIP：检查归档结构、数量和路径。有 PE EXE 时仅标为“便携候选”；不能保证无需依赖或兼容此系统。普通 ZIP 可以解压，但不会自动登记成软件。
- 不支持的格式（包括 7z、RAR、MSIX、脚本、裸便携 EXE 和其他安装器框架）只读提示，绝不调用系统默认打开来尝试执行。ZIP64、多卷、加密 ZIP 不在本版本支持范围。

签名通过 WinVerifyTrust 和已验证签名者证书读取；使用本机缓存的证书/吊销信息，不在后台无限联网查询。缓存不足或无法确定时不放行 EXE。SHA256 只绑定选定文件，不能替代发布者身份或恶意软件检测。

## 解压限制

在 ZipArchive 创建条目对象前，验证 EOCD/中央目录计数、边界及结构，避免伪造数量导致无限分配。最多 10000 条目，源文件/展开总长上限 2 GiB，单条目最大压缩比 1000，中央目录最大 32 MiB；可以通过 DI 的 ArchivePolicy 收紧。

拒绝绝对路径、../、反斜杠穿越、ADS、Windows 设备名（含 COM¹ 等）、尾随空格/点、控制/格式字符、大小写重复、文件/目录冲突、符号链接、设备及重解析点。写入时检查路径必须在隔离临时目录内，实际读出长度不能超过声明值或资源上限。

.NET 10 读取 ZIP 不自动检查 CRC32，因此逐条目显式计算并与归档字段比对，再计算磁盘文件 SHA256 清单。全部完成后同父目录原子移动到新目录，不覆盖已有文件。失败/取消清理本次生成的临时目录，完整目标不被删除。保留 Zone.Identifier=3 网络来源标记，不能写入标记时失败而非静默解除来源保护。目标需要支持 NTFS 数据流；不自动解压嵌套归档。

没有对恶意同权限本地进程提供沙箱保证；用户应选择自己控制、非共享写入的父目录。拒绝链接检查不等同操作系统级安全沙箱。

## 执行与持久化

确认后把所选包复制到唯一 staging 目录，重新比对摘要和签名，保持不可写/不可删除的文件读取租约，执行隔离副本。执行器自身也再次拒绝未知/变化的包。MSI 使用系统 msiexec.exe /i、/norestart 和有界位置的安装日志，不自动下载外部 CAB、不传用户自由命令行。

先提交 Running 意图记录，再开始外部操作。安装器启动后不强杀事务进程；取消按钮对检查/解压有效，对已启动安装器应在供应商界面取消。正常关闭主窗口会异步等待已授权操作结束，界面仍可响应。异常退出后 Running 记录转 Interrupted，不能宣称成功、自动重跑、自动删除不确定目标或按旧 PID 杀进程。

Installed、退出码、需要重启、用户登记和解压结果分别记录：
- ZIP：Extracted；PE 候选登记到 LocalProjects 和 ProjectVersions，明确只是解压候选。
- MSI：仅当成功退出（0/3010）且 Windows Installer 产品状态为已安装，记录 VerifiedInstalled / RebootRequired。存在真实 InstallLocation 才自动关联目录；没有目录可由用户明确登记。不会自动重启。
- EXE 或未系统验证的 MSI：InstallerFinished；等待用户核实实际目录。非成功退出/取消不创建本地项目。
- 用户确认目录：UserRegistered，明确区分于系统验证；保留原 MSI 产品验证状态时，仍标明目录是用户确认的。

InstallationManagement 为第 5 个增量迁移，新增 Installations，现为 15 张业务表。Installations 关联可选 DownloadTask 与 LocalProject；删除下载任务不丢安装历史。项目和版本联动与安装记录更新在一个 SQLite 事务中提交。已有仓库存在时关联 RepositoryId；没有真实仓库 ID 时保留空值，不虚构仓库。ZIP 版本优先用真实 Release 标签；MSI/EXE 使用实际包元数据。ProjectVersions 的 InstalledAtUtc 对便携包表示本地解压登记时间，不表示操作系统完成安装。

安装文件、日志和默认软件目录仍在用户数据根目录；部署配置与用户数据分离。源码/程序包不包含验证数据库、第三方下载文件、解压软件或用户日志。

## 分层

Core：Installation、PackageKind、InstallationStatus。Application：InstallationManager、只读检查模型、确认/检查/解压/执行/工作区/数据库接口和页面 ViewModel。Infrastructure：安全 ZIP、Windows MSI/签名 API、执行器、进程适配器、文件工作区、EF 存储。App：确认 UI、导航映射与退出等待。View CodeBehind 仅 InitializeComponent，无业务逻辑。

## 官方依据

[MSI 只读数据库 API](https://learn.microsoft.com/windows/win32/api/msiquery/nf-msiquery-msiopendatabasew) · [WinVerifyTrust](https://learn.microsoft.com/windows/win32/api/wintrust/nf-wintrust-winverifytrust) · [缓存签名检查](https://learn.microsoft.com/windows/win32/api/wintrust/ns-wintrust-wintrust_data) · [MSI 命令行](https://learn.microsoft.com/windows/win32/msi/standard-installer-command-line-options) · [.NET ZIP 安全建议及 CRC32 版本区别](https://learn.microsoft.com/dotnet/standard/io/zip-tar-best-practices)

测试范围和未执行项见 [第四阶段测试报告](stage4-test-report.md)。
