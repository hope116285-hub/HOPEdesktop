using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class AuraDockWindow : Window
    {
        private class DockIconSlot
        {
            public FrameworkElement HitBox;
            public ScaleTransform Scale;
            public TranslateTransform Lift;
            public Border GlowPill;
            public double CurScale = 1.0;
            public double CurLift = 0.0;
            public double CurPillW = 0.0;
            public bool Pressed = false;
        }

        private struct DockVisualTokens
        {
            public bool IsDarkDock;
            public Color FillTop;
            public Color FillBottom;
            public Color TextPrimary;
            public Color TextSecondary;
            public Color TextMuted;
            public Color Brand;
            public Color Accent;
            public Color Success;
            public Color Danger;
            public Color BorderIdle;
            public Color HoverWash;
            public Color DividerColor;
            public Color TopBevelPeak;
            public double ShadowOpacity;
        }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        private const uint EVENT_OBJECT_SHOW = 0x8002;
        private const uint EVENT_OBJECT_HIDE = 0x8003;
        private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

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

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        private DispatcherTimer _overlapTimer;
        private IntPtr _overlapHookSys = IntPtr.Zero;
        private IntPtr _overlapHookObj = IntPtr.Zero;
        private WinEventDelegate _overlapHookDelegate;
        private bool _yieldedBehindApp = false;
        private bool _overlapCheckQueued = false;
        private HwndSource _dockHwndSource;

        private AppConfig _cfg;
        private readonly Action _openHubCallback;
        private readonly Action _openFocusLockCallback;
        private readonly Action<string> _statusNoteCallback;
        private readonly Action _configMutatedCallback;

        private Border _glassBar;
        private Border _proximityGlow;
        private RadialGradientBrush _proximityBrush;
        private Border _topBevelLine;
        private Border _rimHighlight;
        private Border _topShine;
        private Grid _stage;
        private RadialGradientBrush _specularBrush;
        private StackPanel _contentRow;
        private Border _dragGrip;
        private StackPanel _expandableDrawer;

        private TextBlock _clockText;
        private Ellipse _focusPulseDot;
        private System.Windows.Shapes.Path _ramArcPath;
        private System.Windows.Shapes.Path _ramTrackPath;
        private TextBlock _ramText;
        private Border _tooltipPill;
        private TextBlock _tooltipText;
        private TranslateTransform _tooltipSlide;
        private TranslateTransform _dockSlide;

        private readonly List<DockIconSlot> _iconSlots = new List<DockIconSlot>();
        private double _hoverMouseX = -9999;

        private DispatcherTimer _tickTimer;
        private DispatcherTimer _autoHideTimer;
        private DispatcherTimer _vfxTimer;
        private readonly MusicEngine _musicEngine;

        private Border _lyricsPill;
        private Border _mediaCtrlsWrap;
        private Canvas _vfxCanvas;
        private Polyline _wavePrimary;
        private Polyline _waveSecondary;
        private readonly Ellipse[] _rippleRings = new Ellipse[5];
        private readonly double[] _rippleAge = new double[5];
        private readonly double[] _rippleX = new double[5];
        private readonly double[] _rippleY = new double[5];
        private readonly bool[] _rippleActive = new bool[5];
        private int _nextRippleIndex = 0;
        private double _wavePhase = 0;
        private double _smoothedPeak = 0;
        private double _rollingPeakAvg = 0.05;
        private DateTime _lastRippleUtc = DateTime.MinValue;
        private DateTime _lastAudioUtc = DateTime.MinValue;

        private TextBlock _lyricMainText;
        private TextBlock _lyricSubText;
        private FrameworkElement _musicBadgeIcon;
        private FrameworkElement _playPauseIconHost;
        private Border _playPauseBtn;
        private bool _lastRenderedPlaying = false;
        private bool _isTrimmingMemory = false;
        private bool _isScanningMusic = false;
        private bool _isDragging = false;
        private bool _compactCollapsed = false;
        private DateTime _lastPointerLeaveUtc = DateTime.UtcNow;

        private bool _dockCollapsed;
        private bool _isPointerInside;
        private DateTime _ramFlashUntil = DateTime.MinValue;
        private string _ramFlashLabel = "";
        private DockVisualTokens _dtokens;
        public Action OnFeatureUsed { get; set; }
        public Action OnToggleDesktopWidget { get; set; }

        public AuraDockWindow(AppConfig cfg, Action openHubCallback, Action openFocusLockCallback, Action<string> statusNoteCallback, Action configMutatedCallback)
        {
            _cfg = cfg;
            _openHubCallback = openHubCallback;
            _openFocusLockCallback = openFocusLockCallback;
            _statusNoteCallback = statusNoteCallback;
            _configMutatedCallback = configMutatedCallback;
            _musicEngine = new MusicEngine();

            Title = "HOPEdesktop Optical Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            AllowDrop = true;

            BuildShell();
            ApplyConfig(_cfg);

            DragEnter += OnDockDragEnterOrOver;
            DragOver += OnDockDragEnterOrOver;
            DragLeave += OnDockDragLeave;
            Drop += OnDockDrop;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            _tickTimer = new DispatcherTimer();
            _tickTimer.Interval = TimeSpan.FromMilliseconds(500);
            _tickTimer.Tick += delegate { UpdateClockAndRamTick(); };
            _tickTimer.Start();

            _autoHideTimer = new DispatcherTimer();
            _autoHideTimer.Interval = TimeSpan.FromMilliseconds(220);
            _autoHideTimer.Tick += delegate { EvaluateAutoHide(); };
            _autoHideTimer.Start();

            _vfxTimer = new DispatcherTimer();
            _vfxTimer.Interval = TimeSpan.FromMilliseconds(30);
            _vfxTimer.Tick += delegate { UpdateVfxAndPhysicsTick(); };
            _vfxTimer.Start();

            _overlapTimer = new DispatcherTimer();
            _overlapTimer.Interval = TimeSpan.FromMilliseconds(65);
            _overlapTimer.Tick += delegate { EvaluateWindowOverlapYield(); };
            _overlapTimer.Start();

            SourceInitialized += delegate
            {
                AttachZOrderGuard();
                EnsureOverlapHooks();
                EvaluateWindowOverlapYield();
            };

            Closed += delegate
            {
                try { _tickTimer.Stop(); } catch { }
                try { _autoHideTimer.Stop(); } catch { }
                try { _vfxTimer.Stop(); } catch { }
                try { _overlapTimer.Stop(); } catch { }
                RemoveOverlapHooks();
                try
                {
                    if (_dockHwndSource != null)
                    {
                        _dockHwndSource.RemoveHook(DockWndProc);
                        _dockHwndSource = null;
                    }
                }
                catch { }
                try { _musicEngine.Dispose(); } catch { }
                SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            };
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate { RepositionDock(); }));
        }

        private DockVisualTokens ResolveDockTokens()
        {
            ThemePalette pal = ThemeManager.GetPalette(_cfg.ThemeId);
            string vstyle = _cfg.DockVisualStyle ?? "VisionGlass";
            DockVisualTokens t = new DockVisualTokens();

            if (vstyle == "DynamicObsidian")
            {
                t.IsDarkDock = true;
                t.FillTop = Color.FromArgb(0xEE, 0x0B, 0x0E, 0x18);
                t.FillBottom = Color.FromArgb(0xF6, 0x05, 0x07, 0x0D);
                t.TextPrimary = Color.FromRgb(0xF8, 0xFA, 0xFC);
                t.TextSecondary = Color.FromRgb(0xCB, 0xD5, 0xE1);
                t.TextMuted = Color.FromRgb(0x94, 0xA3, 0xB8);
                t.Brand = Color.FromRgb(0x60, 0xA5, 0xFA);
                t.Accent = Color.FromRgb(0x38, 0xBD, 0xF8);
                t.Success = Color.FromRgb(0x34, 0xD3, 0x99);
                t.Danger = Color.FromRgb(0xFB, 0x71, 0x85);
                t.BorderIdle = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
                t.HoverWash = Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF);
                t.DividerColor = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                t.TopBevelPeak = Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF);
                t.ShadowOpacity = 0.44;
                return t;
            }

            t.IsDarkDock = !pal.IsLight;
            t.TextPrimary = pal.TextPrimary;
            t.TextSecondary = pal.TextSecondary;
            t.TextMuted = pal.TextMuted;
            t.Brand = pal.Brand;
            t.Accent = pal.Accent;
            t.Success = pal.Success;
            t.Danger = pal.Danger;

            if (vstyle == "CrystalMinimal")
            {
                if (pal.IsLight)
                {
                    t.FillTop = Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF);
                    t.FillBottom = Color.FromArgb(0x9E, 0xF1, 0xF5, 0xF9);
                    t.BorderIdle = Color.FromArgb(0x70, 0xE2, 0xE8, 0xF0);
                    t.HoverWash = Color.FromArgb(0x14, 0x0F, 0x17, 0x2A);
                    t.DividerColor = Color.FromArgb(0x20, 0x0F, 0x17, 0x2A);
                    t.TopBevelPeak = Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF);
                    t.ShadowOpacity = 0.11;
                }
                else
                {
                    t.FillTop = Color.FromArgb(0x9E, 0x10, 0x16, 0x2A);
                    t.FillBottom = Color.FromArgb(0x88, 0x09, 0x0D, 0x18);
                    t.BorderIdle = Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF);
                    t.HoverWash = Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF);
                    t.DividerColor = Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
                    t.TopBevelPeak = Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF);
                    t.ShadowOpacity = 0.34;
                }
                return t;
            }

            // Default: VisionGlass (VisionOS frosted crystal pill)
            if (pal.IsLight)
            {
                t.FillTop = Color.FromArgb(0xEA, 0xFF, 0xFF, 0xFF);
                t.FillBottom = Color.FromArgb(0xDC, 0xF4, 0xF7, 0xFB);
                t.BorderIdle = Color.FromArgb(0xAA, 0xCB, 0xD5, 0xE1);
                t.HoverWash = Color.FromArgb(0x12, 0x0F, 0x17, 0x2A);
                t.DividerColor = Color.FromArgb(0x1E, 0x0F, 0x17, 0x2A);
                t.TopBevelPeak = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
                t.ShadowOpacity = 0.15;
            }
            else
            {
                t.FillTop = pal.DockFillTop;
                t.FillBottom = pal.DockFillBottom;
                t.BorderIdle = Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF);
                t.HoverWash = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
                t.DividerColor = Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF);
                t.TopBevelPeak = Color.FromArgb(0x52, 0xFF, 0xFF, 0xFF);
                t.ShadowOpacity = 0.42;
            }
            return t;
        }

        private void BuildShell()
        {
            _stage = new Grid();
            _stage.Margin = new Thickness(20, 6, 20, 34);
            _stage.UseLayoutRounding = true;

            _dockSlide = new TranslateTransform(0, 0);
            _stage.RenderTransform = _dockSlide;

            // 4-Layer VisionOS Optical Glass Pill (anchored TopLeft so overlays never stretch it)
            _glassBar = new Border();
            _glassBar.HorizontalAlignment = HorizontalAlignment.Left;
            _glassBar.VerticalAlignment = VerticalAlignment.Top;
            _glassBar.BorderThickness = new Thickness(1);
            _glassBar.Padding = new Thickness(11, 5, 11, 5);
            _glassBar.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 28,
                ShadowDepth = 7,
                Opacity = 0.16
            };

            Grid barLayers = new Grid();

            // Layer 1: Upper glass sheen wash
            _topShine = new Border();
            _topShine.IsHitTestVisible = false;
            _topShine.VerticalAlignment = VerticalAlignment.Top;
            _topShine.Margin = new Thickness(-11, -5, -11, 0);
            barLayers.Children.Add(_topShine);

            // Layer 2: VisionOS Proximity Inner Glow (tracks cursor horizontally beneath icons)
            _proximityBrush = new RadialGradientBrush();
            _proximityBrush.GradientOrigin = new Point(0.5, 0.5);
            _proximityBrush.Center = new Point(0.5, 0.5);
            _proximityBrush.RadiusX = 0.22;
            _proximityBrush.RadiusY = 1.4;
            _proximityBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x2E, 0x38, 0xBD, 0xF8), 0.0));
            _proximityBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0x63, 0x66, 0xF1), 0.45));
            _proximityBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x38, 0xBD, 0xF8), 1.0));

            _proximityGlow = new Border();
            _proximityGlow.IsHitTestVisible = false;
            _proximityGlow.Margin = new Thickness(-11, -5, -11, -5);
            _proximityGlow.Background = _proximityBrush;
            _proximityGlow.Opacity = 0.0;
            barLayers.Children.Add(_proximityGlow);

            // Layer 3: Precision 1px top specular bevel rim + cursor-tracking edge highlight
            _topBevelLine = new Border();
            _topBevelLine.IsHitTestVisible = false;
            _topBevelLine.Height = 1;
            _topBevelLine.VerticalAlignment = VerticalAlignment.Top;
            _topBevelLine.Margin = new Thickness(8, -5, 8, 0);
            barLayers.Children.Add(_topBevelLine);

            _specularBrush = new RadialGradientBrush();
            _specularBrush.GradientOrigin = new Point(0.5, 0.0);
            _specularBrush.Center = new Point(0.5, 0.0);
            _specularBrush.RadiusX = 0.30;
            _specularBrush.RadiusY = 1.6;
            _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.0));
            _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x0E, 0xA5, 0xE9), 0.35));
            _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF), 1.0));

            _rimHighlight = new Border();
            _rimHighlight.IsHitTestVisible = false;
            _rimHighlight.BorderThickness = new Thickness(1.2);
            _rimHighlight.BorderBrush = _specularBrush;
            _rimHighlight.Margin = new Thickness(-11, -5, -11, -5);
            barLayers.Children.Add(_rimHighlight);

            // Layer 4: Foreground Content Row
            _contentRow = new StackPanel();
            _contentRow.Orientation = Orientation.Horizontal;
            _contentRow.VerticalAlignment = VerticalAlignment.Center;
            barLayers.Children.Add(_contentRow);

            _glassBar.Child = barLayers;
            _glassBar.MouseMove += OnBarMouseMove;
            _glassBar.MouseEnter += OnBarMouseEnter;
            _glassBar.MouseLeave += OnBarMouseLeave;
            _glassBar.MouseLeftButtonDown += OnBarDragMouseDown;
            _glassBar.MouseRightButtonUp += OnBarRightClick;

            _stage.Children.Add(_glassBar);

            // Floating silky optical tooltip inside an overlay Canvas (zero layout inflation)
            Canvas tooltipCanvas = new Canvas { IsHitTestVisible = false };
            Panel.SetZIndex(tooltipCanvas, 50);

            _tooltipPill = new Border();
            _tooltipPill.Padding = new Thickness(10, 4, 10, 4);
            _tooltipPill.CornerRadius = new CornerRadius(9);
            _tooltipPill.BorderThickness = new Thickness(1);
            _tooltipPill.Opacity = 0;
            _tooltipPill.IsHitTestVisible = false;
            _tooltipSlide = new TranslateTransform(0, 4);
            _tooltipPill.RenderTransform = _tooltipSlide;

            _tooltipText = new TextBlock();
            _tooltipText.FontSize = 11;
            _tooltipText.FontWeight = FontWeights.Medium;
            _tooltipText.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _tooltipPill.Child = _tooltipText;
            Canvas.SetLeft(_tooltipPill, 0);
            Canvas.SetTop(_tooltipPill, 0);
            tooltipCanvas.Children.Add(_tooltipPill);

            _stage.Children.Add(tooltipCanvas);
            Content = _stage;
        }

        private void OnBarMouseEnter(object sender, MouseEventArgs e)
        {
            _isPointerInside = true;
            AnimateBarPresence(true);
            SetCompactDrawerExpanded(true);
        }

        private void OnBarMouseLeave(object sender, MouseEventArgs e)
        {
            _isPointerInside = false;
            _hoverMouseX = -9999;
            _lastPointerLeaveUtc = DateTime.UtcNow;
            AnimateBarPresence(false);
            HideTooltip();
        }

        private void OnBarMouseMove(object sender, MouseEventArgs e)
        {
            if (_glassBar == null || _glassBar.ActualWidth <= 1) return;
            Point pt = e.GetPosition(_glassBar);
            _hoverMouseX = pt.X;
            double nx = Math.Max(0.0, Math.Min(1.0, pt.X / _glassBar.ActualWidth));
            double ny = Math.Max(0.0, Math.Min(1.0, pt.Y / Math.Max(1.0, _glassBar.ActualHeight)));
            _specularBrush.GradientOrigin = new Point(nx, ny);
            _specularBrush.Center = new Point(nx, ny);
            _proximityBrush.GradientOrigin = new Point(nx, 0.5);
            _proximityBrush.Center = new Point(nx, 0.5);
        }

        private void AnimateBarPresence(bool inside)
        {
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseOut };
            double rimTarget = inside ? Math.Max(0.28, _cfg.SpecularIntensity / 100.0) : Math.Max(0.12, (_cfg.SpecularIntensity / 100.0) * 0.36);
            _rimHighlight.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(rimTarget, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
            _proximityGlow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(inside ? 1.0 : 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            if (_dragGrip != null)
            {
                _dragGrip.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(inside ? 0.85 : 0.22, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            }
        }

        private void SetCompactDrawerExpanded(bool expanded)
        {
            if (_expandableDrawer == null) return;
            if (!_cfg.DockCompactIdle) expanded = true;

            _compactCollapsed = !expanded;
            Visibility targetVis = expanded ? Visibility.Visible : Visibility.Collapsed;
            if (_expandableDrawer.Visibility != targetVis)
            {
                _expandableDrawer.Visibility = targetVis;
                if (expanded)
                {
                    _expandableDrawer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(210)));
                }
            }
        }

        private void OnBarDragMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (_cfg.LockPosition)
            {
                ShowTooltipForElement(_glassBar, "位置已锁定（右键菜单可解锁拖动）");
                return;
            }
            _isDragging = true;
            try
            {
                DragMove();
                Rect vs = new Rect(
                    SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth,
                    SystemParameters.VirtualScreenHeight);
                double w = ActualWidth > 1 ? ActualWidth : 520;
                double h = ActualHeight > 1 ? ActualHeight : 96;
                Left = Math.Max(vs.Left - 24, Math.Min(vs.Right - w + 24, Left));
                Top = Math.Max(vs.Top - 6, Math.Min(vs.Bottom - h + 24, Top));

                Rect wa = SystemParameters.WorkArea;
                double centerLeft = wa.Left + (wa.Width - w) * 0.5;
                if (Math.Abs(Left - centerLeft) <= 18.0)
                {
                    Left = centerLeft;
                }
                if (Top <= wa.Top + 10)
                {
                    Top = wa.Top - 4;
                }

                _cfg.DockEdgeMode = "Float";
                _cfg.UseCustomPosition = true;
                _cfg.CustomX = Math.Round(Left);
                _cfg.CustomY = Math.Round(Top);
                _cfg.Save();
                if (_configMutatedCallback != null) _configMutatedCallback();
            }
            catch { }
            finally { _isDragging = false; }
        }

        public void ApplyConfig(AppConfig cfg)
        {
            _cfg = cfg;
            if (!_cfg.DockEnabled)
            {
                Hide();
                return;
            }
            if (!IsVisible) Show();
            ApplyDockGeometryAndItems();
            RepositionDock();
        }

        private void ApplyDockGeometryAndItems()
        {
            _dtokens = ResolveDockTokens();
            double cr = _cfg.DockCornerRadius;
            CornerRadius glassCr = new CornerRadius(cr);
            CornerRadius shineCr = new CornerRadius(cr, cr, 0, 0);

            _glassBar.Width = double.NaN;
            _glassBar.Height = _cfg.DockHeight;
            _glassBar.MinHeight = _cfg.DockHeight;
            _glassBar.Padding = new Thickness(11, 5, 11, 5);
            _glassBar.CornerRadius = glassCr;
            _glassBar.BorderBrush = ThemeManager.Brush(_dtokens.BorderIdle);
            _rimHighlight.CornerRadius = glassCr;
            _rimHighlight.Margin = new Thickness(-11, -5, -11, -5);
            _proximityGlow.CornerRadius = glassCr;
            _proximityGlow.Margin = new Thickness(-11, -5, -11, -5);
            _topBevelLine.Margin = new Thickness(8, -5, 8, 0);

            DropShadowEffect dse = _glassBar.Effect as DropShadowEffect;
            if (dse != null)
            {
                dse.Opacity = _dtokens.ShadowOpacity;
                dse.BlurRadius = 28;
                dse.ShadowDepth = 7;
            }

            _specularBrush.GradientStops.Clear();
            if (_dtokens.IsDarkDock)
            {
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xDC, 0xFF, 0xFF, 0xFF), 0.0));
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x38, 0xBD, 0xF8), 0.35));
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF), 1.0));
            }
            else
            {
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.0));
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x0E, 0xA5, 0xE9), 0.35));
                _specularBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x45, 0x94, 0xA3, 0xB8), 1.0));
            }

            LinearGradientBrush bg = new LinearGradientBrush(_dtokens.FillTop, _dtokens.FillBottom, new Point(0, 0), new Point(0, 1));
            bg.Freeze();
            _glassBar.Background = bg;

            _topShine.CornerRadius = shineCr;
            _topShine.Margin = new Thickness(-11, -5, -11, 0);
            _topShine.Height = Math.Max(12, _cfg.DockHeight * 0.44);
            LinearGradientBrush sb = new LinearGradientBrush(
                Color.FromArgb((byte)(_dtokens.IsDarkDock ? 0x20 : 0x70), 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
                new Point(0, 0), new Point(0, 1));
            sb.Freeze();
            _topShine.Background = sb;

            // Precision 1px VisionOS Top Specular Bevel (center luminous -> faded edges)
            LinearGradientBrush bevelBrush = new LinearGradientBrush();
            bevelBrush.StartPoint = new Point(0, 0.5);
            bevelBrush.EndPoint = new Point(1, 0.5);
            bevelBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
            bevelBrush.GradientStops.Add(new GradientStop(_dtokens.TopBevelPeak, 0.5));
            bevelBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
            bevelBrush.Freeze();
            _topBevelLine.Background = bevelBrush;

            _rimHighlight.Opacity = Math.Max(0.12, (_cfg.SpecularIntensity / 100.0) * 0.36);

            _tooltipPill.Background = ThemeManager.Brush(_dtokens.IsDarkDock ? Color.FromArgb(0xEC, 0x0F, 0x17, 0x2A) : Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF));
            _tooltipPill.BorderBrush = ThemeManager.Brush(_dtokens.BorderIdle);
            _tooltipText.Foreground = ThemeManager.Brush(_dtokens.TextPrimary);

            RebuildDockItems();
            UpdateClockAndRamTick();
        }

        private void RebuildDockItems()
        {
            _contentRow.Children.Clear();
            _iconSlots.Clear();
            _lyricsPill = null;
            _mediaCtrlsWrap = null;
            _vfxCanvas = null;
            _wavePrimary = null;
            _waveSecondary = null;
            _lyricMainText = null;
            _lyricSubText = null;
            _musicBadgeIcon = null;
            _playPauseIconHost = null;
            _playPauseBtn = null;
            _expandableDrawer = null;

            _contentRow.Orientation = Orientation.Horizontal;

            _dragGrip = BuildDragGrip();
            _contentRow.Children.Add(_dragGrip);

            if (_cfg.ShowLyricsPill)
            {
                _contentRow.Children.Add(BuildLyricsWavePill());
                _contentRow.Children.Add(MakeDivider());
            }

            if (_cfg.ShowClockPill)
            {
                _contentRow.Children.Add(BuildClockFocusComplication());
            }

            // Expandable Drawer for Compact Island mode (holds apps + RAM gauge + studio)
            _expandableDrawer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            bool hasAppsOrRam = ((_cfg.PinnedItems != null && _cfg.PinnedItems.Count > 0) || _cfg.ShowMemoryPill);
            if (_cfg.ShowClockPill && hasAppsOrRam)
            {
                _expandableDrawer.Children.Add(MakeDivider());
            }

            if (_cfg.PinnedItems != null)
            {
                double tileSize = Math.Max(26, _cfg.DockHeight - 14);
                for (int i = 0; i < _cfg.PinnedItems.Count; i++)
                {
                    DockItemConfig item = _cfg.PinnedItems[i];
                    if (item == null || !item.Enabled) continue;
                    _expandableDrawer.Children.Add(BuildDockAppButton(item, tileSize));
                }
            }

            if (_cfg.ShowMemoryPill)
            {
                _expandableDrawer.Children.Add(MakeDivider());
                _expandableDrawer.Children.Add(BuildGlobalRamComplication());
            }

            _expandableDrawer.Children.Add(MakeDivider());
            _expandableDrawer.Children.Add(BuildStudioLaunchButton());

            _contentRow.Children.Add(_expandableDrawer);

            if (_cfg.DockCompactIdle && !_isPointerInside)
            {
                _expandableDrawer.Visibility = Visibility.Collapsed;
                _compactCollapsed = true;
            }
            else
            {
                _expandableDrawer.Visibility = Visibility.Visible;
                _compactCollapsed = false;
            }
        }

        private Border MakeDivider()
        {
            Border div = new Border();
            div.Width = 1;
            div.Height = Math.Max(14, _cfg.DockHeight * 0.38);
            div.Margin = new Thickness(7, 0, 7, 0);
            div.Background = ThemeManager.Brush(_dtokens.DividerColor);
            return div;
        }

        private Border BuildDragGrip()
        {
            Border grip = new Border();
            grip.CornerRadius = new CornerRadius(6);
            grip.Padding = new Thickness(3, 6, 3, 6);
            grip.Margin = new Thickness(0, 0, 4, 0);
            grip.Background = Brushes.Transparent;
            grip.Opacity = _isPointerInside ? 0.85 : 0.22;
            grip.Cursor = _cfg.LockPosition ? Cursors.Arrow : Cursors.SizeAll;

            FrameworkElement icon = VectorIcons.BuildNavIcon(_cfg.LockPosition ? "lock" : "grip", 12, ThemeManager.Brush(_dtokens.TextMuted));
            grip.Child = icon;

            grip.MouseEnter += delegate
            {
                grip.Background = ThemeManager.Brush(_dtokens.HoverWash);
                ShowTooltipForElement(grip, _cfg.LockPosition ? "位置已锁定（右键菜单解锁）" : "按住自由拖放位置（双击回到顶部居中）");
            };
            grip.MouseLeave += delegate
            {
                grip.Background = Brushes.Transparent;
                HideTooltip();
            };
            grip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    e.Handled = true;
                    _cfg.UseCustomPosition = false;
                    _cfg.DockEdgeMode = "Float";
                    _cfg.DockPosition = "TopCenter";
                    _cfg.CustomX = -1;
                    _cfg.CustomY = -1;
                    _cfg.Save();
                    ApplyConfig(_cfg);
                    if (_configMutatedCallback != null) _configMutatedCallback();
                }
            };
            return grip;
        }

        private UIElement BuildLyricsWavePill()
        {
            double pillH = Math.Max(30, _cfg.DockHeight - 10);
            _lyricsPill = new Border();
            _lyricsPill.CornerRadius = new CornerRadius(Math.Max(10, Math.Min(16, _cfg.DockCornerRadius - 4)));
            _lyricsPill.MinWidth = 152;
            _lyricsPill.MaxWidth = 248;
            _lyricsPill.Height = pillH;
            _lyricsPill.Background = Brushes.Transparent;
            _lyricsPill.ClipToBounds = true;

            Grid layers = new Grid();

            // Living Dual-Phase Audio Sine Wave + Concentric Beat Ripples
            _vfxCanvas = new Canvas();
            _vfxCanvas.IsHitTestVisible = false;
            _vfxCanvas.ClipToBounds = true;

            for (int r = 0; r < _rippleRings.Length; r++)
            {
                Ellipse ring = new Ellipse();
                ring.Stroke = ThemeManager.Brush(r % 2 == 0 ? _dtokens.Accent : _dtokens.Brand);
                ring.StrokeThickness = 1.25;
                ring.Fill = Brushes.Transparent;
                ring.Opacity = 0;
                ring.Width = 10;
                ring.Height = 10;
                _rippleRings[r] = ring;
                _rippleActive[r] = false;
                _vfxCanvas.Children.Add(ring);
            }

            LinearGradientBrush waveBrush = new LinearGradientBrush();
            waveBrush.StartPoint = new Point(0, 0.5);
            waveBrush.EndPoint = new Point(1, 0.5);
            waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0x0E, 0xA5, 0xE9), 0.0));
            waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0x81, 0x8C, 0xF8), 0.5));
            waveBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0xEC, 0x48, 0x99), 1.0));
            waveBrush.Freeze();

            LinearGradientBrush waveSubBrush = new LinearGradientBrush();
            waveSubBrush.StartPoint = new Point(0, 0.5);
            waveSubBrush.EndPoint = new Point(1, 0.5);
            waveSubBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0x38, 0xBD, 0xF8), 0.0));
            waveSubBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0xA8, 0x55, 0xF7), 1.0));
            waveSubBrush.Freeze();

            _waveSecondary = new Polyline();
            _waveSecondary.Stroke = waveSubBrush;
            _waveSecondary.StrokeThickness = 1.25;
            _waveSecondary.StrokeStartLineCap = PenLineCap.Round;
            _waveSecondary.StrokeEndLineCap = PenLineCap.Round;
            _vfxCanvas.Children.Add(_waveSecondary);

            _wavePrimary = new Polyline();
            _wavePrimary.Stroke = waveBrush;
            _wavePrimary.StrokeThickness = 1.8;
            _wavePrimary.StrokeStartLineCap = PenLineCap.Round;
            _wavePrimary.StrokeEndLineCap = PenLineCap.Round;
            _vfxCanvas.Children.Add(_wavePrimary);

            layers.Children.Add(_vfxCanvas);

            Grid row = new Grid();
            row.Margin = new Thickness(7, 2, 5, 2);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border clickBody = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            Grid bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _musicBadgeIcon = VectorIcons.BuildNavIcon("music", 13, ThemeManager.Brush(_dtokens.Brand));
            _musicBadgeIcon.VerticalAlignment = VerticalAlignment.Center;
            _musicBadgeIcon.Margin = new Thickness(0, 0, 7, 0);
            _musicBadgeIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            _musicBadgeIcon.RenderTransform = new ScaleTransform(1, 1);
            Grid.SetColumn(_musicBadgeIcon, 0);
            bodyGrid.Children.Add(_musicBadgeIcon);

            StackPanel textCol = new StackPanel();
            textCol.VerticalAlignment = VerticalAlignment.Center;
            textCol.Margin = new Thickness(0, 0, 4, 0);

            _lyricMainText = new TextBlock();
            _lyricMainText.Text = "等待音乐律动";
            _lyricMainText.FontSize = 11.5;
            _lyricMainText.FontWeight = FontWeights.SemiBold;
            _lyricMainText.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _lyricMainText.Foreground = ThemeManager.Brush(_dtokens.TextPrimary);
            _lyricMainText.TextTrimming = TextTrimming.CharacterEllipsis;
            _lyricMainText.MaxWidth = 148;
            textCol.Children.Add(_lyricMainText);

            _lyricSubText = new TextBlock();
            _lyricSubText.Text = "无播放 · 点击选择音乐软件";
            _lyricSubText.FontSize = 9.5;
            _lyricSubText.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _lyricSubText.Foreground = ThemeManager.Brush(_dtokens.TextMuted);
            _lyricSubText.TextTrimming = TextTrimming.CharacterEllipsis;
            _lyricSubText.MaxWidth = 148;
            textCol.Children.Add(_lyricSubText);

            Grid.SetColumn(textCol, 1);
            bodyGrid.Children.Add(textCol);
            clickBody.Child = bodyGrid;
            clickBody.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            clickBody.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HandleMusicCapsuleClick(false);
            };
            Grid.SetColumn(clickBody, 0);
            Grid.SetColumnSpan(clickBody, 2);
            row.Children.Add(clickBody);

            // Progressive Disclosure: Media transport buttons smoothly unfold only on hover!
            _mediaCtrlsWrap = new Border
            {
                MaxWidth = 0,
                Opacity = 0,
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel ctrls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ctrls.Children.Add(BuildMediaMiniButton("prev", "上一曲", delegate { MusicEngine.PrevTrack(); }));
            _playPauseBtn = BuildMediaMiniButton("play", "播放 / 选歌软件", delegate { HandleMusicCapsuleClick(true); });
            _playPauseIconHost = _playPauseBtn.Child as FrameworkElement;
            _lastRenderedPlaying = false;
            ctrls.Children.Add(_playPauseBtn);
            ctrls.Children.Add(BuildMediaMiniButton("next", "下一曲", delegate { MusicEngine.NextTrack(); }));
            _mediaCtrlsWrap.Child = ctrls;

            Grid.SetColumn(_mediaCtrlsWrap, 2);
            row.Children.Add(_mediaCtrlsWrap);

            layers.Children.Add(row);
            _lyricsPill.Child = layers;

            _lyricsPill.MouseEnter += delegate
            {
                _lyricsPill.Background = ThemeManager.Brush(_dtokens.HoverWash);
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _mediaCtrlsWrap.BeginAnimation(FrameworkElement.MaxWidthProperty, new DoubleAnimation(62, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                _mediaCtrlsWrap.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                MusicState st = _musicEngine.GetSnapshot();
                string tip = st.HasTrack
                    ? (st.DisplayLine + " — " + st.SubLine)
                    : "当前未播放音乐 · 点击自动扫描本机音乐软件";
                ShowTooltipForElement(_lyricsPill, tip);
            };
            _lyricsPill.MouseLeave += delegate
            {
                _lyricsPill.Background = Brushes.Transparent;
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _mediaCtrlsWrap.BeginAnimation(FrameworkElement.MaxWidthProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                _mediaCtrlsWrap.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
                HideTooltip();
            };

            return _lyricsPill;
        }

        private UIElement BuildClockFocusComplication()
        {
            Border pill = new Border();
            pill.CornerRadius = new CornerRadius(10);
            pill.Padding = new Thickness(8, 4, 8, 4);
            pill.Background = Brushes.Transparent;
            pill.Cursor = Cursors.Hand;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _focusPulseDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = ThemeManager.Brush(_dtokens.Accent),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DoubleAnimation pulse = new DoubleAnimation(0.45, 1.0, TimeSpan.FromSeconds(2.2))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _focusPulseDot.BeginAnimation(UIElement.OpacityProperty, pulse);
            row.Children.Add(_focusPulseDot);

            _clockText = new TextBlock();
            _clockText.FontSize = 13;
            _clockText.FontWeight = FontWeights.SemiBold;
            _clockText.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            _clockText.Foreground = ThemeManager.Brush(_dtokens.TextPrimary);
            _clockText.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(_clockText);

            pill.Child = row;
            AttachComplicationFeedback(pill, delegate
            {
                if (OnFeatureUsed != null) OnFeatureUsed();
                if (_openFocusLockCallback != null) _openFocusLockCallback();
            }, "点击进入沉浸锁屏专注模式（全屏倒计时 + 周报记录）");

            pill.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_openHubCallback != null) _openHubCallback();
            };
            return pill;
        }

        private UIElement BuildGlobalRamComplication()
        {
            Border pill = new Border();
            pill.CornerRadius = new CornerRadius(10);
            pill.Padding = new Thickness(8, 4, 8, 4);
            pill.Background = Brushes.Transparent;
            pill.Cursor = Cursors.Hand;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Grid gauge = new Grid { Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _ramTrackPath = new System.Windows.Shapes.Path
            {
                StrokeThickness = 2.0,
                Stroke = ThemeManager.Brush(_dtokens.DividerColor),
                Data = new EllipseGeometry(new Point(8, 8), 6.2, 6.2)
            };
            gauge.Children.Add(_ramTrackPath);

            _ramArcPath = new System.Windows.Shapes.Path
            {
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Stroke = ThemeManager.Brush(_dtokens.Success)
            };
            gauge.Children.Add(_ramArcPath);
            row.Children.Add(gauge);

            _ramText = new TextBlock();
            _ramText.FontSize = 11.5;
            _ramText.FontWeight = FontWeights.Medium;
            _ramText.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            _ramText.Foreground = ThemeManager.Brush(_dtokens.TextSecondary);
            _ramText.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(_ramText);

            pill.Child = row;
            AttachComplicationFeedback(pill, delegate
            {
                RunAsyncGlobalMemoryTrim();
            }, "全局系统物理内存实时占用 · 点击一键深度优化全机");
            return pill;
        }

        private UIElement BuildStudioLaunchButton()
        {
            Grid slot = new Grid();
            slot.Margin = new Thickness(2, 0, 2, 0);
            slot.Background = Brushes.Transparent;
            slot.Cursor = Cursors.Hand;

            double sz = Math.Max(26, _cfg.DockHeight - 14);
            UIElement tile = VectorIcons.BuildAppTile("studio", "", sz);

            Border glowPill = new Border
            {
                Width = 0,
                Height = 2.5,
                CornerRadius = new CornerRadius(1.25),
                Background = ThemeManager.Brush(_dtokens.Brand),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -4),
                Opacity = 0.0
            };

            slot.Children.Add(tile);
            slot.Children.Add(glowPill);

            RegisterHarmonicIconSlot(slot, tile, glowPill, "HOPEdesktop 工坊中心", delegate
            {
                if (_openHubCallback != null) _openHubCallback();
            });
            return slot;
        }

        private UIElement BuildDockAppButton(DockItemConfig item, double tileSize)
        {
            Grid slot = new Grid();
            slot.Margin = new Thickness(3, 0, 3, 0);
            slot.Background = Brushes.Transparent;
            slot.Cursor = Cursors.Hand;

            UIElement tile = VectorIcons.BuildAppTile(item.IconKey, item.Target, tileSize);

            Border glowPill = new Border
            {
                Width = 0,
                Height = 2.5,
                CornerRadius = new CornerRadius(1.25),
                Background = ThemeManager.Brush(_dtokens.Accent),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -4),
                Opacity = 0.0
            };

            slot.Children.Add(tile);
            slot.Children.Add(glowPill);

            RegisterHarmonicIconSlot(slot, tile, glowPill, item.Title + "（右键可排序或移出）", delegate
            {
                LaunchDockItem(item);
            });

            slot.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowDockItemContextMenu(slot, item);
            };
            return slot;
        }

        private void ShowDockItemContextMenu(FrameworkElement anchor, DockItemConfig item)
        {
            ContextMenu cm = new ContextMenu();
            MenuItem mOpen = new MenuItem { Header = "打开「" + item.Title + "」" };
            mOpen.Click += delegate { LaunchDockItem(item); };

            MenuItem mLeft = new MenuItem { Header = "向左移动一位" };
            mLeft.Click += delegate { MovePinnedItem(item, -1); };

            MenuItem mRight = new MenuItem { Header = "向右移动一位" };
            mRight.Click += delegate { MovePinnedItem(item, 1); };

            MenuItem mRemove = new MenuItem { Header = "从任务栏移出此快捷方式" };
            mRemove.Click += delegate { RemovePinnedItem(item); };

            cm.Items.Add(mOpen);
            cm.Items.Add(new Separator());
            cm.Items.Add(mLeft);
            cm.Items.Add(mRight);
            cm.Items.Add(new Separator());
            cm.Items.Add(mRemove);
            cm.PlacementTarget = anchor;
            cm.IsOpen = true;
        }

        private void MovePinnedItem(DockItemConfig item, int dir)
        {
            if (_cfg == null || _cfg.PinnedItems == null || item == null) return;
            int idx = _cfg.PinnedItems.IndexOf(item);
            if (idx < 0) return;

            int target = idx + dir;
            while (target >= 0 && target < _cfg.PinnedItems.Count && !_cfg.PinnedItems[target].Enabled)
            {
                target += dir;
            }
            if (target < 0 || target >= _cfg.PinnedItems.Count) return;

            double oldW = ActualWidth;
            DockItemConfig tmp = _cfg.PinnedItems[target];
            _cfg.PinnedItems[target] = item;
            _cfg.PinnedItems[idx] = tmp;
            _cfg.Save();
            RebuildAndKeepCentered(oldW);
            if (_configMutatedCallback != null) _configMutatedCallback();
        }

        private void RemovePinnedItem(DockItemConfig item)
        {
            if (_cfg == null || _cfg.PinnedItems == null || item == null) return;
            double oldW = ActualWidth;
            if (item.IconKey == "custom")
            {
                _cfg.PinnedItems.Remove(item);
            }
            else
            {
                item.Enabled = false;
            }
            _cfg.Save();
            RebuildAndKeepCentered(oldW);
            if (_statusNoteCallback != null) _statusNoteCallback("已从任务栏移出「" + item.Title + "」并自动收窄任务栏");
            if (_configMutatedCallback != null) _configMutatedCallback();
        }

        private void RebuildAndKeepCentered(double oldWidth)
        {
            ApplyConfig(_cfg);
            if (_cfg != null && _cfg.UseCustomPosition && oldWidth > 10 && ActualWidth > 10)
            {
                double delta = ActualWidth - oldWidth;
                if (Math.Abs(delta) > 0.5)
                {
                    Rect vs = new Rect(
                        SystemParameters.VirtualScreenLeft,
                        SystemParameters.VirtualScreenTop,
                        SystemParameters.VirtualScreenWidth,
                        SystemParameters.VirtualScreenHeight);
                    Left = Math.Max(vs.Left - 24, Math.Min(vs.Right - ActualWidth + 24, Left - delta * 0.5));
                    _cfg.CustomX = Math.Round(Left);
                    _cfg.Save();
                }
            }
        }

        private void RegisterHarmonicIconSlot(FrameworkElement hitBox, UIElement tile, Border glowPill, string tip, Action onClick)
        {
            TransformGroup tg = new TransformGroup();
            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            TranslateTransform tt = new TranslateTransform(0.0, 0.0);
            tg.Children.Add(st);
            tg.Children.Add(tt);
            tile.RenderTransformOrigin = new Point(0.5, 0.88);
            tile.RenderTransform = tg;

            DockIconSlot entry = new DockIconSlot
            {
                HitBox = hitBox,
                Scale = st,
                Lift = tt,
                GlowPill = glowPill
            };
            _iconSlots.Add(entry);

            hitBox.MouseEnter += delegate { ShowTooltipForElement(hitBox, tip); };
            hitBox.MouseLeave += delegate { entry.Pressed = false; HideTooltip(); };
            hitBox.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                entry.Pressed = true;
            };
            hitBox.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                entry.Pressed = false;
                if (onClick != null) onClick();
            };
        }

        private void AttachComplicationFeedback(Border pill, Action onClick, string tip)
        {
            ScaleTransform st = new ScaleTransform(1, 1);
            pill.RenderTransformOrigin = new Point(0.5, 0.5);
            pill.RenderTransform = st;

            pill.MouseEnter += delegate
            {
                pill.Background = ThemeManager.Brush(_dtokens.HoverWash);
                DoubleAnimation sa = new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(130));
                sa.EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
                ShowTooltipForElement(pill, tip);
            };
            pill.MouseLeave += delegate
            {
                pill.Background = Brushes.Transparent;
                DoubleAnimation sa = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150));
                sa.EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
                HideTooltip();
            };
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DoubleAnimation sa = new DoubleAnimation(0.94, TimeSpan.FromMilliseconds(60));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
            };
            pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DoubleAnimation sa = new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(110));
                st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
                if (onClick != null) onClick();
            };
        }

        private Border BuildMediaMiniButton(string iconKey, string tip, Action onClick)
        {
            Border b = new Border();
            b.Width = 18;
            b.Height = 20;
            b.CornerRadius = new CornerRadius(5);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.Child = VectorIcons.BuildNavIcon(iconKey, 10.5, ThemeManager.Brush(_dtokens.TextSecondary));

            b.MouseEnter += delegate
            {
                b.Background = ThemeManager.Brush(_dtokens.HoverWash);
                ShowTooltipForElement(b, tip);
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void ShowTooltipForElement(FrameworkElement el, string text)
        {
            if (string.IsNullOrEmpty(text) || _glassBar == null) return;
            _tooltipText.Text = text;
            _tooltipPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Point p = el.TranslatePoint(new Point(el.ActualWidth * 0.5, 0), _glassBar);
            double barW = _glassBar.ActualWidth > 1 ? _glassBar.ActualWidth : 300;
            double barH = _cfg.DockHeight;
            double tipW = _tooltipPill.DesiredSize.Width;
            double x = Math.Max(0, Math.Min(Math.Max(0, barW - tipW), p.X - tipW * 0.5));
            bool placeBelow = (Top + 6 + barH + 34 <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight);
            double y = placeBelow ? (barH + 6) : 4;
            Canvas.SetLeft(_tooltipPill, x);
            Canvas.SetTop(_tooltipPill, y);
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseOut };
            _tooltipPill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            _tooltipSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(placeBelow ? -4.0 : 4.0, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        }

        private void HideTooltip()
        {
            if (_tooltipPill != null)
            {
                _tooltipPill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(100)));
                _tooltipSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4.0, TimeSpan.FromMilliseconds(100)));
            }
        }

        private void HandleMusicCapsuleClick(bool fromPlayButton)
        {
            MusicState st = _musicEngine.GetSnapshot();
            if (st.HasTrack)
            {
                MusicEngine.PlayPause();
                return;
            }
            if (!string.IsNullOrEmpty(_cfg.PreferredMusicAppPath))
            {
                string p = _cfg.PreferredMusicAppPath;
                bool isUri = p.EndsWith(":", StringComparison.Ordinal);
                if (isUri || File.Exists(p))
                {
                    MusicEngine.LaunchMusicApp(p, "");
                    if (_statusNoteCallback != null)
                    {
                        _statusNoteCallback("正在启动默认音乐软件「" + (_cfg.PreferredMusicAppName ?? p) + "」...");
                    }
                    return;
                }
            }
            PromptMusicAppPicker();
        }

        public void PromptMusicAppPicker()
        {
            if (_isScanningMusic) return;
            _isScanningMusic = true;
            ShowTooltipForElement(_glassBar, "正在检索本机音乐软件...");

            Thread t = new Thread(new ThreadStart(delegate
            {
                List<InstalledMusicApp> apps = MusicEngine.DiscoverInstalledMusicApps();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isScanningMusic = false;
                    HideTooltip();
                    Rect anchor = GetBarScreenRect();
                    MusicPlayerPickerWindow picker = new MusicPlayerPickerWindow(
                        _cfg,
                        apps,
                        anchor,
                        delegate(InstalledMusicApp chosen, bool remember)
                        {
                            if (remember && chosen != null)
                            {
                                _cfg.PreferredMusicAppPath = chosen.ExecutablePath;
                                _cfg.PreferredMusicAppName = chosen.Name;
                                _cfg.Save();
                                if (_configMutatedCallback != null) _configMutatedCallback();
                            }
                            if (chosen != null)
                            {
                                bool ok = MusicEngine.LaunchMusicApp(chosen.ExecutablePath, chosen.Arguments);
                                if (_statusNoteCallback != null)
                                {
                                    _statusNoteCallback(ok ? ("正在启动「" + chosen.Name + "」...") : ("启动「" + chosen.Name + "」失败"));
                                }
                            }
                        },
                        _statusNoteCallback);
                    picker.Show();
                    try { picker.Activate(); } catch { }
                }));
            }));
            t.IsBackground = true;
            t.Start();
        }

        private Rect GetBarScreenRect()
        {
            try
            {
                Point p = _glassBar.TranslatePoint(new Point(0, 0), this);
                double w = _glassBar.ActualWidth > 1 ? _glassBar.ActualWidth : ActualWidth;
                double h = _glassBar.ActualHeight > 1 ? _glassBar.ActualHeight : ActualHeight;
                return new Rect(Left + p.X, Top + p.Y, w, h);
            }
            catch
            {
                return new Rect(Left, Top, ActualWidth > 1 ? ActualWidth : 480, ActualHeight > 1 ? ActualHeight : 60);
            }
        }

        private void RunAsyncGlobalMemoryTrim()
        {
            if (_isTrimmingMemory) return;
            _isTrimmingMemory = true;
            _ramFlashUntil = DateTime.UtcNow.AddSeconds(4);
            _ramFlashLabel = "优化中...";
            UpdateClockAndRamTick();

            Thread t = new Thread(new ThreadStart(delegate
            {
                MemoryTrimReport rpt = TaskbarEngine.TrimGlobalMemory();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isTrimmingMemory = false;
                    _ramFlashUntil = DateTime.UtcNow.AddSeconds(3.2);
                    _ramFlashLabel = string.Format("-{0:F0}M ✓", rpt.SavedMb);
                    UpdateClockAndRamTick();
                    if (_statusNoteCallback != null)
                    {
                        _statusNoteCallback(string.Format("全局总内存优化完成：释放 {0:F0} MB（总占用 {1}% → {2}%，已整理 {3} 个进程）",
                            rpt.SavedMb, rpt.LoadBeforePct, rpt.LoadAfterPct, rpt.ProcessesTrimmed));
                    }
                    if (_configMutatedCallback != null) _configMutatedCallback();
                    if (OnFeatureUsed != null) OnFeatureUsed();
                }));
            }));
            t.IsBackground = true;
            t.Start();
        }

        private void LaunchDockItem(DockItemConfig item)
        {
            try
            {
                if (item.Target == "internal:desktop")
                {
                    Type sh = Type.GetTypeFromProgID("Shell.Application");
                    if (sh != null)
                    {
                        object inst = Activator.CreateInstance(sh);
                        sh.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, inst, null);
                    }
                    if (OnFeatureUsed != null) OnFeatureUsed();
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = (string.Equals(item.Target, "wt.exe", StringComparison.OrdinalIgnoreCase)) ? OsCompatEngine.GetDefaultTerminalCommand() : item.Target;
                psi.Arguments = item.Arguments ?? "";
                psi.UseShellExecute = true;
                Process.Start(psi);
                if (OnFeatureUsed != null) OnFeatureUsed();
            }
            catch (Exception ex)
            {
                if (_statusNoteCallback != null)
                {
                    _statusNoteCallback("启动失败：" + ex.Message);
                }
            }
        }

        private void OnDockDragEnterOrOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
                SetCompactDrawerExpanded(true);
                if (_glassBar != null)
                {
                    _glassBar.BorderBrush = ThemeManager.Brush(_dtokens.Accent);
                    _glassBar.BorderThickness = new Thickness(1.6);
                }
                ShowTooltipForElement(_glassBar, "松手收纳到 HOPEdesktop 任务栏（自动拉长适配）");
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void OnDockDragLeave(object sender, DragEventArgs e)
        {
            if (_glassBar != null)
            {
                _glassBar.BorderBrush = ThemeManager.Brush(_dtokens.BorderIdle);
                _glassBar.BorderThickness = new Thickness(1);
            }
            HideTooltip();
        }

        private void OnDockDrop(object sender, DragEventArgs e)
        {
            OnDockDragLeave(sender, e);
            try
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;

                double oldW = ActualWidth;
                int addedCount = 0;
                string lastTitle = "";
                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    if (string.IsNullOrEmpty(f)) continue;

                    string title;
                    if (Directory.Exists(f))
                    {
                        string trimmed = f.TrimEnd('\\', '/');
                        title = System.IO.Path.GetFileName(trimmed);
                        if (string.IsNullOrEmpty(title)) title = trimmed.Replace(":", "") + "盘";
                    }
                    else
                    {
                        title = System.IO.Path.GetFileNameWithoutExtension(f);
                        if (string.IsNullOrEmpty(title)) title = f;
                    }

                    string id = "custom_" + Math.Abs(f.GetHashCode());
                    bool exists = false;
                    for (int k = 0; k < _cfg.PinnedItems.Count; k++)
                    {
                        if (string.Equals(_cfg.PinnedItems[k].Target, f, StringComparison.OrdinalIgnoreCase))
                        {
                            _cfg.PinnedItems[k].Enabled = true;
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        _cfg.PinnedItems.Add(new DockItemConfig(id, title, f, "", "custom", true));
                    }
                    addedCount++;
                    lastTitle = title;
                }

                if (addedCount > 0)
                {
                    _cfg.Save();
                    RebuildAndKeepCentered(oldW);
                    if (_statusNoteCallback != null)
                    {
                        _statusNoteCallback(addedCount == 1
                            ? ("已将「" + lastTitle + "」收纳到任务栏，已自动延长（右键图标可排序或移出）")
                            : ("已收纳 " + addedCount + " 个快捷方式到任务栏并自动延长"));
                    }
                    if (_configMutatedCallback != null) _configMutatedCallback();
                }
            }
            catch { }
        }

        private void OnBarRightClick(object sender, MouseButtonEventArgs e)
        {
            ContextMenu cm = new ContextMenu();
            MenuItem mHub = new MenuItem { Header = "打开 HOPEdesktop 工坊中心" };
            mHub.Click += delegate { if (_openHubCallback != null) _openHubCallback(); };

            MenuItem mFocus = new MenuItem { Header = "进入沉浸锁屏专注模式" };
            mFocus.Click += delegate { if (_openFocusLockCallback != null) _openFocusLockCallback(); };

            MenuItem mStyleVision = new MenuItem { Header = (_cfg.DockVisualStyle == "VisionGlass" ? "✓ " : "") + "质感预设：VisionOS 液态纯白晶透" };
            mStyleVision.Click += delegate { SwitchDockVisualStyle("VisionGlass"); };
            MenuItem mStyleObs = new MenuItem { Header = (_cfg.DockVisualStyle == "DynamicObsidian" ? "✓ " : "") + "质感预设：Apple 灵动岛曜黑" };
            mStyleObs.Click += delegate { SwitchDockVisualStyle("DynamicObsidian"); };
            MenuItem mStyleCry = new MenuItem { Header = (_cfg.DockVisualStyle == "CrystalMinimal" ? "✓ " : "") + "质感预设：极简无界薄雾" };
            mStyleCry.Click += delegate { SwitchDockVisualStyle("CrystalMinimal"); };

            MenuItem mCompact = new MenuItem { Header = _cfg.DockCompactIdle ? "✓ 关闭灵动岛紧凑折叠" : "开启灵动岛紧凑折叠（平时极简胶囊）" };
            mCompact.Click += delegate
            {
                _cfg.DockCompactIdle = !_cfg.DockCompactIdle;
                _cfg.Save();
                ApplyConfig(_cfg);
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            MenuItem mLock = new MenuItem { Header = _cfg.LockPosition ? "解锁悬浮栏自由拖动" : "锁定当前悬浮栏位置" };
            mLock.Click += delegate
            {
                _cfg.LockPosition = !_cfg.LockPosition;
                _cfg.Save();
                ApplyConfig(_cfg);
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            MenuItem mResetPos = new MenuItem { Header = "重置悬浮栏回顶部居中" };
            mResetPos.Click += delegate
            {
                _cfg.UseCustomPosition = false;
                _cfg.DockEdgeMode = "Float";
                _cfg.DockPosition = "TopCenter";
                _cfg.CustomX = -1;
                _cfg.CustomY = -1;
                _cfg.Save();
                ApplyConfig(_cfg);
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            MenuItem mPickMusic = new MenuItem { Header = "选择 / 启动本机音乐软件" };
            mPickMusic.Click += delegate { PromptMusicAppPicker(); };

            MenuItem mLyrics = new MenuItem { Header = _cfg.ShowLyricsPill ? "隐藏左侧歌词与波纹特效" : "显示左侧歌词与波纹特效" };
            mLyrics.Click += delegate
            {
                _cfg.ShowLyricsPill = !_cfg.ShowLyricsPill;
                _cfg.Save();
                ApplyConfig(_cfg);
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            MenuItem mSingle = new MenuItem { Header = _cfg.HideNativeTaskbar ? "恢复显示 Windows 原生任务栏" : "单任务栏沉浸模式（隐藏系统任务栏）" };
            mSingle.Click += delegate
            {
                _cfg.HideNativeTaskbar = !_cfg.HideNativeTaskbar;
                _cfg.Save();
                TaskbarEngine.SetNativeTaskbarVisible(!_cfg.HideNativeTaskbar);
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            MenuItem mDesktopClock = new MenuItem { Header = _cfg.EnableDesktopWidget ? "隐藏桌面时间小组件（防壁纸自带时间重叠）" : "显示桌面时间小组件" };
            mDesktopClock.Click += delegate
            {
                if (OnToggleDesktopWidget != null) OnToggleDesktopWidget();
            };

            MenuItem mTrim = new MenuItem { Header = "一键全局优化系统总内存" };
            mTrim.Click += delegate { RunAsyncGlobalMemoryTrim(); };

            MenuItem mHide = new MenuItem { Header = "暂时隐藏悬浮交互坞" };
            mHide.Click += delegate
            {
                _cfg.DockEnabled = false;
                _cfg.Save();
                Hide();
                if (_configMutatedCallback != null) _configMutatedCallback();
            };

            cm.Items.Add(mHub);
            cm.Items.Add(mFocus);
            cm.Items.Add(new Separator());
            cm.Items.Add(mStyleVision);
            cm.Items.Add(mStyleObs);
            cm.Items.Add(mStyleCry);
            cm.Items.Add(mCompact);
            cm.Items.Add(new Separator());
            cm.Items.Add(mLock);
            cm.Items.Add(mResetPos);
            cm.Items.Add(mPickMusic);
            cm.Items.Add(mLyrics);
            cm.Items.Add(mSingle);
            cm.Items.Add(mDesktopClock);
            cm.Items.Add(new Separator());
            cm.Items.Add(mTrim);
            cm.Items.Add(mHide);
            cm.IsOpen = true;
        }

        private void SwitchDockVisualStyle(string style)
        {
            _cfg.DockVisualStyle = style;
            _cfg.Save();
            ApplyConfig(_cfg);
            if (_configMutatedCallback != null) _configMutatedCallback();
        }

        private void UpdateClockAndRamTick()
        {
            if (_clockText != null)
            {
                _clockText.Text = DateTime.Now.ToString("HH:mm");
            }
            if (_ramText != null)
            {
                GlobalMemorySnapshot gsnap = TaskbarEngine.GetGlobalMemorySnapshot();
                if (DateTime.UtcNow < _ramFlashUntil && !string.IsNullOrEmpty(_ramFlashLabel))
                {
                    _ramText.Text = _ramFlashLabel;
                }
                else
                {
                    _ramText.Text = string.Format("{0}%", gsnap.MemoryLoadPct);
                }
                UpdateRamMiniArc(gsnap.MemoryLoadPct);
            }

            if (_cfg.ShowLyricsPill && _lyricMainText != null && _lyricSubText != null)
            {
                MusicState st = _musicEngine.GetSnapshot();
                if (_lyricMainText.Text != st.DisplayLine)
                {
                    _lyricMainText.Text = st.DisplayLine;
                }
                if (_lyricSubText.Text != st.SubLine)
                {
                    _lyricSubText.Text = st.SubLine;
                }
                if (_playPauseBtn != null && st.IsPlaying != _lastRenderedPlaying)
                {
                    _lastRenderedPlaying = st.IsPlaying;
                    _playPauseIconHost = VectorIcons.BuildNavIcon(st.IsPlaying ? "pause" : "play", 10.5, ThemeManager.Brush(_dtokens.TextSecondary));
                    _playPauseBtn.Child = _playPauseIconHost;
                }
            }
        }

        private void UpdateRamMiniArc(int loadPct)
        {
            if (_ramArcPath == null) return;
            double ratio = Math.Max(0.04, Math.Min(0.995, loadPct / 100.0));
            double angleDeg = ratio * 360.0;
            double cx = 8.0, cy = 8.0, r = 6.2;
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + angleDeg * Math.PI / 180.0;
            Point pStart = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            Point pEnd = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

            PathFigure pf = new PathFigure();
            pf.StartPoint = pStart;
            pf.Segments.Add(new ArcSegment(pEnd, new Size(r, r), 0, angleDeg > 180.0, SweepDirection.Clockwise, true));
            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(pf);
            _ramArcPath.Data = pg;
            _ramArcPath.Stroke = ThemeManager.Brush(loadPct < 70 ? _dtokens.Success : (loadPct < 86 ? _dtokens.Accent : _dtokens.Danger));
        }

        private void UpdateVfxAndPhysicsTick()
        {
            if (!_cfg.DockEnabled || !IsVisible) return;

            // Compact Dynamic Island grace collapse
            if (_cfg.DockCompactIdle && !_isPointerInside && !_isDragging && !_compactCollapsed)
            {
                if ((DateTime.UtcNow - _lastPointerLeaveUtc).TotalMilliseconds >= 480)
                {
                    SetCompactDrawerExpanded(false);
                }
            }

            // 1. Gaussian Harmonic Wave Dock Magnification (Zero-GC 30ms Spring Interpolation)
            UpdateHarmonicDockWave();

            // 2. Live Music-Reactive Sine Wave & Beat Ripples
            if (!_cfg.ShowLyricsPill || _vfxCanvas == null) return;
            double w = _vfxCanvas.ActualWidth;
            double h = _vfxCanvas.ActualHeight;
            if (w <= 8 || h <= 8) return;

            if (!_cfg.EnableMusicRipple)
            {
                if (_wavePrimary != null) _wavePrimary.Visibility = Visibility.Collapsed;
                if (_waveSecondary != null) _waveSecondary.Visibility = Visibility.Collapsed;
                for (int r = 0; r < _rippleRings.Length; r++)
                {
                    if (_rippleRings[r] != null) _rippleRings[r].Opacity = 0;
                }
                return;
            }
            if (_wavePrimary != null) _wavePrimary.Visibility = Visibility.Visible;
            if (_waveSecondary != null) _waveSecondary.Visibility = Visibility.Visible;

            double rawPeak = _musicEngine.SamplePeak();
            if (rawPeak > 0.01) _lastAudioUtc = DateTime.UtcNow;

            double target = Math.Min(1.0, Math.Pow(rawPeak, 0.72) * 1.15);
            if (target > _smoothedPeak) _smoothedPeak = _smoothedPeak * 0.45 + target * 0.55;
            else _smoothedPeak = _smoothedPeak * 0.84 + target * 0.16;
            _rollingPeakAvg = _rollingPeakAvg * 0.94 + _smoothedPeak * 0.06;

            bool idleSilent = (_smoothedPeak < 0.015) && ((DateTime.UtcNow - _lastAudioUtc).TotalSeconds > 2.5);
            double amp = idleSilent ? 1.1 : (2.2 + _smoothedPeak * Math.Min(11.0, h * 0.34));
            _wavePhase += idleSilent ? 0.05 : (0.14 + _smoothedPeak * 0.34);

            if ((_smoothedPeak > _rollingPeakAvg + 0.055 && _smoothedPeak > 0.08 && (DateTime.UtcNow - _lastRippleUtc).TotalMilliseconds >= 260) ||
                (!idleSilent && _smoothedPeak > 0.18 && (DateTime.UtcNow - _lastRippleUtc).TotalMilliseconds >= 650))
            {
                _lastRippleUtc = DateTime.UtcNow;
                int slot = _nextRippleIndex % _rippleRings.Length;
                _nextRippleIndex++;
                _rippleActive[slot] = true;
                _rippleAge[slot] = 0.0;
                _rippleX[slot] = w * (0.15 + ((slot * 0.19) % 0.68));
                _rippleY[slot] = h * 0.30;
            }

            for (int r = 0; r < _rippleRings.Length; r++)
            {
                Ellipse ring = _rippleRings[r];
                if (ring == null) continue;
                if (!_rippleActive[r])
                {
                    if (ring.Opacity > 0) ring.Opacity = 0;
                    continue;
                }
                _rippleAge[r] += 0.042;
                double t = _rippleAge[r];
                if (t >= 1.0)
                {
                    _rippleActive[r] = false;
                    ring.Opacity = 0;
                }
                else
                {
                    double diameter = 10.0 + t * 88.0;
                    ring.Width = diameter;
                    ring.Height = diameter;
                    Canvas.SetLeft(ring, _rippleX[r] - diameter * 0.5);
                    Canvas.SetTop(ring, _rippleY[r] - diameter * 0.5);
                    ring.Opacity = (1.0 - t) * (1.0 - t) * (0.28 + _smoothedPeak * 0.42);
                }
            }

            if (_wavePrimary != null && _waveSecondary != null)
            {
                int ptsCount = 24;
                PointCollection pts1 = _wavePrimary.Points;
                PointCollection pts2 = _waveSecondary.Points;
                if (pts1 == null) { pts1 = new PointCollection(ptsCount); _wavePrimary.Points = pts1; }
                if (pts2 == null) { pts2 = new PointCollection(ptsCount); _waveSecondary.Points = pts2; }

                double baseLineY = 5.0;
                if (pts1.Count != ptsCount)
                {
                    pts1.Clear();
                    pts2.Clear();
                    for (int i = 0; i < ptsCount; i++)
                    {
                        pts1.Add(new Point(0, baseLineY));
                        pts2.Add(new Point(0, baseLineY));
                    }
                }

                for (int i = 0; i < ptsCount; i++)
                {
                    double u = i / (double)(ptsCount - 1);
                    double x = u * w;
                    double env = Math.Sin(u * Math.PI);
                    double y1 = baseLineY + Math.Sin(u * 9.5 - _wavePhase) * amp * 0.48 * env + Math.Cos(u * 4.2 + _wavePhase * 0.7) * amp * 0.22 * env;
                    double y2 = baseLineY + 1.4 + Math.Sin(u * 7.8 + _wavePhase * 0.85) * amp * 0.36 * env;
                    pts1[i] = new Point(x, Math.Max(1.5, Math.Min(h - 2, y1)));
                    pts2[i] = new Point(x, Math.Max(1.5, Math.Min(h - 2, y2)));
                }
            }

            if (_musicBadgeIcon != null)
            {
                ScaleTransform st = _musicBadgeIcon.RenderTransform as ScaleTransform;
                if (st != null)
                {
                    double s = 1.0 + _smoothedPeak * 0.20;
                    st.ScaleX = s;
                    st.ScaleY = s;
                }
            }
        }

        private void UpdateHarmonicDockWave()
        {
            if (_iconSlots.Count == 0 || _glassBar == null) return;
            bool waveEnabled = (_cfg.MagneticHover && _isPointerInside && _hoverMouseX > -1000 && !_compactCollapsed);

            for (int i = 0; i < _iconSlots.Count; i++)
            {
                DockIconSlot slot = _iconSlots[i];
                double targetScale = 1.0;
                double targetLift = 0.0;
                double targetPillW = 0.0;

                if (waveEnabled && slot.HitBox.IsVisible && slot.HitBox.ActualWidth > 1)
                {
                    Point p = slot.HitBox.TranslatePoint(new Point(slot.HitBox.ActualWidth * 0.5, 0), _glassBar);
                    double dx = _hoverMouseX - p.X;
                    double g = Math.Exp(-(dx * dx) / (2.0 * 46.0 * 46.0));
                    targetScale = 1.0 + 0.28 * g;
                    targetLift = -6.5 * g;
                    if (Math.Abs(dx) < slot.HitBox.ActualWidth * 0.55)
                    {
                        targetPillW = 12.0;
                    }
                }
                if (slot.Pressed)
                {
                    targetScale = 0.90;
                    targetLift = 0.5;
                }

                // Skip idle property writes once settled
                if (!waveEnabled && !slot.Pressed &&
                    Math.Abs(slot.CurScale - 1.0) < 0.002 &&
                    Math.Abs(slot.CurLift) < 0.05 &&
                    slot.CurPillW < 0.1)
                {
                    if (slot.CurScale != 1.0 || slot.CurLift != 0.0 || slot.CurPillW != 0.0)
                    {
                        slot.CurScale = 1.0;
                        slot.CurLift = 0.0;
                        slot.CurPillW = 0.0;
                        slot.Scale.ScaleX = 1.0;
                        slot.Scale.ScaleY = 1.0;
                        slot.Lift.Y = 0.0;
                        if (slot.GlowPill != null) { slot.GlowPill.Width = 0; slot.GlowPill.Opacity = 0; }
                    }
                    continue;
                }

                double speed = slot.Pressed ? 0.55 : 0.28;
                slot.CurScale += (targetScale - slot.CurScale) * speed;
                slot.CurLift += (targetLift - slot.CurLift) * speed;
                slot.CurPillW += (targetPillW - slot.CurPillW) * 0.30;

                slot.Scale.ScaleX = slot.CurScale;
                slot.Scale.ScaleY = slot.CurScale;
                slot.Lift.Y = slot.CurLift;
                if (slot.GlowPill != null)
                {
                    slot.GlowPill.Width = Math.Max(0, slot.CurPillW);
                    slot.GlowPill.Opacity = Math.Min(1.0, slot.CurPillW / 10.0);
                }
            }
        }

        private void EvaluateAutoHide()
        {
            if (!_cfg.DockEnabled || !IsVisible) return;
            if (!_cfg.AutoHideDock || _cfg.UseCustomPosition)
            {
                if (_dockCollapsed)
                {
                    _dockCollapsed = false;
                    AnimateSlide(0);
                }
                return;
            }

            if (_isPointerInside)
            {
                if (_dockCollapsed)
                {
                    _dockCollapsed = false;
                    AnimateSlide(0);
                }
                return;
            }

            System.Drawing.Point cp = System.Windows.Forms.Control.MousePosition;
            Rect wa = SystemParameters.WorkArea;
            bool nearEdge = (_cfg.DockPosition == "TopCenter")
                ? (cp.Y <= wa.Top + 14)
                : (cp.Y >= wa.Bottom - 26);

            if (nearEdge && _dockCollapsed)
            {
                _dockCollapsed = false;
                AnimateSlide(0);
            }
            else if (!nearEdge && !_dockCollapsed)
            {
                _dockCollapsed = true;
                double curH = (_glassBar != null && _glassBar.ActualHeight > 1) ? _glassBar.ActualHeight : _cfg.DockHeight;
                double offset = (_cfg.DockPosition == "TopCenter") ? -(curH + 16) : (curH + 16);
                AnimateSlide(offset);
            }
        }

        private void AnimateSlide(double targetY)
        {
            DoubleAnimation da = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(180));
            da.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _dockSlide.BeginAnimation(TranslateTransform.YProperty, da);
        }

        public void RepositionDock()
        {
            if (!_cfg.DockEnabled) return;
            UpdateLayout();
            Rect wa = SystemParameters.WorkArea;
            double w = ActualWidth > 1 ? ActualWidth : 540;
            double h = ActualHeight > 1 ? ActualHeight : 96;

            if (_cfg.UseCustomPosition && _cfg.CustomX >= SystemParameters.VirtualScreenLeft - 40 && _cfg.CustomY >= SystemParameters.VirtualScreenTop - 40)
            {
                Rect vs = new Rect(
                    SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth,
                    SystemParameters.VirtualScreenHeight);
                Left = Math.Max(vs.Left - 24, Math.Min(vs.Right - w + 24, _cfg.CustomX));
                Top = Math.Max(vs.Top - 6, Math.Min(vs.Bottom - h + 24, _cfg.CustomY));
                return;
            }

            if (_cfg.DockPosition == "BottomCenter")
            {
                Left = wa.Left + (wa.Width - w) * 0.5;
                Top = wa.Bottom - h + 28;
            }
            else if (_cfg.DockPosition == "BottomLeft")
            {
                Left = wa.Left + 8;
                Top = wa.Bottom - h + 28;
            }
            else
            {
                Left = wa.Left + (wa.Width - w) * 0.5;
                Top = wa.Top - 2;
            }
        }

        private void AttachZOrderGuard()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                _dockHwndSource = HwndSource.FromHwnd(hwnd);
                if (_dockHwndSource != null)
                {
                    _dockHwndSource.AddHook(DockWndProc);
                }
            }
            catch { }
        }

        private IntPtr DockWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGING && _yieldedBehindApp && !_isDragging && lParam != IntPtr.Zero)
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

        private void EnsureOverlapHooks()
        {
            if (_overlapHookSys != IntPtr.Zero && _overlapHookObj != IntPtr.Zero) return;
            try
            {
                _overlapHookDelegate = OverlapWinEventCallback;
                if (_overlapHookSys == IntPtr.Zero)
                {
                    _overlapHookSys = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _overlapHookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
                if (_overlapHookObj == IntPtr.Zero)
                {
                    _overlapHookObj = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _overlapHookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                }
            }
            catch { }
        }

        private void RemoveOverlapHooks()
        {
            if (_overlapHookSys != IntPtr.Zero)
            {
                try { UnhookWinEvent(_overlapHookSys); } catch { }
                _overlapHookSys = IntPtr.Zero;
            }
            if (_overlapHookObj != IntPtr.Zero)
            {
                try { UnhookWinEvent(_overlapHookObj); } catch { }
                _overlapHookObj = IntPtr.Zero;
            }
        }

        private void OverlapWinEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_cfg == null || !_cfg.DockEnabled || !IsVisible) return;
            if (idObject != 0 || idChild != 0) return;
            if (eventType == EVENT_OBJECT_LOCATIONCHANGE && hwnd == IntPtr.Zero) return;

            if (!_overlapCheckQueued)
            {
                _overlapCheckQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    _overlapCheckQueued = false;
                    EvaluateWindowOverlapYield();
                }));
            }
        }

        public static bool RectsIntersect(int l1, int t1, int r1, int b1, int l2, int t2, int r2, int b2)
        {
            return l1 < r2 && r1 > l2 && t1 < b2 && b1 > t2;
        }

        public static bool IsDesktopOrShellOverlayClass(string cls)
        {
            return cls == "Progman"
                || cls == "WorkerW"
                || cls == "Shell_TrayWnd"
                || cls == "Shell_SecondaryTrayWnd"
                || cls == "NotifyIconOverflowWindow"
                || cls == "TaskListThumbnailWnd"
                || cls == "Windows.UI.Core.CoreWindow"
                || cls == "ForegroundStaging"
                || cls == "EdgeUiInputTopWndClass"
                || cls == "Shell_InputSwitchTopLevelWindow"
                || cls == "IME"
                || cls == "MSCTFIME UI"
                || cls == "Tooltips_class32"
                || cls == "MultitaskingViewFrame";
        }

        private static string GetWindowClass(IntPtr hwnd)
        {
            StringBuilder sb = new StringBuilder(128);
            int len = GetClassNameW(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : "";
        }

        private static long GetExStyle(IntPtr hwnd)
        {
            return (IntPtr.Size == 8) ? GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hwnd, GWL_EXSTYLE);
        }

        private void EvaluateWindowOverlapYield()
        {
            try
            {
                if (_cfg == null || !_cfg.DockEnabled || !IsVisible || _isDragging) return;
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

                int dockL = 0, dockT = 0, dockR = 0, dockB = 0;
                bool gotBar = false;
                if (_glassBar != null && _glassBar.ActualWidth > 10 && _glassBar.ActualHeight > 10)
                {
                    try
                    {
                        Point p0 = _glassBar.PointToScreen(new Point(0, 0));
                        Point p1 = _glassBar.PointToScreen(new Point(_glassBar.ActualWidth, _glassBar.ActualHeight));
                        dockL = (int)Math.Floor(p0.X);
                        dockT = (int)Math.Floor(p0.Y);
                        dockR = (int)Math.Ceiling(p1.X);
                        dockB = (int)Math.Ceiling(p1.Y);
                        gotBar = (dockR > dockL && dockB > dockT);
                    }
                    catch { gotBar = false; }
                }

                if (!gotBar)
                {
                    RECT dr;
                    if (!GetWindowRect(hwnd, out dr)) return;
                    dockL = dr.Left;
                    dockT = dr.Top;
                    dockR = dr.Right;
                    dockB = dr.Bottom;
                }

                bool overlapped = false;
                EnumWindows(delegate(IntPtr h, IntPtr lp)
                {
                    if (h == hwnd || !IsWindowVisible(h) || IsIconic(h)) return true;

                    int cloaked = 0;
                    if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    {
                        return true;
                    }

                    long ex = GetExStyle(h);
                    if ((ex & WS_EX_TRANSPARENT) != 0) return true;

                    string cls = GetWindowClass(h);
                    if (IsDesktopOrShellOverlayClass(cls)) return true;

                    RECT wr;
                    if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out wr, Marshal.SizeOf(typeof(RECT))) != 0)
                    {
                        if (!GetWindowRect(h, out wr)) return true;
                    }

                    int w = wr.Right - wr.Left;
                    int hgt = wr.Bottom - wr.Top;
                    if (w < 80 || hgt < 40) return true;

                    if (RectsIntersect(dockL, dockT, dockR, dockB, wr.Left, wr.Top, wr.Right, wr.Bottom))
                    {
                        overlapped = true;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);

                if (overlapped)
                {
                    if (!_yieldedBehindApp)
                    {
                        _yieldedBehindApp = true;
                        if (Topmost) Topmost = false;
                        SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                }
                else
                {
                    if (_yieldedBehindApp)
                    {
                        _yieldedBehindApp = false;
                        if (!Topmost) Topmost = true;
                        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                }
            }
            catch { }
        }

        public static bool SelfCheckVerify()
        {
            if (!RectsIntersect(100, 100, 400, 150, 390, 120, 900, 600)) return false;
            if (RectsIntersect(100, 100, 400, 150, 410, 120, 900, 600)) return false;
            if (!IsDesktopOrShellOverlayClass("Progman") || !IsDesktopOrShellOverlayClass("Shell_TrayWnd") || IsDesktopOrShellOverlayClass("CabinetWClass")) return false;
            return true;
        }
    }
}
