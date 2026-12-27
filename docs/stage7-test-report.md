# GitHub Hub 第七阶段测试报告

基线：0.9 / 环境管理。验证日期：2026-12-26。

## 已实现

在原有五项目架构内增加真实本机运行环境版本探测、本地项目依赖检测、状态与证据展示、取消/重试、目录选择和 JSON 快照导出。入口为“环境管理”。

支持 Git、.NET SDK/Runtime、Node.js、Python、Java、CMake、Docker CLI、PowerShell；读取 package.json、requirements.txt、global.json 和有界范围的 .csproj，并核对真实本地 node_modules、项目 .venv 的 dist-info，以及 .NET assets/默认 NuGet 缓存证据。

没有新增出厂假数据。产品使用真实文件与固定版本命令；测试替身只在测试项目使用。不会自动下载安装、修改 PATH、调用包恢复、执行仓库脚本、运行 MSBuild 或修复用户环境。

## 实际执行结果

| 检查 | 结果 | 原始证据 |
|---|---|---|
| Release 全解决方案编译 | **通过，0 警告、0 错误** | artifacts/stage7-build.log |
| 完整本地回归 Category!=Live | **281/281 通过，0 失败、0 跳过** | artifacts/test-results/stage7-local.trx、artifacts/stage7-local.log |
| 本阶段专项回归 | **37/37 通过**，已包含在 281 项内 | artifacts/test-results/stage7-focused.trx、artifacts/stage7-focused.log |
| 真实本机环境验证 | **2/2 通过**，已包含在上述计数内，不能重复相加 | artifacts/test-results/stage7-machine.trx、stage7-local.trx |
| 五项目架构 | **通过，方向正确，无循环** | artifacts/stage7-architecture.log |
| 历史库只读核验 | **数据保留、完整性 ok、无外键错误** | artifacts/stage7-database-result.json |
| Windows 发布 | **通过**，框架依赖运行包 | artifacts/stage7-publish.log |
| 打包脚本语法 | Python py_compile 通过 | scripts/Package-Stage7.py |

281 项包含原有 244 项与本阶段新增 37 项参数化测试实例。原 WPF 布局测试已增加 EnvironmentView，并检查 740×480 内容区域的布局。没有将之前阶段的可选公网测试计入本轮通过数；本阶段检测不依赖网络，没有额外联网安装或下载。

## 真实本机结果

实际快照 UTC：**2026-12-26T08:05:31.1813542+00:00**。系统：Microsoft Windows 10.0.26200，架构：X64。

| 工具 | 实际状态 | 实际版本 |
|---|---|---|
| Git | Detected | 2.55.0 |
| .NET SDK | Detected | 10.0.401 |
| .NET Runtime | Detected | Microsoft.AspNetCore.App 8.0.31; Microsoft.AspNetCore.App 10.0.12; Microsoft.NETCore.App 6.0.11; Microsoft.NETCore.App 8.0.31; Microsoft.NETCore.App 10.0.12; Microsoft.WindowsDesktop.App 6.0.11; Microsoft.WindowsDesktop.App 8.0.31; Microsoft.WindowsDesktop.App 10.0.12 |
| Node.js | Detected | 24.21.0 |
| Python | Missing | — |
| Java | Missing | — |
| CMake | Missing | — |
| Docker CLI | Missing | — |
| PowerShell | Detected | 7.7.0 |

Missing 仅表示本轮 PATH 和受支持标准安装目录未找到普通 EXE；不表示全盘未安装。不会为了让结果“全绿”而填入版本。WindowsApps 别名、shell 函数/脚本及未覆盖的自定义位置不执行。

对当前 GitHubHub 真实源码目录的只读分析获得 **19 条依赖证据**，其中 **16 条 Satisfied、3 条 Unknown**。Unknown 保留属性/导入等无法静态确定的情况；没有把“无法确定”改成成功。完整路径、版本、清单来源与状态见 [真实本机快照](../artifacts/stage7-machine-snapshot.json)。

真实进程验证还覆盖 .NET 输出上限、预取消与随后正常版本查询，使用实际 dotnet.exe。没有安装额外工具来改变本机检测结果。

