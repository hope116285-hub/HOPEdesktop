using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AuraBarStudio
{
    /// <summary>
    /// 格致灵栏 · 桌面极简琉璃小组件层（大字时钟 / 农历日期 / CPU内存胶囊 / 音乐音频频谱）
    /// 特性：
    /// - 锁定后自动设置 WS_EX_TRANSPARENT 鼠标穿透 + HWND_BOTTOM 贴合桌面底层，绝不遮挡工作窗口
    /// - 解锁后可自由拖动位置并持久化坐标
    /// - 绝不在含文字容器中放置 DropShadowEffect，全硬件 ClearType 高清渲染
    /// </summary>
    public class DesktopAmbientWidget : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private AppConfig _cfg;
        private ThemePalette _pal;
        private readonly Grid _rootHost;
        private Border _shadowLayer;
        private Border _cardLayer;
        private StackPanel _contentStack;
        private Border _unlockHintBanner;

        private TextBlock _dateTopTxt;
        private TextBlock _timeShadowTxt;
        private TextBlock _timeMainTxt;
        private Border _statsPill;
        private TextBlock _statsTxt;
        private Border _audioWrap;
        private readonly Border[] _audioBars = new Border[16];
        private readonly double[] _barHeights = new double[16];

        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _audioTimer;
        private ulong _prevIdle = 0;
        private ulong _prevKernel = 0;
        private ulong _prevUser = 0;
        private int _lastCpuPct = 0;
        private DateTime _lastStatsSample = DateTime.MinValue;
        private DateTime _lastAudioActiveUtc = DateTime.MinValue;
        private int _audioPhase = 0;

        public DesktopAmbientWidget(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            _pal = pal ?? ThemeManager.GetPalette("pure_white");

            Title = "AuraBar Desktop Ambient Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowActivated = false;

            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            _rootHost = new Grid { Margin = new Thickness(18) };
            _rootHost.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_cfg != null && !_cfg.DesktopWidgetLocked && e.LeftButton == MouseButtonState.Pressed)
                {
                    try
                    {
                        DragMove();
                        _cfg.DesktopWidgetX = Math.Round(Left);
                        _cfg.DesktopWidgetY = Math.Round(Top);
                        _cfg.Save();
                    }
                    catch { }
                }
            };

            BuildVisualTree();
            Content = _rootHost;

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null) src.AddHook(WndProc);
                    UpdateExStyle();
                    SendToDesktopBottom(hwnd);
                }
                ApplyPosition();
            };

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += delegate { RefreshClockAndStats(); };

            _audioTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
            _audioTimer.Tick += delegate { TickAudioSpectrum(); };

            Closed += delegate
            {
                try { _clockTimer.Stop(); } catch { }
                try { _audioTimer.Stop(); } catch { }
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGING && _cfg != null && _cfg.DesktopWidgetLocked)
            {
                try
                {
                    WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                    if (wp.hwndInsertAfter != HWND_BOTTOM)
                    {
                        wp.hwndInsertAfter = HWND_BOTTOM;
                        Marshal.StructureToPtr(wp, lParam, true);
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private static void SendToDesktopBottom(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try { SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } catch { }
        }

        private void UpdateExStyle()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                long ex = (IntPtr.Size == 8) ? GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hwnd, GWL_EXSTYLE);
                ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (_cfg == null || _cfg.DesktopWidgetLocked)
                {
                    ex |= WS_EX_TRANSPARENT;
                }
                else
                {
                    ex &= ~WS_EX_TRANSPARENT;
                }
                if (IntPtr.Size == 8)
                {
                    SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex));
                }
                else
                {
                    SetWindowLong32(hwnd, GWL_EXSTYLE, (int)ex);
                }
            }
            catch { }
        }

        private void BuildVisualTree()
        {
            _rootHost.Children.Clear();

            // Layer 0: Dedicated empty DropShadow sibling layer (for Glass style or unlocked guide)
            _shadowLayer = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = Brushes.Black,
                Opacity = 0.0,
                IsHitTestVisible = false
            };
            _shadowLayer.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 26,
                ShadowDepth = 6,
                Opacity = 0.25
            };
            _rootHost.Children.Add(_shadowLayer);

            // Layer 1: Crisp ClearType foreground container (zero shaders attached here)
            _cardLayer = new Border
            {
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(24, 16, 24, 16),
                BorderThickness = new Thickness(1)
            };

            _contentStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

            _unlockHintBanner = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(Color.FromArgb(0xCC, 0x0E, 0xA5, 0xE9)),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _unlockHintBanner.Child = new TextBlock
            {
                Text = "按住此区域拖动位置 · 完后在工坊锁定即可恢复鼠标穿透",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            _contentStack.Children.Add(_unlockHintBanner);

            _dateTopTxt = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            };
            _contentStack.Children.Add(_dateTopTxt);

            Grid clockGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -2, 0, 4) };
            _timeShadowTxt = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Light, Microsoft YaHei UI"),
                FontSize = 74,
                FontWeight = FontWeights.Light,
                Foreground = ThemeManager.Brush(Color.FromArgb(0x4A, 0x05, 0x0A, 0x14)),
                RenderTransform = new TranslateTransform(2, 3),
                IsHitTestVisible = false
            };
            _timeMainTxt = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Light, Microsoft YaHei UI"),
                FontSize = 74,
                FontWeight = FontWeights.Light,
                Foreground = Brushes.White
            };
            clockGrid.Children.Add(_timeShadowTxt);
            clockGrid.Children.Add(_timeMainTxt);
            _contentStack.Children.Add(clockGrid);

            _statsPill = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 2, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _statsTxt = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium
            };
            _statsPill.Child = _statsTxt;
            _contentStack.Children.Add(_statsPill);

            _audioWrap = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Height = 24,
                Padding = new Thickness(6, 2, 6, 2)
            };
            StackPanel barPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            for (int i = 0; i < _audioBars.Length; i++)
            {
                Border bar = new Border
                {
                    Width = 4,
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                _audioBars[i] = bar;
                _barHeights[i] = 4.0;
                barPanel.Children.Add(bar);
            }
            _audioWrap.Child = barPanel;
            _contentStack.Children.Add(_audioWrap);

            _cardLayer.Child = _contentStack;
            _rootHost.Children.Add(_cardLayer);
        }

        public void ApplyConfig(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            if (pal != null) _pal = pal;

            if (_cfg == null || !_cfg.EnableDesktopWidget)
            {
                _clockTimer.Stop();
                _audioTimer.Stop();
                Hide();
                return;
            }

            ApplyStyleVisuals();
            UpdateExStyle();
            RefreshClockAndStats();

            if (!IsVisible)
            {
                Show();
            }
            ApplyPosition();

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (_cfg.DesktopWidgetLocked && hwnd != IntPtr.Zero)
            {
                SendToDesktopBottom(hwnd);
            }

            if (!_clockTimer.IsEnabled) _clockTimer.Start();
            if (_cfg.DesktopWidgetShowAudio)
            {
                if (!_audioTimer.IsEnabled) _audioTimer.Start();
            }
            else
            {
                _audioTimer.Stop();
            }
        }

        public void ResetPosition()
        {
            if (_cfg != null)
            {
                _cfg.DesktopWidgetX = -1;
                _cfg.DesktopWidgetY = -1;
                _cfg.Save();
            }
            ApplyPosition();
        }

        private void ApplyPosition()
        {
            UpdateLayout();
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            double w = ActualWidth > 20 ? ActualWidth : 360;
            double h = ActualHeight > 20 ? ActualHeight : 210;

            if (_cfg != null && _cfg.DesktopWidgetX >= 0 && _cfg.DesktopWidgetY >= 0)
            {
                Left = Math.Max(-20, Math.Min(sw - 80, _cfg.DesktopWidgetX));
                Top = Math.Max(0, Math.Min(sh - 80, _cfg.DesktopWidgetY));
            }
            else
            {
                Left = Math.Round((sw - w) * 0.5);
                Top = 76; // Sits gently below top AuraDock capsule
            }
        }

        private void ApplyStyleVisuals()
        {
            string style = (_cfg != null && !string.IsNullOrEmpty(_cfg.DesktopWidgetStyle)) ? _cfg.DesktopWidgetStyle : "Cover";
            bool unlocked = (_cfg != null && !_cfg.DesktopWidgetLocked);
            _unlockHintBanner.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
            Cursor = unlocked ? Cursors.SizeAll : Cursors.Arrow;

            Color accent = _pal != null ? _pal.Brand : Color.FromRgb(0x38, 0xBD, 0xF8);
            Color accent2 = _pal != null ? _pal.Brand3 : Color.FromRgb(0x63, 0x66, 0xF1);

            if (style == "Glass")
            {
                _shadowLayer.Opacity = 0.85;
                _cardLayer.Background = ThemeManager.Brush(Color.FromArgb(0x6C, 0x0F, 0x17, 0x2A));
                _cardLayer.BorderBrush = ThemeManager.Brush(unlocked ? Color.FromRgb(0x38, 0xBD, 0xF8) : Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
                _cardLayer.BorderThickness = new Thickness(unlocked ? 1.5 : 1.0);
                _timeMainTxt.RenderTransform = Transform.Identity;
                _timeShadowTxt.RenderTransform = new TranslateTransform(2, 3);
                _timeMainTxt.FontSize = 68;
                _timeShadowTxt.FontSize = 68;
                _timeMainTxt.FontWeight = FontWeights.SemiBold;
                _timeShadowTxt.FontWeight = FontWeights.SemiBold;
            }
            else if (style == "Tilt")
            {
                _shadowLayer.Opacity = unlocked ? 0.3 : 0.0;
                _cardLayer.Background = unlocked ? ThemeManager.Brush(Color.FromArgb(0x38, 0x0F, 0x17, 0x2A)) : Brushes.Transparent;
                _cardLayer.BorderBrush = unlocked ? ThemeManager.Brush(Color.FromRgb(0x38, 0xBD, 0xF8)) : Brushes.Transparent;
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(new RotateTransform(-5.5));
                _timeMainTxt.RenderTransformOrigin = new Point(0.5, 0.5);
                _timeMainTxt.RenderTransform = tg;
                TransformGroup stg = new TransformGroup();
                stg.Children.Add(new RotateTransform(-5.5));
                stg.Children.Add(new TranslateTransform(3, 5));
                _timeShadowTxt.RenderTransformOrigin = new Point(0.5, 0.5);
                _timeShadowTxt.RenderTransform = stg;
                _timeMainTxt.FontSize = 76;
                _timeShadowTxt.FontSize = 76;
                _timeMainTxt.FontWeight = FontWeights.Bold;
                _timeShadowTxt.FontWeight = FontWeights.Bold;
            }
            else if (style == "Minimal")
            {
                _shadowLayer.Opacity = unlocked ? 0.3 : 0.0;
                _cardLayer.Background = unlocked ? ThemeManager.Brush(Color.FromArgb(0x38, 0x0F, 0x17, 0x2A)) : Brushes.Transparent;
                _cardLayer.BorderBrush = unlocked ? ThemeManager.Brush(Color.FromRgb(0x38, 0xBD, 0xF8)) : Brushes.Transparent;
                _timeMainTxt.RenderTransform = Transform.Identity;
                _timeShadowTxt.RenderTransform = new TranslateTransform(1, 2);
                _timeMainTxt.FontSize = 64;
                _timeShadowTxt.FontSize = 64;
                _timeMainTxt.FontWeight = FontWeights.Light;
                _timeShadowTxt.FontWeight = FontWeights.Light;
            }
            else // Cover
            {
                _shadowLayer.Opacity = unlocked ? 0.3 : 0.0;
                _cardLayer.Background = unlocked ? ThemeManager.Brush(Color.FromArgb(0x38, 0x0F, 0x17, 0x2A)) : Brushes.Transparent;
                _cardLayer.BorderBrush = unlocked ? ThemeManager.Brush(Color.FromRgb(0x38, 0xBD, 0xF8)) : Brushes.Transparent;
                _timeMainTxt.RenderTransform = Transform.Identity;
                _timeShadowTxt.RenderTransform = new TranslateTransform(2, 4);
                _timeMainTxt.FontSize = 80;
                _timeShadowTxt.FontSize = 80;
                _timeMainTxt.FontWeight = FontWeights.ExtraLight;
                _timeShadowTxt.FontWeight = FontWeights.ExtraLight;
            }

            _dateTopTxt.Foreground = ThemeManager.Brush(Color.FromArgb(0xEC, 0xFF, 0xFF, 0xFF));
            _timeMainTxt.Foreground = Brushes.White;
            _statsPill.Visibility = (_cfg != null && _cfg.DesktopWidgetShowStats) ? Visibility.Visible : Visibility.Collapsed;
            _statsPill.Background = ThemeManager.Brush(Color.FromArgb(0x52, 0x0F, 0x17, 0x2A));
            _statsPill.BorderBrush = ThemeManager.Brush(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));
            _statsTxt.Foreground = ThemeManager.Brush(Color.FromArgb(0xF0, 0xF8, 0xFA, 0xFC));

            _audioWrap.Visibility = (_cfg != null && _cfg.DesktopWidgetShowAudio) ? Visibility.Visible : Visibility.Collapsed;
            LinearGradientBrush barBrush = new LinearGradientBrush(accent2, accent, new Point(0, 1), new Point(0, 0));
            barBrush.Freeze();
            for (int i = 0; i < _audioBars.Length; i++)
            {
                _audioBars[i].Background = barBrush;
            }
        }

        private void RefreshClockAndStats()
        {
            DateTime now = DateTime.Now;
            string tStr = now.ToString("HH:mm");
            if (_timeMainTxt.Text != tStr)
            {
                _timeMainTxt.Text = tStr;
                _timeShadowTxt.Text = tStr;
            }

            string dateStr = FormatHeaderDate(now);
            if (_dateTopTxt.Text != dateStr)
            {
                _dateTopTxt.Text = dateStr;
            }

            if (_cfg != null && _cfg.DesktopWidgetShowStats && (DateTime.UtcNow - _lastStatsSample).TotalSeconds >= 1.9)
            {
                _lastStatsSample = DateTime.UtcNow;
                _lastCpuPct = SampleCpuPercent();
                GlobalMemorySnapshot snap = TaskbarEngine.GetGlobalMemorySnapshot();
                _statsTxt.Text = string.Format("CPU {0}%   ·   内存 {1:F1}/{2:F0} GB ({3}%)",
                    _lastCpuPct, snap.UsedPhysMb / 1024.0, snap.TotalPhysMb / 1024.0, snap.MemoryLoadPct);
            }
        }

        private int SampleCpuPercent()
        {
            try
            {
                FILETIME ftIdle, ftKernel, ftUser;
                if (!GetSystemTimes(out ftIdle, out ftKernel, out ftUser)) return _lastCpuPct;
                ulong idle = ((ulong)ftIdle.dwHighDateTime << 32) | ftIdle.dwLowDateTime;
                ulong kernel = ((ulong)ftKernel.dwHighDateTime << 32) | ftKernel.dwLowDateTime;
                ulong user = ((ulong)ftUser.dwHighDateTime << 32) | ftUser.dwLowDateTime;

                if (_prevKernel == 0 && _prevUser == 0)
                {
                    _prevIdle = idle;
                    _prevKernel = kernel;
                    _prevUser = user;
                    return 4;
                }

                ulong dIdle = idle - _prevIdle;
                ulong dTotal = (kernel - _prevKernel) + (user - _prevUser);
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;

                if (dTotal == 0) return _lastCpuPct;
                double pct = (1.0 - ((double)dIdle / dTotal)) * 100.0;
                return Math.Max(0, Math.Min(100, (int)Math.Round(pct)));
            }
            catch { return _lastCpuPct; }
        }

        private void TickAudioSpectrum()
        {
            if (_cfg == null || !_cfg.DesktopWidgetShowAudio) return;
            float peak = MusicEngine.SampleAudioPeakOnce();
            if (peak > 0.008f)
            {
                _lastAudioActiveUtc = DateTime.UtcNow;
                if (_audioTimer.Interval.TotalMilliseconds > 100)
                {
                    _audioTimer.Interval = TimeSpan.FromMilliseconds(65);
                }
            }
            else if ((DateTime.UtcNow - _lastAudioActiveUtc).TotalSeconds > 2.2)
            {
                if (_audioTimer.Interval.TotalMilliseconds < 350)
                {
                    _audioTimer.Interval = TimeSpan.FromMilliseconds(450);
                }
            }

            _audioPhase++;
            double norm = Math.Min(1.0, peak * 1.9);
            for (int i = 0; i < _audioBars.Length; i++)
            {
                double centerWeight = 1.0 - Math.Abs(i - 7.5) / 10.0;
                double wave = 0.55 + 0.45 * Math.Sin((_audioPhase * 0.42) + i * 0.72);
                double targetH = peak > 0.008f ? (4.0 + 18.0 * norm * wave * centerWeight) : 3.5;
                _barHeights[i] += (targetH - _barHeights[i]) * 0.36;
                _audioBars[i].Height = Math.Max(3.0, Math.Min(22.0, _barHeights[i]));
                _audioBars[i].Opacity = peak > 0.008f ? 0.92 : 0.42;
            }
        }

        public static string FormatHeaderDate(DateTime dt)
        {
            string[] weeks = new string[] { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
            string lunar = FormatLunarDate(dt);
            return string.Format("{0:MM月dd日}  ·  {1}  ·  {2}", dt, weeks[(int)dt.DayOfWeek], lunar);
        }

        public static string FormatLunarDate(DateTime dt)
        {
            try
            {
                ChineseLunisolarCalendar cal = new ChineseLunisolarCalendar();
                int year = cal.GetYear(dt);
                int month = cal.GetMonth(dt);
                int leapMonth = cal.GetLeapMonth(year);
                bool isLeap = false;
                if (leapMonth > 0)
                {
                    if (month == leapMonth) isLeap = true;
                    if (month >= leapMonth) month--;
                }
                int day = cal.GetDayOfMonth(dt);

                string[] mNames = new string[] { "", "正月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "冬月", "腊月" };
                string[] dNames = new string[]
                {
                    "", "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
                    "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
                    "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十"
                };

                string ms = (month >= 1 && month < mNames.Length) ? mNames[month] : (month + "月");
                string ds = (day >= 1 && day < dNames.Length) ? dNames[day] : (day + "日");
                return "农历" + (isLeap ? "闰" : "") + ms + ds;
            }
            catch
            {
                return "";
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            try { _clockTimer.Stop(); } catch { }
            try { _audioTimer.Stop(); } catch { }
            base.OnClosed(e);
        }
    }
}
