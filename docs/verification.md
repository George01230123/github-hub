# 第二阶段：GitHub API 与项目发现中心验收

在现有 GitHub Hub 上增量实现，保留原有五项目、导航、数据库、日志和批量下载。验证环境 Windows x64、.NET SDK 10.0.401、.NET/WPF runtime 10.0.12。

## 构建和回归

Release 全方案编译：**0 警告、0 错误**。启用 GITHUBHUB_LIVE_TESTS=1 执行全方案测试：**86 项通过，0 失败，0 跳过**；其中 83 项本地测试、3 项真实联网测试。见 artifacts/build.log、artifacts/test-results/discovery-center-live.trx。

引用白名单与有向图检查通过，无循环引用。编译未发现重复完全限定类型或缺失依赖。Tests 可引用 App 执行实际 WPF 布局测试，生产依赖方向保持不变。见 artifacts/architecture-audit.txt。

## 逐项验收

| 要求 | 实现和验证 |
|---|---|
| 统一 GitHub REST API | GitHubApiClient + GitHubApiTransport；明确版本配置、User-Agent、编码、分页、取消；所有新增端点真实联网验证 |
| 搜索与发现筛选 | 关键词、语言、Star 范围、最近推送日期、许可证、原创/Fork/归档类型、排序分页；实际窗口以 Go + 最低 1000 Star + MIT 搜索 cli/cli 成功 |
| 历史和收藏 | SQLite 最近 50 条历史、收藏快照、取消收藏；单测重开数据库验证，实际窗口完成收藏写入 |
| Trending 来源 | 不抓取网页；近期新仓库按 Star 搜索明确标注为 REST 搜索，不是官方 Trending |
| 仓库详情 | 作者、描述、Stars/Forks、语言/许可证、创建/更新时间、默认分支、README、目录、Release、Tags、Branches；实际窗口与真实端点验证 |
| 安全 Markdown | 原生 WPF 文档；无 WebView/HTML 执行，无图片自动请求；HTTPS 外链校验和确认；恶意 HTML、脚本链接、跟踪图片和复杂输入单测 |
| 缓存与请求管线 | 有界内存缓存、FIFO 队列、并发上限、超时/取消、条件请求、限流与退避；真实服务器返回 304，模拟 403/429/5xx 和取消路径测试 |
| 剩余额度 | 实际解析 core/search 限额头，底部与设置页显示剩余额度、重置时间和数据来源；真实响应验证 |
| 可选 Token | Windows CredRead/CredWrite/CredDelete 实际存取随机测试目标并清理；授权头和身份缓存隔离测试；未提供真实用户 Token，未验证真实 Token 授权范围 |
| 状态和重试 | 分区加载/空状态/错误、断网、超时、取消，刷新重试；部分失败保留其他已成功区域 |
| 回归兼容 | 原批量下载并发、断点 HTTP、历史、退出恢复、路径隔离测试均通过 |

## 真实 API 请求记录

LiveDiscoveryCenterTests 使用真实 DI、真实 HttpClient、匿名模式调用 GitHub，记录实际路径和 HTTP 状态；不是 UI 演示或本地数据替代。完整原始输出见 artifacts/discovery-center-http-trace.txt 和测试 TRX。

| 端点 | 实际结果 |
|---|---|
| Search repositories | HTTP 200，第 1/2 页返回不同仓库；user:dotnet + 最低 100 Star，共 158 个结果 |
| Repository cli/cli | HTTP 200，默认分支 trunk |
| Releases | HTTP 200，v2.108.0 |
| Tags | HTTP 200，第 1/2 页 v2.108.0 / v2.107.0 |
| Branches | HTTP 200，第 1/2 页返回不同分支 |
| Contents 根目录 | HTTP 200，28 项 |
| README | HTTP 200，README.md，6292 字符 |
| Contents 文件 | HTTP 200，读取 README.md 并与 README 端点内容相等 |
| Languages | HTTP 200，6 种语言 |
| ETag 重验证 | HTTP 304，实际发送 If-None-Match，复用经过验证的缓存正文 |

这些数量和版本是测试时观察值，后续可能变化；未写入产品默认数据。真实请求输出带 UTC 时间和服务器额度。测试中没有刻意耗尽公网额度制造 429；限流、指数退避、队列和异常响应使用可控制传输测试验证。

## 运行窗口和数据库

实际窗口已验证：多条件查询、收藏、README 安全渲染、.github 子目录、UTF-8 文件预览、Tags/Branches/Languages 显示、匿名模式及额度。截图见 artifacts/screenshots/discovery-center-live.jpg、readme-safe-live.jpg、contents-live.jpg、tags-live.jpg、branches-live.jpg、api-settings-live.jpg。

DiscoveryCenter 为第 3 个增量迁移，业务表由 13 张扩展为 14 张；新增 SearchHistory，扩展 Repository 收藏快照字段。沿用的真实验证库保留原来 2 条完成下载、2 条成功历史，本轮新增 1 条真实仓库收藏及搜索历史。逐表与外键结果见 artifacts/discovery-center-database.json。

完整当前建库 SQL 见 artifacts/schema-current.sql；从上版升级 SQL 见 artifacts/discovery-center-upgrade.sql。应用使用 MigrateAsync 按迁移历史增量执行。

## 具体边界

API 缓存为内存缓存，重启清空；不把过期缓存伪装成新搜索结果。收藏是本地快照。Contents 受 GitHub 单目录 1000 项限制，不伪造分页。README 支持常用 CommonMark，不执行 HTML，不保证完整 GFM 扩展；图片默认阻止，超大/复杂内容有显示上限和安全文本降级。文件预览仅限小型 UTF-8 文本。

Token 不写 SQLite、部署配置或日志；实际用户 Token 未提供，真实授权额度及私有仓库权限未做联网验收。安装、项目版本管理、合集编辑、更新和环境检测仍未实现。

源码包不包含 bin/obj、验证数据库、下载文件或用户日志；截图中的真实记录不会预填到新用户数据库。