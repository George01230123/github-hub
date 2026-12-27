# GitHub Hub 第三阶段测试报告

验证日期：2026-12-25。环境：Windows，.NET SDK 10.0.401，.NET/WPF 10.0.12，Git for Windows 2.55.0。

## 结论与原始证据

- 最终 Release 编译成功：0 警告、0 错误。[编译日志](../artifacts/stage3-build.log)
- 最终本地测试：130 通过、0 失败、0 跳过。[TRX](../artifacts/test-results/stage3-local-final.trx)
- 较早完整外网轮次：129 通过、0 失败、0 跳过（当时本地 125 + 公网 4）。四类下载均经过真实 GitHub 验证。[TRX](../artifacts/test-results/stage3-live-verified.trx)
- 后续完整复验：130 项中 129 通过、1 失败。唯一失败为既有发现中心的公网搜索/分页测试，GitHub 返回匿名搜索限流 403；客户端显示重置时间并停止。该轮 Release、ZIP、单文件、Git Clone 实际下载测试通过。没有通过换身份、额外 Token、绕过权限或持续请求来消除该失败。[含限流记录的 TRX](../artifacts/test-results/stage3-final.trx)
- 之后补充 3 项本地边界测试及 1 项仓库名称大小写去重测试，当前定义共 134 项（130 本地 + 4 公网）；未将搜索限流记录改为通过或跳过。不能宣称最终 134 项公网全绿。
- 五项目引用方向正常，无循环；C# 编译未发现重复完整类型声明或缺失依赖。[架构检查](../artifacts/stage3-architecture.log)
- SQLite 增量升级：4 个迁移、14 张业务表，integrity_check=ok，foreign_key_check 无错误；旧下载 2 条及历史 2 条保留，界面实际新增 ZIP 下载和历史各 1 条。旧记录摘要保留为空，没有伪造补验。[数据库结果](../artifacts/stage3-database-result.json)

## 真实 GitHub 下载验证

使用测试隔离目录、匿名凭据适配器，不读取用户 Token。测试中的本地临时产物在完成后清理，不作为产品假数据。真实来源：

| 类型 | 来源/校验 |
|---|---|
| Release Asset | PowerShell/PowerShell 当前真实 Release 的 hashes.sha256，限制选择不超过 64 KiB 的文本校验列表；实际大小与 API 元数据一致，历史落库。可用 asset.digest 时进行 SHA256 比对。 |
| ZIP | octocat/Hello-World 默认 master，解析到提交 7fd1a60b01f91b314f59955a4e4d4e80d8edf11d；实际 zipball 文件打开成功，包含 README。此次为 387 字节。 |
| 单文件 | 同提交的 README；13 字节，与克隆后的 README 逐字节一致。 |
| Git Clone | 同仓库同提交，深度 1，实际 git.exe 执行，HEAD 检查和 fsck 通过，存在 .git/shallow；对象落盘统计 322 字节。 |

ZIP 和单文件的请求来自真实 API 提交解析，不使用本地列表冒充 GitHub。上述固定 SHA 是本轮验证结果，产品在每次来源解析时读取真实分支/Tag，不硬编码这些样本。Git SHA256 为工作树清单值，不等同文件 SHA256。

另通过实际桌面窗口输入 octocat/Hello-World、验证来源、加入暂停队列并恢复，下载 387 字节 ZIP，显示真实摘要与“未验证来源真实性”；保存完整文件、完成收据及历史。截图没有改写下载状态或进度：

- [来源表单](../artifacts/screenshots/stage3-source-form.png)
- [下载详情与本地哈希](../artifacts/screenshots/stage3-download-details.png)

GitHub ZIP 端点初次实测返回 415，修正为其要求的 API JSON Accept 后重新验证成功；此问题未隐藏为 UI 演示。

## 故障与行为覆盖

