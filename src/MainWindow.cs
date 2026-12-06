using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class MainWindow : Window
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private readonly AppConfig _cfg;
        private readonly AuraDockWindow _dock;
        private readonly string _appDir;

        private ThemePalette _pal;
        private Border _rootBorder;
        private Border _sidebarBorder;
        private Border _topbarBorder;
        private TextBlock _topbarSubtitle;
        private Border _navIndicator;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly List<Border> _navCardBgs = new List<Border>();
        private readonly string[] _navKeys = new string[] { "overview", "taskbar", "wallpaper", "focus", "memory" };
        private readonly string[] _navTitles = new string[] { "核心控制", "桌面与交互坞", "4K 壁纸", "沉浸专注", "系统与关于" };
        private int _activeTab = 0;
        private int _desktopSubTab = 0;
        private int _focusSubTab = 0;
        private int _systemSubTab = 0;
        private int _focusWeekOffset = 0;
        private FocusLockWindow _activeFocusLock;
        private WallpaperStudioView _wallpaperView;
        private CommunityBoardView _communityView;
        private SupportSponsorWindow _activeSponsorWin;
        private DesktopInitWindow _activeInitWin;
        private Border _modalScrim;
        private MouseFeedbackOverlay _mouseFx;
        private DesktopZenEngine _zenEngine;
        private DesktopAmbientWidget _desktopWidget;
        private ImeHintOverlay _imeOverlay;
        private WindowFxEngine _windowFx;
        private DispatcherTimer _idleMemTimer;

        private Grid _pageHost;
        private Border _updateBadgeDot;
        private Border _statusToast;
        private TextBlock _statusToastText;

        private DispatcherTimer _smartTaskbarTimer;
        private DispatcherTimer _telemetryTimer;
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private bool _forceExit;

        // Live controls needing instant refresh
        private Button _btnMin;
        private Button _btnMaximize;
        private Button _btnClose;
        private TextBlock _ovSelfRamTxt;
        private TextBlock _ovTaskbarTxt;
        private TextBlock _ovDockTxt;
        private TextBlock _memDetailTxt;
        private Border _memBarFill;
        private ColumnDefinition _memBarFillCol;
        private ColumnDefinition _memBarRestCol;
        private TextBox _feedBox;
        private TextBlock _updStatusTxt;
        private TextBlock _updTitleTxt;
        private StackPanel _updNotesPanel;
        private ProgressBar _updProgress;
        private TextBlock _updProgTxt;
        private Button _btnApplyUpdate;
        private UpdateManifest _latestManifest;
        private readonly string _upgradeNotice;

        public MainWindow(AppConfig cfg, bool startInTray)
            : this(cfg, startInTray, null)
        {
        }

        public MainWindow(AppConfig cfg, bool startInTray, string upgradeNotice)
        {
            _cfg = cfg;
            _upgradeNotice = upgradeNotice;
            _appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            _pal = ThemeManager.GetPalette(_cfg.ThemeId);

            Title = "HOPEdesktop v" + UpdateManager.CurrentVersion;
            Width = _cfg.WindowWidth;
            Height = _cfg.WindowHeight;
            MinWidth = 860;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(14);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.ResizeBorderThickness = new Thickness(6);
            WindowChrome.SetWindowChrome(this, chrome);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                try
                {
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null) src.AddHook(WndProc);
                    UpdateWindowCornerVisuals();
                    ApplyDwmTitleMode();
            ApplyScrollBarResources();
                }
                catch { }
            };

            StateChanged += delegate
            {
                UpdateWindowCornerVisuals();
                UpdateMaximizeButtonVisual();
                _cfg.WindowMaximized = (WindowState == WindowState.Maximized);
                _cfg.Save();
            };

            SizeChanged += delegate
            {
                if (WindowState == WindowState.Normal && ActualWidth >= 860 && ActualHeight >= 560)
                {
                    _cfg.WindowWidth = Math.Round(ActualWidth);
                    _cfg.WindowHeight = Math.Round(ActualHeight);
                }
            };

            _dock = new AuraDockWindow(_cfg,
                delegate { RestoreFromTray(); },
                delegate { OpenFocusLockScreen(null, null, null); },
                delegate(string msg) { ShowToast(msg); },
                delegate { SyncMouseFxLifecycle(); RenderActivePage(false); });
            _dock.OnFeatureUsed = delegate { TrackFeatureUse(); };
            _dock.OnToggleDesktopWidget = delegate { ToggleDesktopWidgetVisibility(); };

            _zenEngine = new DesktopZenEngine(Dispatcher, _cfg, _pal, delegate(string msg) { ShowToast(msg); });
            _windowFx = new WindowFxEngine(Dispatcher, _cfg);

            ApplyScrollBarResources();
            BuildChromeAndShell();
            SetupTrayIcon();

            // Apply initial taskbar styling
            ApplyTaskbarVisualNow();
            if (_cfg.HideNativeTaskbar)
            {
                TaskbarEngine.SetNativeTaskbarVisible(false);
            }

            _smartTaskbarTimer = new DispatcherTimer();
            _smartTaskbarTimer.Interval = TimeSpan.FromMilliseconds(550);
            _smartTaskbarTimer.Tick += delegate
            {
                if (_cfg.TaskbarStyle != "Native")
                {
                    TaskbarEngine.ApplyStyle(_cfg.TaskbarStyle, _pal.IsLight, true);
                }
            };
            _smartTaskbarTimer.Start();

            _telemetryTimer = new DispatcherTimer();
            _telemetryTimer.Interval = TimeSpan.FromSeconds(2);
            _telemetryTimer.Tick += delegate { RefreshLiveReadouts(); };
            _telemetryTimer.Start();

            _idleMemTimer = new DispatcherTimer();
            _idleMemTimer.Interval = TimeSpan.FromSeconds(45);
            _idleMemTimer.Tick += delegate
            {
                if (!IsVisible && _cfg.AutoTrimOnHide)
                {
                    if (_windowFx != null) _windowFx.TrimCache();
                    TaskbarEngine.TrimWorkingSetFast();
                }
                else
                {
                    TaskbarEngine.TrimWorkingSetFast();
                }
            };
            _idleMemTimer.Start();

            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!_forceExit && _cfg.MinimizeToTray)
                {
                    e.Cancel = true;
                    HideToTray();
                }
                else
                {
                    CleanupOnExit();
                }
            };

            ContentRendered += delegate
            {
                if (_cfg.WallpaperBootGuard)
                {
                    Thread wg = new Thread(new ThreadStart(delegate { WallpaperEngine.VerifyAndRestoreWallpaper(_cfg, false); }));
                    wg.IsBackground = true;
                    wg.Start();
                }
                if (startInTray)
                {
                    SyncAllOverlayLifecycles();
                    HideToTray();
                }
                else
                {
                    Thread scT = new Thread(new ThreadStart(delegate { EnsureDesktopShortcut(false); }));
                    scT.IsBackground = true;
                    scT.Start();

                    if (_cfg.WindowMaximized)
                    {
                        WindowState = WindowState.Maximized;
                    }
                    try { Activate(); Focus(); } catch { }
                    if (!_cfg.DesktopInitialized)
                    {
                        DispatcherTimer initKick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                        initKick.Tick += delegate
                        {
                            initKick.Stop();
                            OpenDesktopInitWizard(true);
                        };
                        initKick.Start();
                    }
                    else
                    {
                        SyncAllOverlayLifecycles();
                        DispatcherTimer postBootTrim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                        postBootTrim.Tick += delegate
                        {
                            postBootTrim.Stop();
                            TaskbarEngine.TrimSelf();
                        };
                        postBootTrim.Start();

                        if (!string.IsNullOrEmpty(_upgradeNotice))
                        {
                            DispatcherTimer upgNotice = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                            upgNotice.Tick += delegate
                            {
                                upgNotice.Stop();
                                ShowToast(_upgradeNotice);
                            };
                            upgNotice.Start();
                        }
                    }
                }
                if (_cfg.AutoCheckUpdate && !string.IsNullOrEmpty(_cfg.UpdateFeedUrl))
                {
                    RunUpdateCheck(_cfg.UpdateFeedUrl, true);
                }
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0024) // WM_GETMINMAXINFO
            {
                try
                {
                    MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                    IntPtr mon = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
                    if (mon != IntPtr.Zero)
                    {
                        MONITORINFO mi = new MONITORINFO();
                        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                        if (GetMonitorInfo(mon, ref mi))
                        {
                            RECT work = mi.rcWork;
                            RECT monArea = mi.rcMonitor;
                            mmi.ptMaxPosition.x = Math.Abs(work.left - monArea.left);
                            mmi.ptMaxPosition.y = Math.Abs(work.top - monArea.top);
                            mmi.ptMaxSize.x = Math.Abs(work.right - work.left);
                            mmi.ptMaxSize.y = Math.Abs(work.bottom - work.top);
                            Marshal.StructureToPtr(mmi, lParam, true);
                            handled = true;
                        }
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private void ToggleMaximize()
        {
            WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
        }

        private void UpdateMaximizeButtonVisual()
        {
            if (_btnMaximize == null) return;
            bool isMax = (WindowState == WindowState.Maximized);
            _btnMaximize.Content = VectorIcons.BuildNavIcon(isMax ? "restore" : "maximize", 12, ThemeManager.Brush(_pal.TextSecondary));
            _btnMaximize.ToolTip = isMax ? "还原窗口大小" : "放大 / 最大化窗口";
        }

        private void UpdateWindowCornerVisuals()
        {
            bool isMax = (WindowState == WindowState.Maximized);
            if (_rootBorder != null)
            {
                _rootBorder.CornerRadius = new CornerRadius(isMax ? 0 : 14);
                _rootBorder.BorderThickness = new Thickness(isMax ? 0 : 1);
            }
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                OsCompatEngine.ApplyWindowCorners(hwnd, isMax);
            }
            catch { }
        }

        private void ApplyDwmTitleMode()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                OsCompatEngine.ApplyDarkTitleBar(hwnd, !_pal.IsLight);
            }
            catch { }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon();
            _trayIcon.Text = "HOPEdesktop · 全桌面琉璃工坊";
            try
            {
                string icoPath = System.IO.Path.Combine(_appDir, "assets\\aurabar.ico");
                if (File.Exists(icoPath))
                {
                    _trayIcon.Icon = new System.Drawing.Icon(icoPath);
                }
                else
                {
                    _trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                }
            }
            catch { _trayIcon.Icon = System.Drawing.SystemIcons.Application; }
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };

            System.Windows.Forms.ContextMenuStrip cms = new System.Windows.Forms.ContextMenuStrip();
            cms.Items.Add("打开 HOPEdesktop 控制中心", null, delegate { RestoreFromTray(); });
            cms.Items.Add("一键初始化全套极简桌面", null, delegate { RestoreFromTray(); OpenDesktopInitWizard(false); });
            cms.Items.Add("显示/隐藏 桌面时间小组件", null, delegate { ToggleDesktopWidgetVisibility(); });
            cms.Items.Add("切换桌面图标显隐", null, delegate { if (_zenEngine != null) _zenEngine.ToggleDesktopIcons(); });
            cms.Items.Add("进入沉浸锁屏专注模式", null, delegate { OpenFocusLockScreen(null, null, null); });
            cms.Items.Add("显示/隐藏 桌面交互坞", null, delegate
            {
                _cfg.DockEnabled = !_cfg.DockEnabled;
                _cfg.Save();
                _dock.ApplyConfig(_cfg);
                RenderActivePage(false);
            });
            cms.Items.Add("恢复显示系统原生任务栏", null, delegate
            {
                _cfg.HideNativeTaskbar = false;
                _cfg.Save();
                TaskbarEngine.SetNativeTaskbarVisible(true);
                RenderActivePage(false);
            });
            cms.Items.Add("一键深度释放内存", null, delegate
            {
                MemoryTrimReport rpt = TaskbarEngine.TrimShellAndSelf();
                _trayIcon.ShowBalloonTip(2000, "HOPEdesktop", string.Format("已清理 {0:F1} MB（当前壳层 {1:F1} MB）", rpt.SavedMb, rpt.AfterMb), System.Windows.Forms.ToolTipIcon.Info);
            });
            cms.Items.Add("检查版本更新", null, delegate
            {
                _systemSubTab = 1;
                RestoreFromTray();
                SwitchTab(4);
            });
            cms.Items.Add("打开趣味百宝箱（千万别点）", null, delegate
            {
                _systemSubTab = 3;
                RestoreFromTray();
                SwitchTab(4);
            });
            cms.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            cms.Items.Add("退出并还原原生任务栏", null, delegate
            {
                _forceExit = true;
                Close();
            });
            _trayIcon.ContextMenuStrip = cms;
        }

        private void SyncMouseFxLifecycle()
        {
            bool need = (_cfg != null && (_cfg.EnableMouseClickRipple || _cfg.EnableCursorHalo));
            if (need)
            {
                if (_mouseFx == null) _mouseFx = new MouseFeedbackOverlay(_cfg, _pal);
                else _mouseFx.ApplyConfig(_cfg, _pal);
            }
            else if (_mouseFx != null)
            {
                try { _mouseFx.Close(); } catch { }
                _mouseFx = null;
            }
        }

        private void SyncDesktopWidgetLifecycle()
        {
            bool need = (_cfg != null && _cfg.EnableDesktopWidget);
            if (need)
            {
                if (_desktopWidget == null) _desktopWidget = new DesktopAmbientWidget(_cfg, _pal);
                _desktopWidget.ApplyConfig(_cfg, _pal);
            }
            else if (_desktopWidget != null)
            {
                try { _desktopWidget.Close(); } catch { }
                _desktopWidget = null;
            }
        }

        private void SyncImeOverlayLifecycle()
        {
            bool need = (_cfg != null && _cfg.EnableImeHint);
            if (need)
            {
                if (_imeOverlay == null) _imeOverlay = new ImeHintOverlay(_cfg, _pal);
                _imeOverlay.ApplyConfig(_cfg, _pal);
            }
            else if (_imeOverlay != null)
            {
                try { _imeOverlay.Close(); } catch { }
                _imeOverlay = null;
            }
        }

        private void SyncAllOverlayLifecycles()
        {
            if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
            if (_windowFx != null) _windowFx.ApplyConfig(_cfg);
            SyncDesktopWidgetLifecycle();
            SyncImeOverlayLifecycle();
            SyncMouseFxLifecycle();
        }

        public void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Focus();
            if (_telemetryTimer != null && !_telemetryTimer.IsEnabled) _telemetryTimer.Start();
            RenderActivePage(false);
        }

        private void HideToTray()
        {
            try { if (_telemetryTimer != null) _telemetryTimer.Stop(); } catch { }
            try
            {
                if (_pageHost != null) _pageHost.Children.Clear();
                _wallpaperView = null;
                _communityView = null;
                _ovSelfRamTxt = null;
                _memDetailTxt = null;
                _memBarFill = null;
            }
            catch { }
            if (_windowFx != null) _windowFx.TrimCache();
            Hide();
            if (_cfg.AutoTrimOnHide)
            {
                TaskbarEngine.TrimSelf();
                DispatcherTimer secondSweep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                secondSweep.Tick += delegate
                {
                    secondSweep.Stop();
                    if (!IsVisible && _cfg.AutoTrimOnHide)
                    {
                        TaskbarEngine.TrimSelf();
                    }
                };
                secondSweep.Start();
            }
        }

        private void CleanupOnExit()
        {
            try { _smartTaskbarTimer.Stop(); } catch { }
            try { _telemetryTimer.Stop(); } catch { }
            try { if (_idleMemTimer != null) _idleMemTimer.Stop(); } catch { }
            try { _cfg.Save(); } catch { }
            try { TaskbarEngine.RestoreNative(); } catch { }
            try { if (_activeFocusLock != null) _activeFocusLock.Close(); } catch { }
            try { if (_activeSponsorWin != null) _activeSponsorWin.Close(); } catch { }
            try { if (_activeInitWin != null) _activeInitWin.Close(); } catch { }
            try { if (_imeOverlay != null) _imeOverlay.Close(); } catch { }
            try { if (_desktopWidget != null) _desktopWidget.Close(); } catch { }
            try { if (_zenEngine != null) _zenEngine.Dispose(); } catch { }
            try { if (_windowFx != null) _windowFx.Dispose(); } catch { }
            try { DesktopZenEngine.RestoreAllSafe(); } catch { }
            try { if (_mouseFx != null) _mouseFx.Close(); } catch { }
            try { _dock.Close(); } catch { }
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
            }
            catch { }
        }

        public void OpenFocusLockScreen(int? minutesOverride, string taskOverride, string categoryOverride)
        {
            TrackFeatureUse();
            if (_activeFocusLock != null && _activeFocusLock.IsVisible)
            {
                try { _activeFocusLock.Activate(); } catch { }
                return;
            }
            int mins = minutesOverride.HasValue ? minutesOverride.Value : _cfg.FocusDefaultMinutes;
            string task = string.IsNullOrEmpty(taskOverride) ? (_cfg.FocusLastTask ?? "深度专注") : taskOverride;
            string cat = string.IsNullOrEmpty(categoryOverride) ? (_cfg.FocusLastCategory ?? "深度工作") : categoryOverride;

            _activeFocusLock = new FocusLockWindow(
                _cfg,
                mins,
                task,
                cat,
                delegate(FocusRecord rec)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_activeTab == 0 || _activeTab == 1 || _activeTab == 2) RenderActivePage(false);
                        ShowToast(string.Format("已记录专注「{0}」：{1} 分钟", rec.TaskName, rec.DurationMinutes));
                    }));
                },
                delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_activeTab == 0 || _activeTab == 1 || _activeTab == 2) RenderActivePage(false);
                    }));
                });
            _activeFocusLock.Closed += delegate { _activeFocusLock = null; };
            _activeFocusLock.Show();
        }

        private void BuildChromeAndShell()
        {
            _rootBorder = new Border();
            _rootBorder.CornerRadius = new CornerRadius(14);
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.ClipToBounds = true;

            Grid rootGrid = new Grid();
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Navigation Rail (Apple macOS + Linear minimalist craft)
            _sidebarBorder = new Border();
            _sidebarBorder.BorderThickness = new Thickness(0, 0, 1, 0);
            _sidebarBorder.Padding = new Thickness(14, 18, 14, 14);
            Grid.SetColumn(_sidebarBorder, 0);

            Grid sideCol = new Grid();
            sideCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Brand Header (clean 2-row lockup, never clips version badge)
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 22) };
            UIElement brandTile = VectorIcons.BuildAppTile("studio", "", 38);
            brandRow.Children.Add(brandTile);

            StackPanel brandText = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock bTitle = new TextBlock { Text = "HOPEdesktop", FontSize = 15.5, FontWeight = FontWeights.Bold };
            brandText.Children.Add(bTitle);

            StackPanel subVer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock bSub = new TextBlock { Text = "v3.0 极简光感桌面", FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            bSub.Tag = "textMuted";
            subVer.Children.Add(bSub);

            Border vPill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock vTxt = new TextBlock { Text = "v" + UpdateManager.CurrentVersion, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            vPill.Child = vTxt;
            vPill.Tag = "brandGrad";
            subVer.Children.Add(vPill);

            brandText.Children.Add(subVer);
            brandRow.Children.Add(brandText);
            Grid.SetRow(brandRow, 0);
            sideCol.Children.Add(brandRow);

            // Navigation items + sliding indicator
            Grid navHost = new Grid();
            _navIndicator = new Border
            {
                Width = 3.5,
                Height = 20,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(4, 11, 0, 0)
            };
            _navIndicator.RenderTransform = new TranslateTransform(0, 0);
            Panel.SetZIndex(_navIndicator, 5);
            navHost.Children.Add(_navIndicator);

            StackPanel navStack = new StackPanel();
            _navButtons.Clear();
            _navCardBgs.Clear();
            for (int i = 0; i < _navTitles.Length; i++)
            {
                int tabIndex = i;
                Button nb = BuildNavItemButton(_navKeys[i], _navTitles[i], tabIndex == 4);
                nb.Click += delegate { SwitchTab(tabIndex); };
                _navButtons.Add(nb);
                navStack.Children.Add(nb);
            }
            navHost.Children.Add(navStack);
            ScrollViewer navScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            navScroll.Content = navHost;
            Grid.SetRow(navScroll, 1);
            sideCol.Children.Add(navScroll);

            // Theme Swatcher Footer
            Border themeBox = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10) };
            themeBox.Tag = "surfaceCard";
            StackPanel tCol = new StackPanel();
            TextBlock tLbl = new TextBlock { Text = "HOPEdesktop · 外观主题", FontSize = 11, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 0, 0, 8) };
            tLbl.Tag = "textMuted";
            tCol.Children.Add(tLbl);

            StackPanel dotsRow = new StackPanel { Orientation = Orientation.Horizontal };
            string[] tIds = ThemeManager.ThemeOrder;
            string[] dotHexes = new string[] { "#FFFFFF", "#DDD6FE", "#8B5CF6", "#38BDF8", "#E879F9" };
            for (int i = 0; i < tIds.Length; i++)
            {
                string targetId = tIds[i];
                ThemePalette tp = ThemeManager.GetPalette(targetId);
                Button dotBtn = new Button { Width = 28, Height = 22, Margin = new Thickness(0, 0, 7, 0), Cursor = Cursors.Hand, ToolTip = tp.DisplayName };
                ControlTemplate ct = new ControlTemplate(typeof(Button));
                FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
                bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                bd.SetValue(Border.BackgroundProperty, ThemeManager.Brush(ThemeManager.ParseHex(dotHexes[i])));
                bd.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
                bd.SetValue(Border.BorderBrushProperty, ThemeManager.Brush(i == 0 ? ThemeManager.ParseHex("#94A3B8") : Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)));
                ct.VisualTree = bd;
                dotBtn.Template = ct;
                dotBtn.Click += delegate
                {
                    _cfg.ThemeId = targetId;
                    _cfg.Save();
                    ApplyThemePaletteToUi();
                    _dock.ApplyConfig(_cfg);
                    ApplyTaskbarVisualNow();
                };
                dotsRow.Children.Add(dotBtn);
            }
            tCol.Children.Add(dotsRow);
            themeBox.Child = tCol;

            StackPanel sideFooter = new StackPanel();
            sideFooter.Children.Add(themeBox);
            TextBlock copyFooter = new TextBlock
            {
                Text = "本产品为zyyHOPE研发严禁他人商用",
                FontSize = 10,
                Opacity = 0.75,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            copyFooter.Tag = "textMuted";
            sideFooter.Children.Add(copyFooter);
            Grid.SetRow(sideFooter, 2);
            sideCol.Children.Add(sideFooter);

            _sidebarBorder.Child = sideCol;
            rootGrid.Children.Add(_sidebarBorder);

            // Right Content Area
            Grid rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rightCol, 1);

            // Top Drag Bar
            _topbarBorder = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 0, 16, 0) };
            _topbarBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                DependencyObject src = e.OriginalSource as DependencyObject;
                while (src != null)
                {
                    if (src is ButtonBase || src is TextBox) return;
                    src = VisualTreeHelper.GetParent(src);
                }
                if (e.ClickCount == 2)
                {
                    ToggleMaximize();
                    return;
                }
                try
                {
                    if (WindowState == WindowState.Maximized)
                    {
                        double ratioX = ActualWidth > 1 ? (e.GetPosition(this).X / ActualWidth) : 0.5;
                        Point screenPt = PointToScreen(e.GetPosition(this));
                        PresentationSource psrc = PresentationSource.FromVisual(this);
                        double dpiX = (psrc != null && psrc.CompositionTarget != null) ? psrc.CompositionTarget.TransformToDevice.M11 : 1.0;
                        double dpiY = (psrc != null && psrc.CompositionTarget != null) ? psrc.CompositionTarget.TransformToDevice.M22 : 1.0;
                        WindowState = WindowState.Normal;
                        double dipX = screenPt.X / dpiX;
                        double dipY = screenPt.Y / dpiY;
                        Left = dipX - Width * ratioX;
                        Top = Math.Max(0, dipY - 24);
                    }
                    DragMove();
                }
                catch { }
            };

            Grid topGrid = new Grid();
            StackPanel topLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _topbarSubtitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            topLeft.Children.Add(_topbarSubtitle);
            topGrid.Children.Add(topLeft);

            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bTopInit = MakeActionButton("全屏互动引导", false);
            bTopInit.FontSize = 11.5;
            bTopInit.Padding = new Thickness(12, 5, 12, 5);
            bTopInit.Margin = new Thickness(0, 0, 10, 0);
            bTopInit.Click += delegate { OpenDesktopInitWizard(false); };
            winBtns.Children.Add(bTopInit);

            _btnMin = MakeChromeButton("minimize", "最小化到系统托盘");
            _btnMin.Click += delegate { if (_cfg.MinimizeToTray) HideToTray(); else WindowState = WindowState.Minimized; };
            _btnMaximize = MakeChromeButton("maximize", "放大 / 最大化窗口");
            _btnMaximize.Margin = new Thickness(6, 0, 0, 0);
            _btnMaximize.Click += delegate { ToggleMaximize(); };
            _btnClose = MakeChromeButton("close", "隐藏到托盘（右键托盘图标可彻底退出）");
            _btnClose.Margin = new Thickness(6, 0, 0, 0);
            _btnClose.Click += delegate { Close(); };
            winBtns.Children.Add(_btnMin);
            winBtns.Children.Add(_btnMaximize);
            winBtns.Children.Add(_btnClose);
            topGrid.Children.Add(winBtns);
            _topbarBorder.Child = topGrid;
            Grid.SetRow(_topbarBorder, 0);
            rightCol.Children.Add(_topbarBorder);

            // Page Host + Floating Toast
            Grid hostWrap = new Grid();
            _pageHost = new Grid { Margin = new Thickness(22, 16, 22, 18) };
            _pageHost.RenderTransform = new TranslateTransform(0, 0);
            hostWrap.Children.Add(_pageHost);

            _statusToast = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 7, 14, 7),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 14),
                Opacity = 0,
                IsHitTestVisible = false
            };
            _statusToastText = new TextBlock { FontSize = 12, FontWeight = FontWeights.Medium };
            _statusToast.Child = _statusToastText;
            hostWrap.Children.Add(_statusToast);

            Grid.SetRow(hostWrap, 1);
            rightCol.Children.Add(hostWrap);

            rootGrid.Children.Add(rightCol);

            Grid rootHost = new Grid();
            rootHost.Children.Add(rootGrid);

            _modalScrim = new Border
            {
                Background = Brushes.Black,
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = true
            };
            rootHost.Children.Add(_modalScrim);

            _rootBorder.Child = rootHost;
            Content = _rootBorder;

            ApplyThemePaletteToUi();
            SwitchTab(0);
        }

        private Button BuildNavItemButton(string iconKey, string label, bool withUpdateBadge)
        {
            Button btn = new Button
            {
                Height = 42,
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, ThemeManager.Brush(_pal.BgHover), "bd"));
            tpl.Triggers.Add(hov);

            btn.Template = tpl;

            Border cardBg = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 0, 10, 0),
                Background = Brushes.Transparent
            };
            _navCardBgs.Add(cardBg);

            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement icon = VectorIcons.BuildNavIcon(iconKey, 16, ThemeManager.Brush(_pal.TextSecondary));
            icon.Margin = new Thickness(0, 0, 10, 0);
            content.Children.Add(icon);

            TextBlock tb = new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(tb);

            if (withUpdateBadge)
            {
                _updateBadgeDot = new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = ThemeManager.Brush(_pal.Accent),
                    Margin = new Thickness(8, 0, 0, 0),
                    Visibility = Visibility.Collapsed
                };
                content.Children.Add(_updateBadgeDot);
            }

            cardBg.Child = content;
            btn.Content = cardBg;
            btn.Tag = iconKey;
            return btn;
        }

        private void ApplyScrollBarResources()
        {
            try
            {
                string thumbHex = _pal.IsLight ? "#3694A3B8" : "#4494A3B8";
                string thumbHoverHex = _pal.IsLight ? "#7764748B" : "#88CBD5E1";
                string xaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                    "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                    "<Setter Property='Width' Value='6'/>" +
                    "<Setter Property='MinWidth' Value='6'/>" +
                    "<Setter Property='Background' Value='Transparent'/>" +
                    "<Setter Property='Template'>" +
                    "<Setter.Value>" +
                    "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                    "<Grid x:Name='Bg' Background='Transparent' SnapsToDevicePixels='True'>" +
                    "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                    "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                    "<Track.Thumb>" +
                    "<Thumb>" +
                    "<Thumb.Template>" +
                    "<ControlTemplate TargetType='{x:Type Thumb}'>" +
                    "<Border x:Name='tr' CornerRadius='3' Background='" + thumbHex + "' Margin='0,2,0,2'/>" +
                    "<ControlTemplate.Triggers>" +
                    "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='tr' Property='Background' Value='" + thumbHoverHex + "'/></Trigger>" +
                    "</ControlTemplate.Triggers>" +
                    "</ControlTemplate>" +
                    "</Thumb.Template>" +
                    "</Thumb>" +
                    "</Track.Thumb>" +
                    "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                    "</Track>" +
                    "</Grid>" +
                    "</ControlTemplate>" +
                    "</Setter.Value>" +
                    "</Setter>" +
                    "</Style>";
                Style sbStyle = XamlReader.Parse(xaml) as Style;
                if (sbStyle != null) Resources[typeof(ScrollBar)] = sbStyle;
            }
            catch { }
        }

        private Button MakeChromeButton(string iconKey, string tip)
        {
            Button btn = new Button { Width = 30, Height = 28, Cursor = Cursors.Hand, ToolTip = tip };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, ThemeManager.Brush(_pal.BgHover), "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Content = VectorIcons.BuildNavIcon(iconKey, 13, ThemeManager.Brush(_pal.TextSecondary));
            return btn;
        }

        private Button MakeActionButton(string text, bool primary)
        {
            Button btn = new Button { Content = text, FontSize = 12.5, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium, Cursor = Cursors.Hand };
            Brush bg = primary
                ? (Brush)new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1))
                : ThemeManager.Brush(_pal.BgSurface2);
            Brush fg = primary ? Brushes.White : ThemeManager.Brush(_pal.TextPrimary);
            Brush bdr = primary ? ThemeManager.Brush(_pal.Brand2) : ThemeManager.Brush(_pal.BorderStrong);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new Thickness(15, 8, 15, 8));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderBrushProperty, bdr);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.88, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Foreground = fg;
            return btn;
        }

        private UIElement MakeSegmentedControl(string[] labels, int selectedIndex, Action<int> onSelected)
        {
            Border tray = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xF1, 0xF5, 0xF9) : Color.FromRgb(0x13, 0x1B, 0x2B)),
                Padding = new Thickness(3)
            };

            Grid grid = new Grid();
            for (int i = 0; i < labels.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                bool active = (idx == selectedIndex);
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(active ? 1 : 0),
                    BorderBrush = ThemeManager.Brush(active ? _pal.BorderStrong : Colors.Transparent),
                    Background = active ? ThemeManager.Brush(_pal.BgSurface) : Brushes.Transparent
                };

                TextBlock tb = new TextBlock
                {
                    Text = labels[i],
                    FontSize = 12.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                    Foreground = ThemeManager.Brush(active ? _pal.Brand : _pal.TextSecondary),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                pill.Child = tb;

                if (!active)
                {
                    pill.MouseEnter += delegate { pill.Background = ThemeManager.Brush(_pal.BgHover); };
                    pill.MouseLeave += delegate { pill.Background = Brushes.Transparent; };
                }
                pill.MouseLeftButtonUp += delegate
                {
                    if (onSelected != null) onSelected(idx);
                };

                Grid.SetColumn(pill, i);
                grid.Children.Add(pill);
            }

            tray.Child = grid;
            return tray;
        }

        private UIElement MakeGroupedSettingsCard(string sectionTitle, string sectionHint, List<UIElement> rows)
        {
            StackPanel wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };

            if (!string.IsNullOrEmpty(sectionTitle) || !string.IsNullOrEmpty(sectionHint))
            {
                StackPanel hdr = new StackPanel { Margin = new Thickness(4, 0, 4, 7) };
                if (!string.IsNullOrEmpty(sectionTitle))
                {
                    hdr.Children.Add(new TextBlock
                    {
                        Text = sectionTitle,
                        FontSize = 13,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = ThemeManager.Brush(_pal.TextPrimary)
                    });
                }
                if (!string.IsNullOrEmpty(sectionHint))
                {
                    hdr.Children.Add(new TextBlock
                    {
                        Text = sectionHint,
                        FontSize = 11,
                        Foreground = ThemeManager.Brush(_pal.TextMuted),
                        Margin = new Thickness(0, 2, 0, 0),
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                wrap.Children.Add(hdr);
            }

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(6, 5, 6, 5)
            };

            StackPanel inner = new StackPanel();
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0)
                {
                    inner.Children.Add(new Border
                    {
                        Height = 1,
                        Background = ThemeManager.Brush(_pal.Border),
                        Opacity = 0.65,
                        Margin = new Thickness(12, 3, 12, 3)
                    });
                }
                inner.Children.Add(rows[i]);
            }
            card.Child = inner;
            wrap.Children.Add(card);
            return wrap;
        }

        private Border MakeCard(string headerTitle, UIElement body)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel col = new StackPanel();
            if (!string.IsNullOrEmpty(headerTitle))
            {
                TextBlock h = new TextBlock
                {
                    Text = headerTitle,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                col.Children.Add(h);
            }
            col.Children.Add(body);
            card.Child = col;
            return card;
        }

        private Border MakeCollapsiblePclCard(string title, string subtitle, bool defaultExpanded, UIElement innerContent)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            StackPanel col = new StackPanel();

            Grid hdr = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            StackPanel left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextPrimary) });
            if (!string.IsNullOrEmpty(subtitle))
            {
                left.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 2, 0, 0) });
            }
            hdr.Children.Add(left);

            FrameworkElement chev = VectorIcons.BuildNavIcon("chevron", 14, ThemeManager.Brush(_pal.TextSecondary));
            chev.HorizontalAlignment = HorizontalAlignment.Right;
            chev.VerticalAlignment = VerticalAlignment.Center;
            RotateTransform rt = new RotateTransform(defaultExpanded ? 180 : 0);
            chev.RenderTransformOrigin = new Point(0.5, 0.5);
            chev.RenderTransform = rt;
            hdr.Children.Add(chev);

            Border bodyWrap = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Visibility = defaultExpanded ? Visibility.Visible : Visibility.Collapsed,
                Child = innerContent
            };

            hdr.MouseLeftButtonUp += delegate
            {
                bool open = bodyWrap.Visibility == Visibility.Visible;
                bodyWrap.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                DoubleAnimation ra = new DoubleAnimation(open ? 0 : 180, TimeSpan.FromMilliseconds(160));
                ra.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                rt.BeginAnimation(RotateTransform.AngleProperty, ra);
            };

            col.Children.Add(hdr);
            col.Children.Add(bodyWrap);
            card.Child = col;
            return card;
        }

        private void TrackFeatureUse()
        {
            bool shouldPrompt;
            int totalUses;
            MonetizationEngine.RecordFeatureUse(out shouldPrompt, out totalUses);
            if (shouldPrompt)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    OpenSponsorModal("bread_prompt", totalUses);
                }));
            }
        }

        private void OpenSponsorModal(string mode, int totalUsesOverride)
        {
            OpenSponsorModal(mode, totalUsesOverride, false);
        }

        private void OpenSponsorModal(string mode, int totalUsesOverride, bool isPreview)
        {
            if (_activeSponsorWin != null && _activeSponsorWin.IsVisible)
            {
                try { _activeSponsorWin.Activate(); } catch { }
                return;
            }
            int uses = totalUsesOverride > 0 ? totalUsesOverride : Math.Max(1, MonetizationEngine.LoadState().TotalFeatureUses);
            _activeSponsorWin = new SupportSponsorWindow(_pal, mode, uses, delegate { RenderActivePage(false); }, isPreview);
            if (IsVisible)
            {
                _activeSponsorWin.Owner = this;
                _activeSponsorWin.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                if (_modalScrim != null)
                {
                    _modalScrim.Visibility = Visibility.Visible;
                    _modalScrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 0.22, TimeSpan.FromMilliseconds(200)));
                }
            }
            _activeSponsorWin.Closed += delegate
            {
                _activeSponsorWin = null;
                if (_modalScrim != null)
                {
                    DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160));
                    fadeOut.Completed += delegate
                    {
                        if (_activeSponsorWin == null && _activeInitWin == null) _modalScrim.Visibility = Visibility.Collapsed;
                    };
                    _modalScrim.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                }
            };
            _activeSponsorWin.Show();
        }

        private void OpenDesktopInitWizard(bool isFirstRun)
        {
            if (_activeInitWin != null && _activeInitWin.IsVisible)
            {
                try { _activeInitWin.Activate(); } catch { }
                return;
            }

            DesktopOnboardingOptions opts = new DesktopOnboardingOptions();
            opts.Config = _cfg;
            opts.GetAutoStart = delegate { return IsAutoStartEnabled(); };
            opts.SetAutoStart = delegate(bool enable) { SetAutoStartEnabled(enable); };
            opts.ApplyHideNativeTaskbar = delegate(bool hide)
            {
                _cfg.HideNativeTaskbar = hide;
                if (!hide && _cfg.TaskbarStyle == "Native") _cfg.TaskbarStyle = "SmartDynamic";
                _cfg.Save();
                TaskbarEngine.SetNativeTaskbarVisible(!hide);
                ApplyTaskbarVisualNow();
                RefreshLiveReadouts();
            };
            opts.ApplyDesktopWidget = delegate(bool enable, string style)
            {
                _cfg.EnableDesktopWidget = enable;
                if (!string.IsNullOrEmpty(style)) _cfg.DesktopWidgetStyle = style;
                _cfg.Save();
                SyncDesktopWidgetLifecycle();
                RefreshLiveReadouts();
            };
            opts.ApplyDoubleClickHide = delegate(bool enable)
            {
                _cfg.EnableDesktopDoubleClickHide = enable;
                _cfg.Save();
                if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
            };
            opts.ToggleRealDesktopIcons = delegate
            {
                if (_zenEngine != null) _zenEngine.ToggleDesktopIcons();
            };
            opts.ApplyFinalPolish = delegate
            {
                if (_cfg.TaskbarStyle == "Native") _cfg.TaskbarStyle = "SmartDynamic";
                _cfg.EnableExplorerGlass = true;
                if (_cfg.ExplorerGlassOpacity < 55 || _cfg.ExplorerGlassOpacity > 96) _cfg.ExplorerGlassOpacity = 82;
                _cfg.DockEnabled = true;
                _cfg.EnableImeHint = true;
                _cfg.EnableWindowCloseFx = true;
                _cfg.EnableWindowMinimizeFx = true;
                if (string.IsNullOrEmpty(_cfg.WindowCloseFxStyle)) _cfg.WindowCloseFxStyle = "Shatter";
                _cfg.EnableMouseClickRipple = false;
                _cfg.EnableCursorHalo = false;
                _cfg.WallpaperBootGuard = true;
                _cfg.DesktopInitialized = true;
                _cfg.Save();

                try { OsCompatEngine.ApplyDarkTitleBar(new WindowInteropHelper(this).Handle, !_pal.IsLight); } catch { }
                TaskbarEngine.ApplyStyle(_cfg.TaskbarStyle, _pal.IsLight, true);
                TaskbarEngine.SetNativeTaskbarVisible(!_cfg.HideNativeTaskbar);
                _dock.ApplyConfig(_cfg);
                SyncAllOverlayLifecycles();
                if (_cfg.AutoTrimOnHide) TaskbarEngine.TrimSelf();
                RefreshLiveReadouts();
            };
            opts.OnFinishToDesktop = delegate
            {
                RenderActivePage(false);
                HideToTray();
            };
            opts.OnFinishToStudio = delegate
            {
                RenderActivePage(false);
                if (!string.IsNullOrEmpty(_upgradeNotice))
                {
                    ShowToast(_upgradeNotice + " · 欢迎体验全新 3.0 极简界面");
                }
                else
                {
                    ShowToast(isFirstRun
                        ? "欢迎使用 HOPEdesktop 3.0！核心功能均已摆在首页最显眼位置"
                        : "全屏定制已生效 · 所有核心设置均已同步更新");
                }
            };

            _activeInitWin = new DesktopInitWindow(_pal, opts);
            _activeInitWin.Closed += delegate
            {
                _activeInitWin = null;
                if (!_cfg.DesktopInitialized)
                {
                    _cfg.DesktopInitialized = true;
                    _cfg.Save();
                }
                SyncAllOverlayLifecycles();
                if (_cfg.AutoTrimOnHide) TaskbarEngine.TrimSelf();
                RenderActivePage(false);
            };
            _activeInitWin.Show();
            try { _activeInitWin.Activate(); _activeInitWin.Focus(); } catch { }
        }

        private void ToggleDesktopWidgetVisibility()
        {
            _cfg.EnableDesktopWidget = !_cfg.EnableDesktopWidget;
            _cfg.Save();
            SyncDesktopWidgetLifecycle();
            RenderActivePage(false);
            ShowToast(_cfg.EnableDesktopWidget
                ? "已显示桌面时间与农历小组件"
                : "已隐藏桌面时间小组件（若壁纸自带时间可避免重叠）");
        }

        private void RestorePureNativeDesktop()
        {
            _cfg.EnableDesktopDoubleClickHide = false;
            _cfg.EnableExplorerGlass = false;
            _cfg.EnableWindowCloseFx = false;
            _cfg.EnableWindowMinimizeFx = false;
            _cfg.EnableDesktopWidget = false;
            _cfg.EnableImeHint = false;
            _cfg.EnableMouseClickRipple = false;
            _cfg.EnableCursorHalo = false;
            _cfg.HideNativeTaskbar = false;
            if (!TaskbarEngine.IsTranslucentTBRunning())
            {
                _cfg.TaskbarStyle = "Native";
            }
            _cfg.Save();

            DesktopZenEngine.RestoreAllSafe();
            SyncAllOverlayLifecycles();
            TaskbarEngine.RestoreNative();
            RenderActivePage(false);
            ShowToast("已一键还原系统原生桌面（图标/任务栏/窗口质感已全部复原）");
        }

        private void ApplyThemePaletteToUi()
        {
            _pal = ThemeManager.GetPalette(_cfg.ThemeId);
            if (_wallpaperView != null) _wallpaperView.UpdatePalette(_pal);
            if (_communityView != null) _communityView.UpdatePalette(_pal);
            SyncAllOverlayLifecycles();
            ApplyDwmTitleMode();
            ApplyScrollBarResources();

            _rootBorder.Background = ThemeManager.Brush(_pal.BgCanvas);
            _rootBorder.BorderBrush = ThemeManager.Brush(_pal.BorderStrong);
            _sidebarBorder.Background = ThemeManager.Brush(_pal.BgSidebar);
            _sidebarBorder.BorderBrush = ThemeManager.Brush(_pal.Border);
            _topbarBorder.Background = ThemeManager.Brush(_pal.BgSidebar);
            _topbarBorder.BorderBrush = ThemeManager.Brush(_pal.Border);
            _topbarSubtitle.Foreground = ThemeManager.Brush(_pal.TextPrimary);
            _navIndicator.Background = ThemeManager.Brush(_pal.Accent);
            _statusToast.Background = ThemeManager.Brush(_pal.BgSurface2);
            _statusToast.BorderBrush = ThemeManager.Brush(_pal.BorderGlow);
            _statusToastText.Foreground = ThemeManager.Brush(_pal.TextPrimary);

            UpdateThemeTaggedVisuals(_sidebarBorder);
            UpdateNavSelectionStyle();
            if (_btnMin != null) _btnMin.Content = VectorIcons.BuildNavIcon("minimize", 13, ThemeManager.Brush(_pal.TextSecondary));
            if (_btnClose != null) _btnClose.Content = VectorIcons.BuildNavIcon("close", 13, ThemeManager.Brush(_pal.TextSecondary));
            UpdateMaximizeButtonVisual();
            RenderActivePage(false);
        }

        private void UpdateThemeTaggedVisuals(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject ch = VisualTreeHelper.GetChild(root, i);
                FrameworkElement fe = ch as FrameworkElement;
                if (fe != null && fe.Tag is string)
                {
                    string tag = (string)fe.Tag;
                    if (tag == "brandGrad" && fe is Border)
                    {
                        ((Border)fe).Background = new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1));
                    }
                    else if (tag == "surfaceCard" && fe is Border)
                    {
                        ((Border)fe).Background = ThemeManager.Brush(_pal.BgSurface2);
                        ((Border)fe).BorderBrush = ThemeManager.Brush(_pal.Border);
                    }
                    else if (tag == "textMuted" && fe is TextBlock)
                    {
                        ((TextBlock)fe).Foreground = ThemeManager.Brush(_pal.TextMuted);
                    }
                }
                else if (ch is TextBlock && !(fe != null && fe.Parent is Border && ((Border)fe.Parent).Tag as string == "brandGrad"))
                {
                    ((TextBlock)ch).Foreground = ThemeManager.Brush(_pal.TextPrimary);
                }
                UpdateThemeTaggedVisuals(ch);
            }
        }

        private void SwitchTab(int index)
        {
            _activeTab = Math.Max(0, Math.Min(_navTitles.Length - 1, index));
            _topbarSubtitle.Text = _navTitles[_activeTab];

            TranslateTransform tt = _navIndicator.RenderTransform as TranslateTransform;
            if (tt != null)
            {
                DoubleAnimation anim = new DoubleAnimation(_activeTab * 46.0, TimeSpan.FromMilliseconds(200));
                anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                tt.BeginAnimation(TranslateTransform.YProperty, anim);
            }
            UpdateNavSelectionStyle();
            RenderActivePage(true);
        }

        private void UpdateNavSelectionStyle()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                bool active = (i == _activeTab);
                if (i < _navCardBgs.Count && _navCardBgs[i] != null)
                {
                    _navCardBgs[i].Background = active ? ThemeManager.Brush(_pal.BgActive) : Brushes.Transparent;
                }
                Border card = (i < _navCardBgs.Count) ? _navCardBgs[i] : null;
                StackPanel sp = card != null ? (card.Child as StackPanel) : null;
                if (sp != null && sp.Children.Count >= 2)
                {
                    System.Windows.Shapes.Path ico = sp.Children[0] as System.Windows.Shapes.Path;
                    TextBlock txt = sp.Children[1] as TextBlock;
                    if (ico != null) ico.Stroke = ThemeManager.Brush(active ? _pal.Brand : _pal.TextSecondary);
                    if (txt != null)
                    {
                        txt.Foreground = ThemeManager.Brush(active ? _pal.Brand : _pal.TextSecondary);
                        txt.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
                    }
                }
            }
        }

        private void RenderActivePage(bool animate)
        {
            if (_pageHost == null) return;
            _pageHost.Children.Clear();
            _ovSelfRamTxt = null;
            _ovTaskbarTxt = null;
            _ovDockTxt = null;
            _memDetailTxt = null;
            _memBarFill = null;

            UIElement page;
            if (_activeTab == 0) page = BuildOverviewPage();
            else if (_activeTab == 1) page = BuildTaskbarSculptorPage();
            else if (_activeTab == 2) page = BuildWallpaperPage();
            else if (_activeTab == 3) page = BuildFocusHubPage();
            else page = BuildSystemHubPage();

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            FrameworkElement fePage = page as FrameworkElement;
            if (fePage != null)
            {
                fePage.MaxWidth = 1140;
                fePage.HorizontalAlignment = HorizontalAlignment.Stretch;
                fePage.Margin = new Thickness(0, 0, 4, 0);
            }
            sv.Content = page;
            _pageHost.Children.Add(sv);

            if (animate)
            {
                _pageHost.Opacity = 0;
                TranslateTransform tt = _pageHost.RenderTransform as TranslateTransform;
                if (tt != null) tt.Y = 12;
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _pageHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
                if (tt != null) tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
            }
            RefreshLiveReadouts();
        }

        private void ScheduleUiRefresh(int delayMs)
        {
            DispatcherTimer dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(20, delayMs)) };
            dt.Tick += delegate
            {
                dt.Stop();
                RenderActivePage(false);
            };
            dt.Start();
        }

        private UIElement MakeAnimatedPillSwitch(bool initial, Action<bool> onChanged)
        {
            bool state = initial;
            Color offTrackCol = _pal.IsLight ? Color.FromRgb(0xCB, 0xD5, 0xE1) : Color.FromRgb(0x33, 0x41, 0x55);
            Color onTrackCol = _pal.Brand;

            Border track = new Border
            {
                Width = 46,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            SolidColorBrush trackBrush = new SolidColorBrush(state ? onTrackCol : offTrackCol);
            track.Background = trackBrush;

            Border knob = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = Brushes.White,
                BorderThickness = new Thickness(0.5),
                BorderBrush = ThemeManager.Brush(Color.FromArgb(0x28, 0x0F, 0x17, 0x2A)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            TranslateTransform knobSlide = new TranslateTransform(state ? 23.0 : 3.0, 0);
            knob.RenderTransform = knobSlide;
            track.Child = knob;

            track.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                state = !state;
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                knobSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 23.0 : 3.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(state ? onTrackCol : offTrackCol, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                if (onChanged != null) onChanged(state);
            };
            return track;
        }

        private Button MakeChipLinkButton(string text, bool highlight)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 11.5,
                FontWeight = highlight ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 5, 10, 5)
            };
            Brush bg = highlight
                ? ThemeManager.Brush(_pal.BgActive)
                : ThemeManager.Brush(_pal.BgSurface2);
            Brush fg = highlight
                ? ThemeManager.Brush(_pal.Brand)
                : ThemeManager.Brush(_pal.TextSecondary);
            Brush bdr = highlight
                ? ThemeManager.Brush(_pal.Brand2)
                : ThemeManager.Brush(_pal.Border);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderBrushProperty, bdr);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.84, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Foreground = fg;
            return btn;
        }

        private Border MakeCoreFeatureCard(string iconKey, Color iconAccent, string title, string subtitle, bool toggleInitial, Action<bool> onToggled, UIElement footerStrip)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(toggleInitial ? _pal.Brand2 : _pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(18, 16, 18, 16)
            };

            StackPanel col = new StackPanel();

            // Header row: Icon Badge + Title + Toggle Switch
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border icoWrap = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(11),
                Background = ThemeManager.Brush(Color.FromArgb(0x1C, iconAccent.R, iconAccent.G, iconAccent.B)),
                BorderBrush = ThemeManager.Brush(Color.FromArgb(0x45, iconAccent.R, iconAccent.G, iconAccent.B)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            icoWrap.Child = VectorIcons.BuildNavIcon(iconKey, 18, ThemeManager.Brush(iconAccent));
            Grid.SetColumn(icoWrap, 0);
            hdr.Children.Add(icoWrap);

            StackPanel titleCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            titleCol.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            });
            titleCol.Children.Add(new TextBlock
            {
                Text = toggleInitial ? "已开启" : "已关闭",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Brush(toggleInitial ? _pal.Success : _pal.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(titleCol, 1);
            hdr.Children.Add(titleCol);

            UIElement sw = MakeAnimatedPillSwitch(toggleInitial, onToggled);
            Grid.SetColumn(sw, 2);
            hdr.Children.Add(sw);
            col.Children.Add(hdr);

            // Clean readable description
            col.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19,
                Margin = new Thickness(0, 0, 0, 12)
            });

            if (footerStrip != null)
            {
                col.Children.Add(new Border
                {
                    Height = 1,
                    Background = ThemeManager.Brush(_pal.Border),
                    Opacity = 0.7,
                    Margin = new Thickness(0, 0, 0, 10)
                });
                col.Children.Add(footerStrip);
            }

            card.Child = col;
            return card;
        }

        private Border MakeMiniFeatureTile(string iconKey, string title, string badgeText, bool toggleInitial, Action<bool> onToggled, string linkText, Action onLinkClick)
        {
            Border tile = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(14, 12, 14, 12)
            };
            StackPanel col = new StackPanel();
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement ico = VectorIcons.BuildNavIcon(iconKey, 15, ThemeManager.Brush(toggleInitial ? _pal.Brand : _pal.TextMuted));
            ico.Margin = new Thickness(0, 0, 8, 0);
            ico.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ico, 0);
            top.Children.Add(ico);

            TextBlock t = new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(t, 1);
            top.Children.Add(t);

            UIElement sw = MakeAnimatedPillSwitch(toggleInitial, onToggled);
            Grid.SetColumn(sw, 2);
            top.Children.Add(sw);
            col.Children.Add(top);

            Grid bot = new Grid();
            bot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock sub = new TextBlock
            {
                Text = badgeText,
                FontSize = 11,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(sub, 0);
            bot.Children.Add(sub);

            if (!string.IsNullOrEmpty(linkText) && onLinkClick != null)
            {
                Button lb = MakeChipLinkButton(linkText, false);
                lb.Padding = new Thickness(8, 3, 8, 3);
                lb.Click += delegate { onLinkClick(); };
                Grid.SetColumn(lb, 1);
                bot.Children.Add(lb);
            }
            col.Children.Add(bot);
            tile.Child = col;
            return tile;
        }

        private UIElement BuildOverviewPage()
        {
            StackPanel col = new StackPanel();

            // 1. Clean Top Apple Control-Center Status Strip
            Border statusCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(18, 14, 18, 14),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid statusGrid = new Grid();
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel sLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sLeft.Children.Add(new TextBlock
            {
                Text = "核心功能一览",
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            });
            _ovSelfRamTxt = new TextBlock
            {
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                Margin = new Thickness(0, 3, 12, 0),
                TextWrapping = TextWrapping.Wrap
            };
            sLeft.Children.Add(_ovSelfRamTxt);
            Grid.SetColumn(sLeft, 0);
            statusGrid.Children.Add(sLeft);

            StackPanel sBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button bTrimNow = MakeActionButton("一键整理内存", true);
            bTrimNow.Padding = new Thickness(13, 7, 13, 7);
            bTrimNow.Margin = new Thickness(0, 0, 8, 0);
            bTrimNow.Click += delegate
            {
                bTrimNow.IsEnabled = false;
                bTrimNow.Content = "整理中...";
                Thread t = new Thread(new ThreadStart(delegate
                {
                    MemoryTrimReport rpt = TaskbarEngine.TrimGlobalMemory();
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        bTrimNow.IsEnabled = true;
                        bTrimNow.Content = "一键整理内存";
                        RefreshLiveReadouts();
                        ShowToast(string.Format("内存整理完成：释放 {0:F0} MB（总占用 {1}% → {2}%）", rpt.SavedMb, rpt.LoadBeforePct, rpt.LoadAfterPct));
                        TrackFeatureUse();
                    }));
                }));
                t.IsBackground = true;
                t.Start();
            };
            sBtns.Children.Add(bTrimNow);

            Button bGuide = MakeActionButton("全屏引导", false);
            bGuide.Padding = new Thickness(12, 7, 12, 7);
            bGuide.Margin = new Thickness(0, 0, 8, 0);
            bGuide.Click += delegate { OpenDesktopInitWizard(false); };
            sBtns.Children.Add(bGuide);

            Button bNative = MakeActionButton("还原原生", false);
            bNative.Padding = new Thickness(12, 7, 12, 7);
            bNative.Click += delegate { RestorePureNativeDesktop(); };
            sBtns.Children.Add(bNative);

            Grid.SetColumn(sBtns, 1);
            statusGrid.Children.Add(sBtns);
            statusCard.Child = statusGrid;
            col.Children.Add(statusCard);

            // 2. Most Prominent Section: 2x2 Big Core Feature Toggle Cards
            Grid coreGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            coreGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            coreGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            coreGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            coreGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            coreGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            coreGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Card 1: One-Click Hide Native Taskbar
            Grid f1 = new Grid();
            f1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string tbText = _cfg.HideNativeTaskbar
                ? "底部原生栏已隐藏 · 退出自动复原"
                : (TaskbarEngine.IsTranslucentTBRunning() ? "检测到 TranslucentTB 共存运行中" : "当前材质：" + TaskbarEngine.ApplyStyle(_cfg.TaskbarStyle, _pal.IsLight));
            f1.Children.Add(new TextBlock { Text = tbText, FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), VerticalAlignment = VerticalAlignment.Center });
            Button f1Btn = MakeChipLinkButton("切换透明材质 →", false);
            f1Btn.Click += delegate { _desktopSubTab = 0; SwitchTab(1); };
            Grid.SetColumn(f1Btn, 1);
            f1.Children.Add(f1Btn);

            Border core1 = MakeCoreFeatureCard(
                "taskbar", _pal.Brand,
                "一键隐藏原生任务栏",
                "隐藏底部 Windows 原生栏，顶部悬浮光感交互坞清爽接管（退出自动还原）。",
                _cfg.HideNativeTaskbar,
                delegate(bool v)
                {
                    _cfg.HideNativeTaskbar = v;
                    _cfg.Save();
                    TaskbarEngine.SetNativeTaskbarVisible(!v);
                    ShowToast(v ? "已隐藏底部 Windows 原生任务栏" : "已恢复显示系统原生任务栏");
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                f1);
            Grid.SetRow(core1, 0);
            Grid.SetColumn(core1, 0);
            coreGrid.Children.Add(core1);

            // Card 2: Desktop Big Clock Widget
            Grid f2 = new Grid();
            f2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (_cfg.EnableDesktopWidget)
            {
                string[] dwKeys = new string[] { "Cover", "Tilt", "Glass", "Minimal" };
                string[] dwNames = new string[] { "大字封面", "倾斜投影", "琉璃卡片", "极简细体" };
                int dwIdx = Math.Max(0, Array.IndexOf(dwKeys, _cfg.DesktopWidgetStyle ?? "Cover"));
                Button f2Style = MakeChipLinkButton("风格：" + dwNames[dwIdx] + " ↻", true);
                f2Style.HorizontalAlignment = HorizontalAlignment.Left;
                f2Style.Click += delegate
                {
                    int next = (dwIdx + 1) % dwKeys.Length;
                    _cfg.DesktopWidgetStyle = dwKeys[next];
                    _cfg.Save();
                    if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                    RenderActivePage(false);
                };
                Grid.SetColumn(f2Style, 0);
                f2.Children.Add(f2Style);

                Button f2Lock = MakeChipLinkButton(_cfg.DesktopWidgetLocked ? "解锁拖动" : "锁定位置", false);
                f2Lock.Click += delegate
                {
                    _cfg.DesktopWidgetLocked = !_cfg.DesktopWidgetLocked;
                    _cfg.Save();
                    if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                    RenderActivePage(false);
                };
                Grid.SetColumn(f2Lock, 1);
                f2.Children.Add(f2Lock);
            }
            else
            {
                f2.Children.Add(new TextBlock { Text = "壁纸自带时间时建议保持关闭，防止重影", FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), VerticalAlignment = VerticalAlignment.Center });
            }

            Border core2 = MakeCoreFeatureCard(
                "clock", _pal.Accent,
                "桌面大字时间小组件",
                "桌面底层温柔显示大字时钟、农历与音乐频谱（壁纸自带时间时可一键关闭）。",
                _cfg.EnableDesktopWidget,
                delegate(bool v)
                {
                    _cfg.EnableDesktopWidget = v;
                    _cfg.Save();
                    SyncDesktopWidgetLifecycle();
                    ShowToast(v ? "已显示桌面时间与农历小组件" : "已关闭桌面时间小组件");
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                f2);
            Grid.SetRow(core2, 0);
            Grid.SetColumn(core2, 2);
            coreGrid.Children.Add(core2);

            // Card 3: Double-Click Blank Desktop Hide Icons
            Grid f3 = new Grid();
            f3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool iconsVis = DesktopZenEngine.AreDesktopIconsVisible();
            f3.Children.Add(new TextBlock
            {
                Text = iconsVis ? "桌面图标状态：显示中" : "桌面图标状态：已隐藏",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                VerticalAlignment = VerticalAlignment.Center
            });
            Button f3ToggleNow = MakeChipLinkButton(iconsVis ? "立即隐藏桌面图标" : "立即恢复桌面图标", !iconsVis);
            f3ToggleNow.Click += delegate
            {
                if (_zenEngine != null) _zenEngine.ToggleDesktopIcons();
                TrackFeatureUse();
                ScheduleUiRefresh(120);
            };
            Grid.SetColumn(f3ToggleNow, 1);
            f3.Children.Add(f3ToggleNow);

            Border core3 = MakeCoreFeatureCard(
                "sparkles", _pal.Success,
                "双击桌面空白隐/显图标",
                "在桌面空白区双击鼠标左键即刻隐藏满屏图标，再双击即恢复（退出自动复原）。",
                _cfg.EnableDesktopDoubleClickHide,
                delegate(bool v)
                {
                    _cfg.EnableDesktopDoubleClickHide = v;
                    _cfg.Save();
                    if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
                    ShowToast(v ? "已开启双击桌面空白处隐/显图标" : "已暂停双击隐藏图标");
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                f3);
            Grid.SetRow(core3, 2);
            Grid.SetColumn(core3, 0);
            coreGrid.Children.Add(core3);

            // Card 4: Auto Start on Boot
            bool autoStartNow = IsAutoStartEnabled();
            Grid f4 = new Grid();
            f4.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f4.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            f4.Children.Add(new TextBlock
            {
                Text = autoStartNow ? "已开启开机后台静默自启" : "当前为手动启动模式",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(autoStartNow ? _pal.Success : _pal.TextMuted),
                VerticalAlignment = VerticalAlignment.Center
            });
            Button f4Sc = MakeChipLinkButton("创建桌面快捷方式", false);
            f4Sc.Click += delegate
            {
                CreateDesktopShortcut();
                ShowToast("已在桌面创建「HOPEdesktop.lnk」快捷方式！");
            };
            Grid.SetColumn(f4Sc, 1);
            f4.Children.Add(f4Sc);

            Border core4 = MakeCoreFeatureCard(
                "bolt", _pal.Brand3,
                "开机自动静默启动",
                "开机直连 EXE 静默常驻托盘，无弹窗打扰，随时保持极简光感桌面。",
                autoStartNow,
                delegate(bool v)
                {
                    SetAutoStartEnabled(v);
                    ShowToast(v ? "已开启开机自动静默启动" : "已关闭开机自启动");
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                f4);
            Grid.SetRow(core4, 2);
            Grid.SetColumn(core4, 2);
            coreGrid.Children.Add(core4);

            col.Children.Add(coreGrid);

            // 3. Second Row: 3-Column High-Frequency Feature Strip (never bury good features)
            Grid midStrip = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            midStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            midStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            midStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            midStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            midStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border m1 = MakeMiniFeatureTile(
                "image", "文件夹整窗全透明",
                "当前不透明度 " + _cfg.ExplorerGlassOpacity + "%",
                _cfg.EnableExplorerGlass,
                delegate(bool v)
                {
                    _cfg.EnableExplorerGlass = v;
                    _cfg.Save();
                    if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                "调透明度 →",
                delegate { _desktopSubTab = 0; SwitchTab(1); });
            Grid.SetColumn(m1, 0);
            midStrip.Children.Add(m1);

            Border m2 = MakeMiniFeatureTile(
                "wand", "窗口关闭碎裂特效",
                "风格：" + (_cfg.WindowCloseFxStyle == "ThanosSnap" ? "粒子风散" : (_cfg.WindowCloseFxStyle == "MacScale" ? "优雅缩隐" : "方块碎裂")),
                _cfg.EnableWindowCloseFx,
                delegate(bool v)
                {
                    _cfg.EnableWindowCloseFx = v;
                    _cfg.Save();
                    if (_windowFx != null) _windowFx.ApplyConfig(_cfg);
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                "预览特效",
                delegate { if (_windowFx != null) _windowFx.PreviewCloseEffect(_pal); });
            Grid.SetColumn(m2, 2);
            midStrip.Children.Add(m2);

            Border m3 = MakeMiniFeatureTile(
                "icons", "悬浮光感交互坞",
                "支持拖入软件 / 文件夹",
                _cfg.DockEnabled,
                delegate(bool v)
                {
                    _cfg.DockEnabled = v;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                    TrackFeatureUse();
                    ScheduleUiRefresh(175);
                },
                "管理图标 →",
                delegate { _desktopSubTab = 2; SwitchTab(1); });
            Grid.SetColumn(m3, 4);
            midStrip.Children.Add(m3);

            col.Children.Add(midStrip);

            // 4. Minimalist Bottom Scenario Preset Bar
            Border presetCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(14, 10, 14, 10)
            };
            Grid presetGrid = new Grid();
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock pLbl = new TextBlock
            {
                Text = "一键场景",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 12, 0)
            };
            Grid.SetColumn(pLbl, 0);
            presetGrid.Children.Add(pLbl);

            string[] scNames = new string[] { "极简全透（默认）", "专注沉浸", "轻盈办公", "还原纯原生" };
            string[] scKeys = new string[] { "zen", "focus", "light", "native" };
            int curSc = -1;
            if (!_cfg.EnableExplorerGlass && !_cfg.EnableWindowCloseFx && !_cfg.EnableDesktopWidget) curSc = 3;
            else if (_cfg.HideNativeTaskbar && _cfg.DockCompactIdle) curSc = 1;
            else if (_cfg.EnableExplorerGlass && _cfg.ExplorerGlassOpacity >= 88 && !_cfg.EnableDesktopWidget) curSc = 2;
            else if (_cfg.EnableExplorerGlass && _cfg.EnableDesktopWidget) curSc = 0;

            UIElement segSc = MakeSegmentedControl(scNames, curSc, delegate(int idx)
            {
                ApplyScenarioPreset(scKeys[idx]);
                TrackFeatureUse();
            });
            Grid.SetColumn(segSc, 1);
            presetGrid.Children.Add(segSc);

            presetCard.Child = presetGrid;
            col.Children.Add(presetCard);

            return col;
        }

        private UIElement BuildWallpaperPage()
        {
            if (_wallpaperView == null)
            {
                _wallpaperView = new WallpaperStudioView(_cfg, _pal,
                    delegate(string msg) { ShowToast(msg); },
                    delegate { RenderActivePage(false); },
                    delegate { TrackFeatureUse(); },
                    delegate { OpenSponsorModal("pro_4k", 0); });
            }
            _wallpaperView.UpdatePalette(_pal);
            return _wallpaperView.BuildView();
        }

        private UIElement BuildFocusHubPage()
        {
            StackPanel col = new StackPanel();
            Border segWrap = new Border { Margin = new Thickness(0, 0, 0, 14) };
            segWrap.Child = MakeSegmentedControl(
                new string[] { "开始专注", "专注周报" },
                _focusSubTab,
                delegate(int idx)
                {
                    _focusSubTab = idx;
                    RenderActivePage(false);
                });
            col.Children.Add(segWrap);
            col.Children.Add(_focusSubTab == 0 ? BuildFocusStudioPage() : BuildFocusJournalPage());
            return col;
        }

        private UIElement BuildSystemHubPage()
        {
            StackPanel col = new StackPanel();
            Border segWrap = new Border { Margin = new Thickness(0, 0, 0, 14) };
            segWrap.Child = MakeSegmentedControl(
                new string[] { "内存与常驻", "版本与更新", "交流与赞赏", "趣味百宝箱" },
                _systemSubTab,
                delegate(int idx)
                {
                    _systemSubTab = idx;
                    RenderActivePage(false);
                });
            col.Children.Add(segWrap);

            if (_systemSubTab == 0)
            {
                col.Children.Add(BuildMemoryPage());
            }
            else if (_systemSubTab == 1)
            {
                col.Children.Add(BuildUpdatePage());
            }
            else if (_systemSubTab == 2)
            {
                StackPanel spBody = new StackPanel();
                Grid spRow = new Grid();
                spRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                spRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel spInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                spInfo.Children.Add(new TextBlock { Text = "喜欢 HOPEdesktop 3.0 吗？欢迎随心投喂一个面包 ❤️", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextPrimary) });
                spInfo.Children.Add(new TextBlock { Text = "完全自愿随心，所有核心功能均可免费畅享；您的每一份鼓励都会用于持续打磨体验。", FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(spInfo, 0);
                spRow.Children.Add(spInfo);

                StackPanel spBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Button bBread = MakeActionButton("投喂面包", true);
                bBread.Margin = new Thickness(0, 0, 8, 0);
                bBread.Click += delegate { OpenSponsorModal("alipay_bread", 0); };
                spBtns.Children.Add(bBread);

                Button bPro = MakeActionButton("¥3 买断 4K 无限次", false);
                bPro.Click += delegate { OpenSponsorModal("pro_4k", 0); };
                spBtns.Children.Add(bPro);

                Grid.SetColumn(spBtns, 1);
                spRow.Children.Add(spBtns);
                spBody.Children.Add(spRow);

                col.Children.Add(MakeCard("独立开发支持与赞赏", spBody));
                col.Children.Add(BuildCommunityPage());
            }
            else
            {
                col.Children.Add(BuildTreasureBoxPage());
            }
            return col;
        }

        private void ApplyTemporaryThemeForEgg(string themeId)
        {
            _cfg.ThemeId = themeId;
            ApplyThemePaletteToUi();
            _dock.ApplyConfig(_cfg);
            ApplyTaskbarVisualNow();
        }

        private UIElement BuildTreasureBoxPage()
        {
            StackPanel col = new StackPanel();

            // 1. Main Tribute Card: PCL2 "千万别点"
            StackPanel mainBody = new StackPanel();
            mainBody.Children.Add(new TextBlock
            {
                Text = "致敬龙腾猫跃 PCL2 启动器经典「百宝箱」彩蛋——越说别点越想点？纯属无害整活娱乐，点击任意效果均可随时恢复或按 Esc 退出。",
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19,
                Margin = new Thickness(0, 0, 0, 14)
            });

            // Eye-catching Coral-Red "⚠️ 千万别点" Hero Button
            Button bDanger = new Button
            {
                Content = "⚠️  千万别点  （点击解锁 8 种 PCL2 同款整活结局）",
                Height = 48,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 0, 12)
            };
            ControlTemplate dtpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory dbd = new FrameworkElementFactory(typeof(Border));
            dbd.Name = "bd";
            dbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            dbd.SetValue(Border.BackgroundProperty, new LinearGradientBrush(Color.FromRgb(0xF4, 0x3F, 0x5E), Color.FromRgb(0xE1, 0x1D, 0x48), new Point(0, 0), new Point(1, 0)));
            dbd.SetValue(Border.BorderBrushProperty, ThemeManager.Brush(Color.FromRgb(0xFB, 0x71, 0x85)));
            dbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            FrameworkElementFactory dcp = new FrameworkElementFactory(typeof(ContentPresenter));
            dcp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            dcp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            dbd.AppendChild(dcp);
            dtpl.VisualTree = dbd;
            Trigger dhov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            dhov.Setters.Add(new Setter(Border.OpacityProperty, 0.90, "bd"));
            dtpl.Triggers.Add(dhov);
            bDanger.Template = dtpl;
            bDanger.Click += delegate
            {
                DontClickEasterEgg.TriggerNextGag(
                    this,
                    _rootBorder,
                    _pal,
                    ApplyTemporaryThemeForEgg,
                    _cfg.ThemeId,
                    ShowToast,
                    delegate { RenderActivePage(false); });
            };
            mainBody.Children.Add(bDanger);

            Grid subBar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            subBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            subBar.Children.Add(new TextBlock
            {
                Text = string.Format("累计手痒点击：{0} 次  |  图鉴已解锁：{1} / {2} 种整活效果",
                    DontClickEasterEgg.TotalClicks, DontClickEasterEgg.GetUnlockedCount(), DontClickEasterEgg.GagNames.Length),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center
            });

            StackPanel quickOps = new StackPanel { Orientation = Orientation.Horizontal };
            Button bBili = MakeChipLinkButton("直达那个 B站经典视频", true);
            bBili.Margin = new Thickness(0, 0, 8, 0);
            bBili.Click += delegate
            {
                DontClickEasterEgg.OpenBilibiliVideo();
                ShowToast("🎵 正在打开 B 站 BV1GJ411x7h7...");
            };
            quickOps.Children.Add(bBili);

            Button bResetUi = MakeChipLinkButton("一键复位界面", false);
            bResetUi.Click += delegate
            {
                DontClickEasterEgg.ResetInterfaceState(_rootBorder, ApplyTemporaryThemeForEgg, _cfg.ThemeId);
                ShowToast("已立即复位旋转角度与默认主题");
            };
            quickOps.Children.Add(bResetUi);
            Grid.SetColumn(quickOps, 1);
            subBar.Children.Add(quickOps);
            mainBody.Children.Add(subBar);

            // 8-Slot Collectible Encyclopedia Grid (2 columns x 4 rows)
            Grid gagGrid = new Grid();
            gagGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            gagGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            gagGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int rowsNeeded = (DontClickEasterEgg.GagNames.Length + 1) / 2;
            for (int r = 0; r < rowsNeeded; r++)
            {
                gagGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            for (int i = 0; i < DontClickEasterEgg.GagNames.Length; i++)
            {
                int gagIdx = i;
                bool unlocked = DontClickEasterEgg.IsUnlocked(gagIdx);
                Border slot = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    BorderBrush = ThemeManager.Brush(unlocked ? _pal.Brand2 : _pal.Border),
                    Background = ThemeManager.Brush(unlocked ? _pal.BgActive : _pal.BgSurface2),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 8),
                    Cursor = unlocked ? Cursors.Hand : Cursors.Arrow
                };
                Grid sg = new Grid();
                sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                sg.Children.Add(new TextBlock
                {
                    Text = unlocked
                        ? string.Format("#{0} {1}", gagIdx + 1, DontClickEasterEgg.GagNames[gagIdx])
                        : string.Format("#{0} ??? · 点击上方「千万别点」解锁", gagIdx + 1),
                    FontSize = 12,
                    FontWeight = unlocked ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = ThemeManager.Brush(unlocked ? _pal.TextPrimary : _pal.TextMuted),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });

                TextBlock stateLbl = new TextBlock
                {
                    Text = unlocked ? "点击重温 ↻" : "未解锁",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Brush(unlocked ? _pal.Brand : _pal.TextMuted),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                Grid.SetColumn(stateLbl, 1);
                sg.Children.Add(stateLbl);

                slot.Child = sg;
                if (unlocked)
                {
                    slot.MouseLeftButtonUp += delegate
                    {
                        DontClickEasterEgg.TriggerSpecificGag(
                            gagIdx,
                            this,
                            _rootBorder,
                            _pal,
                            ApplyTemporaryThemeForEgg,
                            _cfg.ThemeId,
                            ShowToast,
                            delegate { RenderActivePage(false); });
                    };
                }
                Grid.SetRow(slot, i / 2);
                Grid.SetColumn(slot, (i % 2 == 0) ? 0 : 2);
                gagGrid.Children.Add(slot);
            }
            mainBody.Children.Add(gagGrid);
            col.Children.Add(MakeCard("PCL2 经典百宝箱 · 千万别点", mainBody));

            // 2. Classic Daily Luck (JRRP) Card
            int jrrp = DontClickEasterEgg.ComputeDailyLuck(DateTime.Now, SecurityGuard.GetMachineCode());
            string jrrpComment = DontClickEasterEgg.GetDailyLuckComment(jrrp);
            StackPanel luckBody = new StackPanel();
            Grid luckHdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            luckHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            luckHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border scorePill = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8, 14, 8),
                Background = ThemeManager.Brush(_pal.BgActive),
                BorderBrush = ThemeManager.Brush(_pal.Brand2),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 14, 0)
            };
            scorePill.Child = new TextBlock
            {
                Text = string.Format("{0} / 100", jrrp),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.Brand)
            };
            Grid.SetColumn(scorePill, 0);
            luckHdr.Children.Add(scorePill);

            StackPanel luckTextCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            luckTextCol.Children.Add(new TextBlock
            {
                Text = string.Format("今日人品值（JRRP · {0:yyyy-MM-dd}）", DateTime.Now),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            });
            luckTextCol.Children.Add(new TextBlock
            {
                Text = jrrpComment,
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(luckTextCol, 1);
            luckHdr.Children.Add(luckTextCol);
            luckBody.Children.Add(luckHdr);

            luckBody.Children.Add(new ProgressBar
            {
                Height = 8,
                Minimum = 0,
                Maximum = 100,
                Value = jrrp,
                Foreground = ThemeManager.Brush(jrrp >= 80 ? _pal.Success : (jrrp >= 40 ? _pal.Brand : _pal.Danger)),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                BorderThickness = new Thickness(0)
            });

            col.Children.Add(MakeCard("今日人品测试（JRRP · 每天刷新一次）", luckBody));

            return col;
        }

        private UIElement BuildCommunityPage()
        {
            if (_communityView == null)
            {
                _communityView = new CommunityBoardView(_cfg, _pal,
                    delegate(string msg) { ShowToast(msg); },
                    delegate { RenderActivePage(false); });
            }
            _communityView.UpdatePalette(_pal);
            return _communityView.BuildView();
        }

        private Border BuildStatCard(string title, TextBlock valueTb, string sub)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(14, 12, 14, 12)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(valueTb);
            sp.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            b.Child = sp;
            return b;
        }

        private UIElement BuildFocusStudioPage()
        {
            StackPanel col = new StackPanel();

            // 1. Focus Lock Screen Launcher
            StackPanel launchStack = new StackPanel();

            Grid taskRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            taskRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            taskRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

            TextBox taskBox = new TextBox
            {
                Text = _cfg.FocusLastTask ?? "深度专注",
                FontSize = 12.5,
                Padding = new Thickness(10, 7, 10, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1),
                ToolTip = "填写本次要专注的事情，结束后自动记录"
            };
            taskBox.TextChanged += delegate
            {
                _cfg.FocusLastTask = taskBox.Text != null ? taskBox.Text.Trim() : "";
            };
            Grid.SetColumn(taskBox, 0);
            taskRow.Children.Add(taskBox);

            StackPanel minInputWrap = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            TextBox minsBox = new TextBox
            {
                Text = _cfg.FocusDefaultMinutes.ToString(),
                Width = 54,
                FontSize = 12.5,
                Padding = new Thickness(8, 7, 8, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            minInputWrap.Children.Add(minsBox);
            minInputWrap.Children.Add(new TextBlock { Text = " 分钟", FontSize = 12, Foreground = ThemeManager.Brush(_pal.TextSecondary), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(minInputWrap, 1);
            taskRow.Children.Add(minInputWrap);
            launchStack.Children.Add(taskRow);

            // Categories row
            WrapPanel catRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            catRow.Children.Add(new TextBlock { Text = "分类标签：", FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) });
            string[] cats = FocusManager.PresetCategories;
            for (int i = 0; i < cats.Length; i++)
            {
                string cat = cats[i];
                Button cb = MakeActionButton(cat, _cfg.FocusLastCategory == cat);
                cb.Padding = new Thickness(8, 4, 8, 4);
                cb.Margin = new Thickness(0, 0, 6, 4);
                cb.Click += delegate
                {
                    _cfg.FocusLastCategory = cat;
                    _cfg.Save();
                    RenderActivePage(false);
                };
                catRow.Children.Add(cb);
            }
            launchStack.Children.Add(catRow);

            // Duration presets + launch button
            WrapPanel actionRow = new WrapPanel();
            int[] quickDurs = new int[] { 15, 25, 45, 60 };
            for (int i = 0; i < quickDurs.Length; i++)
            {
                int qm = quickDurs[i];
                Button qb = MakeActionButton(qm + "分", _cfg.FocusDefaultMinutes == qm);
                qb.Margin = new Thickness(0, 0, 6, 6);
                qb.Click += delegate
                {
                    _cfg.FocusDefaultMinutes = qm;
                    _cfg.Save();
                    minsBox.Text = qm.ToString();
                    RenderActivePage(false);
                };
                actionRow.Children.Add(qb);
            }

            Button bStartLock = MakeActionButton("进入丝滑锁屏专注倒计时", true);
            bStartLock.Margin = new Thickness(6, 0, 8, 6);
            bStartLock.Click += delegate
            {
                int parsedMins = _cfg.FocusDefaultMinutes;
                int tmp;
                if (int.TryParse(minsBox.Text != null ? minsBox.Text.Trim() : "", out tmp) && tmp >= 1 && tmp <= 180)
                {
                    parsedMins = tmp;
                }
                _cfg.FocusDefaultMinutes = parsedMins;
                _cfg.FocusLastTask = string.IsNullOrEmpty(taskBox.Text) ? "深度专注" : taskBox.Text.Trim();
                _cfg.Save();
                OpenFocusLockScreen(parsedMins, _cfg.FocusLastTask, _cfg.FocusLastCategory);
            };
            actionRow.Children.Add(bStartLock);

            Button bToJournal = MakeActionButton("查看「专注周报」报表 →", false);
            bToJournal.Margin = new Thickness(0, 0, 0, 6);
            bToJournal.Click += delegate { _focusSubTab = 1; RenderActivePage(false); };
            actionRow.Children.Add(bToJournal);

            launchStack.Children.Add(actionRow);
            col.Children.Add(MakeCard("Apple StandBy 风格 · 沉浸锁屏专注启动台", launchStack));

            // 2. Lock-Screen Background & Appearance Customizer
            StackPanel bgStack = new StackPanel();
            WrapPanel modeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] mKeys = new string[] { "Ambient", "Image", "Video" };
            string[] mNames = new string[] { "内置动态氛围光", "自定义锁屏图片", "自定义循环视频" };
            for (int i = 0; i < mKeys.Length; i++)
            {
                string mk = mKeys[i];
                Button mb = MakeActionButton(mNames[i], _cfg.FocusBgMode == mk);
                mb.Margin = new Thickness(0, 0, 8, 4);
                mb.Click += delegate
                {
                    _cfg.FocusBgMode = mk;
                    _cfg.Save();
                    RenderActivePage(false);
                };
                modeRow.Children.Add(mb);
            }
            bgStack.Children.Add(modeRow);

            WrapPanel mediaBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button bImg = MakeActionButton("选择本地图片壁纸...", false);
            bImg.Margin = new Thickness(0, 0, 8, 4);
            bImg.Click += delegate
            {
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.webp|所有文件|*.*";
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FileName))
                {
                    _cfg.FocusBgMode = "Image";
                    _cfg.FocusBgPath = dlg.FileName;
                    _cfg.Save();
                    RenderActivePage(false);
                    ShowToast("已设置锁屏图片背景：" + System.IO.Path.GetFileName(dlg.FileName));
                }
            };
            mediaBtns.Children.Add(bImg);

            Button bVid = MakeActionButton("选择本地循环视频...", false);
            bVid.Margin = new Thickness(0, 0, 8, 4);
            bVid.Click += delegate
            {
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Filter = "视频文件|*.mp4;*.wmv;*.mov;*.avi;*.mkv|所有文件|*.*";
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FileName))
                {
                    _cfg.FocusBgMode = "Video";
                    _cfg.FocusBgPath = dlg.FileName;
                    _cfg.Save();
                    RenderActivePage(false);
                    ShowToast("已设置锁屏视频背景：" + System.IO.Path.GetFileName(dlg.FileName));
                }
            };
            mediaBtns.Children.Add(bVid);
            bgStack.Children.Add(mediaBtns);

            string mediaInfo = string.IsNullOrEmpty(_cfg.FocusBgPath)
                ? "当前媒体文件：未选择（将优雅展示动态呼吸氛围光背景）"
                : ("当前媒体文件：" + _cfg.FocusBgPath);
            bgStack.Children.Add(new TextBlock
            {
                Text = mediaInfo,
                FontSize = 11,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8)
            });

            WrapPanel ambRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] aKeys = new string[] { "MidnightDeep", "AuroraWhite", "WarmAmber" };
            string[] aNames = new string[] { "深海曜夜", "极光纯白", "暖琥珀落日" };
            for (int i = 0; i < aKeys.Length; i++)
            {
                string ak = aKeys[i];
                Button ab = MakeActionButton(aNames[i], _cfg.FocusAmbientTheme == ak);
                ab.Margin = new Thickness(0, 0, 8, 4);
                ab.Click += delegate
                {
                    _cfg.FocusAmbientTheme = ak;
                    _cfg.FocusBgMode = "Ambient";
                    _cfg.Save();
                    RenderActivePage(false);
                };
                ambRow.Children.Add(ab);
            }
            bgStack.Children.Add(ambRow);

            bgStack.Children.Add(MakeSliderRow("锁屏背景遮罩暗度（保障倒计时清晰）", 15, 85, _cfg.FocusBgDimOpacity, "%", delegate(int v)
            {
                _cfg.FocusBgDimOpacity = v;
                _cfg.Save();
            }));
            bgStack.Children.Add(MakeSliderRow("图片 / 视频背景高斯模糊程度", 0, 24, _cfg.FocusBgBlurRadius, "px", delegate(int v)
            {
                _cfg.FocusBgBlurRadius = v;
                _cfg.Save();
            }));
            bgStack.Children.Add(MakeToggleRow("视频背景静音循环播放", _cfg.FocusVideoMute, delegate(bool v)
            {
                _cfg.FocusVideoMute = v;
                _cfg.Save();
            }));
            col.Children.Add(MakeCollapsiblePclCard("锁屏界面视觉与背景自定义（支持图片 / 视频 / 氛围光）", "自由搭配个人照片或动态循环视频，3 秒无操作自动隐去控件", true, bgStack));
            return col;
        }

        private UIElement BuildFocusJournalPage()
        {
            StackPanel col = new StackPanel();
            List<FocusRecord> allRecords = FocusManager.LoadRecords();
            DateTime targetWeekDate = DateTime.Now.AddDays(_focusWeekOffset * 7);
            WeeklyFocusSummary sum = FocusManager.BuildWeeklySummary(allRecords, targetWeekDate);

            // 1. Dedicated Focus Entry & Reflection Writer Area
            StackPanel writeStack = new StackPanel();
            Grid rowTop = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            rowTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });

            TextBox jTaskBox = new TextBox
            {
                Text = _cfg.FocusLastTask ?? "深度专注",
                FontSize = 12.5,
                Padding = new Thickness(10, 7, 10, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1),
                ToolTip = "填写你专注的具体事项"
            };
            Grid.SetColumn(jTaskBox, 0);
            rowTop.Children.Add(jTaskBox);

            StackPanel durWrap = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            TextBox jMinsBox = new TextBox
            {
                Text = _cfg.FocusDefaultMinutes.ToString(),
                Width = 56,
                FontSize = 12.5,
                Padding = new Thickness(8, 7, 8, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            durWrap.Children.Add(jMinsBox);
            durWrap.Children.Add(new TextBlock { Text = " 分钟", FontSize = 12, Foreground = ThemeManager.Brush(_pal.TextSecondary), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(durWrap, 1);
            rowTop.Children.Add(durWrap);
            writeStack.Children.Add(rowTop);

            // Note / Reflection input box
            TextBox jNoteBox = new TextBox
            {
                FontSize = 12,
                Padding = new Thickness(10, 7, 10, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1),
                AcceptsReturn = false,
                Margin = new Thickness(0, 0, 0, 10),
                Tag = "note",
                ToolTip = "写下这次专注做了什么、完成了哪些进度或感想（选填）"
            };
            writeStack.Children.Add(jNoteBox);

            TextBlock noteHint = new TextBlock
            {
                Text = "心得/备注提示：例如“完成了论文第三章草稿 1500 字，效率很高”（留空也可以直接保存）",
                FontSize = 10.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Margin = new Thickness(2, -6, 0, 10)
            };
            writeStack.Children.Add(noteHint);

            WrapPanel jCatRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            jCatRow.Children.Add(new TextBlock { Text = "专注分类：", FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) });
            string[] cats = FocusManager.PresetCategories;
            for (int i = 0; i < cats.Length; i++)
            {
                string cat = cats[i];
                Button cb = MakeActionButton(cat, _cfg.FocusLastCategory == cat);
                cb.Padding = new Thickness(8, 4, 8, 4);
                cb.Margin = new Thickness(0, 0, 6, 4);
                cb.Click += delegate
                {
                    _cfg.FocusLastCategory = cat;
                    _cfg.Save();
                    RenderActivePage(false);
                };
                jCatRow.Children.Add(cb);
            }
            writeStack.Children.Add(jCatRow);

            WrapPanel jBtns = new WrapPanel();
            int[] quickDurs = new int[] { 15, 25, 45, 60 };
            for (int i = 0; i < quickDurs.Length; i++)
            {
                int qm = quickDurs[i];
                Button qb = MakeActionButton(qm + "分", false);
                qb.Margin = new Thickness(0, 0, 6, 6);
                qb.Click += delegate { jMinsBox.Text = qm.ToString(); };
                jBtns.Children.Add(qb);
            }

            Button bSaveRec = MakeActionButton("保存这条专注记录到本周汇总", true);
            bSaveRec.Margin = new Thickness(6, 0, 8, 6);
            bSaveRec.Click += delegate
            {
                int mins = _cfg.FocusDefaultMinutes;
                int tmp;
                if (int.TryParse(jMinsBox.Text != null ? jMinsBox.Text.Trim() : "", out tmp) && tmp >= 1 && tmp <= 600)
                {
                    mins = tmp;
                }
                string tname = (jTaskBox.Text != null && jTaskBox.Text.Trim().Length > 0) ? jTaskBox.Text.Trim() : "深度专注";
                string noteText = (jNoteBox.Text != null && jNoteBox.Text.Trim().Length > 0) ? jNoteBox.Text.Trim() : "手动记录";

                FocusRecord rec = new FocusRecord
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TaskName = tname,
                    Category = _cfg.FocusLastCategory ?? "深度工作",
                    StartTimeIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                    DurationSeconds = mins * 60,
                    DurationMinutes = mins,
                    Completed = true,
                    Note = noteText
                };
                _cfg.FocusLastTask = tname;
                _cfg.Save();
                FocusManager.AddRecord(rec);
                _focusWeekOffset = 0;
                RenderActivePage(false);
                ShowToast(string.Format("已写入专注账本：「{0}」{1} 分钟", tname, mins));
            };
            jBtns.Children.Add(bSaveRec);

            Button bLaunchTimer = MakeActionButton("去锁屏倒计时 →", false);
            bLaunchTimer.Margin = new Thickness(0, 0, 0, 6);
            bLaunchTimer.Click += delegate { OpenFocusLockScreen(null, jTaskBox.Text, _cfg.FocusLastCategory); };
            jBtns.Children.Add(bLaunchTimer);
            writeStack.Children.Add(jBtns);

            col.Children.Add(MakeCard("记一条专注事项 · 支持事项标题、时长、分类与复盘心得", writeStack));

            // 2. Weekly Summary Report & 7-Day Bar Chart
            StackPanel weekStack = new StackPanel();
            Grid weekNav = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            StackPanel leftNav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            Button bPrevW = MakeActionButton("◀ 上周", false);
            bPrevW.Click += delegate { _focusWeekOffset--; RenderActivePage(false); };
            leftNav.Children.Add(bPrevW);

            Button bThisW = MakeActionButton("本周 (" + sum.WeekRangeLabel + ")", _focusWeekOffset == 0);
            bThisW.Margin = new Thickness(8, 0, 8, 0);
            bThisW.Click += delegate { _focusWeekOffset = 0; RenderActivePage(false); };
            leftNav.Children.Add(bThisW);

            Button bNextW = MakeActionButton("下周 ▶", false);
            bNextW.IsEnabled = (_focusWeekOffset < 0);
            bNextW.Click += delegate { if (_focusWeekOffset < 0) _focusWeekOffset++; RenderActivePage(false); };
            leftNav.Children.Add(bNextW);
            weekNav.Children.Add(leftNav);

            Button bCopySum = MakeActionButton("复制本周总结报告", false);
            bCopySum.HorizontalAlignment = HorizontalAlignment.Right;
            bCopySum.Click += delegate
            {
                try
                {
                    Clipboard.SetText(sum.NarrativeSummary);
                    ShowToast("已复制本周专注总结到剪贴板！");
                }
                catch { }
            };
            weekNav.Children.Add(bCopySum);
            weekStack.Children.Add(weekNav);

            // 4 KPI tiles
            Grid kpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            for (int c = 0; c < 4; c++) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition());

            kpiGrid.Children.Add(MakeWeeklyKpiBox("本周总专注时长", sum.FormattedTotal, _pal.Brand, 0));
            kpiGrid.Children.Add(MakeWeeklyKpiBox("累计专注次数", sum.SessionCount + " 次", _pal.Accent, 1));
            kpiGrid.Children.Add(MakeWeeklyKpiBox("本周活跃天数", sum.ActiveDays + " / 7 天", _pal.Success, 2));
            kpiGrid.Children.Add(MakeWeeklyKpiBox("最长单次记录", sum.LongestSessionMinutes + " 分钟", _pal.Brand2, 3));
            weekStack.Children.Add(kpiGrid);

            // 7-Day Bar Chart (Mon - Sun)
            Border chartBox = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Padding = new Thickness(14, 12, 14, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid chartGrid = new Grid();
            for (int d = 0; d < 7; d++) chartGrid.ColumnDefinitions.Add(new ColumnDefinition());
            int maxDaily = 30;
            for (int d = 0; d < 7; d++)
            {
                if (sum.DailyMinutes[d] > maxDaily) maxDaily = sum.DailyMinutes[d];
            }
            string[] dayNames = new string[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
            DateTime todayDate = DateTime.Now.Date;
            for (int d = 0; d < 7; d++)
            {
                int mins = sum.DailyMinutes[d];
                bool isToday = (_focusWeekOffset == 0 && sum.WeekStart.AddDays(d).Date == todayDate);

                StackPanel dayCol = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
                dayCol.Children.Add(new TextBlock
                {
                    Text = mins > 0 ? (mins + "m") : "0",
                    FontSize = 10,
                    Foreground = ThemeManager.Brush(mins > 0 ? _pal.TextPrimary : _pal.TextMuted),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                });

                double barH = mins > 0 ? Math.Max(10.0, Math.Min(78.0, (mins / (double)maxDaily) * 78.0)) : 4.0;
                Border bar = new Border
                {
                    Width = 22,
                    Height = barH,
                    CornerRadius = new CornerRadius(6, 6, 3, 3),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Background = mins > 0
                        ? (Brush)new LinearGradientBrush(_pal.Brand3, _pal.Brand, new Point(0, 0), new Point(0, 1))
                        : ThemeManager.Brush(_pal.BorderStrong)
                };
                dayCol.Children.Add(bar);

                dayCol.Children.Add(new TextBlock
                {
                    Text = dayNames[d],
                    FontSize = 11,
                    FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = ThemeManager.Brush(isToday ? _pal.Brand : _pal.TextSecondary),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 5, 0, 0)
                });

                Border trackHolder = new Border { Height = 118, VerticalAlignment = VerticalAlignment.Bottom };
                trackHolder.Child = dayCol;
                Grid.SetColumn(trackHolder, d);
                chartGrid.Children.Add(trackHolder);
            }
            chartBox.Child = chartGrid;
            weekStack.Children.Add(chartBox);

            // Category Distribution Bars
            if (sum.TopCategories.Count > 0)
            {
                StackPanel catList = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                for (int i = 0; i < sum.TopCategories.Count; i++)
                {
                    CategoryStat cs = sum.TopCategories[i];
                    Grid cr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    cr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
                    cr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    cr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

                    TextBlock cName = new TextBlock { Text = cs.Category, FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextPrimary), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(cName, 0);
                    cr.Children.Add(cName);

                    Border cTrack = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = ThemeManager.Brush(_pal.BgSurface2), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
                    Grid barProp = new Grid();
                    double ratio = Math.Max(0.03, Math.Min(1.0, cs.SharePct / 100.0));
                    barProp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
                    barProp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - ratio), GridUnitType.Star) });
                    Border barFill = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = ThemeManager.Brush(_pal.Brand) };
                    Grid.SetColumn(barFill, 0);
                    barProp.Children.Add(barFill);
                    cTrack.Child = barProp;
                    Grid.SetColumn(cTrack, 1);
                    cr.Children.Add(cTrack);

                    TextBlock cStat = new TextBlock { Text = string.Format("{0} 分钟 ({1:F0}%)", cs.TotalMinutes, cs.SharePct), FontSize = 11, Foreground = ThemeManager.Brush(_pal.TextMuted), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(cStat, 2);
                    cr.Children.Add(cStat);

                    catList.Children.Add(cr);
                }
                weekStack.Children.Add(catList);
            }

            // Narrative Weekly Summary Banner
            Border sumBanner = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                Background = ThemeManager.Brush(_pal.BgActive),
                Padding = new Thickness(12, 10, 12, 10)
            };
            sumBanner.Child = new TextBlock
            {
                Text = sum.NarrativeSummary,
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap
            };
            weekStack.Children.Add(sumBanner);
            col.Children.Add(MakeCard("2. 每周专注总览与 7 天投入报表", weekStack));

            // 4. Focus Session History Log
            List<FocusRecord> showRecords = sum.WeekRecords.Count > 0 ? sum.WeekRecords : allRecords;
            StackPanel logStack = new StackPanel();
            if (showRecords.Count == 0)
            {
                logStack.Children.Add(new TextBlock
                {
                    Text = "暂无专注记录，点击上方「进入锁屏专注倒计时」开始第一次专注吧。",
                    FontSize = 12,
                    Foreground = ThemeManager.Brush(_pal.TextMuted)
                });
            }
            else
            {
                int limit = Math.Min(15, showRecords.Count);
                for (int i = 0; i < limit; i++)
                {
                    FocusRecord rec = showRecords[i];
                    Border rCard = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        BorderThickness = new Thickness(1),
                        BorderBrush = ThemeManager.Brush(_pal.Border),
                        Background = ThemeManager.Brush(_pal.BgSurface2),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 0, 7)
                    };
                    Grid rg = new Grid();
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel info = new StackPanel();
                    StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal };
                    titleRow.Children.Add(new TextBlock { Text = rec.TaskName, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextPrimary) });
                    Border tagB = new Border { CornerRadius = new CornerRadius(6), Background = ThemeManager.Brush(_pal.BgActive), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0) };
                    tagB.Child = new TextBlock { Text = rec.Category, FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.Brand) };
                    titleRow.Children.Add(tagB);
                    info.Children.Add(titleRow);

                    string notePart = string.IsNullOrEmpty(rec.Note) ? (rec.Completed ? "完整达成 ✓" : "") : rec.Note;
                    string stampSub = string.Format("{0}  ·  {1} 分钟{2}", rec.StartTimeIso, rec.DurationMinutes, string.IsNullOrEmpty(notePart) ? "" : ("  ·  " + notePart));
                    info.Children.Add(new TextBlock { Text = stampSub, FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 3, 0, 0) });
                    Grid.SetColumn(info, 0);
                    rg.Children.Add(info);

                    Button bDel = MakeActionButton("删除", false);
                    bDel.Padding = new Thickness(8, 4, 8, 4);
                    bDel.VerticalAlignment = VerticalAlignment.Center;
                    string recId = rec.Id;
                    bDel.Click += delegate
                    {
                        FocusManager.DeleteRecord(recId);
                        RenderActivePage(false);
                    };
                    Grid.SetColumn(bDel, 1);
                    rg.Children.Add(bDel);

                    rCard.Child = rg;
                    logStack.Children.Add(rCard);
                }
            }
            col.Children.Add(MakeCard("3. 专注事项记录明细（自动保存与归档）", logStack));
            return col;
        }

        private Border MakeWeeklyKpiBox(string title, string val, Color accentCol, int colIdx)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(colIdx == 0 ? 0 : 4, 0, colIdx == 3 ? 0 : 4, 0)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(new TextBlock { Text = val, FontSize = 15.5, FontWeight = FontWeights.Bold, Foreground = ThemeManager.Brush(accentCol), TextTrimming = TextTrimming.CharacterEllipsis });
            b.Child = sp;
            Grid.SetColumn(b, colIdx);
            return b;
        }

        private void ApplyScenarioPreset(string presetKey)
        {
            if (presetKey == "native")
            {
                RestorePureNativeDesktop();
                return;
            }
            if (presetKey == "zen")
            {
                _cfg.EnableExplorerGlass = true;
                _cfg.ExplorerGlassOpacity = 82;
                _cfg.EnableDesktopDoubleClickHide = true;
                _cfg.EnableDesktopWidget = true;
                _cfg.DesktopWidgetStyle = "Cover";
                _cfg.EnableWindowCloseFx = true;
                _cfg.WindowCloseFxStyle = "Shatter";
                _cfg.EnableWindowMinimizeFx = true;
                _cfg.EnableImeHint = true;
                _cfg.DockEnabled = true;
                _cfg.HideNativeTaskbar = false;
                _cfg.DockCompactIdle = false;
            }
            else if (presetKey == "focus")
            {
                _cfg.EnableExplorerGlass = true;
                _cfg.ExplorerGlassOpacity = 86;
                _cfg.EnableDesktopDoubleClickHide = true;
                _cfg.EnableDesktopWidget = false;
                _cfg.EnableWindowCloseFx = true;
                _cfg.WindowCloseFxStyle = "MacScale";
                _cfg.EnableWindowMinimizeFx = true;
                _cfg.EnableImeHint = true;
                _cfg.DockEnabled = true;
                _cfg.HideNativeTaskbar = true;
                _cfg.DockCompactIdle = true;
            }
            else // light
            {
                _cfg.EnableExplorerGlass = true;
                _cfg.ExplorerGlassOpacity = 90;
                _cfg.EnableDesktopDoubleClickHide = true;
                _cfg.EnableDesktopWidget = false;
                _cfg.EnableWindowCloseFx = true;
                _cfg.WindowCloseFxStyle = "MacScale";
                _cfg.EnableWindowMinimizeFx = true;
                _cfg.EnableImeHint = true;
                _cfg.DockEnabled = true;
                _cfg.HideNativeTaskbar = false;
                _cfg.DockCompactIdle = false;
            }

            _cfg.EnableMouseClickRipple = false;
            _cfg.EnableCursorHalo = false;
            _cfg.Save();

            TaskbarEngine.SetNativeTaskbarVisible(!_cfg.HideNativeTaskbar);
            SyncAllOverlayLifecycles();
            _dock.ApplyConfig(_cfg);
            RenderActivePage(false);

            string msg = presetKey == "zen" ? "已一键切换为「极简全透」桌面方案"
                : (presetKey == "focus" ? "已一键切换为「专注沉浸」方案（已自动隐藏原生任务栏与桌面时钟）"
                : "已一键切换为「轻盈办公」温和半透方案");
            ShowToast(msg);
        }

        private UIElement BuildActionFooterRow(UIElement leftBtn, UIElement rightBtn)
        {
            Grid g = new Grid { Margin = new Thickness(12, 8, 12, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (leftBtn != null) { Grid.SetColumn(leftBtn, 0); g.Children.Add(leftBtn); }
            if (rightBtn != null) { Grid.SetColumn(rightBtn, 2); g.Children.Add(rightBtn); }
            return g;
        }

        private UIElement BuildTaskbarSculptorPage()
        {
            StackPanel col = new StackPanel();
            if (_desktopSubTab < 0 || _desktopSubTab > 3) _desktopSubTab = 0;

            // Clean 4-Section Sub-Navigation
            Border subNavWrap = new Border { Margin = new Thickness(0, 0, 0, 14) };
            subNavWrap.Child = MakeSegmentedControl(
                new string[] { "视觉与任务栏", "悬浮交互坞", "固定图标", "动效与音乐" },
                _desktopSubTab,
                delegate(int idx)
                {
                    _desktopSubTab = idx;
                    RenderActivePage(false);
                });
            col.Children.Add(subNavWrap);

            if (_desktopSubTab == 0)
            {
                // 1. Taskbar optical style + Hide Native Taskbar
                List<UIElement> tbRows = new List<UIElement>();
                string[] styleKeys = new string[] { "SmartDynamic", "Clear", "LiquidGlass", "ObsidianTint", "Native" };
                string[] styleNames = new string[] { "智能动态", "极清全透", "液态玻璃", "曜紫磨砂", "系统原生" };
                int curStyleIdx = Array.IndexOf(styleKeys, _cfg.TaskbarStyle ?? "SmartDynamic");
                if (curStyleIdx < 0) curStyleIdx = 0;

                Border tbPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                StackPanel tbSt = new StackPanel();
                tbSt.Children.Add(new TextBlock { Text = "系统任务栏光学材质（自动兼容 TranslucentTB）", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 7) });
                tbSt.Children.Add(MakeSegmentedControl(styleNames, curStyleIdx, delegate(int idx)
                {
                    _cfg.TaskbarStyle = styleKeys[idx];
                    _cfg.Save();
                    ApplyTaskbarVisualNow();
                    TrackFeatureUse();
                    RenderActivePage(false);
                }));
                tbPad.Child = tbSt;
                tbRows.Add(tbPad);

                tbRows.Add(MakeToggleRow("一键隐藏底部 Windows 原生任务栏", "隐藏系统原生栏，由顶部光感交互坞清爽接管（退出自动还原）", _cfg.HideNativeTaskbar, delegate(bool v)
                {
                    _cfg.HideNativeTaskbar = v;
                    _cfg.Save();
                    TaskbarEngine.SetNativeTaskbarVisible(!v);
                    RefreshLiveReadouts();
                }));
                col.Children.Add(MakeGroupedSettingsCard("系统原生任务栏", "控制底部系统栏显隐与动态通透光学材质", tbRows));

                // 2. Explorer Glass & Double-Click Desktop Icons
                List<UIElement> winRows = new List<UIElement>();
                winRows.Add(MakeToggleRow("文件管理器与系统设置整窗全透明", "打开文件夹毫秒级同步生效 · 侧栏/列表/预览区全透 · 零 DLL 注入", _cfg.EnableExplorerGlass, delegate(bool v)
                {
                    _cfg.EnableExplorerGlass = v;
                    _cfg.Save();
                    if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
                    RenderActivePage(false);
                }));
                if (_cfg.EnableExplorerGlass)
                {
                    winRows.Add(MakeSliderRow("整窗不透明度（越小越透明）", 55, 96, _cfg.ExplorerGlassOpacity, "%", delegate(int val)
                    {
                        _cfg.ExplorerGlassOpacity = val;
                        _cfg.Save();
                        if (_zenEngine != null) _zenEngine.RefreshExplorerGlassNow(_cfg, _pal);
                    }));
                }
                winRows.Add(MakeToggleRow("双击桌面空白处隐/显图标", "双击文件照常打开；退出软件自动恢复全部图标绝不丢失", _cfg.EnableDesktopDoubleClickHide, delegate(bool v)
                {
                    _cfg.EnableDesktopDoubleClickHide = v;
                    _cfg.Save();
                    if (_zenEngine != null) _zenEngine.ApplyConfig(_cfg, _pal);
                }));
                bool iconsVis = DesktopZenEngine.AreDesktopIconsVisible();
                Button bTogIconsNow = MakeActionButton(iconsVis ? "立即隐藏桌面图标" : "立即恢复显示桌面图标", false);
                bTogIconsNow.Click += delegate
                {
                    if (_zenEngine != null) _zenEngine.ToggleDesktopIcons();
                    RenderActivePage(false);
                };
                winRows.Add(BuildActionFooterRow(bTogIconsNow, null));
                col.Children.Add(MakeGroupedSettingsCard("窗口透视与纯净桌面", "管理文件管理器透明质感与桌面图标显隐", winRows));

                // 3. Desktop Big Clock Widget
                List<UIElement> widgetRows = new List<UIElement>();
                widgetRows.Add(MakeToggleRow("显示桌面时间、农历与音频频谱小组件", "若动态壁纸已自带时间，关闭此项即可完美避免画面重叠", _cfg.EnableDesktopWidget, delegate(bool v)
                {
                    _cfg.EnableDesktopWidget = v;
                    _cfg.Save();
                    SyncDesktopWidgetLifecycle();
                    RenderActivePage(false);
                }));

                if (_cfg.EnableDesktopWidget)
                {
                    string[] dwKeys = new string[] { "Cover", "Tilt", "Glass", "Minimal" };
                    string[] dwNames = new string[] { "大字封面", "倾斜投影", "琉璃卡片", "极简细体" };
                    int dwIdx = Math.Max(0, Array.IndexOf(dwKeys, _cfg.DesktopWidgetStyle ?? "Cover"));
                    Border styleRowPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                    StackPanel styleStack = new StackPanel();
                    styleStack.Children.Add(new TextBlock { Text = "桌面时钟排版风格", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 7) });
                    styleStack.Children.Add(MakeSegmentedControl(dwNames, dwIdx, delegate(int idx)
                    {
                        _cfg.DesktopWidgetStyle = dwKeys[idx];
                        _cfg.Save();
                        if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                        RenderActivePage(false);
                    }));
                    styleRowPad.Child = styleStack;
                    widgetRows.Add(styleRowPad);

                    widgetRows.Add(MakeToggleRow("下方显示 CPU 与物理内存胶囊", "低开销差值采样，不影响日常流畅度", _cfg.DesktopWidgetShowStats, delegate(bool v)
                    {
                        _cfg.DesktopWidgetShowStats = v;
                        _cfg.Save();
                        if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                    }));
                    widgetRows.Add(MakeToggleRow("下方显示音乐音频律动频谱条", "无音乐播放 2 秒后自动降频休眠省电", _cfg.DesktopWidgetShowAudio, delegate(bool v)
                    {
                        _cfg.DesktopWidgetShowAudio = v;
                        _cfg.Save();
                        if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                    }));

                    Button bLockWidget = MakeActionButton(_cfg.DesktopWidgetLocked ? "解锁拖动小组件位置" : "锁定位置并恢复鼠标穿透", !_cfg.DesktopWidgetLocked);
                    bLockWidget.Click += delegate
                    {
                        _cfg.DesktopWidgetLocked = !_cfg.DesktopWidgetLocked;
                        _cfg.Save();
                        if (_desktopWidget != null) _desktopWidget.ApplyConfig(_cfg, _pal);
                        RenderActivePage(false);
                        ShowToast(_cfg.DesktopWidgetLocked ? "已锁定鼠标穿透，绝不遮挡操作" : "已解锁！请到桌面按住时钟拖动摆放");
                    };
                    Button bResetW = MakeActionButton("重置回居中", false);
                    bResetW.Click += delegate
                    {
                        if (_desktopWidget != null) _desktopWidget.ResetPosition();
                        ShowToast("桌面小组件已恢复默认居中坐标");
                    };
                    widgetRows.Add(BuildActionFooterRow(bLockWidget, bResetW));
                }
                col.Children.Add(MakeGroupedSettingsCard("桌面时间与频谱小组件", "支持自由显隐，适应各类静态与动态壁纸", widgetRows));
            }
            else if (_desktopSubTab == 1)
            {
                List<UIElement> dockStyleRows = new List<UIElement>();
                string[] vsKeys = new string[] { "VisionGlass", "DynamicObsidian", "CrystalMinimal" };
                string[] vsLabels = new string[] { "VisionOS 晶透（推荐）", "灵动岛曜黑", "极简薄雾" };
                int vsIdx = Math.Max(0, Array.IndexOf(vsKeys, _cfg.DockVisualStyle ?? "VisionGlass"));
                Border vsPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                StackPanel vsSt = new StackPanel();
                vsSt.Children.Add(new TextBlock { Text = "悬浮交互坞光学质感", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 7) });
                vsSt.Children.Add(MakeSegmentedControl(vsLabels, vsIdx, delegate(int idx)
                {
                    _cfg.DockVisualStyle = vsKeys[idx];
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                    RenderActivePage(false);
                }));
                vsPad.Child = vsSt;
                dockStyleRows.Add(vsPad);

                string[] pKeys = new string[] { "TopCenter", "BottomCenter", "BottomLeft" };
                string[] pLabels = new string[] { "顶部居中（推荐）", "底部居中", "左下角对齐" };
                int posIdx = _cfg.UseCustomPosition ? -1 : Array.IndexOf(pKeys, _cfg.DockPosition ?? "TopCenter");
                Border posPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                StackPanel posSt = new StackPanel();
                posSt.Children.Add(new TextBlock { Text = "默认停靠坐标（也可直接按住悬浮栏任意空白处拖动）", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 7) });
                posSt.Children.Add(MakeSegmentedControl(pLabels, posIdx, delegate(int idx)
                {
                    _cfg.DockPosition = pKeys[idx];
                    _cfg.DockEdgeMode = "Float";
                    _cfg.UseCustomPosition = false;
                    _cfg.CustomX = -1;
                    _cfg.CustomY = -1;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                    RenderActivePage(false);
                }));
                posPad.Child = posSt;
                dockStyleRows.Add(posPad);

                dockStyleRows.Add(MakeSliderRow("胶囊圆角半径", 4, 26, _cfg.DockCornerRadius, "px", delegate(int val)
                {
                    _cfg.DockCornerRadius = val;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                }));
                dockStyleRows.Add(MakeSliderRow("交互坞高度", 36, 54, _cfg.DockHeight, "px", delegate(int val)
                {
                    _cfg.DockHeight = val;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                }));
                dockStyleRows.Add(MakeSliderRow("光标边缘高光强度", 0, 100, _cfg.SpecularIntensity, "%", delegate(int val)
                {
                    _cfg.SpecularIntensity = val;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                }));

                Button bResetDockPos = MakeActionButton("重置悬浮栏回顶部居中", false);
                bResetDockPos.Click += delegate
                {
                    _cfg.UseCustomPosition = false;
                    _cfg.DockEdgeMode = "Float";
                    _cfg.DockPosition = "TopCenter";
                    _cfg.CustomX = -1;
                    _cfg.CustomY = -1;
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                    RenderActivePage(false);
                    ShowToast("已重置悬浮栏回到顶部居中默认位置");
                };
                dockStyleRows.Add(BuildActionFooterRow(bResetDockPos, null));
                col.Children.Add(MakeGroupedSettingsCard("悬浮任务栏几何与材质", "拖入桌面快捷方式(.lnk) / 软件 / 文件夹进悬浮栏即可收纳并自动拉长", dockStyleRows));

                List<UIElement> dockBehRows = new List<UIElement>();
                dockBehRows.Add(MakeToggleRow("启用独立悬浮光感交互坞", "支持左键拖拽、右键管理单个快捷方式位置与移出", _cfg.DockEnabled, delegate(bool v) { _cfg.DockEnabled = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("灵动岛紧凑折叠模式", "平时仅留歌词与时间胶囊，光标移入丝滑展开图标", _cfg.DockCompactIdle, delegate(bool v) { _cfg.DockCompactIdle = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("锁定当前悬浮栏位置", "防止在高频操作时误触拖偏位置", _cfg.LockPosition, delegate(bool v) { _cfg.LockPosition = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("高斯波浪级联放大动效", "光标滑过图标时联动邻近图标呈液态涟漪放大", _cfg.MagneticHover, delegate(bool v) { _cfg.MagneticHover = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("边缘自动隐藏", "指针离开靠边停靠区时自动滑出屏幕", _cfg.AutoHideDock, delegate(bool v) { _cfg.AutoHideDock = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("显示时间与沉浸锁屏专注入口", "点击时间胶囊一键进入番茄钟专注锁屏", _cfg.ShowClockPill, delegate(bool v) { _cfg.ShowClockPill = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                dockBehRows.Add(MakeToggleRow("显示实时物理内存弧形仪表盘", "点击仪表盘即可一键整理全机冗余内存", _cfg.ShowMemoryPill, delegate(bool v) { _cfg.ShowMemoryPill = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                col.Children.Add(MakeGroupedSettingsCard("显示模块与手感开关", "全部支持实时热更新，所见即所得", dockBehRows));
            }
            else if (_desktopSubTab == 2)
            {
                col.Children.Add(BuildIconsDockPage());
            }
            else
            {
                List<UIElement> fxRows = new List<UIElement>();
                fxRows.Add(MakeToggleRow("启用窗口关闭碎裂 / 消散特效", "采用进程外快照动效，零注入且自动跳过全屏游戏", _cfg.EnableWindowCloseFx, delegate(bool v)
                {
                    _cfg.EnableWindowCloseFx = v;
                    _cfg.Save();
                    if (_windowFx != null) _windowFx.ApplyConfig(_cfg);
                    RenderActivePage(false);
                }));

                if (_cfg.EnableWindowCloseFx)
                {
                    string[] wfxKeys = new string[] { "Shatter", "ThanosSnap", "MacScale" };
                    string[] wfxNames = new string[] { "方块碎裂（默认）", "粒子风散", "优雅缩隐" };
                    int wfxIdx = Math.Max(0, Array.IndexOf(wfxKeys, _cfg.WindowCloseFxStyle ?? "Shatter"));
                    Border wfxPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                    StackPanel wfxSt = new StackPanel();
                    wfxSt.Children.Add(new TextBlock { Text = "窗口关闭动画风格", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 7) });
                    wfxSt.Children.Add(MakeSegmentedControl(wfxNames, wfxIdx, delegate(int idx)
                    {
                        _cfg.WindowCloseFxStyle = wfxKeys[idx];
                        _cfg.Save();
                        if (_windowFx != null) _windowFx.ApplyConfig(_cfg);
                        RenderActivePage(false);
                    }));
                    wfxPad.Child = wfxSt;
                    fxRows.Add(wfxPad);

                    Button bPrevWfx = MakeActionButton("立即预览关闭特效", false);
                    bPrevWfx.Click += delegate
                    {
                        if (_windowFx != null) _windowFx.PreviewCloseEffect(_pal);
                    };
                    fxRows.Add(BuildActionFooterRow(bPrevWfx, null));
                }

                fxRows.Add(MakeToggleRow("启用窗口最小化流光吸入任务栏", "最小化常规窗口时滑落收进底部任务栏", _cfg.EnableWindowMinimizeFx, delegate(bool v)
                {
                    _cfg.EnableWindowMinimizeFx = v;
                    _cfg.Save();
                    if (_windowFx != null) _windowFx.ApplyConfig(_cfg);
                }));
                col.Children.Add(MakeGroupedSettingsCard("窗口物理与消散动效", "赋予系统窗口细腻的高帧率关闭与最小化反馈", fxRows));

                List<UIElement> inputRows = new List<UIElement>();
                inputRows.Add(MakeToggleRow("光标输入法切换轻量浮标提示", "切换 中 / EN / CAPS 时在光标旁轻柔浮现，零键盘钩子", _cfg.EnableImeHint, delegate(bool v)
                {
                    _cfg.EnableImeHint = v;
                    _cfg.Save();
                    SyncImeOverlayLifecycle();
                }));
                col.Children.Add(MakeGroupedSettingsCard("输入法智能感知", "非侵入式前景状态比对，不干扰游戏与全屏应用", inputRows));

                List<UIElement> musicRows = new List<UIElement>();
                musicRows.Add(MakeToggleRow("任务栏左侧实时歌词与播放控制胶囊", "自动同步网易云 / QQ音乐 / Spotify / 网页媒体信息与 LRC 歌词", _cfg.ShowLyricsPill, delegate(bool v) { _cfg.ShowLyricsPill = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));
                musicRows.Add(MakeToggleRow("CoreAudio 音乐实时波纹与节拍扩散光环", "根据系统实际播放声压驱动双层流畅正弦波", _cfg.EnableMusicRipple, delegate(bool v) { _cfg.EnableMusicRipple = v; _cfg.Save(); _dock.ApplyConfig(_cfg); }));

                Button bPickMusic = MakeActionButton("检索本机音乐软件并选择默认播放器", true);
                bPickMusic.Click += delegate { _dock.PromptMusicAppPicker(); };
                Button bClearDefault = null;
                if (!string.IsNullOrEmpty(_cfg.PreferredMusicAppName))
                {
                    bClearDefault = MakeActionButton("清除默认（" + _cfg.PreferredMusicAppName + "）", false);
                    bClearDefault.Click += delegate
                    {
                        _cfg.PreferredMusicAppPath = "";
                        _cfg.PreferredMusicAppName = "";
                        _cfg.Save();
                        RenderActivePage(false);
                        ShowToast("已清除默认播放器记忆，下次点击将重新询问");
                    };
                }
                musicRows.Add(BuildActionFooterRow(bPickMusic, bClearDefault));
                col.Children.Add(MakeGroupedSettingsCard("左侧实时歌词与音频律动", "无声时自动保持极低占用，有音乐时柔和灵动响应", musicRows));

                // Experimental mouse ripples collapsed cleanly
                List<UIElement> mouseRows = new List<UIElement>();
                mouseRows.Add(MakeToggleRow("实验性：全局鼠标点击光感波纹", "默认关闭以保持原装鼠标手感；开启后左/右键产生涟漪", _cfg.EnableMouseClickRipple, delegate(bool v)
                {
                    _cfg.EnableMouseClickRipple = v;
                    _cfg.Save();
                    SyncMouseFxLifecycle();
                    RenderActivePage(false);
                }));
                mouseRows.Add(MakeToggleRow("实验性：光标柔光跟随光环", "移动时轻微跟随，静止 1 秒自动淡隐", _cfg.EnableCursorHalo, delegate(bool v)
                {
                    _cfg.EnableCursorHalo = v;
                    _cfg.Save();
                    SyncMouseFxLifecycle();
                }));
                StackPanel mWrap = new StackPanel();
                for (int mi = 0; mi < mouseRows.Count; mi++) mWrap.Children.Add(mouseRows[mi]);
                if (_cfg.EnableMouseClickRipple)
                {
                    string[] mpKeys = new string[] { "AuroraGlass", "ApplePure", "SakuraGlow" };
                    string[] mpLabels = new string[] { "液态极光", "Apple 蓝调", "樱粉暖金" };
                    int mpIdx = Math.Max(0, Array.IndexOf(mpKeys, _cfg.MouseEffectPreset ?? "AuroraGlass"));
                    Border mpPad = new Border { Padding = new Thickness(12, 8, 12, 8) };
                    mpPad.Child = MakeSegmentedControl(mpLabels, mpIdx, delegate(int idx)
                    {
                        _cfg.MouseEffectPreset = mpKeys[idx];
                        _cfg.Save();
                        if (_mouseFx != null) _mouseFx.ApplyConfig(_cfg, _pal);
                        RenderActivePage(false);
                    });
                    mWrap.Children.Add(mpPad);
                    mWrap.Children.Add(MakeSliderRow("波纹扩散直径", 36, 110, _cfg.MouseRippleSize, "px", delegate(int val)
                    {
                        _cfg.MouseRippleSize = val;
                        _cfg.Save();
                        if (_mouseFx != null) _mouseFx.ApplyConfig(_cfg, _pal);
                    }));
                }
                col.Children.Add(MakeCollapsiblePclCard("可选实验：鼠标点击水波纹（默认已关闭，保护原装鼠标）", "需要纯原装鼠标响应请保持关闭状态", false, mWrap));
            }

            return col;
        }

        private static string ColorToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        private UIElement MakeSliderRow(string label, int min, int max, int initial, string unit, Action<int> onChange)
        {
            Grid g = new Grid { Margin = new Thickness(12, 8, 12, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);

            Slider sl = new Slider { Minimum = min, Maximum = max, Value = initial, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 12, 0) };
            try
            {
                string trackBg = ColorToHex(_pal.IsLight ? Color.FromRgb(0xE2, 0xE8, 0xF0) : Color.FromRgb(0x28, 0x35, 0x48));
                string fillBg = ColorToHex(_pal.Brand);
                string tplXaml = string.Format(
                    "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                    "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{{x:Type Slider}}'>" +
                    "<Grid VerticalAlignment='Center' Height='24'>" +
                    "<Border Height='5' CornerRadius='2.5' Background='{0}' VerticalAlignment='Center'/>" +
                    "<Track x:Name='PART_Track'>" +
                    "<Track.DecreaseRepeatButton>" +
                    "<RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>" +
                    "<RepeatButton.Template><ControlTemplate TargetType='{{x:Type RepeatButton}}'>" +
                    "<Border Height='5' CornerRadius='2.5' Background='{1}' VerticalAlignment='Center'/>" +
                    "</ControlTemplate></RepeatButton.Template>" +
                    "</RepeatButton>" +
                    "</Track.DecreaseRepeatButton>" +
                    "<Track.IncreaseRepeatButton>" +
                    "<RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>" +
                    "<RepeatButton.Template><ControlTemplate TargetType='{{x:Type RepeatButton}}'>" +
                    "<Border Height='16' Background='Transparent'/>" +
                    "</ControlTemplate></RepeatButton.Template>" +
                    "</RepeatButton>" +
                    "</Track.IncreaseRepeatButton>" +
                    "<Track.Thumb>" +
                    "<Thumb Width='16' Height='16' Cursor='Hand'>" +
                    "<Thumb.Template><ControlTemplate TargetType='{{x:Type Thumb}}'>" +
                    "<Border x:Name='th' CornerRadius='8' Background='#FFFFFFFF' BorderBrush='{1}' BorderThickness='2'/>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='th' Property='BorderThickness' Value='3'/></Trigger></ControlTemplate.Triggers>" +
                    "</ControlTemplate></Thumb.Template>" +
                    "</Thumb>" +
                    "</Track.Thumb>" +
                    "</Track>" +
                    "</Grid></ControlTemplate>",
                    trackBg, fillBg);
                ControlTemplate tpl = XamlReader.Parse(tplXaml) as ControlTemplate;
                if (tpl != null) sl.Template = tpl;
            }
            catch { }
            Grid.SetColumn(sl, 1);
            g.Children.Add(sl);

            Border valBadge = new Border
            {
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock valTb = new TextBlock
            {
                Text = initial + " " + unit,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.Brand)
            };
            valBadge.Child = valTb;
            Grid.SetColumn(valBadge, 2);
            g.Children.Add(valBadge);

            sl.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                int v = (int)Math.Round(e.NewValue);
                valTb.Text = v + " " + unit;
                if (onChange != null) onChange(v);
            };
            return g;
        }

        private UIElement MakeToggleRow(string text, bool initial, Action<bool> onChanged)
        {
            string main = text ?? "";
            string sub = "";
            int openParen = main.LastIndexOf("（");
            if (openParen > 2 && main.EndsWith("）"))
            {
                sub = main.Substring(openParen + 1, main.Length - openParen - 2);
                main = main.Substring(0, openParen).Trim();
            }
            return MakeToggleRow(main, sub, initial, onChanged);
        }

        private UIElement MakeToggleRow(string title, string subtitle, bool initial, Action<bool> onChanged)
        {
            bool state = initial;
            Border row = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Brushes.Transparent,
                Padding = new Thickness(12, 8, 12, 8),
                MinHeight = 44,
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel txtCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            txtCol.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                txtCol.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 11,
                    Foreground = ThemeManager.Brush(_pal.TextMuted),
                    Margin = new Thickness(0, 2, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            Grid.SetColumn(txtCol, 0);
            g.Children.Add(txtCol);

            // Animated macOS / iOS Pill Toggle Switch (42 x 24 px)
            Color offTrackCol = _pal.IsLight ? Color.FromRgb(0xCB, 0xD5, 0xE1) : Color.FromRgb(0x33, 0x41, 0x55);
            Color onTrackCol = _pal.Brand;

            Border track = new Border
            {
                Width = 42,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                VerticalAlignment = VerticalAlignment.Center
            };
            SolidColorBrush trackBrush = new SolidColorBrush(state ? onTrackCol : offTrackCol);
            track.Background = trackBrush;

            Border knob = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                BorderThickness = new Thickness(0.5),
                BorderBrush = ThemeManager.Brush(Color.FromArgb(0x28, 0x0F, 0x17, 0x2A)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            TranslateTransform knobSlide = new TranslateTransform(state ? 21.0 : 3.0, 0);
            knob.RenderTransform = knobSlide;
            track.Child = knob;

            Grid.SetColumn(track, 1);
            g.Children.Add(track);
            row.Child = g;

            row.MouseEnter += delegate { row.Background = ThemeManager.Brush(_pal.BgHover); };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate
            {
                state = !state;
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                knobSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 21.0 : 3.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(state ? onTrackCol : offTrackCol, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                if (onChanged != null) onChanged(state);
            };
            return row;
        }

        private UIElement BuildIconsDockPage()
        {
            StackPanel col = new StackPanel();

            StackPanel topRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            Button bAdd = MakeActionButton("＋ 添加本机软件 (.exe) 到交互坞", true);
            bAdd.Click += delegate
            {
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Filter = "可执行程序或快捷方式|*.exe;*.lnk|所有文件|*.*";
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FileName))
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                    _cfg.PinnedItems.Add(new DockItemConfig("custom_" + Math.Abs(dlg.FileName.GetHashCode()), name, dlg.FileName, "", "custom", true));
                    _cfg.Save();
                    _dock.ApplyConfig(_cfg);
                    RenderActivePage(false);
                    ShowToast("已将「" + name + "」固定到光感交互坞");
                }
            };
            topRow.Children.Add(bAdd);
            TextBlock hint = new TextBlock { Text = "提示：直接把桌面快捷方式(.lnk) / 软件(.exe) / 文件夹拖入悬浮栏即可收纳并自动拉长，右键固定图标可排序或移出", FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            topRow.Children.Add(hint);
            col.Children.Add(MakeCard("大厂质感矢量图标与固定应用", topRow));

            StackPanel listStack = new StackPanel();
            for (int i = 0; i < _cfg.PinnedItems.Count; i++)
            {
                int idx = i;
                DockItemConfig item = _cfg.PinnedItems[i];
                Border rowCard = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    BorderBrush = ThemeManager.Brush(_pal.Border),
                    Background = ThemeManager.Brush(_pal.BgSurface2),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                Grid rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                UIElement tile = VectorIcons.BuildAppTile(item.IconKey, item.Target, 34);
                Grid.SetColumn(tile, 0);
                rg.Children.Add(tile);

                StackPanel info = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = item.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextPrimary) });
                info.Children.Add(new TextBlock { Text = item.Target + (string.IsNullOrEmpty(item.Arguments) ? "" : " " + item.Arguments), FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.TextMuted) });
                Grid.SetColumn(info, 1);
                rg.Children.Add(info);

                StackPanel ops = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                CheckBox en = new CheckBox { Content = "显示", IsChecked = item.Enabled, Foreground = ThemeManager.Brush(_pal.TextPrimary), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                en.Checked += delegate { item.Enabled = true; _cfg.Save(); _dock.ApplyConfig(_cfg); };
                en.Unchecked += delegate { item.Enabled = false; _cfg.Save(); _dock.ApplyConfig(_cfg); };
                ops.Children.Add(en);

                if (item.IconKey == "custom")
                {
                    Button rm = MakeActionButton("移除", false);
                    rm.Click += delegate
                    {
                        _cfg.PinnedItems.RemoveAt(idx);
                        _cfg.Save();
                        _dock.ApplyConfig(_cfg);
                        RenderActivePage(false);
                    };
                    ops.Children.Add(rm);
                }
                Grid.SetColumn(ops, 2);
                rg.Children.Add(ops);
                rowCard.Child = rg;
                listStack.Children.Add(rowCard);
            }
            col.Children.Add(MakeCard("当前交互坞图标列表（Apple Squircle + Google 几何风）", listStack));
            return col;
        }

        private UIElement BuildMemoryPage()
        {
            StackPanel col = new StackPanel();

            StackPanel memCardBody = new StackPanel();
            _memDetailTxt = new TextBlock { FontSize = 13, Foreground = ThemeManager.Brush(_pal.TextPrimary), Margin = new Thickness(0, 0, 0, 8) };
            memCardBody.Children.Add(_memDetailTxt);

            Border track = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = ThemeManager.Brush(_pal.BgSurface2), Margin = new Thickness(0, 0, 0, 14), ClipToBounds = true };
            Grid memTrackGrid = new Grid();
            _memBarFillCol = new ColumnDefinition { Width = new GridLength(0.4, GridUnitType.Star) };
            _memBarRestCol = new ColumnDefinition { Width = new GridLength(0.6, GridUnitType.Star) };
            memTrackGrid.ColumnDefinitions.Add(_memBarFillCol);
            memTrackGrid.ColumnDefinitions.Add(_memBarRestCol);
            _memBarFill = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = ThemeManager.Brush(_pal.Success) };
            Grid.SetColumn(_memBarFill, 0);
            memTrackGrid.Children.Add(_memBarFill);
            track.Child = memTrackGrid;
            memCardBody.Children.Add(track);

            WrapPanel btnRow = new WrapPanel();
            Button bTrim = MakeActionButton("一键全局优化系统总内存（整理全机进程工作集）", true);
            bTrim.Margin = new Thickness(0, 0, 10, 6);
            bTrim.Click += delegate
            {
                bTrim.IsEnabled = false;
                bTrim.Content = "正在全局整理内存...";
                Thread t = new Thread(new ThreadStart(delegate
                {
                    MemoryTrimReport rpt = TaskbarEngine.TrimGlobalMemory();
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        bTrim.IsEnabled = true;
                        bTrim.Content = "一键全局优化系统总内存（整理全机进程工作集）";
                        RefreshLiveReadouts();
                        ShowToast(string.Format("全局优化完成：释放 {0:F0} MB（总占用 {1}% → {2}%，已整理 {3} 个进程）",
                            rpt.SavedMb, rpt.LoadBeforePct, rpt.LoadAfterPct, rpt.ProcessesTrimmed));
                        TrackFeatureUse();
                    }));
                }));
                t.IsBackground = true;
                t.Start();
            };
            btnRow.Children.Add(bTrim);

            Button bShortcut = MakeActionButton("创建桌面快捷方式（落地桌面）", false);
            bShortcut.Margin = new Thickness(0, 0, 10, 6);
            bShortcut.Click += delegate
            {
                CreateDesktopShortcut();
                ShowToast("已在桌面创建「HOPEdesktop.lnk」快捷方式！");
            };
            btnRow.Children.Add(bShortcut);
            memCardBody.Children.Add(btnRow);
            col.Children.Add(MakeCard("全局系统内存优化引擎 · 物理内存实时监控", memCardBody));

            StackPanel optStack = new StackPanel();
            optStack.Children.Add(MakeToggleRow("隐藏主窗口到系统托盘时自动执行 GC + 工作集裁剪", _cfg.AutoTrimOnHide, delegate(bool v) { _cfg.AutoTrimOnHide = v; _cfg.Save(); }));
            optStack.Children.Add(MakeToggleRow("关闭主窗口时最小化到托盘（保持后台悬浮坞与动态透明运行）", _cfg.MinimizeToTray, delegate(bool v) { _cfg.MinimizeToTray = v; _cfg.Save(); }));
            optStack.Children.Add(MakeToggleRow("开机自动后台静默启动 HOPEdesktop（直连 EXE，无多余弹窗）", IsAutoStartEnabled(), delegate(bool v) { SetAutoStartEnabled(v); }));
            col.Children.Add(MakeCard("常驻行为与开机自启设置", optStack));

            return col;
        }

        private UIElement BuildUpdatePage()
        {
            StackPanel col = new StackPanel();

            StackPanel cfgStack = new StackPanel();
            cfgStack.Children.Add(new TextBlock
            {
                Text = string.Format("当前版本：v{0} · {1}  |  系统环境：{2}", UpdateManager.CurrentVersion, OsCompatEngine.EditionTag, OsCompatEngine.OsDisplayName),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            });

            Grid urlRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _feedBox = new TextBox
            {
                Text = _cfg.UpdateFeedUrl ?? "",
                FontSize = 12,
                Padding = new Thickness(10, 7, 10, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(_feedBox, 0);
            urlRow.Children.Add(_feedBox);

            Button bSaveFeed = MakeActionButton("保存源地址", false);
            bSaveFeed.Margin = new Thickness(8, 0, 0, 0);
            bSaveFeed.Click += delegate
            {
                _cfg.UpdateFeedUrl = _feedBox.Text != null ? _feedBox.Text.Trim() : "";
                _cfg.Save();
                ShowToast("已保存更新清单地址 (latest.json)");
            };
            Grid.SetColumn(bSaveFeed, 1);
            urlRow.Children.Add(bSaveFeed);
            cfgStack.Children.Add(urlRow);

            WrapPanel actRow = new WrapPanel();
            Button bCheck = MakeActionButton("立即检查更新", true);
            bCheck.Margin = new Thickness(0, 0, 10, 4);
            bCheck.Click += delegate
            {
                string url = _feedBox.Text != null ? _feedBox.Text.Trim() : "";
                _cfg.UpdateFeedUrl = url;
                _cfg.Save();
                RunUpdateCheck(url, false);
            };
            actRow.Children.Add(bCheck);

            Button bDemo = MakeActionButton("加载本地示例新版 (v3.0.1) 测试提醒", false);
            bDemo.Margin = new Thickness(0, 0, 10, 4);
            bDemo.Click += delegate
            {
                string demoPath = System.IO.Path.Combine(_appDir, "demo_release\\latest.json");
                _feedBox.Text = demoPath;
                _cfg.UpdateFeedUrl = demoPath;
                _cfg.Save();
                RunUpdateCheck(demoPath, false);
            };
            actRow.Children.Add(bDemo);

            Button bPrevBread = MakeActionButton("预览赞赏弹窗", false);
            bPrevBread.Margin = new Thickness(0, 0, 10, 4);
            bPrevBread.Click += delegate
            {
                int curUses = Math.Max(10, MonetizationEngine.LoadState().TotalFeatureUses);
                OpenSponsorModal("bread_prompt", curUses, true);
            };
            actRow.Children.Add(bPrevBread);

            Button bOpenPay = MakeActionButton("打开收款码赞赏 / ¥3 激活 Pro", false);
            bOpenPay.Margin = new Thickness(0, 0, 0, 4);
            bOpenPay.Click += delegate { OpenSponsorModal("pro_4k", 0); };
            actRow.Children.Add(bOpenPay);

            cfgStack.Children.Add(actRow);
            cfgStack.Children.Add(MakeToggleRow("启动软件时后台自动检查更新并弹出提醒角标", _cfg.AutoCheckUpdate, delegate(bool v) { _cfg.AutoCheckUpdate = v; _cfg.Save(); }));
            col.Children.Add(MakeCard("版本检查与发布源配置 (latest.json)", cfgStack));

            StackPanel resStack = new StackPanel();
            _updStatusTxt = new TextBlock { Text = "尚未执行检查。点击「立即检查更新」或右侧「加载本地示例新版」体验完整更新流程。", FontSize = 12.5, Foreground = ThemeManager.Brush(_pal.TextSecondary), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            resStack.Children.Add(_updStatusTxt);

            _updTitleTxt = new TextBlock { FontSize = 14, FontWeight = FontWeights.Bold, Foreground = ThemeManager.Brush(_pal.Accent), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 6) };
            resStack.Children.Add(_updTitleTxt);

            _updNotesPanel = new StackPanel { Margin = new Thickness(4, 0, 0, 10) };
            resStack.Children.Add(_updNotesPanel);

            _updProgress = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Value = 0, Foreground = ThemeManager.Brush(_pal.Accent), Background = ThemeManager.Brush(_pal.BgSurface2), BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            resStack.Children.Add(_updProgress);

            _updProgTxt = new TextBlock { FontSize = 11.5, Foreground = ThemeManager.Brush(_pal.TextMuted), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            resStack.Children.Add(_updProgTxt);

            _btnApplyUpdate = MakeActionButton("一键下载校验并重启更新", true);
            _btnApplyUpdate.Visibility = Visibility.Collapsed;
            _btnApplyUpdate.Click += delegate
            {
                if (_latestManifest == null) return;
                _btnApplyUpdate.IsEnabled = false;
                _updProgress.Visibility = Visibility.Visible;
                _updProgTxt.Visibility = Visibility.Visible;
                UpdateManager.DownloadAndApplyAsync(_latestManifest, _appDir,
                    delegate(int pct, string txt)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { _updProgress.Value = pct; _updProgTxt.Text = txt; }));
                    },
                    delegate(bool ok, string msg)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _updProgTxt.Text = msg;
                            if (ok)
                            {
                                _forceExit = true;
                                Close();
                            }
                            else
                            {
                                _btnApplyUpdate.IsEnabled = true;
                                MessageBox.Show("更新失败：\n" + msg, "HOPEdesktop 更新器", MessageBoxButton.OK, MessageBoxImage.Warning);
                            }
                        }));
                    });
            };
            resStack.Children.Add(_btnApplyUpdate);
            col.Children.Add(MakeCard("新版本详情与 SHA256 热更新执行器", resStack));

            if (_latestManifest != null) RenderUpdateResultToPage(_latestManifest);
            col.Children.Add(new TextBlock
            {
                Text = "© 2026 zyyHOPE · 本产品为zyyHOPE研发严禁他人商用",
                FontSize = 11,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Opacity = 0.75,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 2)
            });
            return col;
        }

        private void RunUpdateCheck(string feed, bool silent)
        {
            if (_updStatusTxt != null && !silent) _updStatusTxt.Text = "正在检查更新清单...";
            UpdateManager.CheckAsync(feed, delegate(UpdateCheckResult res)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!res.Success)
                    {
                        if (_updStatusTxt != null && !silent) _updStatusTxt.Text = "检查失败：" + res.ErrorMessage;
                        return;
                    }
                    if (res.HasUpdate && res.Manifest != null)
                    {
                        _latestManifest = res.Manifest;
                        if (_updateBadgeDot != null) _updateBadgeDot.Visibility = Visibility.Visible;
                        RenderUpdateResultToPage(res.Manifest);
                        if (silent)
                        {
                            ShowToast("发现新版本 v" + res.Manifest.version + "！请前往「版本与更新」升级");
                        }
                    }
                    else
                    {
                        _latestManifest = null;
                        if (_updateBadgeDot != null) _updateBadgeDot.Visibility = Visibility.Collapsed;
                        if (_updStatusTxt != null) _updStatusTxt.Text = "当前已是最新版本 (v" + UpdateManager.CurrentVersion + ")。";
                    }
                }));
            });
        }

        private void RenderUpdateResultToPage(UpdateManifest m)
        {
            if (_updStatusTxt == null || m == null) return;
            _updStatusTxt.Text = "检测到可用新版本！";
            _updTitleTxt.Text = string.Format("v{0}  ·  {1}  ({2})", m.version, m.title ?? "功能与体验更新", m.releaseDate ?? "");
            _updTitleTxt.Visibility = Visibility.Visible;
            _updNotesPanel.Children.Clear();
            if (m.changelog != null)
            {
                for (int i = 0; i < m.changelog.Length; i++)
                {
                    _updNotesPanel.Children.Add(new TextBlock
                    {
                        Text = "• " + m.changelog[i],
                        FontSize = 12,
                        Foreground = ThemeManager.Brush(_pal.TextPrimary),
                        Margin = new Thickness(0, 2, 0, 2)
                    });
                }
            }
            _btnApplyUpdate.Visibility = Visibility.Visible;
        }

        private void ApplyTaskbarVisualNow()
        {
            string desc = TaskbarEngine.ApplyStyle(_cfg.TaskbarStyle, _pal.IsLight);
            if (_ovTaskbarTxt != null) _ovTaskbarTxt.Text = desc;
        }

        private void RefreshLiveReadouts()
        {
            GlobalMemorySnapshot gsnap = TaskbarEngine.GetGlobalMemorySnapshot();
            double usedGb = gsnap.UsedPhysMb / 1024.0;
            double totalGb = gsnap.TotalPhysMb / 1024.0;
            double availGb = gsnap.AvailPhysMb / 1024.0;

            if (_ovSelfRamTxt != null)
            {
                string ttbTag = TaskbarEngine.IsTranslucentTBRunning() ? " · TranslucentTB 智能共存" : "";
                _ovSelfRamTxt.Text = string.Format("系统物理内存 {0:F1} / {1:F1} GB ({2}%) · 软件仅占 {3:F1} MB{4}", usedGb, totalGb, gsnap.MemoryLoadPct, gsnap.SelfWorkingSetMb, ttbTag);
            }
            if (_ovDockTxt != null)
            {
                if (!_cfg.DockEnabled)
                {
                    _ovDockTxt.Text = "已暂停";
                }
                else if (_cfg.UseCustomPosition)
                {
                    _ovDockTxt.Text = string.Format("自由悬浮 ({0:F0}, {1:F0}) · 歌词波纹{2}", _cfg.CustomX, _cfg.CustomY, _cfg.ShowLyricsPill ? "开" : "关");
                }
                else
                {
                    _ovDockTxt.Text = string.Format("已启用 ({0} · 圆角 {1}px)", _cfg.DockPosition, _cfg.DockCornerRadius);
                }
            }
            if (_ovTaskbarTxt != null)
            {
                _ovTaskbarTxt.Text = _cfg.HideNativeTaskbar
                    ? "单任务栏沉浸模式（已隐藏系统原生栏）"
                    : (TaskbarEngine.IsTranslucentTBRunning()
                        ? "检测到本机 TranslucentTB 运行中 · 已自动避让不干扰"
                        : ("未检测到 TranslucentTB · 内置透明引擎已接管（" + TaskbarEngine.ApplyStyle(_cfg.TaskbarStyle, _pal.IsLight) + "）"));
            }
            if (_memDetailTxt != null)
            {
                _memDetailTxt.Text = string.Format("系统物理内存已用：{0:F1} / {1:F1} GB（总占用 {2}%）  |  剩余可用：{3:F1} GB  |  本软件仅占 {4:F1} MB",
                    usedGb, totalGb, gsnap.MemoryLoadPct, availGb, gsnap.SelfWorkingSetMb);
            }
            if (_memBarFill != null && _memBarFillCol != null && _memBarRestCol != null)
            {
                double pct = Math.Min(1.0, Math.Max(0.05, gsnap.MemoryLoadPct / 100.0));
                _memBarFillCol.Width = new GridLength(pct, GridUnitType.Star);
                _memBarRestCol.Width = new GridLength(Math.Max(0.001, 1.0 - pct), GridUnitType.Star);
                Color barColor = gsnap.MemoryLoadPct < 70 ? _pal.Success : (gsnap.MemoryLoadPct < 86 ? _pal.Accent : _pal.Danger);
                _memBarFill.Background = ThemeManager.Brush(barColor);
            }
        }

        private void ShowToast(string msg)
        {
            if (_statusToast == null) return;
            _statusToastText.Text = msg;
            _statusToast.BeginAnimation(UIElement.OpacityProperty, null);
            DoubleAnimation fade = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140));
            _statusToast.BeginAnimation(UIElement.OpacityProperty, fade);

            DispatcherTimer hideT = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            hideT.Tick += delegate
            {
                hideT.Stop();
                _statusToast.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)));
            };
            hideT.Start();
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (rk != null) return rk.GetValue("GezhiAuraBarStudio") != null;
                }
            }
            catch { }
            return false;
        }

        private void SetAutoStartEnabled(bool enable)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (rk == null) return;
                    if (enable)
                    {
                        string exe = Assembly.GetExecutingAssembly().Location;
                        rk.SetValue("GezhiAuraBarStudio", "\"" + exe + "\" --tray");
                    }
                    else
                    {
                        rk.DeleteValue("GezhiAuraBarStudio", false);
                    }
                }
            }
            catch { }
        }

        public static void EnsureDesktopShortcut(bool forceOverwrite)
        {
            try
            {
                string exe = System.IO.Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                string deskDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnk = System.IO.Path.Combine(deskDir, "HOPEdesktop.lnk");
                if (!forceOverwrite && File.Exists(lnk))
                {
                    try
                    {
                        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                        if (shellType != null)
                        {
                            object shell = Activator.CreateInstance(shellType);
                            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                            object tp = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                            string curTarget = tp != null ? tp.ToString().Trim() : "";
                            if (!string.IsNullOrEmpty(curTarget) && File.Exists(curTarget) &&
                                string.Equals(System.IO.Path.GetFullPath(curTarget), exe, StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }
                        }
                    }
                    catch { }
                }
                CreateDesktopShortcut();
            }
            catch { }
        }

        public static void CreateDesktopShortcut()
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                string dir = System.IO.Path.GetDirectoryName(exe);
                string deskDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string oldLnk = System.IO.Path.Combine(deskDir, "格致灵栏 AuraBar.lnk");
                try { if (File.Exists(oldLnk)) File.Delete(oldLnk); } catch { }
                string lnk = System.IO.Path.Combine(deskDir, "HOPEdesktop.lnk");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type scT = sc.GetType();
                scT.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { exe });
                scT.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { dir });
                scT.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
                scT.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "HOPEdesktop 全桌面琉璃化与悬浮交互工坊" });
                scT.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }
    }
}
