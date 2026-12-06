using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class MouseFeedbackOverlay : Window
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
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

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private class RippleSlot
        {
            public Ellipse Outer;
            public Ellipse Inner;
            public bool Active;
            public double Age;
            public double Cx;
            public double Cy;
            public double MaxD;
        }

        private struct ClickItem
        {
            public int X;
            public int Y;
            public bool RightButton;
        }

        private AppConfig _cfg;
        private ThemePalette _pal;
        private Canvas _canvas;
        private Ellipse _cursorHalo;
        private readonly RippleSlot[] _slots = new RippleSlot[8];
        private int _nextSlot = 0;

        private readonly Queue<ClickItem> _clickQueue = new Queue<ClickItem>();
        private int _rawMouseX = -9999;
        private int _rawMouseY = -9999;
        private bool _hasMouseMove = false;
        private double _haloCurX = -9999;
        private double _haloCurY = -9999;
        private double _haloOpacity = 0;
        private DateTime _lastMoveUtc = DateTime.MinValue;

        private DispatcherTimer _animTimer;
        private IntPtr _hookId = IntPtr.Zero;
        private LowLevelMouseProc _hookDelegate;

        private Brush _leftStroke;
        private Brush _leftFill;
        private Brush _rightStroke;
        private Brush _rightFill;

        public MouseFeedbackOverlay(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            _pal = pal ?? ThemeManager.GetPalette("pure_white");

            Title = "AuraBar Mouse Optical Layer";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;

            SyncVirtualScreenBounds();

            _canvas = new Canvas { IsHitTestVisible = false };
            for (int i = 0; i < _slots.Length; i++)
            {
                Ellipse outer = new Ellipse
                {
                    StrokeThickness = 2.0,
                    Fill = Brushes.Transparent,
                    Opacity = 0,
                    IsHitTestVisible = false
                };
                Ellipse inner = new Ellipse
                {
                    StrokeThickness = 0,
                    Opacity = 0,
                    IsHitTestVisible = false
                };
                _canvas.Children.Add(inner);
                _canvas.Children.Add(outer);
                _slots[i] = new RippleSlot { Outer = outer, Inner = inner, Active = false };
            }

            _cursorHalo = new Ellipse
            {
                Width = 36,
                Height = 36,
                Opacity = 0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(_cursorHalo);
            Content = _canvas;

            _animTimer = new DispatcherTimer();
            _animTimer.Interval = TimeSpan.FromMilliseconds(20);
            _animTimer.Tick += delegate { OnAnimTick(); };

            SourceInitialized += delegate
            {
                MakeClickThrough();
                if (_cfg != null && (_cfg.EnableMouseClickRipple || _cfg.EnableCursorHalo))
                {
                    InstallMouseHook();
                }
            };
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Closed += delegate
            {
                SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
                UninstallMouseHook();
                if (_animTimer != null) _animTimer.Stop();
            };

            ApplyConfig(_cfg, _pal);
        }

        public static void EvaluateRippleFrame(double age01, double maxDiameter, out double diameter, out double opacity)
        {
            double t = Math.Max(0.0, Math.Min(1.0, age01));
            double inv = 1.0 - t;
            double ease = 1.0 - inv * inv * inv;
            diameter = 8.0 + Math.Max(16.0, maxDiameter - 8.0) * ease;
            opacity = Math.Pow(inv, 1.65) * 0.80;
        }

        public void ApplyConfig(AppConfig cfg, ThemePalette pal)
        {
            _cfg = cfg;
            if (pal != null) _pal = pal;
            UpdatePresetBrushes();

            bool needActive = (_cfg != null && (_cfg.EnableMouseClickRipple || _cfg.EnableCursorHalo));
            if (!needActive)
            {
                UninstallMouseHook();
                ClearVisuals();
                if (IsVisible) Hide();
            }
            else
            {
                InstallMouseHook();
                if (!IsVisible) Show();
            }
        }

        private void ClearVisuals()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i].Active = false;
                _slots[i].Outer.Opacity = 0;
                _slots[i].Inner.Opacity = 0;
            }
            if (_cursorHalo != null) _cursorHalo.Opacity = 0;
            _haloOpacity = 0;
            if (_animTimer != null && _animTimer.IsEnabled) _animTimer.Stop();
        }

        private void UpdatePresetBrushes()
        {
            Color primary = Color.FromRgb(0x0E, 0xA5, 0xE9);
            Color secondary = Color.FromRgb(0x8B, 0x5C, 0xF6);

            if (_cfg != null && _cfg.MouseEffectPreset == "ApplePure")
            {
                primary = _pal != null && _pal.IsLight ? Color.FromRgb(0x25, 0x63, 0xEB) : Color.FromRgb(0xE2, 0xE8, 0xF0);
                secondary = Color.FromRgb(0x38, 0xBD, 0xF8);
            }
            else if (_cfg != null && _cfg.MouseEffectPreset == "SakuraGlow")
            {
                primary = Color.FromRgb(0xEC, 0x48, 0x99);
                secondary = Color.FromRgb(0xF5, 0x9E, 0x0B);
            }

            _leftStroke = ThemeManager.Brush(primary);
            _leftFill = ThemeManager.Brush(Color.FromArgb(0x40, primary.R, primary.G, primary.B));
            _rightStroke = ThemeManager.Brush(secondary);
            _rightFill = ThemeManager.Brush(Color.FromArgb(0x40, secondary.R, secondary.G, secondary.B));

            if (_cursorHalo != null)
            {
                RadialGradientBrush halo = new RadialGradientBrush();
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0x52, primary.R, primary.G, primary.B), 0.0));
                halo.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, secondary.R, secondary.G, secondary.B), 0.55));
                halo.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
                halo.Freeze();
                _cursorHalo.Fill = halo;
            }
        }

        private void SyncVirtualScreenBounds()
        {
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                SyncVirtualScreenBounds();
            }));
        }

        private void MakeClickThrough()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                if (IntPtr.Size == 8)
                {
                    long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                    ex |= (long)(WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                    SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex));
                }
                else
                {
                    int ex = GetWindowLong32(hwnd, GWL_EXSTYLE);
                    ex |= (WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
                    SetWindowLong32(hwnd, GWL_EXSTYLE, ex);
                }
            }
            catch { }
        }

        private void InstallMouseHook()
        {
            if (_hookId != IntPtr.Zero) return;
            try
            {
                _hookDelegate = HookCallback;
                using (Process curProcess = Process.GetCurrentProcess())
                using (ProcessModule curModule = curProcess.MainModule)
                {
                    IntPtr hMod = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
                    _hookId = SetWindowsHookEx(WH_MOUSE_LL, _hookDelegate, hMod, 0);
                }
            }
            catch { }
        }

        private void UninstallMouseHook()
        {
            try
            {
                if (_hookId != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookId);
                    _hookId = IntPtr.Zero;
                }
            }
            catch { }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _cfg != null)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_MOUSEMOVE || msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN)
                {
                    MSLLHOOKSTRUCT hs = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    if (msg == WM_MOUSEMOVE && _cfg.EnableCursorHalo)
                    {
                        _rawMouseX = hs.pt.x;
                        _rawMouseY = hs.pt.y;
                        _hasMouseMove = true;
                        _lastMoveUtc = DateTime.UtcNow;
                        if (_animTimer != null && !_animTimer.IsEnabled) _animTimer.Start();
                    }
                    else if ((msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN) && _cfg.EnableMouseClickRipple)
                    {
                        lock (_clickQueue)
                        {
                            if (_clickQueue.Count < 8)
                            {
                                _clickQueue.Enqueue(new ClickItem
                                {
                                    X = hs.pt.x,
                                    Y = hs.pt.y,
                                    RightButton = (msg == WM_RBUTTONDOWN)
                                });
                            }
                        }
                        if (_animTimer != null && !_animTimer.IsEnabled) _animTimer.Start();
                    }
                }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private Point ScreenDeviceToCanvasDip(int screenX, int screenY)
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            Point globalDip = (src != null && src.CompositionTarget != null)
                ? src.CompositionTarget.TransformFromDevice.Transform(new Point(screenX, screenY))
                : new Point(screenX, screenY);
            return new Point(globalDip.X - Left, globalDip.Y - Top);
        }

        private void OnAnimTick()
        {
            if (!IsVisible || _cfg == null)
            {
                _animTimer.Stop();
                return;
            }

            // 1. Drain pending click ripples
            while (true)
            {
                ClickItem item;
                lock (_clickQueue)
                {
                    if (_clickQueue.Count == 0) break;
                    item = _clickQueue.Dequeue();
                }
                SpawnRipple(item.X, item.Y, item.RightButton);
            }

            bool anyActive = false;

            // 2. Animate dual-ring ripples
            for (int i = 0; i < _slots.Length; i++)
            {
                RippleSlot s = _slots[i];
                if (!s.Active) continue;

                s.Age += 0.048;
                if (s.Age >= 1.0)
                {
                    s.Active = false;
                    s.Outer.Opacity = 0;
                    s.Inner.Opacity = 0;
                }
                else
                {
                    anyActive = true;
                    double outerD, outerOp;
                    EvaluateRippleFrame(s.Age, s.MaxD, out outerD, out outerOp);
                    s.Outer.Width = outerD;
                    s.Outer.Height = outerD;
                    Canvas.SetLeft(s.Outer, s.Cx - outerD * 0.5);
                    Canvas.SetTop(s.Outer, s.Cy - outerD * 0.5);
                    s.Outer.Opacity = outerOp;

                    double innerD = outerD * 0.72;
                    s.Inner.Width = innerD;
                    s.Inner.Height = innerD;
                    Canvas.SetLeft(s.Inner, s.Cx - innerD * 0.5);
                    Canvas.SetTop(s.Inner, s.Cy - innerD * 0.5);
                    s.Inner.Opacity = outerOp * 0.42;
                }
            }

            // 3. Soft cursor halo (smooth spring follow + fades out when still)
            if (_cfg.EnableCursorHalo && _hasMouseMove)
            {
                Point pt = ScreenDeviceToCanvasDip(_rawMouseX, _rawMouseY);
                if (_haloCurX < -1000) { _haloCurX = pt.X; _haloCurY = pt.Y; }
                _haloCurX += (pt.X - _haloCurX) * 0.35;
                _haloCurY += (pt.Y - _haloCurY) * 0.35;

                double idleSec = (DateTime.UtcNow - _lastMoveUtc).TotalSeconds;
                double targetOp = idleSec < 1.0 ? 0.48 : 0.0;
                _haloOpacity += (targetOp - _haloOpacity) * 0.16;
                if (_haloOpacity < 0.01) _haloOpacity = 0.0;

                Canvas.SetLeft(_cursorHalo, _haloCurX - 18.0);
                Canvas.SetTop(_cursorHalo, _haloCurY - 18.0);
                _cursorHalo.Opacity = _haloOpacity;

                if (_haloOpacity > 0.01 || Math.Abs(pt.X - _haloCurX) > 0.4 || Math.Abs(pt.Y - _haloCurY) > 0.4)
                {
                    anyActive = true;
                }
            }
            else if (_cursorHalo.Opacity > 0)
            {
                _cursorHalo.Opacity = 0;
                _haloOpacity = 0;
            }

            // Smart idle power saving: stop timer when completely settled
            if (!anyActive)
            {
                _animTimer.Stop();
            }
        }

        private void SpawnRipple(int screenX, int screenY, bool rightButton)
        {
            Point pt = ScreenDeviceToCanvasDip(screenX, screenY);
            RippleSlot s = _slots[_nextSlot % _slots.Length];
            _nextSlot++;

            s.Active = true;
            s.Age = 0.0;
            s.Cx = pt.X;
            s.Cy = pt.Y;
            s.MaxD = _cfg != null ? _cfg.MouseRippleSize : 64;
            s.Outer.Stroke = rightButton ? _rightStroke : _leftStroke;
            s.Inner.Fill = rightButton ? _rightFill : _leftFill;
            s.Outer.Width = 8;
            s.Outer.Height = 8;
            s.Outer.Opacity = 0.80;
            Canvas.SetLeft(s.Outer, pt.X - 4);
            Canvas.SetTop(s.Outer, pt.Y - 4);
        }
    }
}
