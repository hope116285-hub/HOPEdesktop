using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace AuraBarStudio
{
    /// <summary>
    /// 格致工坊原创全桌面生态交互引擎（零 Windhawk / 零 DLL 注入）
    /// 负责：
    /// 1. 桌面空白处双击优雅隐藏 / 显示桌面图标（退出与异常自动还原）
    /// 2. 文件管理器与系统设置窗口原生 DWM 琉璃材质协调（退出与关闭时自动还原）
    /// </summary>
    public class DesktopZenEngine : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONUP = 0x0202;
        private const uint WM_COMMAND = 0x0111;
        private static readonly IntPtr IDM_TOGGLE_DESKTOP_ICONS = new IntPtr(0x7402);
        private const uint GA_PARENT = 1;
        private const uint GA_ROOT = 2;
        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private const uint LVM_GETSELECTEDCOUNT = 0x1032;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_LAYERED = 0x00080000;
        private const uint LWA_ALPHA = 0x02;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int WCA_ACCENT_POLICY = 19;
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_OBJECT_CREATE = 0x8000;
        private const uint EVENT_OBJECT_SHOW = 0x8002;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWCOMPOSITIONATTRIBDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr childAfter, string className, string winName);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private readonly Dispatcher _dispatcher;
        private readonly Action<string> _onStatusToast;
        private AppConfig _cfg;
        private ThemePalette _pal;

        private IntPtr _mouseHook = IntPtr.Zero;
        private LowLevelMouseProc _mouseHookProc;
        private IntPtr _glassHookObj = IntPtr.Zero;
        private IntPtr _glassHookFg = IntPtr.Zero;
        private WinEventDelegate _glassHookProc;
        private long _lastClickTick = 0;
        private long _lastToggleTick = 0;
        private int _lastClickX = -9999;
        private int _lastClickY = -9999;

        private readonly DispatcherTimer _glassTimer;
        private static readonly Dictionary<IntPtr, bool> _styledHwnds = new Dictionary<IntPtr, bool>();
        private static readonly object _styledLock = new object();
        private bool _disposed = false;

        public DesktopZenEngine(Dispatcher dispatcher, AppConfig cfg, ThemePalette pal, Action<string> onStatusToast)
        {
            _dispatcher = dispatcher;
            _cfg = cfg;
            _pal = pal ?? ThemeManager.GetPalette("pure_white");
            _onStatusToast = onStatusToast;

            _glassTimer = new DispatcherTimer();
            _glassTimer.Interval = TimeSpan.FromMilliseconds(3500);
            _glassTimer.Tick += delegate { ApplyExplorerGlassPass(); };
        }

        public void ApplyConfig(AppConfig cfg, ThemePalette pal)
        {
            if (_disposed) return;
            _cfg = cfg;
            if (pal != null) _pal = pal;

            if (_cfg != null && _cfg.EnableDesktopDoubleClickHide)
            {
                EnsureMouseHook();
            }
            else
            {
                RemoveMouseHook();
            }

            if (_cfg != null && _cfg.EnableExplorerGlass)
            {
                EnsureGlassHooks();
                ApplyExplorerGlassPass();
                if (!_glassTimer.IsEnabled) _glassTimer.Start();
            }
            else
            {
                _glassTimer.Stop();
                RemoveGlassHooks();
                RestoreWindowBackdrops();
            }
        }

        private void EnsureGlassHooks()
        {
            if (_glassHookObj != IntPtr.Zero && _glassHookFg != IntPtr.Zero) return;
            try
            {
                _glassHookProc = GlassWinEventCallback;
                if (_glassHookObj == IntPtr.Zero)
                {
                    _glassHookObj = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_SHOW, IntPtr.Zero, _glassHookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
                if (_glassHookFg == IntPtr.Zero)
                {
                    _glassHookFg = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _glassHookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
            }
            catch { }
        }

        private void RemoveGlassHooks()
        {
            if (_glassHookObj != IntPtr.Zero)
            {
                try { UnhookWinEvent(_glassHookObj); } catch { }
                _glassHookObj = IntPtr.Zero;
            }
            if (_glassHookFg != IntPtr.Zero)
            {
                try { UnhookWinEvent(_glassHookFg); } catch { }
                _glassHookFg = IntPtr.Zero;
            }
        }

        private void GlassWinEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_disposed || _cfg == null || !_cfg.EnableExplorerGlass || hwnd == IntPtr.Zero) return;
            if (idObject != 0 || idChild != 0) return;

            try
            {
                if (IsActiveVideoOrFullscreenMedia())
                {
                    RestoreWindowBackdrops();
                    return;
                }

                string cls = GetWindowClass(hwnd);
                string title = GetWindowTitle(hwnd);
                if (IsGlassTargetWindow(cls, title))
                {
                    bool isLight = (_pal == null || _pal.IsLight);
                    int op = _cfg.ExplorerGlassOpacity;
                    ApplyWindowGlass(hwnd, isLight, op);

                    if (_dispatcher != null)
                    {
                        IntPtr target = hwnd;
                        DispatcherTimer recheck = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(95) };
                        recheck.Tick += delegate
                        {
                            recheck.Stop();
                            if (!_disposed && _cfg != null && _cfg.EnableExplorerGlass && IsWindow(target))
                            {
                                if (IsActiveVideoOrFullscreenMedia())
                                {
                                    RestoreWindowBackdrops();
                                    return;
                                }
                                string rCls = GetWindowClass(target);
                                string rTitle = GetWindowTitle(target);
                                if (IsGlassTargetWindow(rCls, rTitle))
                                {
                                    ApplyWindowGlass(target, (_pal == null || _pal.IsLight), _cfg.ExplorerGlassOpacity);
                                }
                                else
                                {
                                    RestoreNonTargetIfStyled(target);
                                }
                            }
                        };
                        recheck.Start();
                    }
                }
                else
                {
                    RestoreNonTargetIfStyled(hwnd);
                }
            }
            catch { }
        }

        private void EnsureMouseHook()
        {
            if (_mouseHook != IntPtr.Zero) return;
            try
            {
                _mouseHookProc = MouseHookCallback;
                IntPtr hMod = GetModuleHandleW(null);
                _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseHookProc, hMod, 0);
                if (_mouseHook == IntPtr.Zero)
                {
                    _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseHookProc, IntPtr.Zero, 0);
                }
            }
            catch
            {
                _mouseHook = IntPtr.Zero;
            }
        }

        private void RemoveMouseHook()
        {
            if (_mouseHook != IntPtr.Zero)
            {
                try { UnhookWindowsHookEx(_mouseHook); } catch { }
                _mouseHook = IntPtr.Zero;
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && (int)wParam == WM_LBUTTONUP && _cfg != null && _cfg.EnableDesktopDoubleClickHide)
                {
                    MSLLHOOKSTRUCT info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    long now = Environment.TickCount & 0x7FFFFFFF;
                    long sinceToggle = now - _lastToggleTick;
                    if (sinceToggle < 0) sinceToggle += 0x7FFFFFFF;
                    if (sinceToggle < 350)
                    {
                        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    }

                    long dt = now - _lastClickTick;
                    if (dt < 0) dt += 0x7FFFFFFF;

                    uint rawDbl = GetDoubleClickTime();
                    uint dblMs = Math.Max(450u, Math.Min(700u, rawDbl));

                    int dx = Math.Abs(info.pt.X - _lastClickX);
                    int dy = Math.Abs(info.pt.Y - _lastClickY);

                    if (dt > 20 && dt <= dblMs && dx <= 18 && dy <= 18)
                    {
                        _lastClickTick = 0;
                        _lastToggleTick = now;
                        int cx = info.pt.X;
                        int cy = info.pt.Y;
                        if (_dispatcher != null)
                        {
                            _dispatcher.BeginInvoke(new Action(delegate
                            {
                                HandleDesktopDoubleClick(cx, cy);
                            }));
                        }
                    }
                    else
                    {
                        _lastClickTick = now;
                        _lastClickX = info.pt.X;
                        _lastClickY = info.pt.Y;
                    }
                }
            }
            catch { }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private static string GetWindowClass(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            StringBuilder sb = new StringBuilder(128);
            int len = GetClassNameW(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : "";
        }

        private static bool IsDesktopHostClass(string cls)
        {
            return cls == "SysListView32" || cls == "SHELLDLL_DefView" || cls == "WorkerW" || cls == "Progman";
        }

        public static bool IsWallpaperHostProcess(string procName)
        {
            string p = (procName ?? "").Trim().ToLowerInvariant();
            if (p.Length == 0) return false;
            return p == "wallpaper32"
                || p == "wallpaper64"
                || p == "webwallpaper32"
                || p == "lively"
                || p == "wallpaperservice";
        }

        private static string GetProcessNameSafe(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                uint pid = 0;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid > 0)
                {
                    using (Process pr = Process.GetProcessById((int)pid))
                    {
                        return pr.ProcessName ?? "";
                    }
                }
            }
            catch { }
            return "";
        }

        private static bool IsPointOnDesktopSurface(int screenX, int screenY)
        {
            POINT pt;
            pt.X = screenX;
            pt.Y = screenY;
            IntPtr hit = WindowFromPoint(pt);
            if (hit == IntPtr.Zero) return false;

            IntPtr cur = hit;
            for (int depth = 0; depth < 12 && cur != IntPtr.Zero; depth++)
            {
                string cls = GetWindowClass(cur);
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return false;
                if (IsDesktopHostClass(cls)) return true;
                cur = GetAncestor(cur, GA_PARENT);
            }

            IntPtr root = GetAncestor(hit, GA_ROOT);
            if (root != IntPtr.Zero)
            {
                string rCls = GetWindowClass(root);
                if (rCls == "Shell_TrayWnd" || rCls == "Shell_SecondaryTrayWnd") return false;
                if (IsDesktopHostClass(rCls)) return true;
                if (IsWallpaperHostProcess(GetProcessNameSafe(root))) return true;
            }
            if (IsWallpaperHostProcess(GetProcessNameSafe(hit))) return true;
            return false;
        }

        public static bool FindDesktopViews(out IntPtr defView, out IntPtr listView)
        {
            defView = IntPtr.Zero;
            listView = IntPtr.Zero;

            IntPtr progman = FindWindowW("Progman", null);
            if (progman != IntPtr.Zero)
            {
                IntPtr dv = FindWindowExW(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv != IntPtr.Zero)
                {
                    IntPtr lv = FindWindowExW(dv, IntPtr.Zero, "SysListView32", null);
                    if (lv != IntPtr.Zero)
                    {
                        defView = dv;
                        listView = lv;
                        return true;
                    }
                }

                // Windows 11 24H2 nested WorkerW inside Progman
                IntPtr childW = IntPtr.Zero;
                for (int i = 0; i < 32; i++)
                {
                    childW = FindWindowExW(progman, childW, "WorkerW", null);
                    if (childW == IntPtr.Zero) break;
                    IntPtr cdv = FindWindowExW(childW, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (cdv != IntPtr.Zero)
                    {
                        IntPtr clv = FindWindowExW(cdv, IntPtr.Zero, "SysListView32", null);
                        if (clv != IntPtr.Zero)
                        {
                            defView = cdv;
                            listView = clv;
                            return true;
                        }
                    }
                }
            }

            IntPtr foundDv = IntPtr.Zero;
            IntPtr foundLv = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                string cls = GetWindowClass(hWnd);
                if (cls == "WorkerW" || cls == "Progman")
                {
                    IntPtr dv = FindWindowExW(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (dv != IntPtr.Zero)
                    {
                        IntPtr lv = FindWindowExW(dv, IntPtr.Zero, "SysListView32", null);
                        if (lv != IntPtr.Zero)
                        {
                            foundDv = dv;
                            foundLv = lv;
                            return false;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);

            defView = foundDv;
            listView = foundLv;
            return foundLv != IntPtr.Zero;
        }

        public static IntPtr FindDesktopListView()
        {
            IntPtr dv;
            IntPtr lv;
            FindDesktopViews(out dv, out lv);
            return lv;
        }

        private static bool ToggleDesktopIconsNative(IntPtr defView, IntPtr lv, bool targetVisible)
        {
            if (lv == IntPtr.Zero) return false;
            try
            {
                if (IsWindowVisible(lv) == targetVisible) return true;
                if (defView != IntPtr.Zero)
                {
                    IntPtr dummy = IntPtr.Zero;
                    SendMessageTimeoutW(defView, WM_COMMAND, IDM_TOGGLE_DESKTOP_ICONS, IntPtr.Zero, SMTO_ABORTIFHUNG, 200, out dummy);
                }
                if (IsWindowVisible(lv) != targetVisible)
                {
                    ShowWindow(lv, targetVisible ? SW_SHOW : SW_HIDE);
                }
                return IsWindowVisible(lv) == targetVisible;
            }
            catch { return false; }
        }

        private void HandleDesktopDoubleClick(int x, int y)
        {
            try
            {
                if (!IsPointOnDesktopSurface(x, y)) return;
                IntPtr defView;
                IntPtr lv;
                if (!FindDesktopViews(out defView, out lv) || lv == IntPtr.Zero) return;

                if (!IsWindowVisible(lv))
                {
                    if (ToggleDesktopIconsNative(defView, lv, true))
                    {
                        Notify("桌面图标已恢复显示");
                    }
                    return;
                }

                // Wait 30ms so Explorer finishes processing click-2 before checking selected icon count
                DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                settle.Tick += delegate
                {
                    settle.Stop();
                    try
                    {
                        if (_disposed || _cfg == null || !_cfg.EnableDesktopDoubleClickHide) return;
                        if (!IsPointOnDesktopSurface(x, y)) return;
                        IntPtr dvNow;
                        IntPtr lvNow;
                        if (!FindDesktopViews(out dvNow, out lvNow) || lvNow == IntPtr.Zero || !IsWindowVisible(lvNow)) return;

                        IntPtr selRes = IntPtr.Zero;
                        IntPtr ok = SendMessageTimeoutW(lvNow, LVM_GETSELECTEDCOUNT, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 120, out selRes);
                        if (ok != IntPtr.Zero && selRes == IntPtr.Zero)
                        {
                            if (ToggleDesktopIconsNative(dvNow, lvNow, false))
                            {
                                Notify("桌面图标已隐藏（再次双击空白桌面恢复）");
                            }
                        }
                    }
                    catch { }
                };
                settle.Start();
            }
            catch { }
        }

        public static bool AreDesktopIconsVisible()
        {
            try
            {
                IntPtr lv = FindDesktopListView();
                if (lv == IntPtr.Zero) return true;
                return IsWindowVisible(lv);
            }
            catch { return true; }
        }

        public bool ToggleDesktopIcons()
        {
            try
            {
                IntPtr dv;
                IntPtr lv;
                if (!FindDesktopViews(out dv, out lv) || lv == IntPtr.Zero) return true;
                bool currentlyVisible = IsWindowVisible(lv);
                bool targetVisible = !currentlyVisible;
                ToggleDesktopIconsNative(dv, lv, targetVisible);
                bool nowVisible = IsWindowVisible(lv);
                Notify(nowVisible ? "桌面图标已显示" : "桌面图标已隐藏（随时可双击桌面空白处恢复）");
                return nowVisible;
            }
            catch { return true; }
        }

        public static void RestoreDesktopIcons()
        {
            try
            {
                IntPtr dv;
                IntPtr lv;
                if (FindDesktopViews(out dv, out lv) && lv != IntPtr.Zero && !IsWindowVisible(lv))
                {
                    ToggleDesktopIconsNative(dv, lv, true);
                }
            }
            catch { }
        }

        private void Notify(string msg)
        {
            if (_onStatusToast != null)
            {
                try { _onStatusToast(msg); } catch { }
            }
        }

        public void RefreshExplorerGlassNow(AppConfig cfg, ThemePalette pal)
        {
            if (_disposed) return;
            if (cfg != null) _cfg = cfg;
            if (pal != null) _pal = pal;
            ApplyExplorerGlassPass();
        }

        private static string GetWindowTitle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            StringBuilder sb = new StringBuilder(256);
            int len = GetWindowTextW(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : "";
        }

        public static bool IsGlassTargetWindow(string cls, string title)
        {
            if (cls == "CabinetWClass") return true;
            if (cls == "ApplicationFrameWindow")
            {
                string t = (title ?? "").Trim();
                if (string.Equals(t, "设置", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t, "Settings", StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith("设置 -", StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith("Settings -", StringComparison.OrdinalIgnoreCase)
                    || t.EndsWith("- 设置", StringComparison.OrdinalIgnoreCase)
                    || t.EndsWith("- Settings", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                return false;
            }
            return false;
        }

        public static bool IsMediaOrVideoWindow(string procName, string cls, string title)
        {
            string p = (procName ?? "").Trim().ToLowerInvariant();
            string t = (title ?? "").Trim().ToLowerInvariant();
            string[] mediaProcs = new string[]
            {
                "microsoft.media.player", "video.ui", "microsoft.photos",
                "potplayermini64", "potplayermini", "potplayer",
                "vlc", "mpv", "qqplayer", "kmplayer",
                "mpc-hc64", "mpc-hc", "mpc-be64", "iina",
                "bilibili", "douyin", "iqiyi", "youku", "qqlive", "txvideo",
                "wmplayer", "movies"
            };
            for (int i = 0; i < mediaProcs.Length; i++)
            {
                if (p == mediaProcs[i] || p.IndexOf(mediaProcs[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            string[] mediaTitles = new string[]
            {
                ".mp4", ".mkv", ".avi", ".mov", ".webm", ".flv",
                "媒体播放器", "media player", "电影和电视", "movies & tv",
                "哔哩哔哩", "bilibili", "抖音", "爱奇艺", "腾讯视频", "优酷", "youtube"
            };
            for (int i = 0; i < mediaTitles.Length; i++)
            {
                if (t.IndexOf(mediaTitles[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsActiveVideoOrFullscreenMedia()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || !IsWindow(fg)) return false;

                string cls = GetWindowClass(fg);
                string title = GetWindowTitle(fg);
                string procName = "";
                try
                {
                    uint pid = 0;
                    GetWindowThreadProcessId(fg, out pid);
                    if (pid > 0)
                    {
                        using (Process pr = Process.GetProcessById((int)pid))
                        {
                            procName = pr.ProcessName ?? "";
                        }
                    }
                }
                catch { }

                if (IsMediaOrVideoWindow(procName, cls, title))
                {
                    return true;
                }

                if (!IsDesktopHostClass(cls))
                {
                    RECT r;
                    int physW = GetSystemMetrics(SM_CXSCREEN);
                    int physH = GetSystemMetrics(SM_CYSCREEN);
                    if (physW > 0 && physH > 0 && GetWindowRect(fg, out r))
                    {
                        int w = r.Right - r.Left;
                        int h = r.Bottom - r.Top;
                        if (w >= physW && h >= physH && r.Left <= 0 && r.Top <= 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void RestoreNonTargetIfStyled(IntPtr hwnd)
        {
            bool found = false;
            bool orig = false;
            lock (_styledLock)
            {
                if (_styledHwnds.TryGetValue(hwnd, out orig))
                {
                    found = true;
                    _styledHwnds.Remove(hwnd);
                }
            }
            if (found)
            {
                RestoreSingleWindow(hwnd, orig);
            }
        }

        private void ApplyExplorerGlassPass()
        {
            if (_cfg == null || !_cfg.EnableExplorerGlass) return;
            try
            {
                if (IsActiveVideoOrFullscreenMedia())
                {
                    RestoreWindowBackdrops();
                    return;
                }

                bool isLight = (_pal == null || _pal.IsLight);
                int opacityPct = _cfg.ExplorerGlassOpacity;
                List<IntPtr> targets = new List<IntPtr>();
                EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
                {
                    if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
                    string cls = GetWindowClass(hWnd);
                    string title = GetWindowTitle(hWnd);
                    if (IsGlassTargetWindow(cls, title))
                    {
                        targets.Add(hWnd);
                    }
                    return true;
                }, IntPtr.Zero);

                for (int i = 0; i < targets.Count; i++)
                {
                    ApplyWindowGlass(targets[i], isLight, opacityPct);
                }

                List<KeyValuePair<IntPtr, bool>> stale = new List<KeyValuePair<IntPtr, bool>>();
                lock (_styledLock)
                {
                    List<IntPtr> dead = new List<IntPtr>();
                    foreach (KeyValuePair<IntPtr, bool> kv in _styledHwnds)
                    {
                        if (!IsWindow(kv.Key))
                        {
                            dead.Add(kv.Key);
                        }
                        else if (!IsGlassTargetWindow(GetWindowClass(kv.Key), GetWindowTitle(kv.Key)))
                        {
                            stale.Add(kv);
                            dead.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < dead.Count; i++)
                    {
                        _styledHwnds.Remove(dead[i]);
                    }
                }
                for (int i = 0; i < stale.Count; i++)
                {
                    RestoreSingleWindow(stale[i].Key, stale[i].Value);
                }
            }
            catch { }
        }

        private static long GetExStyle(IntPtr hwnd)
        {
            return (IntPtr.Size == 8) ? GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hwnd, GWL_EXSTYLE);
        }

        private static void SetExStyle(IntPtr hwnd, long exStyle)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
            else SetWindowLong32(hwnd, GWL_EXSTYLE, (int)exStyle);
        }

        private static void ApplyWindowGlass(IntPtr hwnd, bool isLight, int opacityPct)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                if (OsCompatEngine.OsBuild >= 22621)
                {
                    int backdrop = 3; // DWMSBT_TRANSIENTWINDOW (Acrylic)
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                    int corner = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
                }
                else
                {
                    uint tint = isLight ? 0x38EEF4FCu : 0x48101828u;
                    SetAccent(hwnd, 3, tint);
                }

                // 整窗通透核心：为 CabinetWClass / ApplicationFrameWindow 叠加原生 WS_EX_LAYERED 透明度，让主工作区与侧栏全部透出壁纸
                long ex = GetExStyle(hwnd);
                bool hasLayered = (ex & WS_EX_LAYERED) != 0;
                lock (_styledLock)
                {
                    if (!_styledHwnds.ContainsKey(hwnd))
                    {
                        _styledHwnds[hwnd] = hasLayered;
                    }
                }
                if (!hasLayered)
                {
                    SetExStyle(hwnd, ex | WS_EX_LAYERED);
                }
                int clamped = Math.Max(55, Math.Min(96, opacityPct));
                byte alphaByte = (byte)Math.Max(140, Math.Min(248, (int)Math.Round(clamped * 2.55)));
                SetLayeredWindowAttributes(hwnd, 0, alphaByte, LWA_ALPHA);
            }
            catch { }
        }

        private static void SetAccent(IntPtr hwnd, int accentState, uint abgrColor)
        {
            ACCENT_POLICY accent = new ACCENT_POLICY();
            accent.AccentState = accentState;
            accent.AccentFlags = (accentState == 0) ? 0 : 2;
            accent.GradientColor = abgrColor;
            int sz = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(sz);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                WINDOWCOMPOSITIONATTRIBDATA data = new WINDOWCOMPOSITIONATTRIBDATA();
                data.Attribute = WCA_ACCENT_POLICY;
                data.SizeOfData = sz;
                data.Data = ptr;
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static void RestoreSingleWindow(IntPtr h, bool originallyLayered)
        {
            try
            {
                if (!IsWindow(h)) return;
                if (originallyLayered)
                {
                    SetLayeredWindowAttributes(h, 0, 255, LWA_ALPHA);
                }
                else
                {
                    long ex = GetExStyle(h);
                    if ((ex & WS_EX_LAYERED) != 0)
                    {
                        SetExStyle(h, ex & ~WS_EX_LAYERED);
                        SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                    }
                }

                if (OsCompatEngine.OsBuild >= 22621)
                {
                    int autoBackdrop = 0;
                    DwmSetWindowAttribute(h, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(int));
                }
                else
                {
                    SetAccent(h, 0, 0);
                }
            }
            catch { }
        }

        public static void RestoreWindowBackdrops()
        {
            List<KeyValuePair<IntPtr, bool>> copy = new List<KeyValuePair<IntPtr, bool>>();
            lock (_styledLock)
            {
                foreach (KeyValuePair<IntPtr, bool> kv in _styledHwnds) copy.Add(kv);
                _styledHwnds.Clear();
            }
            for (int i = 0; i < copy.Count; i++)
            {
                RestoreSingleWindow(copy[i].Key, copy[i].Value);
            }
        }

        public static void RestoreAllSafe()
        {
            RestoreDesktopIcons();
            RestoreWindowBackdrops();
        }

        public static bool SelfCheckVerify()
        {
            if (!IsDesktopHostClass("SysListView32") || !IsDesktopHostClass("SHELLDLL_DefView") || IsDesktopHostClass("Notepad"))
            {
                return false;
            }
            if (!IsGlassTargetWindow("CabinetWClass", "主文件夹")
                || !IsGlassTargetWindow("ApplicationFrameWindow", "设置")
                || !IsGlassTargetWindow("ApplicationFrameWindow", "Settings")
                || IsGlassTargetWindow("ApplicationFrameWindow", "媒体播放器")
                || IsGlassTargetWindow("ApplicationFrameWindow", "电影和电视")
                || IsGlassTargetWindow("ApplicationFrameWindow", "照片")
                || !IsMediaOrVideoWindow("vlc", "", "demo.mp4")
                || !IsWallpaperHostProcess("wallpaper64")
                || IsWallpaperHostProcess("msedge"))
            {
                return false;
            }
            FindDesktopListView();
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _glassTimer.Stop(); } catch { }
            RemoveGlassHooks();
            RemoveMouseHook();
            RestoreAllSafe();
        }
    }
}
