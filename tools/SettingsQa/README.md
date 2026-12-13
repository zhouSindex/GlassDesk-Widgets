# 设置窗口离屏验收

在 Windows 上使用 .NET Framework 4.8 和 PowerShell。先从项目根目录构建 GlassDesk.exe，再从根目录运行以下命令。

```powershell
powershell.exe -NoProfile -File .\tools\SettingsQa\Render.ps1 -Probe -Cycles 10
powershell.exe -NoProfile -File .\tools\SettingsQa\Render.ps1 -Width 760 -Height 500 -Theme dark -Long -Dirty -Docks 5 -FontScale 130 -Language en -Scroll "0,.5,1"
powershell.exe -NoProfile -File .\tools\SettingsQa\Render.ps1 -Empty -Pages "3,5,6" -Scroll "0,1"
```

- 默认读取项目根目录的 GlassDesk.exe。可通过 `-Exe` 指定另一份可信的本项目构建。脚本会把程序复制到随机临时目录，再编译离屏测试程序，不替换运行中的 GlassDesk。
- 用模拟配置创建窗口，传送带和文件盒仅使用测试数据。禁用自动收集快捷方式和商店自动获取，保留内置目录。程序自身仍会查询字体、系统缩放和开机启动状态。检查不会点击应用、下载、重置、恢复或卸载。
- `-Probe` 通过 WPF 控件事件验证当前 11 页的导航、旧入口、预览、滚动位置、搜索结果、空态、Esc 和 Enter。它不会发送系统键盘或鼠标输入。新增页面后请同步调整 Probe.cs 内的唯一页数和测试用例。
- `-Cycles 10` 验证同一窗口隐藏与恢复 10 次，记录窗口数，最终检查预览上下文释放。
- `-Long` 使用超长模拟传送带名。`-Dirty` 仅在草稿中模拟未保存的字号更改。`-Empty` 清空模拟图标并停用节日和组件。`-Density 2` 按双倍像素导出，不修改系统 DPI。
- `-Scroll` 取 0 到 1，表示顶部到末尾的位置。打印的宽高是实际客户区，通常小于输入的窗口尺寸。

| 编号 | 页面 |
|---|---|
| 0 | 常规 |
| 1 | 外观 |
| 2 | 语言 |
| 3 | 桌面组件 |
| 4 | 文件收纳箱 |
| 5 | 传送带 |
| 6 或 1t | 主题与彩蛋 |
| 7 | 字体 |
| 8 | 性能与声音 |
| 9 | 备份与恢复 |
| 10 | 关于与更新 |

首行给出临时结果目录，其中有 PNG、控件边界 TSV、checks.log 和 sandbox。几何检查使用 WPF 控件树和文本测量。check 指需复核的越界或裁切，ellipses 指可能省略的文本。请结合对应 PNG 和鼠标提示判断，二者均为提示项。交互断言失败、内容区不可用、不能滚动至指定位置或测试窗口未释放会导致脚本报错。验证完成后可删除本次结果目录。
