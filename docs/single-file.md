# Windows 单文件 EXE（0.10.1）

单文件自包含发布：下载一个 EXE 即可运行，不需要手动解压、旁边的 DLL、appsettings.json 或预装 .NET Desktop Runtime。目标为 Windows 10/11 x64。

默认配置作为程序集资源内置；普通目录安装仍可由旁边的 appsettings.json 覆盖。存在但损坏的外部配置仍明确失败，不静默忽略。Token 和用户数据仍在既有安全凭据/用户数据位置，不嵌入 EXE。

原生 WPF/SQLite 依赖由 .NET 自动释放到缓存目录，默认位于用户临时目录；此缓存行为不需要用户手动解压。程序仍把数据库、下载、备份、日志放在用户数据目录，不在 EXE 旁写配置或 DLL。

构建：

```powershell
.\scripts\Publish-SingleFile.ps1 -OutputDirectory C:\GitHubHubBuild
```

验证（会启动本项目构建的应用，两次分别验证首次与重复启动；使用隔离用户数据）：

```powershell
.\scripts\Test-SingleFile.ps1 -Executable C:\GitHubHubBuild\GitHubHub-0.10.1-win-x64.exe -EvidenceDirectory C:\GitHubHubEvidence
.\scripts\Test-SingleFile.ps1 -Executable C:\GitHubHubBuild\GitHubHub-0.10.1-win-x64.exe -EvidenceDirectory C:\GitHubHubDefaultCacheEvidence -UseDefaultBundleCache
```

脚本只在临时探测目录复制一个 EXE，以空目录作为工作目录，禁用有效全局 DOTNET_ROOT，核对实际窗口、初始化日志、SQLite/WPF 原生依赖加载、静态 singlefilehost 导出或缓存 CoreCLR、正常退出；原有用户库不修改。失败会记录失败，不写成通过。

这是单文件分发测试，不等于干净 Windows 虚拟机验收，不扩展系统安装器事务回滚能力。旧 v0.10.0 MSI/便携 ZIP 的历史验证记录不冒充为 v0.10.1 的验证。

官方依据：[.NET 单文件部署](https://learn.microsoft.com/dotnet/core/deploying/single-file/)；[静态 singlefilehost 实现](https://github.com/dotnet/runtime/blob/main/src/native/corehost/apphost/static/CMakeLists.txt)。
