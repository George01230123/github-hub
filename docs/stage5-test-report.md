# 第五阶段测试报告

验证日期：2026-12-26。基于既有工程增量实现，没有重建解决方案或注入产品演示数据。

| 验证项 | 实际结果 | 证据 |
|---|---|---|
| Release 编译 | 0 警告、0 错误 | [日志](../artifacts/stage5-build.log) |
| 本地测试 | 216 通过、0 失败、0 跳过 | [TRX](../artifacts/test-results/stage5-local.trx) |
| 本阶段真实公网 | 2 通过、0 失败、0 跳过 | [TRX](../artifacts/test-results/stage5-live.trx) |
| 架构 | 五项目，依赖方向正确，无循环 | [日志](../artifacts/stage5-architecture.log) |
| 数据库 | 6 个迁移、16 张业务表，integrity ok、外键无错误 | [结果](../artifacts/stage5-database-result.json) |
| 实际窗口 | 真实下载登记与真实 Release 检查 | [项目库](../artifacts/screenshots/stage5-library-live.png)、[更新中心](../artifacts/screenshots/stage5-updates-live.png) |

原 177 项本地检查均回归；新增 39 项参数化/独立检查。当前定义 216 项本地和 7 项可选公网测试，本轮仅执行本阶段 2 项公网，不宣称全部 223 项均已执行。

## 新增本地覆盖

- 版本比较 16 项：数字、缺省段、预发布、构建元数据、不合法/未知标签，不猜测排序。
- 原生 Git 7 项：真实本地远程 Fetch、快进、旧引用保留和旧提交导出；已修改/未跟踪文件、隐藏工作区标记、本地领先提交、执行前引用变化、不安全配置。测试不向 GitHub Push。
- 项目库 8 项：实际完成文件登记、不登记不存在的完成记录、元数据筛选、记录删除抑制、二次确认拒绝、隔离移动、缺失路径/哈希错配/重复路径/数据库问题、备份损坏与越界、已安装项目文件清理拒绝（部分场景组合于同一测试）。
- 更新服务 5 项：真实备份文件与测试 API/安装失败端口组合，检查/忽略/未知、配置备份失败阻止入队、安装失败保留旧登记并恢复配置到新目录、失败重试保留审计、调度只检查、便携新版本登记及旧目录回滚。
- latest API 客户端 3 项：请求路由/版本/UA、404 与异常 Release 响应。
- 既有组成根、数据库模型与 WPF STA 布局测试覆盖新增注册、迁移和页面。

失败端口和本地 ZIP 测试材料只存在测试工程。隔离移动、Git 修改和备份恢复使用测试私有临时目录，不操作用户项目或系统安装。

## 真实 GitHub 验证

2026-12-26 05:53 UTC，匿名官方 API 返回 sharkdp/fd latest 为 v10.5.2，旧正式 Release 为 v10.5.1。真实下载旧 Windows ZIP 1,564,314 字节，SHA256 E52306A600E60B7BA92019C81DC753E6EA6665379D005867D38215FFD14CF5C2；更新准备备份旧包后，真实下载 v10.5.2 ZIP 1,564,536 字节，SHA256 7EDAC75EF96B7E9A01EBB251A21EE86EA365A09ADCFB865F1EC3346A906153B6。结果 ReadyToInstall，旧文件字节/摘要及登记版本保持，执行安装器次数为 0。SHA 为实际本地计算值，是否官方摘要匹配由下载记录独立表达，不将本地哈希当来源认证。

真实克隆并 Fetch https://github.com/octocat/Hello-World.git；master 的实际 HEAD 与 tracking 均为 7fd1a60b01f91b314f59955a4e4d4e80d8edf11d，工作区保持干净，README 未改变。使用生产 GitHub HTTPS 限制，不启用测试本地协议。

另在实际 WPF 更新中心手动检查既有 hashes (1).sha256 下载，官方返回 PowerShell v7.7.1，对比登记 v7.6.11，审计为 UpdateAvailable，界面明确提示仅为已下载版本，不表示已安装。未点击安装或清理。

## 数据保留及边界

验证运行库原 3 下载、3 历史均保留，自动登记 3 个真实项目；新增 1 条实际检查审计。安装记录及项目安装版本记录仍为 0，没有虚构已安装软件。运行数据库与真实下载不进入交付包。

未执行第三方安装器、系统卸载或系统级回滚。安装失败是单元测试注入，不宣称实测某厂商安装器失败。终端和 VS Code 启动实现已编译，未在本轮 UI 验证中启动。定时检查为应用内调度，不是 Windows 后台服务。Git 操作保守拒绝脏工作区及不支持的仓库布局。完整边界见 [操作说明](projects-updates.md)。

参考官方语义：[latest Release](https://docs.github.com/en/rest/releases/releases)、[git fetch](https://git-scm.com/docs/git-fetch)、[git merge 快进策略](https://git-scm.com/docs/git-merge)。
