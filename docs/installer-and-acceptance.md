# GitHub Hub 0.10.0 Windows 安装与验收

## 安装和卸载

双击 GitHubHub-0.10.0-win-x64.msi 安装。支持 Windows 10/11 x64、当前用户安装，默认位于 `%LOCALAPPDATA%/Programs/GitHubHub`，添加开始菜单快捷方式。不需要预装 .NET SDK 或 Windows Desktop Runtime；运行时已随包携带。不修改 PATH、不设开机启动、不自动运行项目或第三方安装器。

卸载可在 Windows“设置 → 应用 → 已安装的应用”选择 GitHub Hub，或执行 `msiexec /x {29F7FD18-07CC-5495-A914-41A1D717E5E8}`。卸载移除应用文件、快捷方式和自己的安装登记，保留 `%LOCALAPPDATA%/GitHubHub` 中的数据库、下载、备份及日志。需要删除数据时请自行审阅，不会自动清空。

本安装包未做 Authenticode 签名。installer-manifest.json 中的 SHA256 用于核对文件一致性，不认证发布者。安装前可核对源码和摘要。

## 当前验证状态

真实便携升级/回滚补跑于 2026-12-26T12:33:09.4382302+00:00 通过，含备份恢复、摘要和 SQLite 检查；详见便携补跑报告。此结果不代替干净 Windows 或系统安装器事务回滚测试。

已在开发机上真实安装、显示主窗口、检查随包 coreclr.dll、正常关闭和卸载，安装/卸载退出码均为 0，应用目录/快捷方式/安装登记移除，测试用户数据保留。开发机不是干净 Windows，不能替代下述验收。

## 在干净 Windows 虚拟机验收

使用新建的 Windows 10/11 x64 虚拟机，复制本目录。在64位 Windows PowerShell中执行以下命令；ExecutionPolicy Bypass 只用于这一次已审阅脚本的进程，不修改系统策略：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Test-CleanWindows.ps1 -Msi .\GitHubHub-0.10.0-win-x64.msi -Manifest .\installer-manifest.json -EvidenceDirectory C:\GitHubHubAcceptanceEvidence -Execute -RequireCleanMachine
```

脚本先核对 MSI 摘要、固定 ProductCode 和当前用户作用域，再要求没有既有安装目录、既有 GitHub Hub 用户数据和全局 Desktop Runtime。此检查不证明整台系统来源，仍需使用实际新建的干净虚拟机。

`-Execute` 会实际安装此包、启动并关闭应用、卸载并检查数据保留；不带该开关仅做预检查。脚本拒绝覆盖既有安装路径。结果、安装和卸载日志保存在 EvidenceDirectory；passed=true 才表示该次流程通过。已创建的数据保留，不自动清理。

## 使用 Windows Sandbox

本机如果已启用 Windows Sandbox，可先生成配置；脚本不会启用功能或要求重启：

```powershell
.\New-SandboxConfig.ps1 -PackageDirectory $PWD -EvidenceDirectory C:\GitHubHubSandboxEvidence
```

双击生成的 GitHubHub-CleanWindows.wsb。配置关闭网络、剪贴板和 vGPU，把安装包目录只读映射，把证据目录单独映射为可写，在新 Sandbox 中自动运行干净系统验收。等待宿主证据目录出现 latest-result.json 并核对 passed、窗口启动、随包运行时、卸载和数据保留结果，再关闭 Sandbox。

本次用户没有可用 Sandbox/干净虚拟机，因此这一项保留为待验证，没有伪造结果。目录移动后请重新生成 .wsb，避免旧的绝对宿主路径失效。

## 重建 MSI

源码保留五项目解决方案，安装包通过独立脚本构建，不新增第六个业务项目。使用 .NET SDK 自包含发布，再使用 Python 与固定 WiX 5.0.2：

```powershell
dotnet tool install wix --tool-path ./work/wix5 --version 5.0.2
dotnet publish src/GitHubHub.App/GitHubHub.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish-acceptance
python scripts/Build-Installer.py --wix ./work/wix5/wix.exe --output ./artifacts/installer-output
```

WiX 构建工具：[WiX 5.0.2 包](https://www.nuget.org/packages/wix/5.0.2)。每用户安装作用域：[WiX PackageScope](https://docs.firegiant.com/wix/schema/wxs/packagescopetype/)。
