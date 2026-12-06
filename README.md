<div align="center">

<img src="docs/hope_icon.png" alt="HOPEdesktop Logo" width="112" height="112" />

# HOPEdesktop (AuraBar Studio)

**单文件极简轻量级 Windows 10 / 11 桌面美化、动态窗口引擎与悬浮交互坞**

`C# 5.0 (.NET Framework 4.8)` · `零第三方 DLL 依赖` · `单文件仅 595 KB` · `纯 Win32/DWM 原生 API 驱动`

<!-- 实时揽客、社区热度与全版本下载统计 -->
<p>
  <img src="https://komarev.com/ghpvc/?username=hope116285-hub-HOPEdesktop&label=Page+Views&color=3B82F6&style=flat-square" alt="Page Views" />
  <a href="https://github.com/hope116285-hub/HOPEdesktop/stargazers"><img src="https://img.shields.io/github/stars/hope116285-hub/HOPEdesktop?style=flat-square&color=F59E0B" alt="GitHub Stars" /></a>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/network/members"><img src="https://img.shields.io/github/forks/hope116285-hub/HOPEdesktop?style=flat-square&color=8B5CF6" alt="GitHub Forks" /></a>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/releases/latest"><img src="https://img.shields.io/github/v/release/hope116285-hub/HOPEdesktop?style=flat-square&color=10B981" alt="Latest Release" /></a>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/releases"><img src="https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/total?label=Total+Downloads&style=flat-square&color=EC4899" alt="Total Downloads" /></a>
</p>
<p>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v3.0.0"><img src="https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v3.0.0/total?label=v3.0.0+DL&style=flat-square&color=0EA5E9" alt="v3.0.0 Downloads" /></a>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v2.5.1"><img src="https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v2.5.1/total?label=v2.5.1+DL&style=flat-square&color=6366F1" alt="v2.5.1 Downloads" /></a>
  <a href="https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v2.5.0"><img src="https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v2.5.0/total?label=v2.5.0+DL&style=flat-square&color=64748B" alt="v2.5.0 Downloads" /></a>
</p>

