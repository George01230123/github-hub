# GitHub Hub

当前版本为 Android v0.13.6 和 Windows v0.13.7。浏览公开仓库、查看发布附件、收藏、下载与版本检查均无需 AI。

## 下载与验收

- [Windows x64 单文件 EXE](https://github.com/George01230123/github-hub/releases/download/v0.13.7/GitHubHub-0.13.7-win-x64.exe) · [Windows v0.13.5 验收](docs/v0.13.5-windows-acceptance.md)
- [Android 8.0 及以上签名 APK](https://github.com/George01230123/github-hub/releases/download/v0.13.6/GitHubHub-0.13.6-universal.apk) · [Android 验收](docs/v0.13.6-android-acceptance.md)
- [Android 更新说明与 SHA-256](https://github.com/George01230123/github-hub/releases/tag/v0.13.6) · [Windows 下载与校验](https://github.com/George01230123/github-hub/releases/tag/v0.13.7)

Windows 单文件自带 .NET 10 桌面运行时，未签 Authenticode。Android 沿用 v0.12.0 的包名与签名，可覆盖升级。请核对下载文件和校验值。应用不会代替用户确认安装。

## 软件商店

Windows 内置 112 款第三方精选，提供独立作者栏目、每日联网目录、星标榜、下载榜、新发布榜和本地个性化推荐。更新前可勾选批量下载，或仅忽略指定版本。支持优先分类、首页置顶、已安装匹配、手动检查和可选启动更新提醒。摘要完整、架构匹配的 EXE 或 MSI 可选择下载并安装，复核后再确认。Android 内置 115 款第三方精选，联网后每天同步目录和榜单，支持本地个性化推荐、批量下载更新和按版本忽略提醒。作者项目独立展示。两端数据各自保存在本机。

在线搜索及版本信息依赖 GitHub。公开发布页在 API 限流时可作为部分功能的备用来源。并非所有仓库都会提供相应平台的安装包。第三方图标与预览归各项目权利人所有，[素材清单](docs/store-media.md)记录了来源。

## 历史版本与构建说明

程序会自动在临时缓存目录加载随包原生依赖；数据库、下载和备份仍存于用户数据目录。当前单文件版未做数字签名。

[单文件构建说明](docs/single-file.md) · [本机实际测试报告](docs/single-file-test-report.md)：289项本地测试通过，独立/默认缓存下共4次单EXE启动、数据库初始化与正常退出通过；干净Windows仍未实测。原 v0.10.0 分目录/MSI 交付仍保留在 [旧版 Release](https://github.com/George01230123/github-hub/releases/tag/v0.10.0)：

- **Setup.zip**：正式每用户 MSI、安装说明、干净 Windows/Sandbox 验收脚本和验证证据。
- **Portable-win-x64.zip**：解压后运行 `GitHubHub.App.exe`。
- **MSI**：Windows 10/11 x64 当前用户安装，开始菜单入口，支持系统卸载。

运行包自带 .NET 运行时，不需要预装开发 SDK 或 Windows Desktop Runtime。安装包目前未做 Authenticode 签名；摘要用于校验文件一致性，不认证发布者。

## 已实现

- 真实 GitHub 搜索、仓库详情、README、文件目录、Release、Tags 和 Branches。
- Release Assets、源码 ZIP、Git Clone、单文件下载；队列、暂停、取消、有限重试、检查点与摘要校验。
- 包识别、安全 ZIP 解压、逐次明确确认后的受控安装。
- 本地项目登记、管理、重新定位、真实 Git 信息及干净工作区快进。
- Release 更新检查、旧包/配置备份、便携新版本登记及有限回滚。
- 合集 CRUD、成员搜索排序、JSON 导入导出、Release 订阅与持久提醒。
- 本机工具版本与本地依赖元数据检测、多语言项目类型识别。

下载不等于执行，订阅不自动下载安装。未知可执行类型拒绝执行。更新、恢复和清理保护用户文件，不自动 reset、clean 或覆盖未提交修改。

## 原 v0.10.0 实际验证状态（保留历史记录）

- 最新全量本地回归：**286/286 通过**。
- 原验收轮次：6 个真实 GitHub 公网用例通过。
- 便携补跑：真实 `sharkdp/fd v10.5.1 → v10.5.2 → v10.5.1` 通过，包含备份恢复、包/配置/目录摘要和 SQLite 检查；未执行第三方程序。
- Release 编译 0 警告、0 错误；五项目依赖方向正确。
- MSI 在开发机实际安装、启动、核对随包运行时、关闭和卸载通过，用户数据保留。
- **干净 Windows 安装卸载尚未实测；系统安装器事务回滚、第三方程序运行兼容性未标为通过。**

[15 项验收报告](docs/acceptance-report.md) · [便携补跑报告](docs/portable-upgrade-rerun-report.md) · [JSON 实测证据](artifacts/acceptance-portable-upgrade-result.json) · [安装与干净系统验收](docs/installer-and-acceptance.md)

首次公网限流失败和额度恢复后的成功结果分开保留，不把不同轮次写成一次性全部通过。产品不内置假业务数据；测试材料只在测试项目使用。

## 从源码构建

需要 Windows、项目声明的 .NET SDK 10.0.401 或允许补丁；Git 功能需要 Git for Windows。

```powershell
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore GitHubHub.sln
dotnet build GitHubHub.sln -c Release
dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
& ./scripts/Verify-Architecture.ps1
dotnet run --project src/GitHubHub.App
```

真实公网测试按需开启，会消耗 GitHub 额度并传输真实文件：

```powershell
$env:GITHUBHUB_LIVE_TESTS = '1'
dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LivePortableUpgradeAcceptanceTests"
```

默认用户数据目录为 `%LOCALAPPDATA%/GitHubHub`。`GITHUBHUB_DATA_HOME` 可指定隔离运行目录。Token 保存在 Windows Credential Manager，不写入数据库、配置或日志。

## 架构与文档

`Core → Application → Infrastructure / App` 按既有依赖方向分层，保留五项目解决方案、七个迁移和既有用户数据。

[架构](docs/architecture.md) · [项目更新](docs/projects-updates.md) · [下载](docs/downloads.md) · [安装安全边界](docs/installations.md) · [合集订阅](docs/collections-subscriptions.md) · [环境检测](docs/environment-management.md) · [项目交接](PROJECT_HANDOFF.md)

历史阶段记录保留在 docs；其中旧版本数量和旧状态以最新验收报告为准。仓库只保留源码和选定验证证据，用户数据库、下载、备份、凭据、构建目录及完整运行数据不上传。