| 场景 | 验证方式与结果 |
|---|---|
| 暂停/续传 | 回环 HTTP 实际慢速发送 512 KiB；取消后检查真实前缀，再验证 Range/If-Range 和最终逐字节一致。 |
| 拒绝 Range | 200 忽略 Range 会截断重下；416 完整 GET；缺少验证器或服务器能力不续传。错误 Content-Range/变化 ETag 不拼接。 |
| 文件损坏 | 修改同长度临时文件，检查点 SHA256 不符后完整重下；预期 SHA256 不符不提交；注入写入损坏后磁盘复读摘要发现错误。 |
| 网络断开/超时 | 真正回环连接 Abort、响应头延迟、流读取闲置；均有限超时并保留可检查的临时文件，未产生完整文件。 |
| 403/404/429/5xx | 可控 HTTP 响应验证权限错误不重试、限流重置时间与 Retry-After、瞬时 5xx 有限重试。超长等待不提前请求。 |
| 重定向 | 可控 HTTP handler 检查 API 授权头存在、转到 GitHub 资源域名后授权头不存在；恶意域名、降级 HTTP、带用户信息 URL 被拒绝。公网实际经过 GitHub CDN。 |
| 空间与权限不足 | 可注入文件 I/O 端口分别制造预检空间不足、写入磁盘满、UnauthorizedAccessException；断言不提交完整文件。未填满真实系统盘或更改系统目录 ACL。 |
| 重复/覆盖 | 同来源同目录防重复；同名资源自动分配不同目标；预留所有临时/侧车路径；存在完整目标时拒绝覆盖。 |
| 优先级/并发 | 暂停批量入队后按优先级启动；取消等待任务不执行。实际 4 路 HTTP 文件任务在上限 2 下运行，服务器同时传输峰值为 2，全部字节匹配。 |
| 重试/取消 | 瞬时错误最多 3 次尝试（初始 + 2 次重试），非瞬时错误 1 次；退避期间可取消和暂停；手动重试保留历史。 |
| 删除/历史 | 删除任务保留完整文件和历史，历史外键置空；完成状态和历史同事务。 |
| 程序重启 | SQLite 重建队列对象，启动默认暂停、不得自动联网；校验真实断点。模拟原子重命名两侧的中断窗口，完成收据重新验证并补记历史。实际桌面启动也验证旧数据库的 4 个迁移与历史保留。 |
| Git branch/tag/full/shallow | 本地真实 Git 仓库创建提交、分支及 Tag，执行完整/深度 1 克隆；检查 HEAD、shallow 标记、fsck、清单及日志。 |
| Git 取消 | 本地真实 Git 克隆 24 MiB 随机二进制测试文件时取消，断言日志中所属进程已退出、目标未发布；清理后真实重新克隆成功。 |
| Git 错误与清理 | 预期提交不符不提交；非所属临时目录拒绝删除；生产执行器拒绝 file:// 仓库；本地测试专用开关不进入生产配置。 |
| 空文件 | 不匹配的零长度 Ready 收据不能直接发布；必须重新真实请求及计算正确空文件摘要。 |
| WPF | STA 下实例化实际下载控件、只读进度和历史并布局；人工检查实际窗口并修正下拉框文字对比度。 |

测试数据和故障注入只存在于 Tests；生产默认注入真实网络、文件、数据库、Git 实现。没有模拟下载路径或按定时器增长的假进度条。

## 明确边界

Git 暂停后恢复重新克隆，不续用未完成 Git 仓库；Git 对象落盘速度不等同网络吞吐，未知总长不计算百分比和 ETA。完整克隆不递归子模块/LFS 内容；Git 单进程硬超时 10 分钟。SHA256 不替代发布者签名认证。

未使用真实私有仓库/用户 Token 做外网测试；权限和凭据隔离通过可控响应及既有 Windows 凭据存储测试验证。未真实断电、强制关闭操作系统或改变真实磁盘 ACL；中断恢复通过持久化检查点与重启队列覆盖，不能宣称已经进行物理断电测试。Job Object 的父进程意外退出语义用于关闭 Git 子进程，实际取消测试验证了进程退出。

## 复现命令

    dotnet build GitHubHub.sln -c Release
    dotnet test GitHubHub.sln -c Release --filter "Category!=Live"
    powershell -File scripts/Verify-Architecture.ps1

需要公网验证时启用（消耗匿名额度；限流时等待服务器重置后再由用户执行）：

    $env:GITHUBHUB_LIVE_TESTS = "1"
    dotnet test GitHubHub.sln -c Release --filter "Category=Live"

本地测试需要 Windows、Git for Windows 和 Windows Desktop Runtime。验证用 runtime-data 不包含在源码/程序压缩包中；截图与只读结果文件仅为本次验收证据。