## 新增回归覆盖

- 纯数字精确版本、比较符 AND、完整版本 ^/~ 的边界；不支持的裸主版本、通配、OR、预发布和外部声明保持 Unknown。
- 未找到工具不启动进程；退出码失败、不可识别输出、真实版本输出与取消分别处理。
- 固定命令、无 shell、无窗口、绝对 EXE、拒绝脚本/UNC/相对路径；不继承 Node/Python/Java/.NET 启动注入变量或凭据。
- Node 本地包、scope 包、缺失包、明确版本不符、包名路径穿越；Python 项目 .venv 名称归一化、版本比较、缺失包与不跟随外部需求行。
- SDK/共享 Runtime 的实际列表核对；未知 SDK 策略、MSBuild 条件、缺失或损坏还原清单不猜测。
- 损坏/重复字段 JSON、无效结构、XML DTD、超大文件、扫描文件/行数上限与取消。
- 实际 Windows 目录 junction 不被作为安装包证据追踪；路径从卷根向下检查，先拒绝父链接再访问子文件。
- 外部 Node/Python 依赖地址不执行，不把 URL 内凭据原样写入报告。
- ViewModel 审阅拒绝时零探测；完整检测后导出实际快照；取消/关闭等待探测结束，不发布部分结果。
- WPF 新页面加载与小窗口布局、既有组合根解析和旧功能回归。

## 数据与兼容性

按需环境快照仅保存在当前界面和用户显式导出的 JSON 中，未新增数据库实体/字段，因此本阶段**不需要新增迁移**。现有七个迁移、模型快照与启动升级流程保留；基础测试验证无待生成模型变更。

使用现有只读核验脚本，对原第五阶段历史验证库与第六阶段升级副本再逐表比较，原有字段值保持一致；副本仍为 **7 迁移 / 17 张业务表**，3 下载、3 下载历史、3 本地项目及收藏/搜索/审计记录保留。此次没有改写默认用户库或上述历史验证库。运行包和源码包排除数据库、下载、备份、运行日志及运行数据目录。

## 边界与未验证项目

- “证据满足”只针对受支持的一行静态条件，不保证项目完整可运行、包文件完整、平台兼容或构建成功。
- Node 不运行 npm/pnpm/yarn/Corepack，不检查全局包或解析锁文件；Python 仅支持根 requirements.txt 与本项目 .venv 的 Windows 布局，不解析完整 PEP 440、Conda、pyproject.toml；Java 等本阶段仅做工具版本探测，不解析 Maven/Gradle。
- .NET 不模拟 MSBuild、SDK/runtime roll-forward、工作负载、中央包版本、复杂 NuGet 范围或自定义缓存。输入复杂时明确 Unknown。
- 每条版本命令 5 秒上限，stdout/stderr 合计 65536 字符。清单、目录数、深度和结果数均有上限，达到上限展示不完整/无效原因。
- 本轮未手工点击真实路径审阅、文件夹选择和导出覆盖对话框；适配已编译，命令/审阅拒绝/导出数据路径有自动化测试。未用人为挂起的真实工具验证 5 秒超时场景；真实输出超限与预取消路径已验证。
- WPF 布局测试不替代全部人工键盘、屏幕阅读器和不同 DPI 验收。没有声称这是执行沙箱或可以抵御同等权限进程的并发路径替换。

## 复现

在源码包 GitHubHub 目录，使用 Windows 与项目声明的 .NET SDK 执行：

```powershell
dotnet restore GitHubHub.sln
dotnet build GitHubHub.sln -c Release
dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
& ./scripts/Verify-Architecture.ps1
```

真实本机测试为 Category=Machine；只验证受支持路径中实际发现的本机工具，不访问网络。可单独运行并保存证据：

```powershell
$env:GITHUBHUB_ENV_EVIDENCE_DIRECTORY = Join-Path $PWD 'artifacts'
dotnet test GitHubHub.sln -c Release --filter "Category=Machine"
```

功能说明见 [环境管理说明](environment-management.md)。运行包解压后启动 GitHubHub.App.exe，依赖 .NET 10 Windows Desktop Runtime。
