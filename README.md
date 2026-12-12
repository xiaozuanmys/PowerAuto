# PowerAuto

一个 Windows 托盘小工具：按 CPU / GPU 负载、键鼠空闲和全屏状态，在系统自带的 **节能 ⇄ 均衡 ⇄ 高性能** 三个电源计划之间自动切换。空闲时省电降温，一有活干立刻回到性能，你手动改计划时它会主动让位。

![PowerAuto 浮动面板](docs/screenshot.png)

**中文** · [English](#english)

## 这是什么

Windows 的电源计划默认常年不动：一直开「高性能」，机器闲置时风扇照转、白白耗电；切到「节能」，打游戏、剪视频又可能降频。PowerAuto 不做任何"魔改"——只调用系统自带的 `powercfg`，在合适的时机把计划切到合适的那一档，切完即止，不碰计划内部设置、不改电压频率。

- 单文件自包含（.NET 8 发布，免装运行时），无驱动、无服务
- 注册表只写 `HKCU\...\Run` 一个自启键；文件只写 `%LOCALAPPDATA%`
- 检测到计划被外部改掉（你手动切的，或别的软件切的）→ 自动让位 30 分钟不插手，可与 [PowerSwitcher](https://github.com/Petrroll/PowerSwitcher) 这类手动切换工具并存

## 切换规则

| 动作 | 触发条件 | 默认值 |
|---|---|---|
| → 节能 | 键鼠无输入 ≥ N 秒，且 CPU、GPU 都低 | 空闲 300 秒、CPU < 8%、GPU < 5%，再安静 15 秒 |
| → 高性能 | CPU 或 GPU 持续偏高；或瞬时冲高；或白名单进程在跑；或 GPU 高负载的全屏程序 | CPU ≥ 70% 或 GPU ≥ 50% 持续 6 秒；CPU ≥ 90% 立刻 |
| → 均衡 | 有输入、轻使用（打字、刷网页、看视频） | 输入发生即升档 |

防抖：降档前保持高性能 30 秒；两次切换最小间隔 20 秒；程序启动后静默 20 秒。
面板上还有三档灵敏度预设（保守 / 标准 / 积极），"设置…"里可逐项改阈值、改三个计划映射到哪些实际电源计划、维护强制高性能的进程列表。

## 使用

从 [Releases](../../releases) 下载 `PowerAuto-win-x64-v1.0.zip`，解压后双击 `PowerAuto.exe` 即可直接运行（免安装）。右下角出现彩色闪电图标——**绿=节能、蓝=均衡、红=高性能、灰=暂停、棕=手动接管中**；Win11 可能把它收在托盘溢出区（`^`），拖出来即可。

点图标弹出浮动面板：自动开关、手动指定三档、灵敏度、暂停自动 30 分钟、设置、日志。

想装成"开机自启"，双击压缩包里的 `安装.bat`（等效于 `PowerAuto.exe --install`）：

1. 复制到 `%LOCALAPPDATA%\Programs\PowerAuto\`
2. 写入开机自启（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run\PowerAuto`）
3. 建开始菜单快捷方式并启动

卸载双击 `卸载.bat`（等效 `--uninstall`），配置和日志会保留在 `%LOCALAPPDATA%\PowerAuto\`。

### 命令行（排查用）

```powershell
PowerAuto.exe --status            # 当前计划、传感器读数、生效阈值
PowerAuto.exe --selftest 30       # 采样 30 秒打印每次判定，不改任何设置
PowerAuto.exe --set saver         # 立刻切换：saver / balanced / performance / ultimate
```

配置文件：`%LOCALAPPDATA%\PowerAuto\config.json`；日志：`%LOCALAPPDATA%\PowerAuto\powerauto.log`。

## 从源码构建

需要 .NET 8 SDK：

```powershell
dotnet publish src/PowerAuto -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=true
```

发布目录里的 `安装.bat` / `卸载.bat` 只是对 `--install` / `--uninstall` 的包装。

## 已知说明

- 只在 x64 Windows 上测试过（Win11 24H2）。程序以普通权限运行，不需要管理员
- 「卓越性能」计划在部分系统（如 Win11 家庭版）默认隐藏，设置窗口里勾了选不到会自动回退到「高性能」
- 节能档就是系统内置「节能」计划。本机验证过它靠**关睿频、禁核心停车**省电，不锁最大处理器状态，所以不会把 CPU 死锁在低频
- 与 PowerSwitcher 并存没有问题：谁手动改了计划，PowerAuto 都会识别为外部接管并暂停 30 分钟

## Credits

- [Petrroll/PowerSwitcher](https://github.com/Petrroll/PowerSwitcher)（MIT）——手动电源计划切换工具。本项目最初就是作为它的"自动档"搭配使用的，「检测到外部修改就让位」的共存逻辑即为此设计。本仓库不含其任何源码。

## License

[MIT](LICENSE) © 2026 xiaozuanmys

---

## English

A Windows tray utility that switches between the built-in **Power saver ⇄ Balanced ⇄ High performance** plans based on CPU/GPU load, keyboard/mouse idle time and fullscreen state. It saves power and fan noise when idle, and jumps back to performance the moment there's work to do.

No hacks — it only calls the system's own `powercfg`. It never touches plan internals, voltages or frequencies, ships no driver or service, writes one `HKCU\...\Run` autostart value and files under `%LOCALAPPDATA%` only. If the plan is changed externally (by you or another app), PowerAuto steps aside for 30 minutes, so it coexists happily with manual switchers like [PowerSwitcher](https://github.com/Petrroll/PowerSwitcher).

Rules (defaults): → Saver after 300 s idle with CPU < 8% and GPU < 5% (held 15 s); → Performance at CPU ≥ 70% or GPU ≥ 50% for 6 s, instantly at CPU ≥ 90%, or for whitelisted processes / GPU-busy fullscreen apps; → Balanced on any input. Hysteresis everywhere: 30 s hold before downshifting, 20 s minimum between switches, 20 s startup grace. Three sensitivity presets (conservative / standard / aggressive) plus per-threshold settings, plan remapping and a process whitelist.

Download `PowerAuto-win-x64-v1.0.zip` from [Releases](../../releases) and run `PowerAuto.exe` — a single self-contained file, no .NET runtime needed. The tray icon color shows the current mode (green/blue/red = saver/balanced/performance); click it for the flyout panel. `安装.bat` (`--install`) copies it to `%LOCALAPPDATA%\Programs\PowerAuto`, adds autostart and a Start Menu entry; `卸载.bat` (`--uninstall`) removes them and keeps your config/logs.

```powershell
PowerAuto.exe --status            # current plan, sensor readings, thresholds
PowerAuto.exe --selftest 30       # log decisions for 30 s, change nothing
PowerAuto.exe --set saver         # saver / balanced / performance / ultimate
```

Build with the .NET 8 SDK:

```powershell
dotnet publish src/PowerAuto -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=true
```

Tested on x64 Windows 11 24H2; runs without elevation. See the [Credits](#credits) and [MIT license](LICENSE).
