# 第四阶段测试报告：安装管理

验证日期：2026-12-26（UTC）。Windows / .NET SDK 10.0.401 / WPF net10.0-windows。在原五项目增量开发，没有重建方案。

## 可核查结果

| 项目 | 结果 | 证据 |
|---|---|---|
| Release 编译 | 0 警告、0 错误 | [日志](../artifacts/stage4-build.log) |
| 本地测试 | 177 通过、0 失败、0 跳过；包含前三阶段回归 | [TRX](../artifacts/test-results/stage4-local.trx) |
| 第四阶段真实公网端到端 | 1 通过、0 失败、0 跳过 | [TRX](../artifacts/test-results/stage4-live.trx) |
| 架构 | 仍为 5 项目，引用方向正确、无循环；编译无重复类型/缺失依赖 | [日志](../artifacts/stage4-architecture.log) |
| 数据库 | 5 个迁移、15 张业务表；完整性 ok、无外键错误 | [结果](../artifacts/stage4-database-result.json) |
| 实际界面 | 已完成的真实 Release 校验文本被识别为 Unknown，“审阅并请求”禁用，没有执行 | [截图](../artifacts/screenshots/stage4-unknown-blocked.png) |

新增 47 项本地检查（含参数化用例），当前定义本地 177 项、公网 5 项。本轮仅额外运行安装阶段的 1 项公网测试；既有 4 项公网发现/下载测试本轮未重新消耗额度，不宣称本轮全部 182 项公网全绿。第三阶段公网限流历史保留于原报告。

验证 UI 数据库保留原 3 条真实下载和 3 条下载历史。UI 只做识别，没有插入示例安装记录；Installations / LocalProjects / ProjectVersions 保持实际空状态。便携联动结果在隔离端到端测试数据库验证，不注入产品演示数据。

## 真实 Release 端到端

2026-12-26T05:12:01Z 验证 GitHub sharkdp/fd 的真实 Release：

- 来源：[fd-v10.5.2-x86_64-pc-windows-msvc.zip](https://github.com/sharkdp/fd/releases/download/v10.5.2/fd-v10.5.2-x86_64-pc-windows-msvc.zip)
- 实际下载 1,564,536 字节，经过既有真实下载队列落盘。
- 包 SHA256：7EDAC75EF96B7E9A01EBB251A21EE86EA365A09ADCFB865F1EC3346A906153B6。
- 识别 PortableZip，14 个条目、4,302,867 字节展开量；通过中央目录、路径、CRC32 与摘要检查。
- 工作树清单 SHA256：51D8BDC6CF4DE7798D50DA6CA64C18A7D3E905E0945987C1EF8756CFF385101A。
- 安装/解压历史 1 条，本地项目 1 条，版本记录 v10.5.2；找到真实 fd.exe 并检查网络来源标记。
- **执行程序次数为 0**。只解压，不启动 fd.exe。测试确认端口显式授权本次隔离解压，以验证确认边界后的真实流程；它不是在用户界面自动代替用户批准安装。
- 测试结束清理独立临时数据。包、可执行文件和解压目录不放进交付压缩包。

样本来源只存在于测试；产品仍读取用户所选 Release 的实际 API 资源，不硬编码此版本或虚构结果。

## 本地覆盖

| 范围 | 检查 |
|---|---|
| 文件识别 | 扩展名不足以放行 EXE/MSI/脚本；普通 PE 禁止执行；Inno/NSIS 格式与签名条件必须同时满足。识别正例的签名适配器只在单元测试使用，生产注入 Windows 原生实现。 |
| Windows MSI | 用 Windows Installer API 生成仅含属性的测试数据库，真实只读解析名称/版本/厂商/ProductCode，确认前后字节相同、产品未安装。没有执行测试 MSI。 |
| Windows 签名 | 对系统现有 msiexec.exe 调用 WinVerifyTrust/签名者解析，不启动文件；缓存不能确认时允许报告未验证，不伪造签名通过。 |
| 明确确认 | 拒绝确认时零执行、零解压、零安装记录；未知文件即使测试确认端口允许也在确认前被拒绝。 |
| 确认后变化 | 确认回调中修改源包，快照摘要比对阻断；执行器还独立拒绝未知或变化的包。快照租约拒绝写入，保留 Zone.Identifier。 |
| 启动命令 | 通过记录型测试进程端口检查系统 msiexec、完整路径独立参数、交互界面、/norestart、没有 /quiet、没有 /qn；特殊字符和空格不进入命令解释器。进程端口测试不代表真的安装了软件。 |
| 结果真实性 | 0、3010、1602、1603 状态区分；成功退出但未系统验证时不创建假“已安装”项目。用户手动确认目录与系统验证分开记录。 |
| ZIP 路径 | 拒绝 ../、绝对路径、盘符、反斜杠穿越、ADS、设备名（含 COM¹/CONOUT$）、尾点/空格。 |
| ZIP 结构 | 拒绝重复/大小写冲突、文件目录冲突、符号链接；文件数、展开量、压缩比超限；伪造中央目录条目数量在 ZipArchive 分配前拒绝。 |
| ZIP 完整性 | 错误 CRC32、变化摘要不提交目录；正常逐字节解压、清单摘要、来源标记；拒绝覆盖已有目录；取消不提交目标。 |
| 项目联动 | 便携候选创建真实目录关联和版本；普通归档只记录解压；安装记录与项目版本事务提交，手动登记幂等受限；解压期间删除下载任务后仍保留安装历史和项目联动，外键置空。 |
| 意外退出 | Running 转 Interrupted，零重新执行、零虚构项目；同进程重新检查数据库不把活动操作误标为崩溃。 |
| WPF / DI | 新安装页、项目库页参与 STA 真实布局回归；组合根解析完整服务；实际安装页手工检查未知文件禁用状态。 |

所有测试夹具位于 Tests。生产中不注册测试确认器、测试签名、测试 MSI 元数据或记录型进程执行器。

## 未实际执行与限制

本轮**没有在此电脑安装/卸载任何第三方 MSI/EXE，没有自动点 UAC，也没有启动新下载的程序**。MSI/EXE 的生产交互执行代码已完成、编译并通过命令/确认/状态边界测试；不能把这些测试写成“第三方安装器已经实际安装成功”。真实外网验证覆盖到安全解压、记录和库联动。

缓存模式不能保证取得最新在线吊销状态；失败时 EXE 不放行。有效签名不等于无恶意行为。便携候选不等于兼容性或来源真实性认证。

只支持 MSI、通过签名的 Inno/NSIS EXE、非加密普通 ZIP；不解包 7z/RAR/ZIP64，不自动处理外部 CAB、不递归安装归档中的文件，不做静默安装、卸载、自动更新、强制回滚或重启。NTFS 来源标记写入失败会停止。进程意外退出不会强杀可能仍运行的安装器；中断记录必须由用户核实。

真实物理断电、恶意同权限进程竞态、OS UAC 交互和第三方供应商安装器全流程未覆盖，报告不作相应保证。解压/执行与 SQLite 不是跨系统原子事务；文件已提交但数据库未保存时显示 Interrupted，不自动再次执行。

## 复现

    dotnet build GitHubHub.sln -c Release
    dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
    powershell -File scripts/Verify-Architecture.ps1

单独执行第四阶段公网验证（真实下载、消耗 API 额度，仅解压）：

    $env:GITHUBHUB_LIVE_TESTS = "1"
    dotnet test GitHubHub.sln -c Release --filter "FullyQualifiedName~LiveInstallationTests"

使用方式、限额及设计见 [安装管理说明](installations.md)。交付包排除用户数据库、用户日志、第三方软件和安装快照。
