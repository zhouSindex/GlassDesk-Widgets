# 琉璃桌面 · GlassDesk v2.10.0

这是可独立构建的 Windows x64 源码仓库。程序基于 `.NET Framework 4.8`、C# 5 与 WPF，零第三方运行库依赖，编译后发布为单个 `GlassDesk.exe`（内嵌全部 12 种语言表与主题素材）。版本号在 [AppInfo.cs](src/Application/AppInfo.cs) 维护。

> 直接下载使用请前往 [GitHub Releases](https://github.com/zhouSindex/GlassDesk-Widgets/releases) 获取最新 `GlassDesk-v2.10.0-win64.zip` 或单文件 `GlassDesk.exe`。

## v2.10.0 核心新特性

- **系统资源监控桌面小组件（CPU / GPU+显存 / 内存）**：
  - CPU 基于 `GetSystemTimes` 精确扣除 Idle 计算；GPU 基于 DXGI 64 位显存与 PDH `(LUID, phys, eng)` 物理引擎聚合取最繁忙引擎（对齐任务管理器算法），支持 **自动 / 独显 / 核显** 切换与独立显存条；
  - 共享 `AppScheduler` + 单飞 `ThreadPool` 自适应采样（默认 2 秒 / 悬停或展开排行 1 秒 / 折叠单行 3 秒 / 隐藏或全屏或锁屏时 0 采样并释放 PDH 句柄）；
  - 固定 60 槽环形缓冲实时曲线、点击卡片展开 Top-5 进程榜、滞回防闪烁告警与持续高负载轻量提醒；
  - 完整继承 `GlassWidgetChrome`（全部玻璃材质、描边、60fps 实时取色预览与 12 语言），并内置 **Ocean 水位波浪 / Starry 星轨 / BTTH 异火** 专属动效。
- **安全手动两档内存优化（默认免管理员，禁止默认自动清理）**：
  - **🟢 轻量优化（默认）**：仅释放 GlassDesk 自身闲置画刷缓存与闲置资源、执行 GC 并修剪自身工作集；
  - **🟡 标准优化（用户自选）**：弹窗列出占用 `>= 20 MB` 的非受保护后台进程，仅对勾选进程执行工作集修剪；
  - 内置 60 秒防连点冷却、30 秒回弹复核与诚实文案（如“可用内存增加 +1.24 GB”）。
- **全新 Studio 设置中心 & 海洋主题体系（继承自 2.9.0）**：
  - 左侧分组导航 + 全局搜索定位 + 跨页草稿/撤销 + 实时桌面预览；
  - 海洋主题（波浪、灯塔、航船、水下气泡与限时邂逅）、独立桌面组件（传送带、收纳箱、AI 额度、时钟、霓虹音乐、系统监控）统一架构与 `GD001–GD004` Roslyn 架构门禁。

## 在开发副本中验证

架构检查使用 PowerShell 7 自带的 Roslyn，程序运行和常规构建无需它。

~~~powershell
pwsh -NoProfile -File .\tools\Check-Architecture.ps1 -SelfTest
powershell.exe -NoProfile -File .\build.ps1 -WarnAsError -Stress
powershell.exe -NoProfile -File .\tools\SettingsQa\Render.ps1 -Probe -Cycles 10 -Scroll "0,1"
~~~

日常编译可省略 `-Stress`。要保留已有程序，可用 `-OutExe` 指定另一个输出路径，再把它作为 `-Exe` 传给界面测试。构建脚本按目录递归收集源文件，请把测试、实验和旧版副本放在 `src` 之外。

## 任务地图

| 想修改的内容 | 首先查看 | 职责 |
|---|---|---|
| 启动、托盘、组件协作与退出 | [Application/Host](src/Application/Host/) | 按生命周期和功能协调多个窗口。启动参数在 `Application/Program.cs`。 |
| 帧调度、性能策略、日志 | [Core](src/Core/) | Runtime 管理帧时钟、调度和降频；Diagnostics 处理诊断。 |
| 配置读写和兼容 | [Configuration](src/Configuration/) | Models 定义数据，ConfigNormalizer 处理默认值，Persistence 负责迁移、原子写入与恢复索引，Shortcuts 负责导入来源与还原。 |
| Windows 集成 | [Platform](src/Platform/) | Shell、Taskbar、Windows 分开处理系统接口。 |
| 字体、语言、玻璃样式与视觉常量 | [Presentation](src/Presentation/) | 从 Typography、Localization、Theme 或 Controls 找到对应规则。 |
| 跨功能共用的控件、图标与窗口 | [Shared](src/Shared/) | 只放有多个使用方的通用实现，保留各功能自己的交互规则。 |
| 传送带的点击启动 | [Features/Dock/Launch](src/Features/Dock/Launch/) | 处理绑定、启动计划和快捷方式。窗口与对话框在相邻的 Window 和 Dialogs 目录。 |
| 文件收纳、桌面图标 | [Features/FileBox](src/Features/FileBox/) 和 [Desktop](src/Features/Desktop/) | 收纳窗口和桌面管理各有入口。处理导入与归还时同时检查 `Configuration/Shortcuts`。 |
| 系统资源监控与内存优化 | [Features/SystemMonitor](src/Features/SystemMonitor/) | 监控采集在 Monitoring，安全内存优化在 Optimization，模型在 Models，窗口在 Window。 |
| AI 额度、时钟、音乐 | [Features/AiQuota](src/Features/AiQuota/)、[Clock](src/Features/Clock/)、[Music](src/Features/Music/) | 额度采集与解析在 Monitoring，显示和交互在 Window。 |
| 节日、海洋、星空、主题包 | [Features/Themes](src/Features/Themes/) | 分别进入 Festival、Ocean、Starry、Store 或 Btth。主题动效和设置预览共用已有渲染能力。 |
| 引导、恢复与更新 | [Features](src/Features/) | 分别进入 Onboarding、Recovery 和 Updates。 |
| 设置窗口 | [Settings](src/Settings/) | SettingsWindow 管理窗口生命周期，Shell 管理导航与搜索，Pages 放各页，Controls 放一致的行和选择器，State 管理编辑，Preview 管理预览。 |

## 架构约束（`Check-Architecture.ps1`）

| 编号 | 约束 |
|---|---|
| GD001 | 关键类型及其 partial 文件由固定目录维护。 |
| GD002 | 配置、指定服务和提交逻辑避免直接引用宿主，配置与服务通过契约取得所需数据。 |
| GD003 | 隔离配置、传送带启动、额度与系统监控和设置提交中的 WPF 界面依赖。 |
| GD004 | 传送带、收纳箱、时钟、音乐、额度、系统监控组件之间禁止直接引用对方的窗口类型。 |

## 发布和恢复

发布前保留旧程序与用户数据的本地备份。用托盘退出后再替换程序。运行数据位于 `%APPDATA%\GlassDesk`。交付时的 `SHA256SUMS.txt` 记录发布文件哈希。
