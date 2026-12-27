# 第七阶段：环境与依赖检测

基线 0.9，入口为“环境管理”。本阶段提供真实本机工具版本查询与本地项目依赖的静态证据，不是包管理器、构建器或自动安装器。

## 操作

1. 点击“检测本机环境…”。应用先从 PATH 和受支持标准安装目录发现实际 EXE，显示全部路径及来源。确认可信后才执行固定版本查询；取消审阅不会执行命令。
2. 查看每项工具的状态、实际版本、EXE 路径、检测 UTC 和证据。未找到仅表示在本轮受支持路径中没有找到，不表示全盘未安装。
3. 刷新本地项目登记后选择目录型项目，或选择其他本地目录；也可直接填写绝对路径。点击“只读检查此目录的依赖”。
4. 依赖表展示清单来源、声明要求、实际元数据版本、状态和限制。先检测本机环境可以为 Node 引擎、.NET SDK/Runtime 比较提供真实版本证据。
5. 操作可取消。关闭应用会取消并等待探测进程与扫描结束。失败或取消保留此前已完成快照，不把部分结果当作完整成功。
6. 导出 JSON 保存真实快照。导出有系统覆盖确认，并采用临时文件与原子移动；快照包含本地工具/项目路径，分享前可自行检查。工具按各自检测时间展示；重新扫描机器会清空旧项目依赖，需要重新检查项目。

## 本机工具范围

| 工具 | 固定查询 |
|---|---|
| Git | git.exe --version |
| .NET SDK | dotnet.exe --list-sdks |
| .NET Runtime | dotnet.exe --list-runtimes |
| Node.js | node.exe --version |
| Python | python.exe -I -S --version |
| Java | java.exe -version |
| CMake | cmake.exe --version |
| Docker CLI | docker.exe --version |
| PowerShell | pwsh.exe --version |

只发现本地绝对 EXE 路径，不用 shell 查找或执行命令，不执行 .cmd/.bat、WindowsApps 执行别名或 PATH 中的相对项。除 PATH 外，检查 Program Files 的 Git、dotnet、nodejs、CMake、Docker、PowerShell 常见目录，以及受限数量的 Java、Eclipse Adoptium 和当前用户 Python 安装目录。每类显示第一个受支持候选，不承诺穷尽所有安装、架构或自定义目录。

进程在独立临时工作目录运行，不以项目目录作为 cwd；环境从最小系统变量重新构造，不继承 NODE_OPTIONS、PYTHONPATH、PYTHONSTARTUP、Java agent 变量、DOTNET_STARTUP_HOOKS、凭据等。固定命令每次最多 5 秒、stdout/stderr 合计最多 65536 字符。复用已有 Windows Job Object 进程保护；超限、取消和退出会终止本次拥有的进程树并等待结束。退出码非零、超时、权限失败与版本无法识别分别保留真实失败/未知结果，不伪造版本。

检测不是安全沙箱，用户仍应审阅可执行文件来源。Docker 版本只证明 CLI 可响应，不证明 daemon、容器或 WSL 可用；其他工具同样不表示特定项目可运行。

## 支持的依赖清单

### Node.js

只读项目根目录 package.json 的 engines、dependencies、devDependencies、optionalDependencies、peerDependencies 和 packageManager。Node engine 与本轮或此前实际 Node 探测值比较。包安装证据只读项目 node_modules 内对应 package.json 的 name/version，身份不一致、链接、损坏文件或不支持范围为“无法确定”。不读取全局包，不运行生命周期脚本、Corepack、npm/pnpm/yarn，不把 optional/peer 包的存在性当成完整安装结论。

版本比较支持完整纯数字精确版本、比较符 AND、完整版本的 ^/~；裸主版本、通配段、OR、预发布、别名、工作区/文件/Git/URL 依赖等复杂语义不猜测。外部 URL 与过长声明在结果中隐藏原文，不导出其中可能的凭据；不会读取或下载该地址。npm、pnpm 等引擎和 packageManager 只展示静态声明，不执行包装脚本或判定满足。

### Python

只读根目录 requirements.txt。支持简单包名、完整纯数字精确版本和数值比较符组合。按规范化包名在本项目 .venv/Lib/site-packages/*.dist-info/METADATA 中寻找 Name/Version，不运行项目虚拟环境的 python.exe，也不执行 pip。

不跟随 -r/-e、URL、平台标记、extras、哈希、复杂 PEP 440 表达式。不支持全局、Conda、其他命名/布局的虚拟环境或 pyproject.toml 依赖解析。含复杂声明的行以“无法确定”展示，不原样导出外部地址。元数据证据不证明虚拟环境解释器可用或全部文件完整。

### .NET

读取根目录 global.json 的 SDK 精确版本，并与实际 --list-sdks 列表核对。没有精确版本时，除明确未找到 SDK 外均为“无法确定”，不会自行模拟 rollForward/allowPrerelease。

在目录深度最多 3、最多 200 个目录内寻找最多 30 个 .csproj；跳过 .git、node_modules、.venv、venv、bin、obj、artifacts、packages 和隔离清理目录。XML 禁止 DTD 与外部实体，不运行 MSBuild、不评估导入、属性、条件、目标或工作负载。

可静态读取的 netX.Y / netX.Y-windows 目标核对同主/次版本共享 Runtime 的存在；WPF/WinForms 核对 WindowsDesktop Runtime。证据只代表共享 Runtime 存在，不模拟 roll-forward 或证明编译/运行兼容。无法静态确定的目标框架为未知。

PackageReference 与相邻 obj/project.assets.json 的 libraries 对照，并检查默认当前用户 .nuget/packages 缓存目录；版本需与字面完整声明一致（也支持单版本方括号形式）才可能满足。条件、VersionOverride、集中版本、范围、自定义缓存、缺失/损坏/较旧 assets 和包路径异常不猜测。未运行 NuGet 恢复、构建或包内容校验。

## 结果含义与资源边界

- “证据满足”只针对该行支持的静态条件，不是项目完整可运行认证。界面没有“所有环境正常”或“项目可以运行”的无证据成功结论。
- “未找到”限定检测路径或当前项目安装目录；“版本不符”只用于支持的数值约束明确不匹配；“无法确定”不等于已安装；损坏/超限清单为“声明/文件无效”。
- 根目录与读取路径必须是本地绝对路径。逐级从卷根检查并拒绝重解析点，先检查父路径，再访问子文件；UNC 路径不读取。静态路径检查不承诺抵御具有同等系统权限的并发路径替换。
- 每个清单最大 1 MiB、JSON 最大 32 层，重复字段无效；requirements 最多 1000 行，Python 元数据最多 500 个目录、每项最多读取 32768 字节前缀；每个清单/整次展示有 500 条结果上限，达到扫描上限明确提示不完整。包名不允许路径穿越。
- 本阶段没有扫描远程仓库清单、Maven/Gradle/TOML/任意 YAML、注册表全盘盘点、环境安装/卸载/修复、自动恢复或系统服务检测。

## 架构与数据

Application/Environments 提供检测契约、快照、保守版本比较与协调；Infrastructure/Environments 提供固定工具清单、进程隔离、路径/文件上限和真实元数据读取；App 提供审阅/目录/导出对话框及 EnvironmentView；EnvironmentViewModel 复用本地项目存储读取登记。

检测快照为易过期的按需结果，仅保存在当前界面和用户显式导出的报告中。本阶段不新增数据库表或持久化进程路径，保留七个历史迁移与既有模型，启动迁移流程不变。不会修改 PATH、项目文件、包目录、Token 或用户库来伪造环境状态。

实际验证见 [第七阶段测试报告](stage7-test-report.md)。
