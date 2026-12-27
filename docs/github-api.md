# 统一 GitHub API 与发现中心

## 分层和端点

保留 IGitHubClient 端口，唯一生产实现改名为 GitHubApiClient。GitHubApiTransport 统一请求策略；ApiRequestQueue / ApiResponseCache / ApiSessionState 为共享基础设施。DTO 只在 Infrastructure，Application 使用独立 Catalog 只读模型，View 只绑定状态与命令。

| 数据 | 路径 | 分页 / 参数 |
|---|---|---|
| Search | GET /search/repositories | q、sort、order、page、per_page，最多前 1000 条 |
| Repository | GET /repos/{owner}/{repo} | 正规编码的路径段 |
| Release | GET /repos/{owner}/{repo}/releases | page、per_page、Link |
| Tags | GET /repos/{owner}/{repo}/tags | page、per_page、Link |
| Branches | GET /repos/{owner}/{repo}/branches | page、per_page、Link |
| Contents | GET /repos/{owner}/{repo}/contents/{path} | ref；GitHub 单目录最多 1000 项，接口不提供 page 分页 |
| README | GET /repos/{owner}/{repo}/readme | ref，base64 解码 |
| Languages | GET /repos/{owner}/{repo}/languages | 源码字节数字典，不提供分页 |

固定源站 https://api.github.com/，User-Agent: GitHubHub/0.4，Accept: application/vnd.github+json，X-GitHub-Api-Version 从配置读取。API 自动重定向关闭，客户端只显式跟随同 HTTPS API 源站重定向，最多 3 次；不向外部源站转发 Token。分页只使用 Link 的 next 标识，自己构造下一页 URL。

## 请求队列、缓存和限流

FIFO 请求队列最多等待 128 个任务，默认并发 3 个。搜索默认间隔 6500ms，可取消队列中的等待请求。每个网络尝试使用独立 30 秒截止令牌，覆盖响应头和响应体。响应体上限 4 MiB，防止无界内存读取。

内存缓存最多 128 项、32 MiB；按身份修订、版本和完整路径查询键隔离。无凭据和有凭据缓存不共用；凭据变化后旧结果不可被新身份读取。搜索新鲜期不超过 30 秒，其他默认 60 秒。新鲜命中明确展示缓存来源，过期发送 If-None-Match 或 If-Modified-Since，304 复用已验证内容，更新额度显示。网络失败不把过期缓存伪装成新搜索结果。

服务器 X-RateLimit-Remaining/Limit/Reset/Resource 转为可观察状态，页面显示实际额度与本地重置时间，未知项不编造。403 结合额度头、Retry-After 和次级限流消息判定；429 同样处理。指数退避用于暂态 5xx/网络失败及允许短等的限流，默认最多 2 次重试。优先尊重 Retry-After/Reset；未知次级限流保守等待至少 60 秒。恢复时间超过自动等待上限 15 秒时向用户报告并阻止提前重试，不绕过服务器限额。

## Token

ISecureTokenStore 由 WindowsCredentialTokenStore 实现，调用 CredWriteW/CredReadW/CredDeleteW。只访问本应用目标 GitHubHub/GitHubToken，不枚举用户其他凭据。

UI 使用 PasswordBox.SecurePassword 与 SecureString 绑定；写入凭据时使用临时非托管缓冲，完成后清零释放。HTTP 发起时按需读取，TokenSnapshot.ToString 隐去内容；不在配置、SQLite 或日志写 Token。保存/删除以及检测到 Windows 凭据外部变更都会更新身份修订。请求仅在固定 GitHub API 源站携带 Bearer，不用于图片或外链。

真实用户 Token 未提供，因此未验证真实 Token 对 GitHub 的授权范围；Windows 安全凭据的读写删除实际测试使用独立临时目标并清理，授权头和身份缓存隔离使用测试凭据验证。

## README 和文件安全

README 经 Markdig CommonMark AST 解析成受限 MarkdownBlock/Span 模型，在原生 FlowDocument 中创建 Paragraph/Run/Hyperlink；不构造 HTML DOM，不使用 XamlReader 或浏览器控件。HTML 不执行，图片仅为阻止加载的占位文本，不会请求跟踪像素。相对链接转换到指定仓库引用的 GitHub blob 页面；仅 HTTPS、无用户信息、默认端口和无控制字符的地址可交给外链服务，并再次校验和确认域名/完整地址。

支持常用标题、强调、列表、引用、代码和链接；不执行仓库 HTML，不承诺完整 GitHub Flavored Markdown 扩展。README 最大解码 512 KiB；原生显示按块数、行内数和字符数限制，复杂解析超限转为最多 64K 字符的安全文本预览并提示。二进制、无 base64 内容或超过 100 KiB 的文件不做文本预览。

## 搜索、历史、收藏与来源

SearchQueryBuilder 生成语言、Star 范围、pushed 日期、license、fork/archived 和 is:public 约束，关键词仍支持 GitHub 搜索语法。日期筛选是 GitHub 可用的最近推送语义，不把它冒充仓库元数据 updated_at。

DiscoveryLibrary 使用 EF Core/SQLite 保存最近 50 条实际成功搜索及 Favorite/Repository 快照。重复历史合并更新时间，收藏幂等；打开收藏重新请求 API。界面明确区分在线结果、缓存与本地收藏快照。

不抓取 Trending 网页。近期视图仅执行 created 日期约束并按 Star 排序，明确标注为 REST 搜索，不是官方 Trending，也不声称实时趋势。

## 官方参考

- [Search](https://docs.github.com/en/rest/search/search)
- [Repositories](https://docs.github.com/en/rest/repos/repos)
- [Contents 与 README](https://docs.github.com/en/rest/repos/contents)
- [Release](https://docs.github.com/en/rest/releases/releases)
- [API 版本](https://docs.github.com/en/rest/about-the-rest-api/api-versions)
- [限流](https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api)