[快速下载 (Releases)](https://github.com/hope116285-hub/HOPEdesktop/releases) · [实时下载趋势报表](analytics/DOWNLOAD_REPORT.md) · [系统架构原理解析](#developer-architecture) · [赞赏与支持](#sponsor-support)

</div>

---

<div align="center">
  <img src="docs/preview_16x9.jpg" alt="HOPEdesktop UI Preview" width="880" />
</div>

## 1. 版本矩阵与下载说明

本仓库公开发布最新正式版及向上两个历史版本，提供 Windows 11 与 Windows 10 x64 独立整合包及单文件可执行程序，均附带 `SHA256SUMS.txt` 校验文件：

| 版本 | 状态 | 适配系统 | 实时下载量 | 核心演进与变更说明 | 获取链接 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **`v3.0.0`** | **Latest (推荐)** | Win11 / Win10 x64 | ![v3.0.0](https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v3.0.0/total?label=DL&style=flat-square&color=0EA5E9) | 极简纯白硬件加速首启引导；**LOH 紧致 GC + WorkingSet 深度压榨（单文件 609 KB，静默自检 1.76 MB，常态界面 29.9 MB）**；无互斥锁前置旧版自动覆盖更新；首次常规启动自动创建桌面快捷方式；Win11 24H2 与 Wallpaper Engine 桌面双击显隐图标修复；新增 PCL2 致敬「千万别点」彩蛋 | [前往 v3.0.0](https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v3.0.0) |
| **`v2.5.1`** | Stable Archive | Win11 / Win10 x64 | ![v2.5.1](https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v2.5.1/total?label=DL&style=flat-square&color=6366F1) | 修复 Win11 24H2 多层嵌套 `WorkerW` 与动态壁纸宿主进程下的空白桌面双击误判；优化窗口避让与双平台 ZIP 分包 | [前往 v2.5.1](https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v2.5.1) |
| **`v2.5.0`** | Legacy Archive | Win11 x64 | ![v2.5.0](https://img.shields.io/github/downloads/hope116285-hub/HOPEdesktop/v2.5.0/total?label=DL&style=flat-square&color=64748B) | 初代全功能稳定打包版（`AuraDock` 悬浮交互坞、动态窗口关闭动效、透明资源管理器、专注锁屏与热更新基线） | [前往 v2.5.0](https://github.com/hope116285-hub/HOPEdesktop/releases/tag/v2.5.0) |

> [!TIP]
> **安装建议**：下载对应系统包（如 `HOPEdesktop_v3.0.0_Win11_x64.zip`）解压至任意非临时目录运行 `HOPEdesktop.exe` 即可。若本机曾安装旧版，v3.0.0 在获取互斥锁前会自动定位并停用旧实例、覆盖旧程序路径并自动在桌面生成快捷方式。可使用 `certutil -hashfile HOPEdesktop.exe SHA256` 核对 `SHA256SUMS.txt`。

---

<a id="developer-architecture"></a>
## 2. 开发者视角：系统架构与底层实现原理

HOPEdesktop 坚持 **“单文件、零外部托管包、直接调用 Windows 用户态原生子系统 API”** 的工程路线——直接通过 .NET Framework 4.8 自带的 `csc.exe` 将 `src/*.cs` 与内嵌图标/资源编译为单一 64 位 PE 可执行文件（`609,280 bytes`）。以下从开发人员角度拆解各核心模块的架构与底层原理。

```mermaid
flowchart TD
    Boot["Program.cs: 入口与引导"] --> PreUpdate["UpdateManager.DetectAndOverwriteLegacyInstalls()"]
    PreUpdate -->|互斥锁前检测并覆盖旧版| Mutex["Single-Instance Mutex + DPI PerMonitorV2"]
    Mutex -->|"--self-check 无头压测"| SelfCheck["SelfCheck 校验闭环并退出"]
    Mutex -->|常规启动| Shortcut["EnsureDesktopShortcut() 创建桌面快捷方式"]
    Shortcut --> FirstRun{"首次运行?"}
    FirstRun -->|是| InitWin["DesktopInitWindow: 6 阶段纯白硬件引导"]
    FirstRun -->|否| MainConsole["MainWindow: 5 标签控制台 / 托盘驻留"]
    InitWin --> MainConsole

    MainConsole --> Zen["DesktopZenEngine: WinEventHook + WH_MOUSE_LL + DWM 注入"]
    MainConsole --> Fx["WindowFxEngine: BitBlt/PrintWindow 离屏捕获动效"]
    MainConsole --> Dock["AuraDockWindow: Z 序自动避让 + CoreAudio + DragDrop"]
    MainConsole --> Mem["TaskbarEngine: LOH 紧致 GC + WorkingSet 深度裁剪"]
    MainConsole --> Sec["SecurityGuard: DPAPI + HMAC-SHA256 密封存储"]
    MainConsole --> Egg["DontClickEasterEgg: 8 阶段交互彩蛋引擎"]
```

### 2.1 桌面与资源管理器零 Hook 注入渲染管线 (`src/DesktopZenEngine.cs`)

市面上多数窗口透明工具依赖高权限 DLL 注入或全局 CBT Hook，极易触发安全软件误报或导致 `explorer.exe` 崩溃。`DesktopZenEngine` 完全在自身进程内完成感知与属性下发：

1. **WinEvent 事件驱动的异步修饰**：
   - 注册 `SetWinEventHook`，仅订阅 `EVENT_SYSTEM_FOREGROUND`、`EVENT_OBJECT_CREATE` 与 `EVENT_OBJECT_SHOW` 三类窗口事件。
   - 过滤类名为 `CabinetWClass`（传统资源管理器）与 `ApplicationFrameWindow`（UWP 框架窗口）的句柄。
   - 按系统能力依次下发 DWM 与未文档化合成接口：`DWMWA_SYSTEMBACKDROP_TYPE`（Mica / Acrylic 主流背景材质）、`WCA_ACCENT_POLICY`（SetWindowCompositionAttribute 亚克力模糊/色度混合）以及 `WS_EX_LAYERED` 透明掩码。
2. **视频播放与全屏隔离保护**：
   - 在施加透明/材质属性前，通过 `IsMediaOrVideoWindow` 与 `IsActiveVideoOrFullscreenMedia` 检测浏览器/播放器/全屏独占状态，避免网页视频或全屏播放时背景穿透泛白。
3. **Win11 24H2 与动态壁纸兼容的双击桌面显隐图标**：
   - 挂载低级鼠标钩子 `WH_MOUSE_LL` 监听左键双击坐标，不吞噬任何系统点击事件。
   - **关键难点突破**：Windows 11 24H2 重构了桌面合成层，且 Wallpaper Engine / Lively 等动态壁纸软件会插入多层 `WorkerW`。引擎通过 `FindDesktopViews` **递归遍历** `Progman` 与所有 `WorkerW` 子树，精准定位承载图标的 `SHELLDLL_DefView` 及其子控件 `SysListView32`。
   - 触发双击时：通过 `LVM_GETSELECTEDCOUNT` 确认当前未选中任何桌面图标、且点击命中的并非动态壁纸宿主渲染进程（`IsWallpaperHostProcess`）后，向 `SHELLDLL_DefView` 发送原生的切换桌面图标命令 `WM_COMMAND (0x7402)`。
4. **崩溃/退出安全回滚**：
   - 在 `AppDomain.UnhandledException` 与正常退出链路中调用 `RestoreAllSafe()`，摘除钩子并复原被调整过属性的窗口及桌面图标状态。

### 2.2 离屏捕获与非侵入窗口动效 (`src/WindowFxEngine.cs`)

为了在不阻塞目标进程 UI 线程的前提下实现类似 macOS 缩放（`MacScale`）、神灯最小化（`MagicMinimize`）、玻璃碎裂（`Shatter`）和响指粒子消散（`ThanosSnap`）动效：

- **有界帧缓存机制**：仅针对非全屏独占且未处于 `DWMWA_CLOAKED`（虚拟桌面隐藏）的窗口维护轻量缩略图缓存。硬性约束 **最多缓存 4 个活跃窗口、最大宽度 480px**，以 `900ms` 节流定时器刷新并通过 `TrimCache()` 及时释放 GDI/位图句柄，防止内存随窗口开关线性膨胀。
- **双通道高 DPI 精准抓取**：关闭/最小化触发时（带 `2400ms` 同句柄去重冷却），按光标/窗口所在显示器的 PerMonitorV2 DPI 缩放比（`GetDpiForMonitor` / `GetScaleForPoint`）计算物理像素区域，优先用 `BitBlt(SRCCOPY | CAPTUREBLT)` 捕获分层表面，失败时无缝降级至 `PrintWindow(PW_RENDERFULLCONTENT)`，交由独立透明叠层窗口 `WindowAnimFxOverlay` 完成帧动画后自动销毁。

### 2.3 动态 Z 序避让悬浮交互坞 (`src/AuraDockWindow.cs`)

1. **无遮挡的智能 Z 序避让**：
   - `EvaluateWindowOverlapYield` 周期性扫描可见非桌面窗口矩形与 Dock 区域是否发生交叠；并在窗口消息 `WM_WINDOWPOSCHANGING` 中拦截系统重排请求。
   - 当全屏应用、最大化窗口或工作窗口贴近 Dock 区域时，主动将自身切换至 `HWND_NOTOPMOST` + `HWND_BOTTOM` 沉底让行；当桌面重新留空时立即恢复 `HWND_TOPMOST`。
2. **原生快捷方式拖拽与音频感知**：
   - 利用 `SHGetFileInfoW` 提取拖入的 `.exe`、`.lnk` 与文件夹大图标并持久化列表；内置 CoreAudio 音频峰值监听与 LRC 歌词解析胶囊。
   - 自动检测 `TranslucentTB.exe` 运行状态，若存在则主动协调任务栏接管策略，做到无缝共存不打架。

### 2.4 极限内存压榨与惰性生命周期 (`src/TaskbarEngine.cs` & `src/MainWindow.cs`)

针对桌面驻留工具常见的高内存痛点（WPF 空闲常驻动辄 120–200 MB），`v3.0.0` 从三个层面做了激进优化：

| 优化维度 | 核心实现机制 | 实测内存水位 |
| :--- | :--- | :--- |
| **启动静默闭环自检** | `--self-check` 跳过渲染管线运行 11 项核心集成校验后立即释放 | **`1.76 MB`** (`Win11`) / **`1.77 MB`** (`Win10`) |
| **LOH 大对象堆紧致** | `TaskbarEngine.TrimSelf()` 设置 `GCSettings.LargeObjectHeapCompactionMode = CompactOnce`，执行阻塞式全代紧致回收，随后调用 Win32 `EmptyWorkingSet` 与 `SetProcessWorkingSetSizeEx(-1, -1)` 归还物理工作集页 | 常态 UI 引导后 **`29.91 MB`**（优化前 **`160.18 MB`**） |
| **托盘态视图树拆解与惰性加载** | `HideToTray()` 主动卸载非必要 UI 视觉元素并触发二次延迟修剪（`1.2s` + `45s` `_idleMemTimer`）；`SyncMouseFxLifecycle` / `SyncDesktopWidgetLifecycle` / `SyncImeOverlayLifecycle` 严格按开关惰性创建与销毁子窗体 | 最小化驻留托盘（4s 稳态）**`37.77 MB`** |

### 2.5 纯白硬件首启向导与旧版无锁覆盖 (`src/DesktopInitWindow.cs` & `src/UpdateManager.cs`)

- **纯白首启引导 (`DesktopInitWindow`)**：采用硬件合成优先设计（显式设置 `AllowsTransparency=false` 与 `Background=Brushes.White`，避免全屏透明叠层带来的合成掉帧），提供 6 个交互阶段：双语问候（`你好 -> Hello`）、隐藏/保留任务栏预览卡片开关、桌面实时时钟组件选型、**内嵌交互式双击空白桌面练兵沙盒（带波纹动效）**、开机自启开关及总结页。
- **互斥锁前置旧版检测与覆盖 (`UpdateManager.DetectAndOverwriteLegacyInstalls`)**：在 `Program.cs` 申请单实例互斥锁**之前**扫描标准安装目录及历史可执行路径，通过 `ShouldOverwriteCandidate` 比对版本特征；若存在旧版运行，平滑通知停用进程并热覆盖旧版二进制，无需用户手动卸载重装。
- **防篡改配置仓 (`SecurityGuard`)**：核心配置与授权状态采用 Windows `DPAPI` 结合 `HMAC-SHA256` 进行本地签名封存，热更新包通过 `latest.json` 下发并执行严格 `SHA256` 校验。

### 2.6 彩蛋引擎与工程完整性验证 (`src/DontClickEasterEgg.cs`)

- 致敬 PCL2 启动器经典「千万别点」机制：内置 8 阶段交互台词与动画剧本，完整联动桌面抖动、伪装提示、每日人品测算 (`ComputeDailyLuck`) 及最终跳转 Bilibili 经典彩蛋视频 `BV1GJ411x7h7`。
- **安全扫描实证**：`v3.0.0` 全量压缩包与单文件均已通过卡巴斯基 (`avp.com SCAN`) 本地扫描验证（**26/26 OK，0 检出**）。

---

## 3. 从源码零依赖构建与自检

环境要求：任意 Windows 10 / 11（内置 `.NET Framework 4.8` 与 PowerShell 5.1，**无需安装 Visual Studio 或 .NET SDK**）。

```powershell
# 1. 编译单文件 HOPEdesktop.exe 并生成双系统发布压缩包
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 2. 运行无头核心逻辑自检（校验首启默认策略、旧版覆盖、内存修剪、彩蛋与 UI 版本）
.\HOPEdesktop.exe --self-check
```

成功自检会输出 `AURABAR_SELF_CHECK_OK`，并验证 `FirstRunOnboarding=DefaultOn`、`LegacyAutoUpgrade=OK`、`AutoShortcutOnLaunch=OK`、`UltraLowMem=OK`、`UiV30=OK`、`FullscreenOnboarding=OK`、`DontClickBox=OK(8Gags+Bili)`。

---

## 4. 实时揽客与下载量统计机制

本仓库内置 **双通道流量与下载实时监控体系**，满足开发者对访客曝光与资产转化的持续观测需求：

1. **云端自动追踪（GitHub Actions + Badges）**：
   - 本页顶部集成即时页面访问量（PV）、Star/Fork 与各版本实时下载徽章。
   - 工作流 [`.github/workflows/track-stats.yml`](.github/workflows/track-stats.yml) 每 **6 小时**自动抓取全库与分版本资产下载数，持久化至 [`analytics/stats_history.csv`](analytics/stats_history.csv) 并自动生成 [`analytics/DOWNLOAD_REPORT.md`](analytics/DOWNLOAD_REPORT.md)。
   - *（可选增强）*：在仓库 `Settings -> Secrets and variables -> Actions` 中配置一个拥有 `repo` 只读权限的 PAT 并命名为 `TRAFFIC_TOKEN`，Actions 即可每 6 小时把 14 天独立访客（UV）、PV 与克隆数一并归档进 CSV（注：GitHub 默认内置 `GITHUB_TOKEN` 仅返回下载/Star/Fork，不返回 `/traffic/views`）。
2. **本地一键实时透视（无需额外配置 Secret）**：
   - 作者或维护者在已登录 `gh` CLI 的本地终端直接运行：

```powershell
.\tools\Track-GitHubStats.ps1
```

即可实时拉取 **最近 14 天访客 PV/UV 每日明细、Top 引流来源（Referrers）、最热访问页面、Clone 次数与各版本单文件下载排行榜**，并自动记录至本地 `analytics/local_traffic_log.csv`。

---

<a id="sponsor-support"></a>
## 5. 赞赏与支持

HOPEdesktop 是一款由个人开发者独立打磨的轻量工具。如果它让你的 Windows 桌面更加顺眼或提升了日常工作效率，欢迎通过下方渠道自愿赞赏支持作者继续迭代：

<div align="center">

| 支付宝 (Alipay) | 微信支付 (WeChat Pay) |
| :---: | :---: |
| <img src="docs/alipay_qr.png" alt="Alipay QR Code" width="220" /> | <img src="docs/wechat_qr.png" alt="WeChat Pay QR Code" width="220" /> |

</div>

---

## 6. 开源协议与版权声明

- 本项目源代码以 [`LICENSE`](LICENSE) 个人非商业学习协议公开，欢迎学习技术原理与提交 Issue / PR 交流改进。
- **版权声明**：`Copyright © 2026 zyyHOPE · 本产品为zyyHOPE研发严禁他人商用` —— 未经作者 zyyHOPE 明确书面授权，严禁将本软件、打包成品、衍生修改版用于任何商业售卖、付费分发、捆绑推广或企业商用场景。
