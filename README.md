# 琉璃桌面 · GlassDesk-Widgets

<p align="center">
  <strong>高颜值 Windows 10 / 11 磨砂 / 液态玻璃桌面套件（单文件 ~1.79 MB · 零外部依赖 · 开箱即用）</strong><br/>
  <em>极简淡紫液态玻璃默认 + 全平台底部任务栏联动 + 6 款矢量花边 + 61 枚 3D 节日彩蛋素材 + 顶部实时迷你预览 + 零覆盖安全还原</em>
</p>

---

## 核心亮点（v1.6.0）

桌面堆满杂乱快捷方式和临时文件既不美观又难找。**GlassDesk-Widgets** 将 Windows 11 磨砂玻璃 / Apple 风格 **液态玻璃（Liquid Glass）** 美学、高刷硬件渲染与跨边框 3D 节日装饰融为一体，单文件免安装、双击即用：

### 1. 全平台 Windows 底部任务栏样式联动（新增三层引擎）
- **无需强制安装第三方软件，开箱即同步底部任务栏**（设置中心、右键配色菜单与托盘菜单均常显开关，并显示当前引擎状态）：
  - **TranslucentTB 深度联动**（自动识别 Store MSIX / 便携 ZIP / 常规目录）：同步 `accent`（`clear` / 液态 `blur` / 磨砂 `acrylic` / `opaque`）、`color`（`#RRGGBBAA`）、`blur_radius`、`show_line`（雾化/无侧边自动隐藏顶线），以及所有已启用的窗口态配置块（`visible` / `maximized` / `start` / `search`），完整保留注释与嵌套 `rules`。
  - **Windows 10 / Windows 11 21H2 原生玻璃**：无 TranslucentTB 时通过原生 `SetWindowCompositionAttribute` 同步主/副屏任务栏，退出自动还原。
  - **Windows 11 22H2+ 原生亚克力染色**：无 TranslucentTB 时自动备份并写入 `AccentPalette` / `ColorPrevalence` / `EnableTransparency`（保持应用浅/深色模式不变，自动限制亮色亮度确保白色图标清晰），退出、关闭开关或强杀崩溃守护时均自动还原；设置页同时提供可选的一键获取 TranslucentTB 入口以解锁 `0%` 全透明与液态高斯模糊。
- **全生命周期同步**：启动、配色/材质/透明度/描边切换、节日开关与地区切换、一键极简推荐预设、恢复默认均即时联动。

### 2. 双玻璃材质 × 五种描边样式（含 6 款矢量花边 & 无侧边双平行玻璃面）
- **极简液态玻璃新默认**：新用户默认采用 **淡紫色液态玻璃、`27%` 不透明度、`23px` 圆角、细描边、纯图标、日常关闭花边与倒影**；老用户升级完整保留原 `config.json`，并可在设置中心「外观」页顶部一键套用推荐方案。
- **磨砂玻璃（Frosted） / 液态玻璃（Liquid Glass）一键切换**：精确 DIP SDF 水晶折射、菲涅尔亮边、顶部弧形镜面高光与柔和鼠标追光，彻底消除圆角外围矩形残影。
- **五种描边样式**：正常细描边 / 自定义彩色描边 / **雾化无边框融合** / **无侧边（双平行玻璃面）** / **矢量花边装饰**（贝壳边 `scallop`、藤蔓 `vine`、祥云 `cloud`、星月 `starlight`、樱花花瓣 `petal`、赛博切角光纹 `cyber`，5px 安全内边距不裁切，修复全局切换同步）。

### 3. 极简自动隐藏控件 + 等尺寸九宫格 + 实时迷你预览设置中心
- **传送带控件自动隐藏**：设置齿轮与收起按钮采用统一线性矢量图标，静止隐藏、悬停淡入；分页模式取消左右箭头改为纯鼠标滚轮翻页，翻页时短暂淡入页码胶囊（`1.9s` 后自动隐藏）。
- **等尺寸九宫格 & 全部图标弹窗**：九宫格按钮与常规应用等大（含倒影与竖线分隔）；点击展开等宽多行网格弹窗（支持节日横幅与背景粒子、平滑滚动、2D 拖拽排序、外部拖入）。
- **设置中心顶部固定实时预览**：调整颜色、材质、透明度、圆角、花边、倒影、纯图标或节日时实时渲染迷你传送带；全界面统一为 16 枚线性矢量图标与圆角按钮（告别 Emoji 与老式按钮混用）。

### 4. 零覆盖安全还原 + 精确原位布局 + 强杀 0% CPU 守护
- **绝不覆盖同名文件 / 普通文档**：还原严格校验 `.lnk`/`.url` 后缀；字节一致自动跳过重写；内容不同则以 `FileMode.CreateNew` 原子重命名为 `名称 (还原 N).lnk` / `Name (Restored N).lnk`；还原失败时保留传送带管理记录不误删。
- **跨目录同名快捷方式隔离**：托管目录自动按内容复用或追加源路径 SHA-256 前 8 位后缀，互不覆盖；严格校验 `.url` 文件 `URL=` 有效性，拒绝空网址与裸协议。
- **官方 Windows Shell COM 精确布局快照 & 强杀守护**：首次点「暂不导入」自动关闭后续自动收纳；退出或任务管理器强杀时按原坐标还原快捷方式、清理 `:Zone.Identifier` 刷新图标缓存，并还原原生任务栏备份。

