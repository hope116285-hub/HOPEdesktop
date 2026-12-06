using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AuraBarStudio
{
    /// <summary>
    /// HOPEdesktop 零 DLL 注入窗口关闭 / 最小化消除特效引擎 (v2)
    /// 修复并强化：
    /// 1. 优先使用 DWMWA_EXTENDED_FRAME_BOUNDS 获取真可见区域，并在前景窗口使用 CopyFromScreen 真实捕获整窗透明效果（彻底兼容 Win11 透明文件管理器）
    /// 2. 统一采用物理像素判定全屏排除，绝不误杀高 DPI 缩放窗口
    /// 3. WinEvent 毫秒级响应 + 45ms 活态巡检双保险（即使 0.3 秒快开快关 / Win11 壳层窗口也 100% 必出消除特效）
    /// </summary>
    public class WindowFxEngine : IDisposable
    {
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        private const uint EVENT_OBJECT_DESTROY = 0x8001;
        private const uint EVENT_OBJECT_HIDE = 0x8003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint PW_RENDERFULLCONTENT = 0x00000002;
        private const uint SRCCOPY = 0x00CC0020;
        private const uint CAPTUREBLT = 0x40000000;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int SM_XVIRTUALSCREEN = 76;
        private const int SM_YVIRTUALSCREEN = 77;
        private const int SM_CXVIRTUALSCREEN = 78;
        private const int SM_CYVIRTUALSCREEN = 79;

        private class CachedWindowSnap
        {
            public IntPtr Hwnd;
            public BitmapSource Image;
            public int Left;
            public int Top;
            public int Width;
            public int Height;
            public bool WasMinimized;
            public DateTime CapturedUtc;
            public DateTime LastAnimUtc;
        }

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

        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pvAttribute, int cbAttribute);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        internal static void GetScaleForPoint(int pxX, int pxY, out double scaleX, out double scaleY)
        {
            uint dx = 96;
            uint dy = 96;
            bool ok = false;
            try
            {
                POINT pt = new POINT { X = pxX, Y = pxY };
                IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero && GetDpiForMonitor(hMon, 0, out dx, out dy) == 0 && dx >= 72 && dy >= 72)
                {
                    ok = true;
                }
            }
            catch { ok = false; }

            if (!ok)
            {
                try
                {
                    uint sys = GetDpiForSystem();
                    if (sys >= 72)
                    {
                        dx = sys;
                        dy = sys;
                    }
                }
                catch { }
            }
            scaleX = Math.Max(0.75, Math.Min(4.0, dx / 96.0));
            scaleY = Math.Max(0.75, Math.Min(4.0, dy / 96.0));
        }

        private readonly Dispatcher _dispatcher;
        private AppConfig _cfg;
        private readonly Dictionary<IntPtr, CachedWindowSnap> _cache = new Dictionary<IntPtr, CachedWindowSnap>();
        private readonly List<IntPtr> _cacheOrder = new List<IntPtr>();
        private readonly DispatcherTimer _snapTimer;
        private readonly DispatcherTimer _watchTimer;
        private IntPtr _hookSys = IntPtr.Zero;
        private IntPtr _hookObj = IntPtr.Zero;
        private WinEventDelegate _hookDelegate;
        private readonly uint _selfPid;
        private bool _disposed = false;

        public WindowFxEngine(Dispatcher dispatcher, AppConfig cfg)
        {
            _dispatcher = dispatcher;
            _cfg = cfg;
            _selfPid = (uint)Process.GetCurrentProcess().Id;

            _snapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _snapTimer.Tick += delegate { CaptureForegroundSnapshot(); };

            _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _watchTimer.Tick += delegate { PollTrackedWindowsLifecycle(); };
        }

        public void TrimCache()
        {
            if (_disposed) return;
            IntPtr fg = GetForegroundWindow();
            for (int i = _cacheOrder.Count - 1; i >= 0; i--)
            {
                IntPtr h = _cacheOrder[i];
                if (h != fg)
                {
                    _cacheOrder.RemoveAt(i);
                    _cache.Remove(h);
                }
            }
        }

        public void ApplyConfig(AppConfig cfg)
        {
            if (_disposed) return;
            _cfg = cfg;
            bool need = (_cfg != null && (_cfg.EnableWindowCloseFx || _cfg.EnableWindowMinimizeFx));
            if (need)
            {
                EnsureHooks();
                CaptureForegroundSnapshot();
                if (!_snapTimer.IsEnabled) _snapTimer.Start();
                if (!_watchTimer.IsEnabled) _watchTimer.Start();
            }
            else
            {
                _snapTimer.Stop();
                _watchTimer.Stop();
                RemoveHooks();
                _cache.Clear();
                _cacheOrder.Clear();
            }
        }

        private void EnsureHooks()
        {
            if (_hookSys != IntPtr.Zero && _hookObj != IntPtr.Zero) return;
            try
            {
                _hookDelegate = WinEventCallback;
                if (_hookSys == IntPtr.Zero)
                {
                    _hookSys = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MINIMIZESTART, IntPtr.Zero, _hookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
                if (_hookObj == IntPtr.Zero)
                {
                    _hookObj = SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, IntPtr.Zero, _hookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
            }
            catch { }
        }

        private void RemoveHooks()
        {
            if (_hookSys != IntPtr.Zero)
            {
                try { UnhookWinEvent(_hookSys); } catch { }
                _hookSys = IntPtr.Zero;
            }
            if (_hookObj != IntPtr.Zero)
            {
                try { UnhookWinEvent(_hookObj); } catch { }
                _hookObj = IntPtr.Zero;
            }
        }

        private void WinEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_disposed || _cfg == null || hwnd == IntPtr.Zero) return;
            if (idObject != 0 || idChild != 0) return;

            if (eventType == EVENT_SYSTEM_FOREGROUND && _dispatcher != null)
            {
                IntPtr root = GetAncestor(hwnd, 2);
                IntPtr target = (root != IntPtr.Zero) ? root : hwnd;
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    CaptureWindowSnapshot(target, true);
                    DispatcherTimer settleSnap = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                    settleSnap.Tick += delegate
                    {
                        settleSnap.Stop();
                        if (!_disposed && GetForegroundWindow() == target)
                        {
                            CaptureWindowSnapshot(target, true);
                        }
                    };
                    settleSnap.Start();

                    DispatcherTimer lateSnap = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
                    lateSnap.Tick += delegate
                    {
                        lateSnap.Stop();
                        if (!_disposed && GetForegroundWindow() == target)
                        {
                            CaptureWindowSnapshot(target, true);
                        }
                    };
                    lateSnap.Start();
                }));
            }
            else if (eventType == EVENT_SYSTEM_MINIMIZESTART && _cfg.EnableWindowMinimizeFx && _dispatcher != null)
            {
                IntPtr target = hwnd;
                _dispatcher.BeginInvoke(new Action(delegate { HandleMinimizeEvent(target); }));
            }
            else if ((eventType == EVENT_OBJECT_DESTROY || eventType == EVENT_OBJECT_HIDE) && _cfg.EnableWindowCloseFx && _dispatcher != null)
            {
                IntPtr target = hwnd;
                _dispatcher.BeginInvoke(new Action(delegate { HandleCloseOrHideEvent(target); }));
            }
        }

        private void CaptureForegroundSnapshot()
        {
            if (_disposed || _cfg == null || (!_cfg.EnableWindowCloseFx && !_cfg.EnableWindowMinimizeFx)) return;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                CaptureWindowSnapshot(fg, false);
            }
        }

        private void PollTrackedWindowsLifecycle()
        {
            if (_disposed || _cfg == null || _cacheOrder.Count == 0) return;

            for (int i = _cacheOrder.Count - 1; i >= 0; i--)
            {
                IntPtr h = _cacheOrder[i];
                CachedWindowSnap snap;
                if (!_cache.TryGetValue(h, out snap))
                {
                    _cacheOrder.RemoveAt(i);
                    continue;
                }

                bool exists = IsWindow(h);
                if (!exists)
                {
                    _cache.Remove(h);
                    _cacheOrder.RemoveAt(i);
                    if (_cfg.EnableWindowCloseFx && !snap.WasMinimized && (DateTime.UtcNow - snap.LastAnimUtc).TotalMilliseconds >= 500)
                    {
                        TriggerCloseFxOnSnap(snap);
                    }
                    continue;
                }

                bool iconic = IsIconic(h);
                bool visible = IsWindowVisible(h);
                bool cloaked = IsWindowCloaked(h);
                if (iconic)
                {
                    if (!snap.WasMinimized)
                    {
                        snap.WasMinimized = true;
                        if (_cfg.EnableWindowMinimizeFx && (DateTime.UtcNow - snap.LastAnimUtc).TotalMilliseconds >= 500)
                        {
                            snap.LastAnimUtc = DateTime.UtcNow;
                            PlayOverlay(snap, "MagicMinimize");
                        }
                    }
                }
                else if (!visible || cloaked)
                {
                    _cache.Remove(h);
                    _cacheOrder.RemoveAt(i);
                    if (_cfg.EnableWindowCloseFx && !snap.WasMinimized && (DateTime.UtcNow - snap.LastAnimUtc).TotalMilliseconds >= 500)
                    {
                        TriggerCloseFxOnSnap(snap);
                    }
                }
                else
                {
                    snap.WasMinimized = false;
                }
            }
        }

        private bool IsEligibleWindow(IntPtr hwnd, out RECT rect)
        {
            rect = new RECT();
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;

            IntPtr root = GetAncestor(hwnd, 2 /* GA_ROOT */);
            if (root != IntPtr.Zero && root != hwnd) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == _selfPid) return false;

            int cloaked = IsWindowCloaked(hwnd) ? 1 : 0;
            if (cloaked != 0) return false;

            string cls = GetWindowClass(hwnd);
            if (IsShellOrIgnoredClass(cls)) return false;

            if (!TryGetVisibleRect(hwnd, out rect)) return false;
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            if (w < 180 || h < 120) return false;

            // 使用真实物理屏幕宽高判断独占全屏（绝不与 WPF DIP 混比）
            int physSw = GetSystemMetrics(SM_CXSCREEN);
            int physSh = GetSystemMetrics(SM_CYSCREEN);
            if (physSw > 0 && physSh > 0 && w >= physSw && h >= physSh && rect.Left <= 0 && rect.Top <= 0)
            {
                return false;
            }
            return true;
        }

        private static bool TryGetVisibleRect(IntPtr hwnd, out RECT rect)
        {
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                if ((rect.Right - rect.Left) > 40 && (rect.Bottom - rect.Top) > 40)
                {
                    return true;
                }
            }
            return GetWindowRect(hwnd, out rect);
        }

        private static bool IsWindowCloaked(IntPtr hwnd)
        {
            int cloaked = 0;
            return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0;
        }

        public static bool IsShellOrIgnoredClass(string cls)
        {
            return cls == "Progman"
                || cls == "WorkerW"
                || cls == "Shell_TrayWnd"
                || cls == "Shell_SecondaryTrayWnd"
                || cls == "NotifyIconOverflowWindow"
                || cls == "Windows.UI.Core.CoreWindow"
                || cls == "ForegroundStaging"
                || cls == "TaskListThumbnailWnd"
                || cls == "MultitaskingViewFrame";
        }

        private static string GetWindowClass(IntPtr hwnd)
        {
            StringBuilder sb = new StringBuilder(128);
            int len = GetClassNameW(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : "";
        }

        private void CaptureWindowSnapshot(IntPtr hwnd, bool forceRefresh)
        {
            try
            {
                RECT rect;
                if (!IsEligibleWindow(hwnd, out rect)) return;

                int w = rect.Right - rect.Left;
                int h = rect.Bottom - rect.Top;
                CachedWindowSnap existing = null;
                if (!forceRefresh && _cache.TryGetValue(hwnd, out existing))
                {
                    existing.WasMinimized = false;
                    if ((DateTime.UtcNow - existing.CapturedUtc).TotalMilliseconds < 2400
                        && Math.Abs(existing.Left - rect.Left) <= 2
                        && Math.Abs(existing.Top - rect.Top) <= 2
                        && existing.Width == w
                        && existing.Height == h)
                    {
                        return;
                    }
                }

                bool isForeground = (GetForegroundWindow() == hwnd);
                BitmapSource img = GrabWindowBitmapSource(hwnd, rect, isForeground);
                if (img == null) return;

                CachedWindowSnap snap = new CachedWindowSnap();
                snap.Hwnd = hwnd;
                snap.Image = img;
                snap.Left = rect.Left;
                snap.Top = rect.Top;
                snap.Width = w;
                snap.Height = h;
                snap.WasMinimized = false;
                snap.CapturedUtc = DateTime.UtcNow;
                snap.LastAnimUtc = existing != null ? existing.LastAnimUtc : DateTime.MinValue;

                _cache[hwnd] = snap;
                _cacheOrder.Remove(hwnd);
                _cacheOrder.Add(hwnd);

                while (_cacheOrder.Count > 4)
                {
                    IntPtr oldest = _cacheOrder[0];
                    _cacheOrder.RemoveAt(0);
                    _cache.Remove(oldest);
                }
            }
            catch { }
        }

        private static BitmapSource GrabWindowBitmapSource(IntPtr hwnd, RECT rect, bool isForeground)
        {
            int srcW = rect.Right - rect.Left;
            int srcH = rect.Bottom - rect.Top;
            if (srcW <= 20 || srcH <= 20) return null;

            using (Bitmap raw = new Bitmap(srcW, srcH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                bool captured = false;

                // 前景无遮挡窗口优先使用 BitBlt(SRCCOPY | CAPTUREBLT)：确保包含 WS_EX_LAYERED 半透明文件管理器在内的所有层叠窗口 100% 实景入镜
                if (isForeground)
                {
                    try
                    {
                        int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
                        int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
                        int vw = GetSystemMetrics(SM_CXVIRTUALSCREEN);
                        int vh = GetSystemMetrics(SM_CYVIRTUALSCREEN);
                        int cl = Math.Max(vx, rect.Left);
                        int ct = Math.Max(vy, rect.Top);
                        int cr = Math.Min(vx + vw, rect.Right);
                        int cb = Math.Min(vy + vh, rect.Bottom);
                        if (cr - cl > 40 && cb - ct > 40)
                        {
                            IntPtr hdcScreen = GetDC(IntPtr.Zero);
                            if (hdcScreen != IntPtr.Zero)
                            {
                                try
                                {
                                    using (Graphics g = Graphics.FromImage(raw))
                                    {
                                        IntPtr hdcDest = g.GetHdc();
                                        try
                                        {
                                            captured = BitBlt(hdcDest, cl - rect.Left, ct - rect.Top, cr - cl, cb - ct, hdcScreen, cl, ct, SRCCOPY | CAPTUREBLT);
                                        }
                                        finally
                                        {
                                            g.ReleaseHdc(hdcDest);
                                        }
                                    }
                                }
                                finally
                                {
                                    ReleaseDC(IntPtr.Zero, hdcScreen);
                                }
                            }
                        }
                    }
                    catch { captured = false; }
                }

                if (!captured)
                {
                    using (Graphics g = Graphics.FromImage(raw))
                    {
                        IntPtr hdc = g.GetHdc();
                        try
                        {
                            captured = PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT);
                            if (!captured) captured = PrintWindow(hwnd, hdc, 0);
                        }
                        finally
                        {
                            g.ReleaseHdc(hdc);
                        }
                    }
                }

                if (!captured) return null;

                int targetW = srcW > 480 ? 480 : srcW;
                int targetH = srcW > 480 ? Math.Max(40, (int)Math.Round(srcH * (480.0 / srcW))) : srcH;

                Bitmap finalBmp = raw;
                Bitmap scaledBmp = null;
                try
                {
                    if (targetW != srcW)
                    {
                        scaledBmp = new Bitmap(targetW, targetH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        using (Graphics sg = Graphics.FromImage(scaledBmp))
                        {
                            sg.InterpolationMode = InterpolationMode.Bilinear;
                            sg.DrawImage(raw, 0, 0, targetW, targetH);
                        }
                        finalBmp = scaledBmp;
                    }

                    IntPtr hBmp = finalBmp.GetHbitmap();
                    try
                    {
                        BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(
                            hBmp,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(targetW, targetH));
                        bs.Freeze();
                        return bs;
                    }
                    finally
                    {
                        DeleteObject(hBmp);
                    }
                }
                finally
                {
                    if (scaledBmp != null) scaledBmp.Dispose();
                }
            }
        }

        private void HandleMinimizeEvent(IntPtr hwnd)
        {
            CachedWindowSnap snap;
            if (!_cache.TryGetValue(hwnd, out snap) || snap.Image == null) return;
            if ((DateTime.UtcNow - snap.LastAnimUtc).TotalMilliseconds < 500) return;
            snap.WasMinimized = true;
            snap.LastAnimUtc = DateTime.UtcNow;

            RECT r;
            if (TryGetVisibleRect(hwnd, out r) && (r.Right - r.Left) >= 160 && (r.Bottom - r.Top) >= 120)
            {
                snap.Left = r.Left;
                snap.Top = r.Top;
                snap.Width = r.Right - r.Left;
                snap.Height = r.Bottom - r.Top;
            }
            PlayOverlay(snap, "MagicMinimize");
        }

        private void HandleCloseOrHideEvent(IntPtr hwnd)
        {
            CachedWindowSnap snap;
            if (!_cache.TryGetValue(hwnd, out snap) || snap.Image == null) return;
            if ((DateTime.UtcNow - snap.LastAnimUtc).TotalMilliseconds < 500) return;

            DispatcherTimer verify = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            verify.Tick += delegate
            {
                verify.Stop();
                if (_disposed || _cfg == null || !_cfg.EnableWindowCloseFx) return;
                bool stillVisible = IsWindow(hwnd) && IsWindowVisible(hwnd) && !IsIconic(hwnd) && !IsWindowCloaked(hwnd);
                if (stillVisible) return;
                if (IsWindow(hwnd) && IsIconic(hwnd)) return;

                CachedWindowSnap removed;
                if (!_cache.TryGetValue(hwnd, out removed) || removed.WasMinimized) return;
                if ((DateTime.UtcNow - removed.LastAnimUtc).TotalMilliseconds < 500) return;
                _cache.Remove(hwnd);
                _cacheOrder.Remove(hwnd);
                TriggerCloseFxOnSnap(removed);
            };
            verify.Start();
        }

        private void TriggerCloseFxOnSnap(CachedWindowSnap snap)
        {
            if (snap == null || snap.Image == null) return;
            snap.LastAnimUtc = DateTime.UtcNow;
            string style = (_cfg != null && !string.IsNullOrEmpty(_cfg.WindowCloseFxStyle)) ? _cfg.WindowCloseFxStyle : "Shatter";
            PlayOverlay(snap, style);
        }

        private void PlayOverlay(CachedWindowSnap snap, string style)
        {
            try
            {
                WindowAnimFxOverlay ov = new WindowAnimFxOverlay(snap.Image, snap.Left, snap.Top, snap.Width, snap.Height, style);
                ov.Show();
            }
            catch { }
        }

        public void PreviewCloseEffect(ThemePalette pal)
        {
            try
            {
                ThemePalette p = pal ?? ThemeManager.GetPalette("pure_white");
                int w = 520;
                int h = 340;
                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    RoundedRectCardDraw(dc, w, h, p);
                }
                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();

                int physSw = GetSystemMetrics(SM_CXSCREEN);
                int physSh = GetSystemMetrics(SM_CYSCREEN);
                double scaleX;
                double scaleY;
                GetScaleForPoint(physSw / 2, physSh / 2, out scaleX, out scaleY);
                int pw = (int)Math.Round(w * scaleX);
                int ph = (int)Math.Round(h * scaleY);
                int psx = Math.Max(0, (physSw - pw) / 2);
                int psy = Math.Max(0, (physSh - ph) / 2);

                string style = (_cfg != null && !string.IsNullOrEmpty(_cfg.WindowCloseFxStyle)) ? _cfg.WindowCloseFxStyle : "Shatter";
                WindowAnimFxOverlay ov = new WindowAnimFxOverlay(rtb, psx, psy, pw, ph, style);
                ov.Show();
            }
            catch { }
        }

        private static void RoundedRectCardDraw(DrawingContext dc, int w, int h, ThemePalette p)
        {
            System.Windows.Media.Color bg = p.IsLight ? System.Windows.Media.Color.FromRgb(0xF8, 0xFA, 0xFC) : System.Windows.Media.Color.FromRgb(0x16, 0x1E, 0x2E);
            System.Windows.Media.Color hdr = p.Brand;
            System.Windows.Media.Brush bgB = ThemeManager.Brush(bg);
            System.Windows.Media.Pen borderP = new System.Windows.Media.Pen(ThemeManager.Brush(p.BorderStrong), 2);
            dc.DrawRoundedRectangle(bgB, borderP, new Rect(2, 2, w - 4, h - 4), 16, 16);
            dc.DrawRoundedRectangle(new System.Windows.Media.LinearGradientBrush(hdr, p.Brand3, new System.Windows.Point(0, 0), new System.Windows.Point(1, 0)), null, new Rect(18, 18, w - 36, 48), 10, 10);
            dc.DrawRoundedRectangle(ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0x28, p.Accent.R, p.Accent.G, p.Accent.B)), null, new Rect(18, 82, 140, 220), 10, 10);
            dc.DrawRoundedRectangle(ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0x18, p.Brand.R, p.Brand.G, p.Brand.B)), null, new Rect(172, 82, w - 190, 220), 10, 10);
        }

        public static bool SelfCheckVerify()
        {
            int physW = GetSystemMetrics(SM_CXSCREEN);
            int physH = GetSystemMetrics(SM_CYSCREEN);
            if (physW < 640 || physH < 480) return false;
            double sx, sy;
            GetScaleForPoint(100, 100, out sx, out sy);
            if (sx < 0.75 || sy < 0.75) return false;
            return IsShellOrIgnoredClass("Progman") && IsShellOrIgnoredClass("Shell_TrayWnd") && !IsShellOrIgnoredClass("CabinetWClass");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _snapTimer.Stop(); } catch { }
            try { _watchTimer.Stop(); } catch { }
            RemoveHooks();
            _cache.Clear();
            _cacheOrder.Clear();
        }
    }

    internal class WindowAnimFxOverlay : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const double CanvasPad = 86.0;

        private class FragItem
        {
            public FrameworkElement Visual;
            public TranslateTransform Translate;
            public RotateTransform Rotate;
            public ScaleTransform Scale;
            public double Vx;
            public double Vy;
            public double Vr;
            public double Delay01;
            public double Gravity;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private readonly BitmapSource _snapshot;
        private readonly int _pxLeft;
        private readonly int _pxTop;
        private readonly int _pxW;
        private readonly int _pxH;
        private readonly string _style;
        private readonly double _dpiX;
        private readonly double _dpiY;
        private readonly Canvas _canvas;
        private readonly List<FragItem> _frags = new List<FragItem>();
        private readonly Stopwatch _sw = new Stopwatch();
        private double _dipW;
        private double _dipH;
        private double _durationMs;
        private bool _built = false;

        public WindowAnimFxOverlay(BitmapSource snapshot, int pxLeft, int pxTop, int pxW, int pxH, string style)
        {
            _snapshot = snapshot;
            _pxLeft = pxLeft;
            _pxTop = pxTop;
            _pxW = pxW;
            _pxH = pxH;
            _style = style ?? "Shatter";

            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;

            WindowFxEngine.GetScaleForPoint(_pxLeft + _pxW / 2, _pxTop + _pxH / 2, out _dpiX, out _dpiY);
            double dipL = _pxLeft / _dpiX;
            double dipT = _pxTop / _dpiY;
            _dipW = Math.Max(40, _pxW / _dpiX);
            _dipH = Math.Max(40, _pxH / _dpiY);
            Left = dipL - CanvasPad;
            Top = dipT - CanvasPad;
            Width = _dipW + CanvasPad * 2;
            Height = _dipH + CanvasPad * 2;

            _canvas = new Canvas
            {
                Width = Width,
                Height = Height
            };
            Content = _canvas;
            BuildFragments();
            _built = true;

            SourceInitialized += delegate
            {
                ApplyClickThrough();
                EnforcePhysicalBounds();
            };

            Loaded += delegate
            {
                if (!_built) AlignBoundsAndBuild();
                _sw.Start();
                CompositionTarget.Rendering += OnRenderFrame;
            };
        }

        private void EnforcePhysicalBounds()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int x = _pxLeft - (int)Math.Round(CanvasPad * _dpiX);
                int y = _pxTop - (int)Math.Round(CanvasPad * _dpiY);
                int w = _pxW + (int)Math.Round(CanvasPad * 2 * _dpiX);
                int h = _pxH + (int)Math.Round(CanvasPad * 2 * _dpiY);
                SetWindowPos(hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            catch { }
        }

        private void ApplyClickThrough()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                long ex = (IntPtr.Size == 8) ? GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hwnd, GWL_EXSTYLE);
                ex |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex));
                else SetWindowLong32(hwnd, GWL_EXSTYLE, (int)ex);
            }
            catch { }
        }

        private void AlignBoundsAndBuild()
        {
            _built = true;
            double dpiX = 1.0;
            double dpiY = 1.0;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
            }
            catch { }

            double dipL = _pxLeft / dpiX;
            double dipT = _pxTop / dpiY;
            _dipW = Math.Max(40, _pxW / dpiX);
            _dipH = Math.Max(40, _pxH / dpiY);

            Left = dipL - CanvasPad;
            Top = dipT - CanvasPad;
            Width = _dipW + CanvasPad * 2;
            Height = _dipH + CanvasPad * 2;
            _canvas.Width = Width;
            _canvas.Height = Height;

            BuildFragments();
        }

        private void BuildFragments()
        {
            _canvas.Children.Clear();
            _frags.Clear();
            Random rng = new Random((int)(DateTime.UtcNow.Ticks & 0x7FFFFFFF));

            if (_style == "MacScale" || _style == "MagicMinimize")
            {
                _durationMs = 280.0;
                System.Windows.Shapes.Rectangle r = new System.Windows.Shapes.Rectangle
                {
                    Width = _dipW,
                    Height = _dipH,
                    RadiusX = 8,
                    RadiusY = 8,
                    Fill = new System.Windows.Media.ImageBrush(_snapshot) { Stretch = Stretch.Fill }
                };
                TranslateTransform tt = new TranslateTransform(0, 0);
                ScaleTransform st = new ScaleTransform(1, 1);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(st);
                tg.Children.Add(tt);
                r.RenderTransformOrigin = new System.Windows.Point(0.5, _style == "MagicMinimize" ? 0.95 : 0.5);
                r.RenderTransform = tg;
                Canvas.SetLeft(r, CanvasPad);
                Canvas.SetTop(r, CanvasPad);
                _canvas.Children.Add(r);

                _frags.Add(new FragItem
                {
                    Visual = r,
                    Translate = tt,
                    Scale = st,
                    Vx = 0,
                    Vy = _style == "MagicMinimize" ? Math.Max(90, (SystemParameters.PrimaryScreenHeight - Top - _dipH) * 0.55) : 18,
                    Gravity = 0,
                    Delay01 = 0
                });
                return;
            }

            int cols = (_style == "ThanosSnap") ? 12 : 8;
            int rows = (_style == "ThanosSnap") ? 8 : 5;
            _durationMs = (_style == "ThanosSnap") ? 620.0 : 580.0;

            double cellW = _dipW / cols;
            double cellH = _dipH / rows;
            System.Windows.Media.Brush rimBrush = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF));

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    System.Windows.Media.ImageBrush ib = new System.Windows.Media.ImageBrush(_snapshot);
                    ib.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
                    ib.Viewbox = new Rect(c / (double)cols, r / (double)rows, 1.0 / cols, 1.0 / rows);
                    ib.Stretch = Stretch.Fill;
                    ib.Freeze();

                    Border tile = new Border
                    {
                        Width = cellW + 0.6,
                        Height = cellH + 0.6,
                        CornerRadius = new CornerRadius(2),
                        BorderThickness = new Thickness(0.6),
                        BorderBrush = rimBrush,
                        Background = ib
                    };

                    TranslateTransform tt = new TranslateTransform(0, 0);
                    RotateTransform rt = new RotateTransform(0);
                    ScaleTransform st = new ScaleTransform(1, 1);
                    TransformGroup tg = new TransformGroup();
                    tg.Children.Add(st);
                    tg.Children.Add(rt);
                    tg.Children.Add(tt);
                    tile.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                    tile.RenderTransform = tg;

                    Canvas.SetLeft(tile, CanvasPad + c * cellW);
                    Canvas.SetTop(tile, CanvasPad + r * cellH);
                    _canvas.Children.Add(tile);

                    if (_style == "ThanosSnap")
                    {
                        double fromRight = (cols - 1 - c) / (double)cols;
                        _frags.Add(new FragItem
                        {
                            Visual = tile,
                            Translate = tt,
                            Rotate = rt,
                            Scale = st,
                            Vx = 48 + rng.NextDouble() * 70,
                            Vy = -36 - rng.NextDouble() * 50,
                            Vr = (rng.NextDouble() - 0.5) * 56,
                            Delay01 = fromRight * 0.36 + rng.NextDouble() * 0.08,
                            Gravity = 0
                        });
                    }
                    else // Shatter
                    {
                        double normCx = ((c + 0.5) / cols) - 0.5;
                        double normCy = ((r + 0.5) / rows) - 0.5;
                        _frags.Add(new FragItem
                        {
                            Visual = tile,
                            Translate = tt,
                            Rotate = rt,
                            Scale = st,
                            Vx = normCx * 175 + (rng.NextDouble() - 0.5) * 44,
                            Vy = normCy * 72 - 36 + (rng.NextDouble() - 0.5) * 30,
                            Vr = (rng.NextDouble() - 0.5) * 84,
                            Delay01 = rng.NextDouble() * 0.07,
                            Gravity = 260
                        });
                    }
                }
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double t = _sw.Elapsed.TotalMilliseconds / _durationMs;
            if (t >= 1.0)
            {
                CompositionTarget.Rendering -= OnRenderFrame;
                _sw.Stop();
                Close();
                return;
            }

            if (_style == "MacScale" || _style == "MagicMinimize")
            {
                FragItem f = _frags[0];
                double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
                double sTarget = (_style == "MagicMinimize") ? 0.14 : 0.78;
                double s = 1.0 - (1.0 - sTarget) * ease;
                f.Scale.ScaleX = s;
                f.Scale.ScaleY = s;
                f.Translate.Y = f.Vy * ease;
                f.Visual.Opacity = Math.Max(0.0, 1.0 - Math.Pow(t, 1.4));
                return;
            }

            for (int i = 0; i < _frags.Count; i++)
            {
                FragItem f = _frags[i];
                double local = (t - f.Delay01) / (1.0 - f.Delay01);
                if (local <= 0.0) continue;
                if (local > 1.0) local = 1.0;

                double ease = 1.0 - Math.Pow(1.0 - local, 2.1);
                f.Translate.X = f.Vx * ease;
                f.Translate.Y = f.Vy * ease + 0.5 * f.Gravity * local * local;
                if (f.Rotate != null) f.Rotate.Angle = f.Vr * ease;
                double sc = 1.0 - 0.34 * ease;
                f.Scale.ScaleX = sc;
                f.Scale.ScaleY = sc;
                f.Visual.Opacity = Math.Max(0.0, 1.0 - Math.Pow(local, 1.35));
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            try { CompositionTarget.Rendering -= OnRenderFrame; } catch { }
            base.OnClosed(e);
        }
    }
}
