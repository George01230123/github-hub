# GitHub Hub 0.10.1 单文件 EXE 验证

**已生成一个可单独分发的 Windows x64 EXE，不需要用户手动解压，也不需要旁边的配置/DLL 或另装 .NET。**

文件：`GitHubHub-0.10.1-win-x64.exe`；大小：69,382,002 字节（约 66.2 MiB）。

SHA256：`6337e98874eb1ca7ae88221f3040b6f1bd93f0fb00a92646ff7d2f9d502e5947`

构建源码提交：`e2a41f966b524e377cb269024b922849b018325f`。该提交之后的报告提交不修改运行代码。v0.10.0 的 MSI 和目录版交付保留不变，最新单文件使用独立 v0.10.1。

## 实际执行

- 全量本地回归 **289/289 通过**，包含 3 项新增配置测试：无外部配置使用内置默认值、原外部配置可覆盖、损坏外部配置明确失败。
- 自包含、单文件、原生依赖包含、压缩、禁用裁剪的发布配置产生且只产生一个 EXE；默认配置嵌入程序集资源。
- 使用 Windows 系统自带的 64 位 Windows PowerShell，通过 shell-open 启动，行为对应文件资源管理器的打开动作；没有声称人工鼠标逐次双击。
- 在包含中文与空格的临时路径只放一个 EXE，从空工作目录运行，禁用有效全局 DOTNET_ROOT。
- 独立原生缓存和系统默认临时缓存分别验证首次与重复启动，共 **4 次实际启动**，均显示 GitHub Hub 主窗口、完成初始化并以退出码0正常关闭。
- 核对 SQLite 和 WPF 原生模块来自随包缓存；现代 singlefilehost 静态链接 CoreCLR，因此核对主 EXE 的 DotNetRuntimeInfo 导出，而不是错误地要求单独的 coreclr.dll。
- 两套实际数据库均应用7个迁移，完整性 ok、无外键错误；仓库、下载、安装、本地项目、订阅和合集初始记录均为0，无预置假数据。原用户库未修改。

## 边界

运行时会自动在临时缓存目录释放少量原生依赖；这是 .NET 单文件运行方式，不要求用户手动解压。程序数据库、下载、备份和日志仍位于用户数据目录。

当前文件未做 Authenticode 签名（NotSigned）。本次没有干净 Windows VM/Sandbox、所有硬件/DPI、所有网络服务或第三方项目的完整兼容性实测，不能据此把这些项目标成通过。既有 v0.10.0 公网和 MSI 记录保留为历史结果，没有本次重复运行的声明。

原有 MSI 探针曾因要求 coreclr.dll 而失败；该假设不适用于静态 singlefilehost。最终探针改为验证实际 EXE 的运行时导出，并继续严格检查随包原生依赖、数据库和正常退出；不是忽略失败。最终通过的结构化证据见 [单文件启动证据](../artifacts/singlefile-verified-smoke.json)。

## 复现

```powershell
.\scripts\Publish-SingleFile.ps1 -OutputDirectory C:\GitHubHubBuild
.\scripts\Test-SingleFile.ps1 -Executable C:\GitHubHubBuild\GitHubHub-0.10.1-win-x64.exe -EvidenceDirectory C:\GitHubHubEvidence
.\scripts\Test-SingleFile.ps1 -Executable C:\GitHubHubBuild\GitHubHub-0.10.1-win-x64.exe -EvidenceDirectory C:\GitHubHubDefaultEvidence -UseDefaultBundleCache
```

[单文件部署与缓存语义](https://learn.microsoft.com/dotnet/core/deploying/single-file/) · [静态 singlefilehost 原理](https://github.com/dotnet/runtime/blob/main/src/native/corehost/apphost/static/CMakeLists.txt)