### 5. 真低功耗模式 + 帧率设置 + 严格 SHA-256 自动静默更新
- 真实时间步长（`dt`）驱动动画，支持 **30 ~ 240 FPS 及「无上限」** 自由调节；开启 **低功耗 / 流畅模式** 后真正休眠空闲动态水面倒影与节日持续渲染循环（点击彩蛋爆发时按需唤醒）。
- 自动更新改为 **严格精确文件名 SHA-256 强制校验**（缺失哈希直接中止并清理临时文件，`.zip → GlassDesk.exe` 回退同步更新目标文件名），保留 `.bak` 自动回滚，完整继承 `config.json`。

### 6. `384px` 文件收纳箱 + 61 枚 3D 节日彩蛋素材 + 完整 12 国语言
- **3×3 文件收纳箱**：高度升级至 **`384px`**，完整显示 3 行共 9 项双行文件名不再遮挡；内置实时搜索栏与双向拖拽。
- **9 套立体 3D / 像素节日主题（61 枚透明 3D PNG）**：装饰图层严格位于应用图标之下、屏幕顶部自适应防截断缩放，支持点击触发交互式彩蛋烟花爆发；内置 **我的世界像素主题** 与 **雷霆奶蛙 8 款原声大笑音效**。
- **12 国语言即时切换**：`zh-CN` / `zh-TW` / `en` 全量翻译（英文与其余 9 门语言回退 **零中文残留**）。

---

## 快速使用（免安装 · 直接分享给朋友）

1. 前往 **[Releases 最新版本](https://github.com/zhouSindex/GlassDesk-Widgets/releases/latest)** 页面，下载 **`GlassDesk-v1.6.0-win64.zip`**（便携压缩包）或直接下载单文件 **`GlassDesk.exe`**。
2. 解压/放置到任意固定文件夹，双击 **`GlassDesk.exe`** 即可运行。
3. 老用户直接覆盖旧版 `GlassDesk.exe`（或通过自动更新）即可无缝升级，原有 `config.json` 配置与样式自动继承。
4. 鼠标悬停传送带右上角点击齿轮图标（或右键组件 / 系统托盘图标），即可随时打开设置中心。

> **提示**：由于未购买商业代码签名证书，首次从网络下载运行时如 Windows SmartScreen 弹出提示，点击「更多信息」→「仍要运行」即可。本软件 100% 开源、无广告、无数据采集；除可选的 GitHub Releases 更新检查（可在设置中心随时关闭）外完全离线本地运行。

---

## 从源码自行编译（零外部依赖）

无需安装 Visual Studio 或额外 SDK，Windows 10 / 11 系统自带 `.NET Framework 4.8` 编译器即可直接编译：

```powershell
git clone https://github.com/zhouSindex/GlassDesk-Widgets.git
cd GlassDesk-Widgets
pwsh -ExecutionPolicy Bypass -File .\build.ps1
```

编译完成后会在当前目录生成独立单文件 `GlassDesk.exe`（约 `1.79 MB` / `1831 KB`，内嵌 61 枚透明 3D 节日素材与 8 款奶蛙原声）。

### 项目结构
- `Core.cs`：配置模型、`RenderPerformance` 时间步长与帧率控制、磨砂 / 液态玻璃 / SDF 雾化 / 无侧边双平行玻璃着色引擎、分层透明合成与图标提取
- `ConveyorWindow.cs` / `ConveyorDrawerHandleWindow.cs`：多实例应用传送带（九宫格按钮、纯图标隐藏名称、左/右边缘调宽、独立样式、顶部抽屉、水面倒影、圆角几何裁剪）
- `AllIconsPopupWindow.cs`：与传送带等宽同样式的多行九宫格全部图标弹窗（自动上下避让、平滑滚动、2D 拖拽排序）
- `FileBoxWindow.cs` / `SidebarHandleWindow.cs`：3×3 文件收纳箱（左/右侧边栏抽屉、实时文件搜索、双向拖拽）
- `DesktopLayoutManager.cs`：Windows Shell `IFolderView2` COM 桌面图标精确坐标快照/还原、图标缓存刷新与 `0% CPU` 强杀守护进程
- `AutoUpdater.cs`：GitHub Releases 定时/手动静默更新器（重定向兜底、可选镜像、SHA-256 & PE32+ 校验、`.bak` 自动回滚）
- `SettingsWindow.cs`：现代 5 分栏全局设置中心（实时生效、VSync 合并滑块、性能帧率与自动更新面板）
- `FestivalEngine.cs` / `FestivalFrameDecorWindow.cs`：9 套节日/趣味主题粒子画布 + 独立鼠标穿透跨边框立体装饰层
- `LiveColorPickerWindow.cs` / `FirstRunPickerWindow.cs` / `OrderManagerWindow.cs`：实时取色盘、首次导入向导、排序管理器
- `Localization.cs` / `AppMain.cs` / `build.ps1` / `assets/`：12 国语言引擎、多实例主控与托盘总控、一键编译脚本与内置素材

---

## 系统要求

- Windows 10 (1903+) / Windows 11（推荐 Windows 11 22H2+，64 位）
- .NET Framework 4.8（Windows 10 / 11 系统内置）

## 开源协议与素材致谢

- 本项目基于 [MIT License](LICENSE) 开源，欢迎 Star、Fork 和分享给朋友！
- 节日 3D 透明素材致谢 [Icons8 3D Fluency](https://icons8.com)（免费署名授权，`94×94` PNG）与 [Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji)（MIT License）。
- 奶蛙趣味素材与原声切片致谢 [gezi-wen/dsh-naiwa-laugh](https://github.com/gezi-wen/dsh-naiwa-laugh)（MIT License）。
