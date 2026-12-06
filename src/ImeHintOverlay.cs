using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AuraBarStudio
{
    /// <summary>
    /// 格致灵栏 · 光标输入法中/英 & 大写锁定轻量浮标提示（零键盘钩子、绝不卡游戏）
    /// 采用非侵入式前景线程语言与 IME 状态比对，状态切换时在光标旁轻柔浮现「中 / EN / CAPS」胶囊并在 1 秒后淡隐。
    /// </summary>
    public class ImeHintOverlay : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint WM_IME_CONTROL = 0x0283;
        private const uint IMC_GETCONVERSIONMODE = 0x0001;
        private const uint IMC_GETOPENSTATUS = 0x0005;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const int VK_CAPITAL = 0x14;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private AppConfig _cfg;
        private ThemePalette _pal;
        private readonly Grid _root;
        private readonly Border _shadowLayer;
        private readonly Border _pillBorder;
        private readonly Border _dot;
        private readonly TextBlock _labelTxt;

        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _hideTimer;
        private bool _hasBaseline = false;
        private string _lastBadge = "";

        public ImeHintOverlay(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            _pal = pal ?? ThemeManager.GetPalette("pure_white");

            Title = "AuraBar IME Indicator";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Opacity = 0;

            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            _root = new Grid { Margin = new Thickness(10) };

            _shadowLayer = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = Brushes.White,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 3,
                    Opacity = 0.18
                }
            };
            _root.Children.Add(_shadowLayer);

            _pillBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 11, 5)
            };
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _dot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _labelTxt = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(_dot);
            sp.Children.Add(_labelTxt);
            _pillBorder.Child = sp;
            _root.Children.Add(_pillBorder);

            Content = _root;

            SourceInitialized += delegate { ApplyTransparentExStyle(); };

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _pollTimer.Tick += delegate { PollImeState(); };

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
            _hideTimer.Tick += delegate
            {
                _hideTimer.Stop();
                DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
                fadeOut.Completed += delegate
                {
                    if (Opacity <= 0.02) Hide();
                };
                BeginAnimation(UIElement.OpacityProperty, fadeOut);
            };

            Closed += delegate
            {
                try { _pollTimer.Stop(); } catch { }
                try { _hideTimer.Stop(); } catch { }
            };
        }

        private void ApplyTransparentExStyle()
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

        public void ApplyConfig(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            if (pal != null) _pal = pal;

            if (_cfg != null && _cfg.EnableImeHint)
            {
                _hasBaseline = false;
                if (!_pollTimer.IsEnabled) _pollTimer.Start();
            }
            else
            {
                _pollTimer.Stop();
                _hideTimer.Stop();
                Hide();
            }
        }

        private void PollImeState()
        {
            if (_cfg == null || !_cfg.EnableImeHint) return;
            try
            {
                bool capsOn = (GetKeyState(VK_CAPITAL) & 0x0001) != 0;
                IntPtr fg = GetForegroundWindow();
                ushort langId = 0x0804;
                bool imeOpen = false;
                int convMode = 0;

                if (fg != IntPtr.Zero)
                {
                    uint pid;
                    uint tid = GetWindowThreadProcessId(fg, out pid);
                    IntPtr hkl = GetKeyboardLayout(tid);
                    langId = (ushort)((ulong)hkl.ToInt64() & 0xFFFF);

                    IntPtr imeWnd = ImmGetDefaultIMEWnd(fg);
                    if (imeWnd != IntPtr.Zero)
                    {
                        IntPtr openRes;
                        if (SendMessageTimeoutW(imeWnd, WM_IME_CONTROL, new IntPtr(IMC_GETOPENSTATUS), IntPtr.Zero, SMTO_ABORTIFHUNG, 55, out openRes) != IntPtr.Zero)
                        {
                            imeOpen = openRes != IntPtr.Zero;
                        }
                        IntPtr convRes;
                        if (SendMessageTimeoutW(imeWnd, WM_IME_CONTROL, new IntPtr(IMC_GETCONVERSIONMODE), IntPtr.Zero, SMTO_ABORTIFHUNG, 55, out convRes) != IntPtr.Zero)
                        {
                            convMode = (int)convRes.ToInt64();
                        }
                    }
                }

                string badge = ResolveImeBadge(capsOn, langId, imeOpen, convMode);
                if (!_hasBaseline)
                {
                    _hasBaseline = true;
                    _lastBadge = badge;
                    return;
                }

                if (badge != _lastBadge)
                {
                    _lastBadge = badge;
                    ShowBadgeNearCursor(badge);
                }
            }
            catch { }
        }

        public static string ResolveImeBadge(bool capsOn, ushort langId, bool imeOpen, int convMode)
        {
            if (capsOn) return "CAPS";
            int primaryLang = langId & 0x03FF;
            if (primaryLang == 0x04 || primaryLang == 0x11 || primaryLang == 0x12)
            {
                if (imeOpen && (convMode & 0x0001) != 0)
                {
                    return "中";
                }
            }
            return "EN";
        }

        private void ShowBadgeNearCursor(string badge)
        {
            bool isLight = (_pal == null || _pal.IsLight);
            _shadowLayer.Background = ThemeManager.Brush(isLight ? Color.FromRgb(0xFC, 0xFD, 0xFF) : Color.FromRgb(0x16, 0x1F, 0x30));
            _pillBorder.Background = ThemeManager.Brush(isLight ? Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xEC, 0x14, 0x1D, 0x2E));
            _pillBorder.BorderBrush = ThemeManager.Brush(isLight ? Color.FromRgb(0xD8, 0xE3, 0xF0) : Color.FromRgb(0x33, 0x41, 0x55));

            Color dotCol;
            if (badge == "CAPS") dotCol = Color.FromRgb(0xF5, 0x9E, 0x0B);
            else if (badge == "中") dotCol = _pal != null ? _pal.Brand : Color.FromRgb(0x0E, 0xA5, 0xE9);
            else dotCol = _pal != null ? _pal.Brand3 : Color.FromRgb(0x63, 0x66, 0xF1);

            _dot.Background = ThemeManager.Brush(dotCol);
            _labelTxt.Foreground = ThemeManager.Brush(isLight ? Color.FromRgb(0x0F, 0x17, 0x2A) : Color.FromRgb(0xF1, 0xF5, 0xF9));
            _labelTxt.Text = badge;

            POINT pt;
            if (GetCursorPos(out pt))
            {
                double dpiX = 1.0;
                double dpiY = 1.0;
                try
                {
                    PresentationSource ps = PresentationSource.FromVisual(this);
                    if (ps != null && ps.CompositionTarget != null)
                    {
                        dpiX = ps.CompositionTarget.TransformToDevice.M11;
                        dpiY = ps.CompositionTarget.TransformToDevice.M22;
                    }
                }
                catch { }
                Left = Math.Max(0, (pt.X / dpiX) + 14);
                Top = Math.Max(0, (pt.Y / dpiY) + 18);
            }

            if (!IsVisible) Show();
            BeginAnimation(UIElement.OpacityProperty, null);
            BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(Opacity, 0.98, TimeSpan.FromMilliseconds(110)));

            _hideTimer.Stop();
            _hideTimer.Start();
        }

        protected override void OnClosed(EventArgs e)
        {
            try { _pollTimer.Stop(); } catch { }
            try { _hideTimer.Stop(); } catch { }
            base.OnClosed(e);
        }
    }
}
